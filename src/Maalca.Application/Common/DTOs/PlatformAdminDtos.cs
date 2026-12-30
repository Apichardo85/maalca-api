namespace Maalca.Application.Common.DTOs;

public record PlatformOpsOverviewDto(
    int TotalAffiliates,
    int EntrepreneurCount,
    int FreeCount,
    decimal MrrUsd,
    int NewThisMonth,
    int PublishedCount,
    decimal MrrPlansUsd,
    decimal MrrAddOnsUsd,
    // "stripe" = cobrado real; "estimate" = Stripe no respondió, plan × lista vigente.
    string MrrSource,
    int PayingSubscriptions,
    // Lo que MaalCa regala: plan de cada negocio exonerado a precio de lista (PricingSettings). No suma ni resta al MRR.
    decimal GiftedMrrUsd = 0m,
    int GiftedCount = 0);

public record PlatformAffiliateSummaryDto(
    Guid Id,
    string Name,
    string Slug,
    string BusinessType,
    string Plan,
    string PlanStatus,
    bool Published,
    bool IsActive,
    DateTime CreatedAt,
    int OrdersLast30Days,
    bool StripeConnectChargesEnabled,
    List<string> Alerts,
    string? LogoUrl = null,
    /// Módulos efectivamente activos (ya filtrados por ModuleCatalog.FilterActive) — la misma
    /// lista que ve el afiliado en /space/{slug}/modules, expuesta acá para que /ops pueda
    /// mostrar y editar el toggle real.
    List<string>? ModulosActivos = null,
    /// Modo "Solo pantallas" (sin setup, sin catálogo demo) — ver Affiliate.ScreensOnly.
    bool ScreensOnly = false,
    /// Módulos regalados por encima del plan ("*" = todo lo prendido). Ver ModuleAccess.
    List<string>? ModulosCortesia = null,
    /// Nivel efectivo: Starter · Growth · Professional (un trial vigente cuenta como Professional).
    string? EffectiveTier = null,
    // Lo que ops tiene prendido (sin el filtro del plan). ModulosActivos = lo que el negocio VE.
    List<string>? ModulosSeleccionados = null,
    /// Destacado en /casos (maalca.com/casos). Lo cura MaalCa desde /ops, no el afiliado.
    bool IsFeatured = false,
    /// Exoneración de cobro: "Community" | "Courtesy" | null. Ver BillingExemptReason.
    string? BillingExemptReason = null,
    string? BillingExemptNote = null,
    DateTime? BillingExemptAt = null,
    /// Espacio demo de MaalCa (lo enlaza la home nueva desde la pestaña de su tipo). Ver Affiliate.IsPlatformDemo.
    bool IsPlatformDemo = false);

/// <summary>Exonerar el cobro de un negocio desde /ops. Reason: "Community" | "Courtesy". Plan: el que usa mientras
/// esté exonerado ("Entrepreneur" = Growth, "Enterprise" = Professional); no puede ser Free.</summary>
public record SetBillingExemptRequest(string Reason, string Plan, string? Note);

/// <summary>Módulos que MaalCa regala por encima del plan (vacío = ninguno; ["*"] = todo lo prendido).</summary>
public record SetAffiliateCortesiaRequest(List<string> Modules);

/// <summary>Plan mínimo de un módulo, editable desde /ops/modulos: "Starter" | "Growth" | "Professional".</summary>
public record SetModuleRuleRequest(string MinTier);

/// <summary>Control de módulos por afiliado (Etapa: MaalCa converge plan + overrides) — MaalCa
/// puede prender/apagar cualquier token del whitelist por encima de lo que el plan normalmente
/// daría. Lista vacía = explícitamente ningún módulo (distinto de nunca haberlo configurado).</summary>
public record SetAffiliateModulesRequest(List<string> Modules);

public record ImpersonationSessionDto(Guid AffiliateId, string Slug, string Name, DateTime ExpiresAt);

public record SetAffiliateStatusRequest(bool? Published, bool? Active, bool? IsFeatured = null, bool? IsPlatformDemo = null);

/// <summary>Cambio manual de tier desde /ops — MaalCa puede mover un negocio de Gratis a
/// Emprendedor/Enterprise (o al revés) sin pasar por Stripe, ej. cortesía, negociación directa,
/// o corregir un caso donde el pago no sincronizó. Acción de Owner únicamente (igual que
/// publicar/suspender) por su impacto financiero.</summary>
public record SetAffiliatePlanRequest(string Plan);

/// <summary>Gestión manual del trial de un afiliado desde /ops — Action es uno de "extend",
/// "expireNow" o "clearOverride". Days solo aplica a "extend" (default 30 si se omite).
/// Independiente de Stripe — para casos piloto/existentes (ej. Pegote, The Little Dominican)
/// donde hay que extender, resetear o forzar el vencimiento del trial a mano.</summary>
public record SetAffiliateTrialRequest(string Action, int? Days);

/// <summary>Estado del trial de un afiliado tras un SetAffiliateTrialAsync.</summary>
public record AffiliateTrialDto(Guid AffiliateId, DateTime? TrialOverrideEndsAt, bool IsTrialExpired);

/// <summary>Corrige el rubro de un negocio elegido mal en el onboarding (ej. alguien de Creador
/// que solo tenía Restaurant/Barber/Service/Retail para escoger y terminó con el template
/// equivocado). Limitado a los tipos con plantilla pública (PlatformAdminService.BusinessTypesWithTemplate);
/// Professional existe en el enum pero no tiene plantilla todavía y asignarlo rompería la página.</summary>
public record SetAffiliateBusinessTypeRequest(string BusinessType);

/// <summary>Info del propio admin autenticado — reemplaza el antiguo { isPlatformAdmin: bool } de /api/me/admin-status.</summary>
public record MyAdminStatusDto(bool IsPlatformAdmin, string? Role);

public record PlatformTeamMemberDto(Guid Id, string Email, string Role, bool Pending, DateTime CreatedAt);

public record InvitePlatformAdminRequest(string Email, string Role);

public record UpdatePlatformAdminRoleRequest(string Role);

public record AffiliateNoteDto(Guid Id, string AuthorEmail, string Text, DateTime CreatedAt);

public record CreateAffiliateNoteRequest(string Text);

/// <summary>Borrado real (no reversible) desde /ops — solo Owner. Los flujos normales de
/// negocio (Anular factura, Cancelar orden/cita) nunca borran nada a propósito; esto existe
/// aparte, solo para limpiar datos de prueba que nunca debieron llegar a producción (ej. "QA
/// Walk-in Claude"). Confirm debe venir en true — es una segunda traba además del gate de rol,
/// pensada para que nunca se dispare por un doble-click o un curl copiado sin pensar.</summary>
public record OpsHardDeleteRequest(bool Confirm);

/// <summary>Resultado de borrar un cliente en cascada — cuántas filas ligadas se llevó (citas,
/// fila, propuestas, reservas, facturas). No incluye Order — Order no tiene relación por id con
/// Customer, es una copia suelta de nombre/teléfono (ver Order.CustomerName), se borra aparte.</summary>
public record CustomerCascadeDeleteResultDto(
    int Appointments, int QueueEntries, int Proposals, int TableReservations, int Invoices);
