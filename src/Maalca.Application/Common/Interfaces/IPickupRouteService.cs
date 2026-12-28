using Maalca.Application.Common.DTOs;

namespace Maalca.Application.Common.Interfaces;

/// <summary>Lo que Embarques le agrega a una ruta: anuncio público, paradas de recogida, avisos, etiquetas y pagos por confirmar.</summary>
public interface IPickupRouteService
{
    Task<RouteDto?> AddPickupStopsAsync(Guid affiliateId, Guid routeId, AddPickupStopsRequest request, string? actorId);
    Task<RouteAnnouncementDto?> GetAnnouncementAsync(Guid affiliateId, Guid routeId);
    Task<RouteAnnouncementDto?> UpdateAnnouncementAsync(Guid affiliateId, Guid routeId, UpdateRouteAnnouncementRequest request, string? actorId);
    Task<NotifyEnRouteResultDto?> NotifyEnRouteAsync(Guid affiliateId, Guid routeId, Guid stopId, Guid? restrictDriverId = null);
    Task<IReadOnlyList<PieceLabelDto>?> GetLabelsAsync(Guid affiliateId, Guid routeId, Guid stopId, Guid? restrictDriverId = null);
    Task<PrivatePhotoPathDto?> NewPaymentProofPathAsync(Guid affiliateId, Guid routeId, Guid stopId, string? contentType, Guid? restrictDriverId = null);
    /// <summary>Marca como recibido (o desmarca) un pago por Zelle o Cash App. Devuelve el cuadre ya actualizado.</summary>
    Task<RouteReconciliationDto?> ConfirmPaymentAsync(Guid affiliateId, Guid routeId, Guid stopId, bool received, string? supabaseUserId, string? actorName);
}
