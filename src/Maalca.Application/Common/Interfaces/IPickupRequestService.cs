using Maalca.Application.Common.DTOs;

namespace Maalca.Application.Common.Interfaces;

/// <summary>
/// Solicitudes de recogida. Null = no existe, o el módulo está apagado en las operaciones públicas (404 sin más pistas).
/// ArgumentException = dato inválido; InvalidOperationException = conflicto de estado.
/// </summary>
public interface IPickupRequestService
{
    // Público, sin cuenta
    Task<PickupFormDto?> GetFormAsync(string slug, string? routeCode);
    Task<PickupEstimateDto?> EstimateAsync(string slug, PickupEstimateRequest request);
    Task<PrivatePhotoPathDto?> NewPhotoPathAsync(string slug, string? contentType);
    Task<PublicPickupResultDto?> CreatePublicAsync(string slug, CreatePickupRequestRequest request);
    Task<PickupTrackingDto?> GetTrackingAsync(string token);
    Task<bool> SubscribeAsync(string token, TrackingSubscribeRequest request);

    /// <summary>Cliente con sesión de la tienda. UnauthorizedAccessException = mandó el token de seguimiento.</summary>
    Task<ClaimPickupResultDto?> ClaimAsync(string slug, string supabaseUserId, string? claimToken);

    // Dashboard
    Task<PickupRequestListDto> ListAsync(Guid affiliateId, PickupRequestFilter filter);
    Task<(PickupRequestDto Request, bool Duplicate)> CreateByOperatorAsync(Guid affiliateId, CreatePickupRequestRequest request, string? supabaseUserId);
    Task<PickupRequestDto?> UpdateAsync(Guid affiliateId, Guid id, UpdatePickupRequestRequest request);
}
