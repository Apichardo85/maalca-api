namespace Maalca.Application.Common.DTOs;

// ── Payload público de la home (GET /api/public/site) ─────────────────────────────────────────
// Solo contenido de plataforma, ya en el idioma pedido. De un afiliado sale solo el slug de su
// espacio demo, y solo si está marcado IsPlatformDemo.

public record PublicSiteDto(
    IReadOnlyList<SiteContentEntryDto> Content,
    IReadOnlyList<PublicSiteSectionDto> Sections,
    IReadOnlyList<PublicBusinessTypeDto> BusinessTypes,
    IReadOnlyList<PublicFeatureDto> Features,
    IReadOnlyList<PublicFaqDto> Faqs);

public record PublicSiteSectionDto(string Key, bool Visible, int Order);

public record PublicMediaDto(string Kind, string? Url, string? YouTubeId, string? Poster, int? DurationSeconds, string? Alt);

public record PublicModuleDto(string Token, string Name);

public record PublicDemoDto(string Slug);

public record PublicBusinessTypeDto(
    string BusinessType,
    string? Title,
    string? Summary,
    PublicMediaDto? Video,
    PublicDemoDto? Demo,
    IReadOnlyList<PublicModuleDto> Modules,
    int ModuleTotal,
    bool SignupOpen);

/// <summary>Un tipo de negocio que se puede crear desde /onboarding (GET /api/public/signup-types).</summary>
public record PublicSignupTypeDto(string BusinessType, string? Title, string? Summary);

public record PublicFeatureDto(string Group, string? Title, string? Text, PublicMediaDto? Media);

public record PublicFaqDto(string? Question, string? Answer);

// ── /ops/sitio ─────────────────────────────────────────────────────────────────────────────────

public record PlatformMediaDto(
    Guid Id, string Kind, string? Lang, string? Url, string? YouTubeId, string? PosterUrl,
    int? DurationSeconds, string? AltEs, string? AltEn, DateTime? UpdatedAt, string? UpdatedBy);

public record UpsertPlatformMediaRequest(
    string Kind, string? Lang, string? Url, string? YouTubeId, string? PosterUrl,
    int? DurationSeconds, string? AltEs, string? AltEn);

public record BusinessTypeShowcaseDto(
    Guid Id, string BusinessType, bool IsPublished, int SortOrder,
    string? TitleEs, string? TitleEn, string? SummaryEs, string? SummaryEn,
    Guid? VideoEsId, Guid? VideoEnId, Guid? DemoAffiliateId, string? DemoSlug,
    IReadOnlyList<PublicModuleDto> Modules, DateTime? UpdatedAt, string? UpdatedBy,
    bool SignupOpen = false, IReadOnlyList<string>? FeaturedModules = null);

public record UpsertBusinessTypeShowcaseRequest(
    string BusinessType, bool IsPublished, int SortOrder,
    string? TitleEs, string? TitleEn, string? SummaryEs, string? SummaryEn,
    Guid? VideoEsId, Guid? VideoEnId, Guid? DemoAffiliateId,
    // null = no se cambia (un cliente viejo que no los manda no cierra el registro ni borra los destacados).
    bool? SignupOpen = null, IReadOnlyList<string>? FeaturedModules = null);

public record PlatformFeatureDto(
    Guid Id, string Group, bool IsPublished, int SortOrder,
    string? TitleEs, string? TitleEn, string? TextEs, string? TextEn,
    string? VisibleCountries, Guid? MediaId, DateTime? UpdatedAt, string? UpdatedBy);

public record UpsertPlatformFeatureRequest(
    string Group, bool IsPublished, int SortOrder,
    string? TitleEs, string? TitleEn, string? TextEs, string? TextEn,
    string? VisibleCountries, Guid? MediaId);

public record PlatformFaqDto(
    Guid Id, string? QuestionEs, string? QuestionEn, string? AnswerEs, string? AnswerEn,
    int SortOrder, bool IsPublished, DateTime? UpdatedAt, string? UpdatedBy);

public record UpsertPlatformFaqRequest(
    string? QuestionEs, string? QuestionEn, string? AnswerEs, string? AnswerEn, int SortOrder, bool IsPublished);

/// <summary>Todas las secciones, también las que no tienen fila (visible = false).</summary>
public record PlatformSectionDto(string Key, bool IsVisible, int SortOrder, DateTime? UpdatedAt, string? UpdatedBy);

public record UpsertPlatformSectionRequest(bool IsVisible, int SortOrder);

/// <summary>Un espacio demo de MaalCa, para el selector de "Ver demo en vivo".</summary>
public record PlatformDemoAffiliateDto(Guid Id, string Name, string? Slug, string BusinessType);
