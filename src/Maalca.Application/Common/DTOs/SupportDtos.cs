namespace Maalca.Application.Common.DTOs;

// ── Helpdesk de soporte (ver Domain/Entities/Support.cs) ──────────────────────────────────────────

public record SupportRequestTypeDto(
    Guid Id,
    string Key,
    string NameEs,
    string NameEn,
    string? DescEs,
    string? DescEn,
    int Weight,
    bool IsQuote,
    int SortOrder,
    bool Active,
    string ImpactLevel,
    int EstimatedTokens);

/// <summary>Consumo del mes de un negocio. Plan: "starter" | "growth" | "professional".</summary>
public record SupportUsageDto(
    string Period,
    string Plan,
    bool HasAddOn,
    int MonthlyPoints,
    int UsedPoints,
    int RemainingPoints,
    int ResponseHours);

public record SupportMessageDto(
    Guid Id,
    string AuthorKind,
    string? AuthorEmail,
    string Body,
    bool Internal,
    DateTime CreatedAt);

public record SupportTicketSummaryDto(
    Guid Id,
    int Number,
    Guid AffiliateId,
    string AffiliateName,
    string? AffiliateSlug,
    string TypeKey,
    string TypeNameEs,
    string TypeNameEn,
    string Subject,
    string Status,
    string Priority,
    int Weight,
    bool IsQuote,
    bool OverQuota,
    string Channel,
    Guid? AssignedAdminId,
    string? AssignedAdminEmail,
    int? ProposedWeight,
    DateTime? DueAt,
    DateTime CreatedAt,
    DateTime LastActivityAt,
    string TypeImpactLevel,
    bool Escalated);

public record SupportTicketDetailDto(
    SupportTicketSummaryDto Ticket,
    string Description,
    string? ContextModule,
    string? ContextPath,
    string? RequestedByEmail,
    string? ProposedWeightBy,
    DateTime? FirstResponseAt,
    DateTime? ResolvedAt,
    IReadOnlyList<SupportMessageDto> Messages,
    SupportUsageDto Usage,
    SupportImpactDto Impact);

/// <summary>Impacto de la solicitud: nivel típico del tipo, gasto de IA estimado y real del negocio este mes.</summary>
public record SupportImpactDto(string TypeLevel, string? TypeNoteEs, int EstimatedTokens, long AiTokensThisMonth, decimal AiCostUsdThisMonth, bool Escalated, DateTime? EscalatedAt);

public record SupportTicketCountsDto(int New, int InProgress, int WaitingCustomer, int Mine, int Unassigned, int Overdue, int PendingWeight, int Escalated);

public record SupportOpsListDto(IReadOnlyList<SupportTicketSummaryDto> Items, SupportTicketCountsDto Counts);

public record SupportQuotaDto(string Key, int MonthlyPoints, int ResponseHours);

public record SupportCatalogDto(IReadOnlyList<SupportRequestTypeDto> Types, IReadOnlyList<SupportQuotaDto> Quotas);

/// <summary>Lo que ve el negocio al abrir "Pedir ayuda": tipos activos y su consumo del mes.</summary>
public record SupportSpaceOverviewDto(SupportUsageDto Usage, IReadOnlyList<SupportRequestTypeDto> Types, IReadOnlyList<SupportTicketSummaryDto> Tickets);

// ── Peticiones ──

public record CreateSupportTicketRequest(string TypeKey, string Subject, string Description, string? ContextModule, string? ContextPath);

/// <summary>Soporte registra a mano una solicitud que llegó por otro lado (llamada, WhatsApp, correo).</summary>
public record OpsCreateSupportTicketRequest(Guid AffiliateId, string TypeKey, string Subject, string Description, string? Channel);

public record SupportMessageRequest(string Body, bool? Internal);

public record SupportStatusRequest(string Status);

/// <summary>ToMe = asignármelo. Si no, AdminId (null = quitar la asignación).</summary>
public record SupportAssignRequest(bool? ToMe, Guid? AdminId);

public record SupportWeightRequest(int Weight);

public record SupportPriorityRequest(string Priority);

public record SupportTypeUpsertRequest(
    string Key,
    string NameEs,
    string NameEn,
    string? DescEs,
    string? DescEn,
    int Weight,
    bool IsQuote,
    int SortOrder,
    bool Active,
    string? ImpactLevel,
    int? EstimatedTokens);

public record SupportQuotasUpdateRequest(IReadOnlyList<SupportQuotaDto> Quotas);

public record AdminPushSubscribeRequest(string Endpoint, string P256dh, string Auth, string? Lang);

public record AdminPushUnsubscribeRequest(string Endpoint);

// ── Historial de configuración (Fase 2) ──

/// <summary>Valores como JSON crudo (ej. "12.5", "\"Mofongo\"", "null").</summary>
public record ChangeFieldDto(string Field, string? Before, string? After);

public record ChangeRecordDto(
    Guid Id,
    string EntityType,
    string EntityLabelEs,
    string EntityLabelEn,
    Guid EntityId,
    string? EntityName,
    string Operation,
    IReadOnlyList<ChangeFieldDto> Fields,
    string ImpactLevel,
    IReadOnlyList<string> SurfacesEs,
    IReadOnlyList<string> SurfacesEn,
    string? NoteEs,
    string? NoteEn);

public record ChangeSetDto(
    Guid Id,
    Guid AffiliateId,
    DateTime CreatedAt,
    string? ActorEmail,
    string ActorKind,
    Guid? SupportTicketId,
    int? SupportTicketNumber,
    Guid? RevertOfChangeSetId,
    DateTime? RevertedAt,
    string? RevertedBy,
    string ImpactLevel,
    IReadOnlyList<ChangeRecordDto> Records);

/// <summary>Conflicts: lo que NO se revirtió porque alguien lo cambió después (o ya no existe).</summary>
public record RevertResultDto(bool Reverted, int Applied, IReadOnlyList<string> Conflicts, ChangeSetDto ChangeSet);

public record RevertChangeSetRequest(bool? Force);

// ── Mapa de impacto (Fase 3) ──

public record ImpactRuleDto(string Level, IReadOnlyList<string> SurfacesEs, IReadOnlyList<string> SurfacesEn, string? NoteEs, string? NoteEn);
public record ImpactFieldDto(string Field, ImpactRuleDto Rule);
public record ImpactEntityDto(string EntityType, string LabelEs, string LabelEn, ImpactRuleDto Default, IReadOnlyList<ImpactFieldDto> Fields);
