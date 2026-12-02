using Maalca.Application.Common;
using Maalca.Application.Common.DTOs;
using Maalca.Application.Common.Interfaces;
using Maalca.Application.Services;
using Maalca.Domain.Entities;
using Maalca.Domain.Enums;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Application.Creator;

/// <summary>
/// Revisión humana de una traducción. La IA hace el borrador (WorkTranslationService); una revisora con un enlace
/// firmado —sin cuenta de MaalCa, y que solo abre esta obra en este idioma— compara con el original, corrige y
/// valida capítulo por capítulo. Mientras haya una revisora activa, el autor solo publica capítulos validados.
///
/// Una revisora activa por obra e idioma: asignar otra retira a la anterior (su enlace deja de servir). Cotización =
/// palabras del original × precio por 1,000 palabras del extra de plataforma "editorial-traduccion" (/ops/precios),
/// guardada al asignar.
/// </summary>
public class TranslationReviewService : ITranslationReviewService
{
    public const string PriceKey = "editorial-traduccion";
    private const int MaxChapterChars = 400_000;

    private readonly AppDbContext _db;
    private readonly IReaderMailer _mailer;
    private readonly SignedIdTokens _tokens;

    public TranslationReviewService(AppDbContext db, IReaderMailer mailer, SignedIdTokens tokens)
    {
        _db = db;
        _mailer = mailer;
        _tokens = tokens;
    }

    // ── Panel del autor ──────────────────────────────────────────────────────────

    public async Task<TranslationReviewPanelDto?> GetPanelAsync(Guid affiliateId, Guid workId, string language)
    {
        var lang = Lang(language);
        if (!await _db.Works.AnyAsync(w => w.Id == workId && w.AffiliateId == affiliateId)) return null;

        var words = await _db.WorkChapters.Where(c => c.WorkId == workId).SumAsync(c => c.WordCount);
        var chapters = await _db.WorkChapters.CountAsync(c => c.WorkId == workId);
        var price = await PriceAsync();
        var reviewers = await _db.WorkTranslationReviewers.AsNoTracking()
            .Where(x => x.WorkId == workId && x.Language == lang)
            .OrderBy(x => x.Status == "active" ? 0 : 1).ThenByDescending(x => x.CreatedAt)
            .ToListAsync();
        var ids = reviewers.Select(r => r.Id).ToList();
        var validated = await _db.WorkChapterTranslations.AsNoTracking()
            .Where(t => t.ValidatedByReviewerId != null && ids.Contains(t.ValidatedByReviewerId.Value) && t.ValidatedAt != null)
            .GroupBy(t => t.ValidatedByReviewerId!.Value).Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count);

        return new TranslationReviewPanelDto(lang, words, chapters, price, Quote(words, price),
            reviewers.Select(r => new TranslationReviewerDto(
                r.Id, r.Name, r.Email, r.Status, r.QuotedWords, r.PricePer1000Usd, r.QuoteUsd,
                r.CreatedAt, r.LastSentAt, r.LastSeenAt, validated.GetValueOrDefault(r.Id), Url(r.Id))).ToList());
    }

    public async Task<TranslationReviewPanelDto?> AssignAsync(Guid affiliateId, Guid workId, string language, AssignTranslationReviewerRequest r)
    {
        var lang = Lang(language);
        var work = await _db.Works.Include(w => w.Affiliate).FirstOrDefaultAsync(w => w.Id == workId && w.AffiliateId == affiliateId);
        if (work is null) return null;

        var name = r.Name?.Trim() ?? "";
        var email = r.Email?.Trim().ToLowerInvariant() ?? "";
        if (name.Length is < 2 or > 160) throw new ArgumentException("Escribe el nombre de la revisora (2 a 160 caracteres).");
        if (email.Length > 256 || !System.Net.Mail.MailAddress.TryCreate(email, out _)) throw new ArgumentException("El correo de la revisora no es válido.");

        var now = DateTime.UtcNow;
        foreach (var old in await _db.WorkTranslationReviewers.Where(x => x.WorkId == workId && x.Language == lang && x.Status == "active").ToListAsync())
        {
            old.Status = "revoked";
            old.UpdatedAt = now;
        }

        var words = await _db.WorkChapters.Where(c => c.WorkId == workId).SumAsync(c => c.WordCount);
        var price = await PriceAsync();
        var reviewer = new WorkTranslationReviewer
        {
            WorkId = workId, Language = lang, Name = name, Email = email, Status = "active",
            QuotedWords = words, PricePer1000Usd = price, QuoteUsd = Quote(words, price), CreatedAt = now,
        };
        _db.WorkTranslationReviewers.Add(reviewer);

        // Crédito al leer la traducción, si el autor no puso uno.
        var settings = await _db.WorkTranslationSettings.FirstOrDefaultAsync(s => s.WorkId == workId && s.Language == lang);
        if (settings is null)
        {
            settings = new WorkTranslationSettings { WorkId = workId, Language = lang, CreatedAt = now };
            _db.WorkTranslationSettings.Add(settings);
        }
        if (string.IsNullOrWhiteSpace(settings.Credit)) settings.Credit = $"Translated by {name}";

        await _db.SaveChangesAsync();
        // Si el correo no sale, la asignación queda igual: el panel muestra "sin enviar" y el enlace para copiar.
        await SendAsync(work, reviewer);
        return await GetPanelAsync(affiliateId, workId, lang);
    }

    public async Task<TranslationReviewPanelDto?> ResendAsync(Guid affiliateId, Guid workId, string language, Guid reviewerId)
    {
        var lang = Lang(language);
        var work = await _db.Works.Include(w => w.Affiliate).FirstOrDefaultAsync(w => w.Id == workId && w.AffiliateId == affiliateId);
        if (work is null) return null;
        var reviewer = await _db.WorkTranslationReviewers.FirstOrDefaultAsync(x => x.Id == reviewerId && x.WorkId == workId && x.Language == lang);
        if (reviewer is null) return null;
        if (reviewer.Status != "active") throw new ArgumentException("Esta revisora fue retirada. Asígnala de nuevo.");
        if (!await SendAsync(work, reviewer))
            throw new InvalidOperationException("No se pudo enviar el correo. Copia el enlace y mándaselo tú.");
        return await GetPanelAsync(affiliateId, workId, lang);
    }

    public async Task<TranslationReviewPanelDto?> RevokeAsync(Guid affiliateId, Guid workId, string language, Guid reviewerId)
    {
        var lang = Lang(language);
        if (!await _db.Works.AnyAsync(w => w.Id == workId && w.AffiliateId == affiliateId)) return null;
        var reviewer = await _db.WorkTranslationReviewers.FirstOrDefaultAsync(x => x.Id == reviewerId && x.WorkId == workId && x.Language == lang);
        if (reviewer is null) return null;
        reviewer.Status = "revoked";
        reviewer.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return await GetPanelAsync(affiliateId, workId, lang);
    }

    private async Task<bool> SendAsync(Work work, WorkTranslationReviewer reviewer)
    {
        if (work.Affiliate is null) return false;
        var sent = await _mailer.SendTranslationReviewAsync(work.Affiliate, reviewer.Email, reviewer.Name, work.Title, reviewer.Language, Url(reviewer.Id));
        if (!sent) return false;
        reviewer.LastSentAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return true;
    }

    // ── Lado de la revisora (enlace firmado) ─────────────────────────────────────

    public async Task<PublicTranslationReviewDto?> GetPublicAsync(string token)
    {
        var reviewer = await ReviewerAsync(token, touch: true);
        if (reviewer is null) return null;
        var work = await _db.Works.AsNoTracking().Include(w => w.Affiliate).FirstAsync(w => w.Id == reviewer.WorkId);
        var settings = await _db.WorkTranslationSettings.AsNoTracking().FirstOrDefaultAsync(s => s.WorkId == work.Id && s.Language == reviewer.Language);
        var chapters = await _db.WorkChapters.AsNoTracking().Where(c => c.WorkId == work.Id).OrderBy(c => c.Number)
            .Select(c => new { c.Id, c.Number, c.Title, c.ContentHtml, c.WordCount }).ToListAsync();
        var translations = await _db.WorkChapterTranslations.AsNoTracking()
            .Where(t => t.WorkId == work.Id && t.Language == reviewer.Language).ToDictionaryAsync(t => t.ChapterId);

        return new PublicTranslationReviewDto(work.Title, work.Byline ?? work.Affiliate?.Name ?? "", reviewer.Language, reviewer.Name,
            settings?.Brief, settings?.Glossary,
            chapters.Select(c =>
            {
                translations.TryGetValue(c.Id, out var t);
                return new PublicReviewChapterRefDto(c.Id, c.Number, c.Title, c.WordCount, t?.Status, t?.Title,
                    t is not null && Stale(t, c.Title, c.ContentHtml), t?.ValidatedAt is not null);
            }).ToList());
    }

    public async Task<PublicReviewChapterDto?> GetPublicChapterAsync(string token, Guid chapterId)
    {
        var reviewer = await ReviewerAsync(token);
        if (reviewer is null) return null;
        var ch = await _db.WorkChapters.AsNoTracking().FirstOrDefaultAsync(c => c.Id == chapterId && c.WorkId == reviewer.WorkId);
        if (ch is null) return null;
        var t = await _db.WorkChapterTranslations.AsNoTracking().FirstOrDefaultAsync(x => x.ChapterId == chapterId && x.Language == reviewer.Language);
        return ToChapter(ch, t);
    }

    public async Task<PublicReviewChapterDto?> SavePublicChapterAsync(string token, Guid chapterId, SaveReviewChapterRequest r)
    {
        var reviewer = await ReviewerAsync(token);
        if (reviewer is null) return null;
        var ch = await _db.WorkChapters.AsNoTracking().FirstOrDefaultAsync(c => c.Id == chapterId && c.WorkId == reviewer.WorkId);
        if (ch is null) return null;
        var title = r.Title?.Trim() ?? "";
        if (title.Length is 0 or > 200) throw new ArgumentException("El título traducido va de 1 a 200 caracteres.");
        if (r.ContentHtml is { Length: > MaxChapterChars }) throw new ArgumentException("El capítulo es demasiado largo.");

        var now = DateTime.UtcNow;
        var t = await _db.WorkChapterTranslations.FirstOrDefaultAsync(x => x.ChapterId == chapterId && x.Language == reviewer.Language);
        if (t is null)
        {
            t = new WorkChapterTranslation { WorkId = reviewer.WorkId, ChapterId = chapterId, Language = reviewer.Language, CreatedAt = now };
            _db.WorkChapterTranslations.Add(t);
        }
        if (t.Status == "generating") throw new ArgumentException("El borrador de este capítulo se está generando. Espera un momento y recarga.");

        var html = HtmlScrub.SanitizeRichText(r.ContentHtml);
        var changed = t.Title != title || t.ContentHtml != html;
        t.Title = title;
        t.ContentHtml = html;
        t.WordCount = WorkService.CountWords(html);
        t.Status = t.Status == "published" ? "published" : "draft";
        t.Error = null;
        t.ReviewedAt = now;
        t.SourceHash = WorkTranslationService.Hash(ch.Title, ch.ContentHtml);
        t.UpdatedAt = now;
        if (r.Validate)
        {
            t.ValidatedAt = now;
            t.ValidatedByReviewerId = reviewer.Id;
        }
        else if (changed)
        {
            t.ValidatedAt = null;
            t.ValidatedByReviewerId = null;
        }
        await _db.SaveChangesAsync();
        return ToChapter(ch, t);
    }

    public async Task<PublicReviewChapterDto?> ValidatePublicChapterAsync(string token, Guid chapterId, bool validated)
    {
        var reviewer = await ReviewerAsync(token);
        if (reviewer is null) return null;
        var ch = await _db.WorkChapters.AsNoTracking().FirstOrDefaultAsync(c => c.Id == chapterId && c.WorkId == reviewer.WorkId);
        if (ch is null) return null;
        var t = await _db.WorkChapterTranslations.FirstOrDefaultAsync(x => x.ChapterId == chapterId && x.Language == reviewer.Language);
        if (t is null || string.IsNullOrWhiteSpace(t.ContentHtml)) throw new ArgumentException("Este capítulo todavía no tiene traducción que validar.");
        if (t.Status is "queued" or "generating") throw new ArgumentException("El borrador de este capítulo todavía se está generando.");
        if (validated && Stale(t, ch.Title, ch.ContentHtml))
            throw new ArgumentException("El autor cambió el original después de esta traducción. Revísala contra el texto nuevo y guarda antes de validar.");

        t.ValidatedAt = validated ? DateTime.UtcNow : null;
        t.ValidatedByReviewerId = validated ? reviewer.Id : null;
        t.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return ToChapter(ch, t);
    }

    // ── Apoyo ────────────────────────────────────────────────────────────────────

    private async Task<WorkTranslationReviewer?> ReviewerAsync(string token, bool touch = false)
    {
        var id = _tokens.Read(SignedIdTokens.TranslationReview, token);
        if (id is null) return null;
        var reviewer = await _db.WorkTranslationReviewers.FirstOrDefaultAsync(x => x.Id == id && x.Status == "active");
        if (reviewer is not null && touch)
        {
            reviewer.LastSeenAt = DateTime.UtcNow;
            await _db.SaveChangesAsync();
        }
        return reviewer;
    }

    private async Task<decimal?> PriceAsync()
    {
        var addOn = await _db.PlatformAddOns.AsNoTracking()
            .FirstOrDefaultAsync(a => a.Key == PriceKey && a.Active && a.Unit == AddOnUnit.Per1000Words);
        return addOn?.Price;
    }

    private static decimal? Quote(int words, decimal? per1000) => per1000 is null ? null : Math.Round(words / 1000m * per1000.Value, 2);

    private string Url(Guid reviewerId) => $"{ReaderMailer.WebUrl ?? "https://maalca.com"}/traduccion/{_tokens.Issue(SignedIdTokens.TranslationReview, reviewerId)}";

    private static bool Stale(WorkChapterTranslation t, string title, string? html)
        => t.Status is "draft" or "published" && t.SourceHash is not null && t.SourceHash != WorkTranslationService.Hash(title, html);

    private static PublicReviewChapterDto ToChapter(WorkChapter ch, WorkChapterTranslation? t)
        => new(ch.Id, ch.Number, ch.Title, ch.ContentHtml, t?.Status, t?.Title, t?.ContentHtml,
            t is not null && Stale(t, ch.Title, ch.ContentHtml), t?.ValidatedAt);

    private static string Lang(string language)
    {
        var l = (language ?? "").Trim().ToLowerInvariant();
        if (!WorkTranslationService.Languages.ContainsKey(l)) throw new ArgumentException($"Idioma no disponible: {language}.");
        return l;
    }
}
