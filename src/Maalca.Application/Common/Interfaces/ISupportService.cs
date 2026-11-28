using Maalca.Application.Common.DTOs;

namespace Maalca.Application.Common.Interfaces;

/// <summary>
/// Helpdesk de soporte. Lado del negocio (/space): pedir ayuda, ver sus solicitudes y responder.
/// Lado de MaalCa (/ops): bandeja, asignar, estados, puntos, catálogo y topes.
/// Errores de validación = ArgumentException; no encontrado = KeyNotFoundException;
/// falta de permiso = UnauthorizedAccessException.
/// </summary>
public interface ISupportService
{
    // ── Negocio ──
    Task<SupportSpaceOverviewDto> GetSpaceOverviewAsync(Guid affiliateId);
    Task<SupportTicketDetailDto> CreateFromSpaceAsync(Guid affiliateId, string userId, string? email, CreateSupportTicketRequest request);
    Task<SupportTicketDetailDto> GetForAffiliateAsync(Guid affiliateId, Guid ticketId);
    Task<SupportTicketDetailDto> AddCustomerMessageAsync(Guid affiliateId, Guid ticketId, string userId, string? email, SupportMessageRequest request);
    Task<SupportTicketDetailDto> CancelFromSpaceAsync(Guid affiliateId, Guid ticketId, string userId, string? email);

    // ── MaalCa (/ops). adminUserId = claim "sub"; isOwner = rol Owner de plataforma. ──
    Task<SupportOpsListDto> ListAsync(string adminUserId, string? status, bool mine, Guid? affiliateId);
    Task<SupportTicketDetailDto> GetAsync(Guid ticketId);
    Task<SupportTicketDetailDto> CreateFromOpsAsync(string adminUserId, string? email, OpsCreateSupportTicketRequest request);
    Task<SupportTicketDetailDto> AddStaffMessageAsync(Guid ticketId, string adminUserId, string? email, SupportMessageRequest request);
    Task<SupportTicketDetailDto> SetStatusAsync(Guid ticketId, string adminUserId, string? email, SupportStatusRequest request);
    Task<SupportTicketDetailDto> AssignAsync(Guid ticketId, string adminUserId, string? email, SupportAssignRequest request);
    Task<SupportTicketDetailDto> SetPriorityAsync(Guid ticketId, string? email, SupportPriorityRequest request);
    Task<SupportTicketDetailDto> SetWeightAsync(Guid ticketId, string? email, bool isOwner, SupportWeightRequest request);
    Task<SupportTicketDetailDto> ResolveWeightProposalAsync(Guid ticketId, string? email, bool approve);
    Task<SupportUsageDto> GetUsageAsync(Guid affiliateId);

    Task<SupportCatalogDto> GetCatalogAsync();
    Task<SupportRequestTypeDto> UpsertTypeAsync(string? email, SupportTypeUpsertRequest request);
    Task<IReadOnlyList<SupportQuotaDto>> UpdateQuotasAsync(string? email, SupportQuotasUpdateRequest request);

    /// <summary>Soporte intentó un cambio en rojo: marca la solicitud (si la hay) y avisa a los Owner. Nunca lanza por el push.</summary>
    Task EscalateAsync(Guid affiliateId, Guid? ticketId, string? actorEmail, IReadOnlyList<string> details);
    Task<SupportTicketDetailDto> ClearEscalationAsync(Guid ticketId, string? email);

    Task SubscribeAdminPushAsync(string adminUserId, AdminPushSubscribeRequest request);
    Task UnsubscribeAdminPushAsync(string endpoint);
}
