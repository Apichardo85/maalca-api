using System.Text.RegularExpressions;
using Maalca.Application.Common.DTOs;
using Maalca.Application.Common.Interfaces;
using Maalca.Domain.Entities;
using Maalca.Domain.Enums;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Application.Creator;

/// <summary>
/// Página literaria (LiteraryProfile) y colecciones del sello (ImprintCollection).
///
/// Decisiones:
/// - Texto plano con saltos de línea: un poema pierde sus versos si pasa por un saneador de HTML. Se guarda
///   tal cual (recortado) y la web lo pinta como texto con white-space: pre-line.
/// - El fragmento apunta a una obra por llave y solo a una del propio espacio; si la obra se borra, el
///   fragmento se queda sin obra (FK SET NULL) en vez de romperse.
/// - Colecciones: solo un sello las tiene. Una obra entra solo en una colección del sello con el que sale
///   (Work.ImprintId == colección.ImprintId); WorkService y ImprintService la sueltan si eso deja de cumplirse.
/// - En público, un sello lista solo autores con contrato activo y espacio publicado; un autor, solo sellos
///   publicados con los que tiene contrato activo.
/// </summary>
public class LiteraryService : ILiteraryService
{
    private static readonly Regex HexColor = new("^#[0-9A-Fa-f]{6}$", RegexOptions.Compiled);
    private static readonly Regex EmailRx = new(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.Compiled);
    private static readonly BusinessType[] LiteraryTypes = { BusinessType.Creator, BusinessType.Publisher };

    private readonly AppDbContext _db;

    public LiteraryService(AppDbContext db) => _db = db;

    // ── Perfil ─────────────────────────────────────────────────────────────────────

    public async Task<LiteraryProfileDto> GetProfileAsync(Guid affiliateId)
    {
        var p = await _db.LiteraryProfiles.AsNoTracking().FirstOrDefaultAsync(x => x.AffiliateId == affiliateId);
        return ToDto(p);
    }

    public async Task<LiteraryProfileDto> UpsertProfileAsync(Guid affiliateId, UpsertLiteraryProfileRequest r)
    {
        var type = await _db.Affiliates.Where(a => a.Id == affiliateId).Select(a => (BusinessType?)a.BusinessType).FirstOrDefaultAsync();
        if (type is null || !LiteraryTypes.Contains(type.Value))
            throw new InvalidOperationException("La página literaria es de autores y sellos.");

        if (r.FragmentWorkId is Guid wid && !await _db.Works.AnyAsync(w => w.Id == wid && w.AffiliateId == affiliateId))
            throw new ArgumentException("Página: el fragmento debe ser de una obra tuya.");
        var email = Clip(r.SubmissionsEmail, 254);
        if (email is not null && !EmailRx.IsMatch(email))
            throw new ArgumentException("Página: el correo para publicar no es válido.");

        var p = await _db.LiteraryProfiles.FirstOrDefaultAsync(x => x.AffiliateId == affiliateId);
        if (p is null)
        {
            p = new LiteraryProfile { AffiliateId = affiliateId };
            _db.LiteraryProfiles.Add(p);
        }
        else p.UpdatedAt = DateTime.UtcNow;

        p.PhotoUrl = HttpUrl(Clip(r.PhotoUrl, 500));
        p.Bio = Text(r.Bio, 4000);
        p.BioEn = Text(r.BioEn, 4000);
        p.FragmentText = Text(r.FragmentText, 2000);
        p.FragmentTextEn = Text(r.FragmentTextEn, 2000);
        p.FragmentWorkId = r.FragmentWorkId;
        // Lo del sello solo tiene sentido en un sello; en un autor se guarda vacío.
        var imprint = type == BusinessType.Publisher;
        p.Manifesto = imprint ? Text(r.Manifesto, 4000) : null;
        p.ManifestoEn = imprint ? Text(r.ManifestoEn, 4000) : null;
        p.SubmissionsText = imprint ? Text(r.SubmissionsText, 2000) : null;
        p.SubmissionsTextEn = imprint ? Text(r.SubmissionsTextEn, 2000) : null;
        p.SubmissionsEmail = imprint ? email?.ToLowerInvariant() : null;

        await _db.SaveChangesAsync();
        return ToDto(p);
    }

    // ── Colecciones ────────────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<ImprintCollectionDto>> GetCollectionsAsync(Guid imprintId)
    {
        await RequirePublisherAsync(imprintId);
        return await CollectionsAsync(imprintId, publishedOnly: false);
    }

    public async Task<ImprintCollectionDto> CreateCollectionAsync(Guid imprintId, UpsertImprintCollectionRequest r)
    {
        await RequirePublisherAsync(imprintId);
        var c = new ImprintCollection { ImprintId = imprintId };
        ApplyCollection(c, r);
        c.Slug = await UniqueCollectionSlugAsync(imprintId, c.Name, null);
        if (r.SortOrder is null)
            c.SortOrder = (await _db.ImprintCollections.Where(x => x.ImprintId == imprintId).MaxAsync(x => (int?)x.SortOrder) ?? -1) + 1;
        _db.ImprintCollections.Add(c);
        await _db.SaveChangesAsync();
        return ToDto(c, 0);
    }

    public async Task<ImprintCollectionDto?> UpdateCollectionAsync(Guid imprintId, Guid collectionId, UpsertImprintCollectionRequest r)
    {
        await RequirePublisherAsync(imprintId);
        var c = await _db.ImprintCollections.FirstOrDefaultAsync(x => x.Id == collectionId && x.ImprintId == imprintId);
        if (c is null) return null;
        var oldName = c.Name;
        ApplyCollection(c, r);
        if (!string.Equals(oldName, c.Name, StringComparison.Ordinal))
            c.Slug = await UniqueCollectionSlugAsync(imprintId, c.Name, c.Id);
        c.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        var count = await _db.Works.CountAsync(w => w.CollectionId == c.Id);
        return ToDto(c, count);
    }

    public async Task<bool> DeleteCollectionAsync(Guid imprintId, Guid collectionId)
    {
        await RequirePublisherAsync(imprintId);
        var c = await _db.ImprintCollections.FirstOrDefaultAsync(x => x.Id == collectionId && x.ImprintId == imprintId);
        if (c is null) return false;
        // Las obras no se tocan: solo dejan de estar en la colección (FK SET NULL).
        _db.ImprintCollections.Remove(c);
        await _db.SaveChangesAsync();
        return true;
    }

    public async Task<bool> SetWorkCollectionAsync(Guid imprintId, Guid workId, Guid? collectionId)
    {
        await RequirePublisherAsync(imprintId);
        var work = await _db.Works.FirstOrDefaultAsync(w => w.Id == workId && w.ImprintId == imprintId);
        if (work is null) return false;
        if (collectionId is Guid cid && !await _db.ImprintCollections.AnyAsync(c => c.Id == cid && c.ImprintId == imprintId))
            throw new ArgumentException("Colección: no es de este sello.");
        work.CollectionId = collectionId;
        work.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return true;
    }

    // ── Público ────────────────────────────────────────────────────────────────────

    public async Task<PublicLiteraryDto?> GetPublicAsync(string slug)
    {
        var owner = await _db.Affiliates.AsNoTracking()
            .Where(a => a.Slug == slug && a.Published && LiteraryTypes.Contains(a.BusinessType))
            .Select(a => new { a.Id, a.BusinessType })
            .FirstOrDefaultAsync();
        if (owner is null) return null;
        var isImprint = owner.BusinessType == BusinessType.Publisher;

        var p = await _db.LiteraryProfiles.AsNoTracking().FirstOrDefaultAsync(x => x.AffiliateId == owner.Id);

        PublicFragmentDto? fragment = null;
        if (p is not null && (!string.IsNullOrWhiteSpace(p.FragmentText) || !string.IsNullOrWhiteSpace(p.FragmentTextEn)))
        {
            // La obra solo se nombra si está publicada (un borrador no se enlaza).
            var work = p.FragmentWorkId is Guid wid
                ? await _db.Works.AsNoTracking().Where(w => w.Id == wid && w.Status == "published")
                    .Select(w => new { w.Title, w.TitleEn, w.Slug }).FirstOrDefaultAsync()
                : null;
            fragment = new PublicFragmentDto(p.FragmentText, p.FragmentTextEn, work?.Title, work?.TitleEn, work?.Slug);
        }

        var authors = new List<PublicLiteraryLinkDto>();
        var imprints = new List<PublicLiteraryLinkDto>();
        if (isImprint)
        {
            var rows = await _db.ImprintAuthors.AsNoTracking()
                .Where(c => c.ImprintId == owner.Id && c.Status == "active" && c.Author!.Published)
                .Select(c => new { c.AuthorId, c.Author!.Name, c.Author.Slug, c.Author.LogoUrl })
                .ToListAsync();
            var ids = rows.Select(r => r.AuthorId).ToList();
            var photos = await _db.LiteraryProfiles.AsNoTracking().Where(x => ids.Contains(x.AffiliateId))
                .ToDictionaryAsync(x => x.AffiliateId, x => x.PhotoUrl);
            var counts = await _db.Works.AsNoTracking()
                .Where(w => w.ImprintId == owner.Id && w.Status == "published" && ids.Contains(w.AffiliateId))
                .GroupBy(w => w.AffiliateId).Select(g => new { g.Key, N = g.Count() })
                .ToDictionaryAsync(x => x.Key, x => x.N);
            authors = rows
                .Select(r => new PublicLiteraryLinkDto(r.Name, r.Slug, r.LogoUrl, photos.GetValueOrDefault(r.AuthorId), counts.GetValueOrDefault(r.AuthorId)))
                .OrderByDescending(a => a.WorkCount).ThenBy(a => a.Name)
                .ToList();
        }
        else
        {
            var rows = await _db.ImprintAuthors.AsNoTracking()
                .Where(c => c.AuthorId == owner.Id && c.Status == "active" && c.Imprint!.Published)
                .Select(c => new { c.ImprintId, c.Imprint!.Name, c.Imprint.Slug, c.Imprint.LogoUrl })
                .ToListAsync();
            var ids = rows.Select(r => r.ImprintId).ToList();
            var counts = await _db.Works.AsNoTracking()
                .Where(w => w.AffiliateId == owner.Id && w.Status == "published" && w.ImprintId != null && ids.Contains(w.ImprintId!.Value))
                .GroupBy(w => w.ImprintId!.Value).Select(g => new { g.Key, N = g.Count() })
                .ToDictionaryAsync(x => x.Key, x => x.N);
            imprints = rows
                .Select(r => new PublicLiteraryLinkDto(r.Name, r.Slug, r.LogoUrl, null, counts.GetValueOrDefault(r.ImprintId)))
                .OrderByDescending(i => i.WorkCount).ToList();
        }

        var collections = isImprint ? await CollectionsAsync(owner.Id, publishedOnly: true) : Array.Empty<ImprintCollectionDto>();

        return new PublicLiteraryDto(
            isImprint ? "imprint" : "author",
            p?.PhotoUrl, p?.Bio, p?.BioEn, fragment,
            isImprint ? p?.Manifesto : null, isImprint ? p?.ManifestoEn : null,
            isImprint ? p?.SubmissionsText : null, isImprint ? p?.SubmissionsTextEn : null,
            isImprint ? p?.SubmissionsEmail : null,
            collections, authors, imprints);
    }

    // ── Apoyo ──────────────────────────────────────────────────────────────────────

    private async Task<IReadOnlyList<ImprintCollectionDto>> CollectionsAsync(Guid imprintId, bool publishedOnly)
    {
        var rows = await _db.ImprintCollections.AsNoTracking()
            .Where(c => c.ImprintId == imprintId)
            .OrderBy(c => c.SortOrder).ThenBy(c => c.Name)
            .ToListAsync();
        var ids = rows.Select(c => c.Id).ToList();
        var counts = await _db.Works.AsNoTracking()
            .Where(w => w.CollectionId != null && ids.Contains(w.CollectionId!.Value)
                        && (!publishedOnly || w.Status == "published" || w.Announce))
            .GroupBy(w => w.CollectionId!.Value).Select(g => new { g.Key, N = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.N);
        return rows.Select(c => ToDto(c, counts.GetValueOrDefault(c.Id))).ToList();
    }

    private async Task RequirePublisherAsync(Guid imprintId)
    {
        if (!await _db.Affiliates.AnyAsync(a => a.Id == imprintId && a.BusinessType == BusinessType.Publisher))
            throw new InvalidOperationException("Este espacio no es un sello editorial.");
    }

    private static void ApplyCollection(ImprintCollection c, UpsertImprintCollectionRequest r)
    {
        var name = Clip(r.Name, 80);
        if (name is null) throw new ArgumentException("Colección: falta el nombre.");
        var color = (r.Color ?? string.Empty).Trim();
        if (color.Length > 0 && !HexColor.IsMatch(color)) throw new ArgumentException("Colección: el color va como #RRGGBB.");
        c.Name = name;
        c.NameEn = Clip(r.NameEn, 80);
        c.Genre = Clip(r.Genre, 60);
        c.GenreEn = Clip(r.GenreEn, 60);
        c.Description = Text(r.Description, 600);
        c.DescriptionEn = Text(r.DescriptionEn, 600);
        if (color.Length > 0) c.Color = color.ToUpperInvariant();
        if (r.SortOrder is int order) c.SortOrder = Math.Clamp(order, 0, 10_000);
    }

    private async Task<string> UniqueCollectionSlugAsync(Guid imprintId, string name, Guid? exceptId)
    {
        var baseSlug = Slugify(name);
        if (baseSlug.Length == 0) baseSlug = "coleccion";
        var slug = baseSlug;
        for (var i = 2; await _db.ImprintCollections.AnyAsync(c => c.ImprintId == imprintId && c.Slug == slug && c.Id != exceptId); i++)
            slug = $"{baseSlug}-{i}";
        return slug;
    }

    private static string Slugify(string value)
    {
        var normalized = value.Normalize(System.Text.NormalizationForm.FormD);
        var sb = new System.Text.StringBuilder();
        foreach (var ch in normalized)
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch) == System.Globalization.UnicodeCategory.NonSpacingMark) continue;
            var c = char.ToLowerInvariant(ch);
            if (c is >= 'a' and <= 'z' or >= '0' and <= '9') sb.Append(c);
            else if (sb.Length > 0 && sb[^1] != '-') sb.Append('-');
        }
        var s = sb.ToString().Trim('-');
        return s.Length > 80 ? s[..80].Trim('-') : s;
    }

    private static LiteraryProfileDto ToDto(LiteraryProfile? p) => p is null
        ? new LiteraryProfileDto(null, null, null, null, null, null, null, null, null, null, null)
        : new LiteraryProfileDto(p.PhotoUrl, p.Bio, p.BioEn, p.FragmentText, p.FragmentTextEn, p.FragmentWorkId,
            p.Manifesto, p.ManifestoEn, p.SubmissionsText, p.SubmissionsTextEn, p.SubmissionsEmail);

    private static ImprintCollectionDto ToDto(ImprintCollection c, int count)
        => new(c.Id, c.Name, c.NameEn, c.Slug, c.Genre, c.GenreEn, c.Description, c.DescriptionEn, c.Color, c.SortOrder, count);

    private static string? Clip(string? value, int max)
    {
        var v = value?.Trim();
        if (string.IsNullOrEmpty(v)) return null;
        return v.Length > max ? v[..max] : v;
    }

    /// <summary>Texto plano multilínea: normaliza saltos, recorta los bordes y quita líneas vacías de más.</summary>
    private static string? Text(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var v = value.Replace("\r\n", "\n").Replace('\r', '\n').Trim();
        v = Regex.Replace(v, "\n{3,}", "\n\n");
        return v.Length > max ? v[..max] : v;
    }

    private static string? HttpUrl(string? url)
    {
        if (url is null) return null;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
            throw new ArgumentException("Página: la foto debe ser una dirección http(s).");
        return url;
    }
}
