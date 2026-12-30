using System.Text.RegularExpressions;
using Maalca.Application.Common;
using Maalca.Application.Common.DTOs;
using Maalca.Application.Common.Interfaces;
using Maalca.Domain.Entities;
using Maalca.Domain.Enums;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Primitives;

namespace Maalca.Application.Services;

/// <summary>
/// Contenido de plataforma de la home de maalca.com, editable desde /ops/sitio (plan del rebrand, 2026-12-29).
/// La home no lee clientes: lee tipos de negocio, bloques, preguntas, medios y secciones que MaalCa controla.
/// Los módulos de cada tipo no se guardan: salen de ModuleCatalog, así un módulo nuevo aparece solo.
///
/// El payload público se cachea 5 min por idioma y país, y cualquier escritura lo invalida. Los textos sueltos
/// (PlatformContent) no entran en esa caché: se leen de IPlatformContentService, que tiene la suya, para que
/// editar un titular se vea enseguida sin depender de esta.
/// </summary>
public class PlatformSiteService : IPlatformSiteService
{
    private static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(5);
    private static CancellationTokenSource _cacheReset = new();
    private static readonly object CacheResetLock = new();

    private static readonly Regex YouTubeIdPattern = new(@"^[A-Za-z0-9_-]{11}$", RegexOptions.Compiled);
    private static readonly Regex CountryPattern = new(@"^[A-Z]{2}$", RegexOptions.Compiled);
    // Copy de marketing en texto plano: cualquier cosa con forma de etiqueta se rechaza (nunca se guarda HTML).
    private static readonly Regex HtmlPattern = new(@"<\s*[a-zA-Z/!?]", RegexOptions.Compiled);
    private const string StoragePathPrefix = "/storage/v1/object/public/platform-media/";

    private readonly AppDbContext _db;
    private readonly IMemoryCache _cache;
    private readonly IPlatformContentService _content;
    private readonly string? _storageHost;

    /// <param name="storageProjectUrl">Supabase:ProjectUrl. Solo se aceptan medios de ese host, bucket platform-media.</param>
    public PlatformSiteService(AppDbContext db, IMemoryCache cache, IPlatformContentService content, string? storageProjectUrl)
    {
        _db = db;
        _cache = cache;
        _content = content;
        _storageHost = Uri.TryCreate(storageProjectUrl, UriKind.Absolute, out var u) ? u.Host : null;
    }

    // ── Payload de la home ────────────────────────────────────────────────────────────────────

    public async Task<PublicSiteDto> GetSiteAsync(string? lang, string? country, bool preview)
    {
        var l = NormalizeLang(lang);
        var c = NormalizeCountry(country);
        var content = await _content.GetAllAsync();

        if (preview)
        {
            var draft = await BuildAsync(l, c, preview: true);
            return draft with { Content = content };
        }

        var key = $"platform-site:{l}:{c ?? "*"}";
        if (!_cache.TryGetValue(key, out PublicSiteDto? cached) || cached is null)
        {
            cached = await BuildAsync(l, c, preview: false);
            CancellationToken token;
            lock (CacheResetLock) token = _cacheReset.Token;
            _cache.Set(key, cached, new MemoryCacheEntryOptions()
                .SetAbsoluteExpiration(CacheTtl)
                .AddExpirationToken(new CancellationChangeToken(token)));
        }
        return cached with { Content = content };
    }

    private async Task<PublicSiteDto> BuildAsync(string lang, string? country, bool preview)
    {
        var sectionRows = await _db.PlatformSections.AsNoTracking().ToListAsync();
        var sections = Enum.GetValues<PlatformSectionKey>()
            .Select(k =>
            {
                var row = sectionRows.FirstOrDefault(r => r.Section == k);
                // En la vista previa todo se ve; publicar la home sigue siendo el interruptor HomeV2.
                var visible = preview ? k != PlatformSectionKey.HomeV2 || (row?.IsVisible ?? false) : row?.IsVisible ?? false;
                return new PublicSiteSectionDto(k.ToString(), visible, row?.SortOrder ?? DefaultOrder(k));
            })
            .OrderBy(s => s.Order).ToList();

        var showcases = await _db.BusinessTypeShowcases.AsNoTracking()
            .Include(s => s.VideoEs).Include(s => s.VideoEn).Include(s => s.DemoAffiliate)
            .Where(s => preview || s.IsPublished)
            .OrderBy(s => s.SortOrder).ThenBy(s => s.BusinessType)
            .ToListAsync();
        var businessTypes = showcases.Select(s => new PublicBusinessTypeDto(
            s.BusinessType.ToString(),
            Pick(lang, s.TitleEs, s.TitleEn),
            Pick(lang, s.SummaryEs, s.SummaryEn),
            ToPublicMedia(lang == "en" ? s.VideoEn ?? s.VideoEs : s.VideoEs ?? s.VideoEn, lang),
            DemoOf(s.DemoAffiliate, preview),
            FeaturedModulesFor(s, lang),
            ModulesFor(s.BusinessType, lang).Count,
            IsOpenForSignup(s.BusinessType, s))).ToList();

        var featureRows = await _db.PlatformFeatures.AsNoTracking().Include(f => f.Media)
            .Where(f => preview || f.IsPublished)
            .OrderBy(f => f.Group).ThenBy(f => f.SortOrder)
            .ToListAsync();
        var features = featureRows
            .Where(f => preview || VisibleIn(f.VisibleCountries, country))
            .Select(f => new PublicFeatureDto(f.Group.ToString(), Pick(lang, f.TitleEs, f.TitleEn), Pick(lang, f.TextEs, f.TextEn), ToPublicMedia(f.Media, lang)))
            .ToList();

        var faqs = await _db.PlatformFaqs.AsNoTracking()
            .Where(q => preview || q.IsPublished)
            .OrderBy(q => q.SortOrder)
            .ToListAsync();

        return new PublicSiteDto(
            Array.Empty<SiteContentEntryDto>(),
            sections,
            businessTypes,
            features,
            faqs.Select(q => new PublicFaqDto(Pick(lang, q.QuestionEs, q.QuestionEn), Pick(lang, q.AnswerEs, q.AnswerEn))).ToList());
    }

    // ── Registro (/onboarding) ─────────────────────────────────────────────────────────────────

    /// <summary>
    /// Tipos abiertos al registro cuando el tipo no tiene fila en la vitrina (la lista que existía en
    /// OnboardingService). Con fila, manda "Abierto al registro" de /ops/sitio. Publisher nunca: el único
    /// sello es Duende Ediciones y se crea desde /ops.
    /// </summary>
    public static readonly IReadOnlySet<BusinessType> DefaultSignupTypes = new HashSet<BusinessType>
    {
        BusinessType.Restaurant, BusinessType.Barber, BusinessType.Service, BusinessType.Retail,
        BusinessType.Community, BusinessType.Dealer, BusinessType.Creator,
    };

    public static bool IsOpenForSignup(BusinessType type, BusinessTypeShowcase? row) =>
        type != BusinessType.Publisher && (row?.SignupOpen ?? DefaultSignupTypes.Contains(type));

    public static async Task<bool> IsOpenForSignupAsync(AppDbContext db, BusinessType type)
    {
        var row = await db.BusinessTypeShowcases.AsNoTracking().FirstOrDefaultAsync(s => s.BusinessType == type);
        return IsOpenForSignup(type, row);
    }

    public async Task<IReadOnlyList<PublicSignupTypeDto>> ListSignupTypesAsync(string? lang)
    {
        var l = NormalizeLang(lang);
        var rows = await _db.BusinessTypeShowcases.AsNoTracking().ToListAsync();
        return Enum.GetValues<BusinessType>()
            .Select(t => (Type: t, Row: rows.FirstOrDefault(r => r.BusinessType == t)))
            .Where(x => IsOpenForSignup(x.Type, x.Row))
            // Primero los de la vitrina en su orden; los que no tienen fila, después, en el orden del enum.
            .OrderBy(x => x.Row?.SortOrder ?? 100000 + (int)x.Type)
            .Select(x => new PublicSignupTypeDto(x.Type.ToString(),
                x.Row is null ? null : Pick(l, x.Row.TitleEs, x.Row.TitleEn),
                x.Row is null ? null : Pick(l, x.Row.SummaryEs, x.Row.SummaryEn)))
            .ToList();
    }

    /// <summary>Lo que la home muestra en "Lo que trae": los destacados de /ops/sitio, o los primeros 6 del catálogo.</summary>
    public static IReadOnlyList<PublicModuleDto> FeaturedModulesFor(BusinessTypeShowcase s, string lang)
    {
        var all = ModulesFor(s.BusinessType, lang);
        var featured = ParseTokens(s.FeaturedModules);
        if (featured.Count == 0) return all.Take(6).ToList();
        return featured.Select(t => all.FirstOrDefault(m => m.Token == t)).Where(m => m is not null).Select(m => m!).ToList();
    }

    private static List<string> ParseTokens(string? csv) => (csv ?? "")
        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>Los módulos que nacen prendidos para un negocio de ese tipo: los mismos que verá al crear su espacio.</summary>
    public static IReadOnlyList<PublicModuleDto> ModulesFor(BusinessType type, string lang) =>
        ModuleCatalog.FilterActive(null, type.ToString())
            .Select(ModuleCatalog.Get)
            .Where(m => m is not null)
            .Select(m => new PublicModuleDto(m!.Token, lang == "en" ? m.En : m.Es))
            .ToList();

    private static PublicDemoDto? DemoOf(Affiliate? a, bool preview)
    {
        if (a is null || !a.IsPlatformDemo || string.IsNullOrWhiteSpace(a.Slug)) return null;
        if (!preview && (!a.Published || !a.IsActive)) return null;
        return new PublicDemoDto(a.Slug);
    }

    private static PublicMediaDto? ToPublicMedia(PlatformMedia? m, string lang) => m is null
        ? null
        : new PublicMediaDto(m.Kind.ToString(), m.Url, m.YouTubeId, m.PosterUrl, m.DurationSeconds, Pick(lang, m.AltEs, m.AltEn));

    /// <summary>null = se ve en todos. Con lista, solo si conocemos el país del visitante y está en ella.</summary>
    public static bool VisibleIn(string? visibleCountries, string? country)
    {
        if (string.IsNullOrWhiteSpace(visibleCountries)) return true;
        if (country is null) return false;
        return visibleCountries.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Contains(country, StringComparer.OrdinalIgnoreCase);
    }

    private static int DefaultOrder(PlatformSectionKey k) => (int)k * 10;

    private static string? Pick(string lang, string? es, string? en) => lang == "en" ? en ?? es : es ?? en;

    private static string NormalizeLang(string? lang) => string.Equals(lang?.Trim(), "en", StringComparison.OrdinalIgnoreCase) ? "en" : "es";

    private static string? NormalizeCountry(string? country)
    {
        var c = country?.Trim().ToUpperInvariant();
        return c is not null && CountryPattern.IsMatch(c) ? c : null;
    }

    // ── Medios ────────────────────────────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<PlatformMediaDto>> ListMediaAsync() =>
        (await _db.PlatformMedia.AsNoTracking().OrderByDescending(m => m.CreatedAt).ToListAsync()).Select(ToDto).ToList();

    public async Task<PlatformMediaDto> CreateMediaAsync(UpsertPlatformMediaRequest request, string? adminEmail)
    {
        var media = new PlatformMedia();
        ApplyMedia(media, request, adminEmail);
        _db.PlatformMedia.Add(media);
        await _db.SaveChangesAsync();
        InvalidateCache();
        return ToDto(media);
    }

    public async Task<PlatformMediaDto> UpdateMediaAsync(Guid id, UpsertPlatformMediaRequest request, string? adminEmail)
    {
        var media = await _db.PlatformMedia.FirstOrDefaultAsync(m => m.Id == id) ?? throw new KeyNotFoundException("Ese medio no existe.");
        ApplyMedia(media, request, adminEmail);
        media.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        InvalidateCache();
        return ToDto(media);
    }

    public async Task DeleteMediaAsync(Guid id)
    {
        var media = await _db.PlatformMedia.FirstOrDefaultAsync(m => m.Id == id) ?? throw new KeyNotFoundException("Ese medio no existe.");
        _db.PlatformMedia.Remove(media); // las FK que lo usan quedan en null (SetNull)
        await _db.SaveChangesAsync();
        InvalidateCache();
    }

    private void ApplyMedia(PlatformMedia media, UpsertPlatformMediaRequest r, string? adminEmail)
    {
        var kind = ParseEnum<PlatformMediaKind>(r.Kind, "Tipo de medio");
        var lang = r.Lang?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(lang)) lang = null;
        else if (lang is not ("es" or "en")) throw new ArgumentException("El idioma del medio debe ser es o en.");

        string? url = null, youTubeId = null;
        if (kind == PlatformMediaKind.YouTube)
        {
            youTubeId = r.YouTubeId?.Trim();
            if (youTubeId is null || !YouTubeIdPattern.IsMatch(youTubeId))
                throw new ArgumentException("El ID de YouTube debe tener 11 caracteres (letras, números, - o _).");
            if (!string.IsNullOrWhiteSpace(r.Url)) throw new ArgumentException("Un video de YouTube no lleva URL de archivo.");
        }
        else
        {
            url = StorageUrl(r.Url, "La URL del archivo") ?? throw new ArgumentException("Falta la URL del archivo.");
            if (!string.IsNullOrWhiteSpace(r.YouTubeId)) throw new ArgumentException("Solo un video de YouTube lleva ID de YouTube.");
        }

        if (r.DurationSeconds is < 0 or > 3600) throw new ArgumentException("La duración debe estar entre 0 y 3600 segundos.");

        media.Kind = kind;
        media.Lang = lang;
        media.Url = url;
        media.YouTubeId = youTubeId;
        media.PosterUrl = StorageUrl(r.PosterUrl, "La URL del poster");
        media.DurationSeconds = r.DurationSeconds;
        media.AltEs = Text(r.AltEs, 300, "El texto alternativo (ES)");
        media.AltEn = Text(r.AltEn, 300, "El texto alternativo (EN)");
        media.UpdatedBy = adminEmail;
    }

    /// <summary>null si viene vacía. Si no, https, del host de Supabase del proyecto y del bucket platform-media.</summary>
    private string? StorageUrl(string? value, string field)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var v = value.Trim();
        if (v.Length > 1000) throw new ArgumentException($"{field} es demasiado larga.");
        if (_storageHost is null) throw new ArgumentException("El API no tiene configurado Supabase:ProjectUrl; no se pueden aceptar medios.");
        if (!Uri.TryCreate(v, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps
            || !string.Equals(uri.Host, _storageHost, StringComparison.OrdinalIgnoreCase)
            || !uri.AbsolutePath.StartsWith(StoragePathPrefix, StringComparison.Ordinal))
            throw new ArgumentException($"{field} debe ser un archivo del bucket platform-media de Supabase.");
        return v;
    }

    private static PlatformMediaDto ToDto(PlatformMedia m) => new(
        m.Id, m.Kind.ToString(), m.Lang, m.Url, m.YouTubeId, m.PosterUrl, m.DurationSeconds, m.AltEs, m.AltEn, m.UpdatedAt, m.UpdatedBy);

    // ── Tipos de negocio ──────────────────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<BusinessTypeShowcaseDto>> ListBusinessTypesAsync()
    {
        var rows = await _db.BusinessTypeShowcases.AsNoTracking().Include(s => s.DemoAffiliate)
            .OrderBy(s => s.SortOrder).ThenBy(s => s.BusinessType).ToListAsync();
        return rows.Select(ToDto).ToList();
    }

    public async Task<BusinessTypeShowcaseDto> CreateBusinessTypeAsync(UpsertBusinessTypeShowcaseRequest request, string? adminEmail)
    {
        var showcase = new BusinessTypeShowcase();
        await ApplyShowcaseAsync(showcase, request, adminEmail);
        _db.BusinessTypeShowcases.Add(showcase);
        await _db.SaveChangesAsync();
        InvalidateCache();
        return await ReloadShowcaseAsync(showcase.Id);
    }

    public async Task<BusinessTypeShowcaseDto> UpdateBusinessTypeAsync(Guid id, UpsertBusinessTypeShowcaseRequest request, string? adminEmail)
    {
        var showcase = await _db.BusinessTypeShowcases.FirstOrDefaultAsync(s => s.Id == id)
            ?? throw new KeyNotFoundException("Ese tipo de negocio no está en la vitrina.");
        await ApplyShowcaseAsync(showcase, request, adminEmail);
        showcase.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        InvalidateCache();
        return await ReloadShowcaseAsync(showcase.Id);
    }

    public async Task DeleteBusinessTypeAsync(Guid id)
    {
        var showcase = await _db.BusinessTypeShowcases.FirstOrDefaultAsync(s => s.Id == id)
            ?? throw new KeyNotFoundException("Ese tipo de negocio no está en la vitrina.");
        _db.BusinessTypeShowcases.Remove(showcase);
        await _db.SaveChangesAsync();
        InvalidateCache();
    }

    private async Task ApplyShowcaseAsync(BusinessTypeShowcase s, UpsertBusinessTypeShowcaseRequest r, string? adminEmail)
    {
        var type = ParseEnum<BusinessType>(r.BusinessType, "Tipo de negocio");
        if (await _db.BusinessTypeShowcases.AnyAsync(x => x.BusinessType == type && x.Id != s.Id))
            throw new InvalidOperationException($"{type} ya tiene su pestaña; edítala en vez de crear otra.");
        if (r.SortOrder is < 0 or > 10000) throw new ArgumentException("El orden debe estar entre 0 y 10000.");

        await EnsureVideoAsync(r.VideoEsId, "El video en español");
        await EnsureVideoAsync(r.VideoEnId, "El video en inglés");
        if (r.DemoAffiliateId is Guid demoId
            && !await _db.Affiliates.AnyAsync(a => a.Id == demoId && a.IsPlatformDemo))
            throw new ArgumentException("El espacio demo tiene que estar marcado como espacio demo de MaalCa en /ops/negocios.");

        s.BusinessType = type;
        s.IsPublished = r.IsPublished;
        s.SortOrder = r.SortOrder;
        s.TitleEs = Text(r.TitleEs, 160, "El título (ES)");
        s.TitleEn = Text(r.TitleEn, 160, "El título (EN)");
        s.SummaryEs = Text(r.SummaryEs, 1200, "El resumen (ES)");
        s.SummaryEn = Text(r.SummaryEn, 1200, "El resumen (EN)");
        s.VideoEsId = r.VideoEsId;
        s.VideoEnId = r.VideoEnId;
        s.DemoAffiliateId = r.DemoAffiliateId;
        if (r.SignupOpen is bool open)
        {
            if (open && type == BusinessType.Publisher)
                throw new ArgumentException("El sello editorial no se abre al registro: se crea desde /ops.");
            s.SignupOpen = open;
        }
        else if (_db.Entry(s).State == EntityState.Detached)
        {
            s.SignupOpen = DefaultSignupTypes.Contains(type); // fila nueva sin el campo: lo que había antes
        }
        if (r.FeaturedModules is not null)
        {
            var valid = ModulesFor(type, "es").Select(m => m.Token).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var tokens = r.FeaturedModules.Select(t => t.Trim()).Where(t => t.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (tokens.Count > 8) throw new ArgumentException("Destaca 8 módulos como máximo.");
            var bad = tokens.FirstOrDefault(t => !valid.Contains(t));
            if (bad is not null) throw new ArgumentException($"El módulo {bad} no es de este tipo de negocio.");
            s.FeaturedModules = tokens.Count == 0 ? null : string.Join(',', tokens);
        }
        s.UpdatedBy = adminEmail;
        if (s.IsPublished && s.TitleEs is null && s.TitleEn is null)
            throw new ArgumentException("Para publicar la pestaña hace falta un título.");
    }

    private async Task EnsureVideoAsync(Guid? id, string field)
    {
        if (id is not Guid mediaId) return;
        var kind = await _db.PlatformMedia.Where(m => m.Id == mediaId).Select(m => (PlatformMediaKind?)m.Kind).FirstOrDefaultAsync();
        if (kind is null) throw new ArgumentException($"{field} no existe en Medios.");
        if (kind == PlatformMediaKind.Image) throw new ArgumentException($"{field} tiene que ser un video, no una imagen.");
    }

    private async Task<BusinessTypeShowcaseDto> ReloadShowcaseAsync(Guid id) =>
        ToDto(await _db.BusinessTypeShowcases.AsNoTracking().Include(s => s.DemoAffiliate).FirstAsync(s => s.Id == id));

    private static BusinessTypeShowcaseDto ToDto(BusinessTypeShowcase s) => new(
        s.Id, s.BusinessType.ToString(), s.IsPublished, s.SortOrder, s.TitleEs, s.TitleEn, s.SummaryEs, s.SummaryEn,
        s.VideoEsId, s.VideoEnId, s.DemoAffiliateId, s.DemoAffiliate?.Slug, ModulesFor(s.BusinessType, "es"), s.UpdatedAt, s.UpdatedBy,
        s.SignupOpen, ParseTokens(s.FeaturedModules));

    // ── Bloques (producto, problema → solución, fiscal) ──────────────────────────────────────

    public async Task<IReadOnlyList<PlatformFeatureDto>> ListFeaturesAsync() =>
        (await _db.PlatformFeatures.AsNoTracking().OrderBy(f => f.Group).ThenBy(f => f.SortOrder).ToListAsync()).Select(ToDto).ToList();

    public async Task<PlatformFeatureDto> CreateFeatureAsync(UpsertPlatformFeatureRequest request, string? adminEmail)
    {
        var feature = new PlatformFeature();
        await ApplyFeatureAsync(feature, request, adminEmail);
        _db.PlatformFeatures.Add(feature);
        await _db.SaveChangesAsync();
        InvalidateCache();
        return ToDto(feature);
    }

    public async Task<PlatformFeatureDto> UpdateFeatureAsync(Guid id, UpsertPlatformFeatureRequest request, string? adminEmail)
    {
        var feature = await _db.PlatformFeatures.FirstOrDefaultAsync(f => f.Id == id) ?? throw new KeyNotFoundException("Ese bloque no existe.");
        await ApplyFeatureAsync(feature, request, adminEmail);
        feature.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        InvalidateCache();
        return ToDto(feature);
    }

    public async Task DeleteFeatureAsync(Guid id)
    {
        var feature = await _db.PlatformFeatures.FirstOrDefaultAsync(f => f.Id == id) ?? throw new KeyNotFoundException("Ese bloque no existe.");
        _db.PlatformFeatures.Remove(feature);
        await _db.SaveChangesAsync();
        InvalidateCache();
    }

    private async Task ApplyFeatureAsync(PlatformFeature f, UpsertPlatformFeatureRequest r, string? adminEmail)
    {
        var group = ParseEnum<PlatformFeatureGroup>(r.Group, "Grupo del bloque");
        if (r.SortOrder is < 0 or > 10000) throw new ArgumentException("El orden debe estar entre 0 y 10000.");
        if (r.MediaId is Guid mediaId && !await _db.PlatformMedia.AnyAsync(m => m.Id == mediaId))
            throw new ArgumentException("El medio elegido no existe en Medios.");

        f.Group = group;
        f.IsPublished = r.IsPublished;
        f.SortOrder = r.SortOrder;
        f.TitleEs = Text(r.TitleEs, 160, "El título (ES)");
        f.TitleEn = Text(r.TitleEn, 160, "El título (EN)");
        f.TextEs = Text(r.TextEs, 1200, "El texto (ES)");
        f.TextEn = Text(r.TextEn, 1200, "El texto (EN)");
        f.VisibleCountries = Countries(r.VisibleCountries);
        f.MediaId = r.MediaId;
        f.UpdatedBy = adminEmail;
        if (f.IsPublished && f.TitleEs is null && f.TitleEn is null)
            throw new ArgumentException("Para publicar el bloque hace falta un título.");
    }

    /// <summary>"us, do" → "US,DO". Vacío = null (todos los países).</summary>
    public static string? Countries(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var codes = value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(c => c.ToUpperInvariant()).Distinct().ToList();
        if (codes.Count == 0) return null;
        if (codes.Any(c => !CountryPattern.IsMatch(c)))
            throw new ArgumentException("Los países van como códigos de dos letras separados por coma (ej. US,DO).");
        return string.Join(',', codes);
    }

    private static PlatformFeatureDto ToDto(PlatformFeature f) => new(
        f.Id, f.Group.ToString(), f.IsPublished, f.SortOrder, f.TitleEs, f.TitleEn, f.TextEs, f.TextEn, f.VisibleCountries, f.MediaId, f.UpdatedAt, f.UpdatedBy);

    // ── Preguntas frecuentes ──────────────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<PlatformFaqDto>> ListFaqsAsync() =>
        (await _db.PlatformFaqs.AsNoTracking().OrderBy(q => q.SortOrder).ToListAsync()).Select(ToDto).ToList();

    public async Task<PlatformFaqDto> CreateFaqAsync(UpsertPlatformFaqRequest request, string? adminEmail)
    {
        var faq = new PlatformFaq();
        ApplyFaq(faq, request, adminEmail);
        _db.PlatformFaqs.Add(faq);
        await _db.SaveChangesAsync();
        InvalidateCache();
        return ToDto(faq);
    }

    public async Task<PlatformFaqDto> UpdateFaqAsync(Guid id, UpsertPlatformFaqRequest request, string? adminEmail)
    {
        var faq = await _db.PlatformFaqs.FirstOrDefaultAsync(q => q.Id == id) ?? throw new KeyNotFoundException("Esa pregunta no existe.");
        ApplyFaq(faq, request, adminEmail);
        faq.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        InvalidateCache();
        return ToDto(faq);
    }

    public async Task DeleteFaqAsync(Guid id)
    {
        var faq = await _db.PlatformFaqs.FirstOrDefaultAsync(q => q.Id == id) ?? throw new KeyNotFoundException("Esa pregunta no existe.");
        _db.PlatformFaqs.Remove(faq);
        await _db.SaveChangesAsync();
        InvalidateCache();
    }

    private static void ApplyFaq(PlatformFaq q, UpsertPlatformFaqRequest r, string? adminEmail)
    {
        if (r.SortOrder is < 0 or > 10000) throw new ArgumentException("El orden debe estar entre 0 y 10000.");
        q.QuestionEs = Text(r.QuestionEs, 300, "La pregunta (ES)");
        q.QuestionEn = Text(r.QuestionEn, 300, "La pregunta (EN)");
        q.AnswerEs = Text(r.AnswerEs, 2000, "La respuesta (ES)");
        q.AnswerEn = Text(r.AnswerEn, 2000, "La respuesta (EN)");
        if (q.QuestionEs is null && q.QuestionEn is null) throw new ArgumentException("Falta la pregunta.");
        q.SortOrder = r.SortOrder;
        q.IsPublished = r.IsPublished;
        q.UpdatedBy = adminEmail;
    }

    private static PlatformFaqDto ToDto(PlatformFaq q) => new(
        q.Id, q.QuestionEs, q.QuestionEn, q.AnswerEs, q.AnswerEn, q.SortOrder, q.IsPublished, q.UpdatedAt, q.UpdatedBy);

    // ── Secciones ─────────────────────────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<PlatformSectionDto>> ListSectionsAsync()
    {
        var rows = await _db.PlatformSections.AsNoTracking().ToListAsync();
        return Enum.GetValues<PlatformSectionKey>()
            .Select(k =>
            {
                var row = rows.FirstOrDefault(r => r.Section == k);
                return new PlatformSectionDto(k.ToString(), row?.IsVisible ?? false, row?.SortOrder ?? DefaultOrder(k), row?.UpdatedAt, row?.UpdatedBy);
            })
            .OrderBy(s => s.SortOrder).ToList();
    }

    public async Task<PlatformSectionDto> UpsertSectionAsync(string key, UpsertPlatformSectionRequest request, string? adminEmail)
    {
        var section = ParseEnum<PlatformSectionKey>(key, "Sección");
        if (request.SortOrder is < 0 or > 10000) throw new ArgumentException("El orden debe estar entre 0 y 10000.");

        var row = await _db.PlatformSections.FirstOrDefaultAsync(s => s.Section == section);
        if (row is null)
        {
            row = new PlatformSection { Section = section };
            _db.PlatformSections.Add(row);
        }
        else row.UpdatedAt = DateTime.UtcNow;
        row.IsVisible = request.IsVisible;
        row.SortOrder = request.SortOrder;
        row.UpdatedBy = adminEmail;
        await _db.SaveChangesAsync();
        InvalidateCache();
        return new PlatformSectionDto(section.ToString(), row.IsVisible, row.SortOrder, row.UpdatedAt, row.UpdatedBy);
    }

    // ── Espacios demo ─────────────────────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<PlatformDemoAffiliateDto>> ListDemoAffiliatesAsync() =>
        (await _db.Affiliates.AsNoTracking().Where(a => a.IsPlatformDemo)
            .OrderBy(a => a.BusinessType).ThenBy(a => a.Name)
            .Select(a => new { a.Id, a.Name, a.Slug, a.BusinessType })
            .ToListAsync())
        .Select(a => new PlatformDemoAffiliateDto(a.Id, a.Name, a.Slug, a.BusinessType.ToString()))
        .ToList();

    // ── Utilidades ────────────────────────────────────────────────────────────────────────────

    /// <summary>Recorta, convierte vacío en null y rechaza lo que pase el máximo o tenga forma de HTML.</summary>
    public static string? Text(string? value, int max, string field)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var v = value.Trim();
        if (v.Length > max) throw new ArgumentException($"{field} pasa de {max} caracteres.");
        if (HtmlPattern.IsMatch(v)) throw new ArgumentException($"{field} no puede llevar HTML.");
        return v;
    }

    private static T ParseEnum<T>(string? value, string field) where T : struct, Enum
    {
        if (Enum.TryParse<T>(value?.Trim(), ignoreCase: true, out var parsed) && Enum.IsDefined(parsed)
            && !int.TryParse(value!.Trim(), out _))
            return parsed;
        throw new ArgumentException($"{field} no es válido: {value}.");
    }

    internal static void InvalidateCache()
    {
        lock (CacheResetLock)
        {
            var old = _cacheReset;
            _cacheReset = new CancellationTokenSource();
            old.Cancel();
            old.Dispose();
        }
    }
}
