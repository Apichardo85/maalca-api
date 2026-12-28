namespace Maalca.Application.Common.DTOs;

public record SpaceResponse(
    BusinessDto Business,
    IReadOnlyList<SpaceItemDto> Items,
    int ProductCount,
    ProgressDto Progress,
    KpisDto Kpis,
    string Role,
    // Sesión de soporte (impersonation, ver PlatformAdminService.StartImpersonationAsync) —
    // el frontend usa esto para mostrar el banner "modo soporte" y el botón de salida real
    // dentro de /space, en vez de obligar a volver a /ops escribiendo la URL a mano.
    bool IsImpersonation = false,
    DateTime? ImpersonationExpiresAt = null,
    // Perfil de acceso del usuario en este negocio (ver AccessProfiles); null = sin perfil.
    string? Profile = null
);

public record BusinessDto(
    Guid Id,
    string Slug,
    string Name,
    string BusinessType,
    string Plan,
    string PlanStatus,
    string? Whatsapp,
    string? PrimaryColor,
    string? LogoUrl,
    string? DescriptionEn,
    IReadOnlyList<CanalDto> Canales,
    IReadOnlyList<string> ModulosActivos,
    IReadOnlyList<ProcessStepDto> ProcessSteps,
    IReadOnlyList<FaqItemDto> Faq,
    IReadOnlyList<HorarioEntryDto> Horario,
    string? Timezone,
    int? TrialDaysRemaining,
    DateTime? TrialEndsAt,
    string Currency = "USD",
    string? ZoomLink = null,
    string? SecondaryColor = null,
    string? AccentColor = null,
    IReadOnlyDictionary<string, MealPeriodRangeDto>? MealPeriodHours = null,
    IReadOnlyDictionary<string, CategoryTranslationDto>? CategoryTranslations = null,
    // Idioma principal del negocio (Affiliate.Language) y bandera junto a "ES" (Settings.spanishFlag).
    string Language = "es",
    string? SpanishFlag = null,
    // Nivel efectivo (Starter · Growth · Professional; un trial vigente cuenta como Professional),
    // módulos con candado por plan y pantallas que puede usar hoy. Ver ModuleAccess.
    string EffectiveTier = "Starter",
    IReadOnlyList<Maalca.Application.Common.LockedModuleDto>? LockedModules = null,
    int ScreenAllowance = 0,
    // Plantilla de tienda (Retail): "boutique" | "marketplace" — la lee Diseño > Configuración.
    string StoreLayout = "boutique",
    // Portada de la página pública ("band" | "overlay" | null = default de la plantilla) — la lee Diseño.
    string? CoverDisplay = null,
    // Modo de venta de la tienda ("buy" | "quote" | "both") y si los miembros ven precios en modo cotización.
    string StoreSaleMode = "buy",
    bool StoreQuoteShowPrices = true,
    // Idioma de la página pública ("visitor" | "business") — lo lee Diseño > Configuración.
    string LanguagePolicy = "visitor",
    // País del negocio (ISO-2): el panel muestra la tarjeta de sales tax por estado solo con "US" y formatea la moneda.
    string? Country = null
);

public record ProcessStepDto(string Title, string Description);

public record FaqItemDto(string Question, string Answer);

public record HorarioEntryDto(string Dia, string Abre, string Cierra, bool Cerrado);

public record SpaceItemDto(
    Guid Id,
    string Name,
    string? Category,
    bool IsDemo,
    bool Active,
    string? ImageUrl,
    string? Description = null,
    IReadOnlyList<string>? Periods = null,      // Product only
    IReadOnlyList<string>? Flags = null,        // Product only
    bool? Featured = null,                      // Product only
    bool? Popular = null,                       // Product only
    decimal? Price = null,
    IReadOnlyList<string>? WeekDays = null,     // Product only
    string? NameEn = null,                      // Product only
    string? DescriptionEn = null,               // Product only
    bool? Visible = null,                       // IsPubliclyVisible: sale o no en la página pública (independiente de Active)
    bool? PriceOnRequest = null                 // InventoryItem only — "precio bajo consulta"
);

public record ProgressDto(
    bool FirstProductAdded,
    bool CanalesConfigured,
    bool LinkShared
);
