using Maalca.Domain.Common;

namespace Maalca.Domain.Entities;

/// <summary>
/// Una parada de la ruta, en cierto orden: un cliente a visitar ("delivery") o una solicitud a recoger ("pickup").
/// El check CK_RouteStop_KindSubject exige en la base exactamente la FK que pide Kind.
/// </summary>
public class RouteStop : BaseEntity
{
    public Guid AffiliateId { get; set; }
    public Guid RouteId { get; set; }
    /// <summary>Solo en "delivery". En una recogida es null: quien envía no es cliente hasta que se registra.</summary>
    public Guid? CustomerId { get; set; }
    /// <summary>Solo en "pickup".</summary>
    public Guid? PickupRequestId { get; set; }
    public int SortOrder { get; set; }
    /// <summary>"pending" | "visited" | "skipped" | "failed".</summary>
    public string Status { get; set; } = "pending";
    public DateTime? VisitedAt { get; set; }
    /// <summary>Motivo si se saltó o falló (cerrado, no estaba, etc.).</summary>
    public string? Notes { get; set; }
    /// <summary>Modo camión: cuándo el conductor marcó "llegué" y dónde estaba (para validar la visita).</summary>
    public DateTime? ArrivedAt { get; set; }
    public decimal? ArrivalLat { get; set; }
    public decimal? ArrivalLng { get; set; }
    /// <summary>Cuándo el conductor marcó "salí" de la parada.</summary>
    public DateTime? DepartedAt { get; set; }

    /// <summary>
    /// Qué se hace en la parada: "delivery" (se entrega, el reparto de siempre) o "pickup" (se recoge).
    /// Las rutas existentes quedan en "delivery"; nada cambia para ellas.
    /// </summary>
    public string Kind { get; set; } = RouteStopKinds.Delivery;
    /// <summary>Sin uso: la parada se liga por FK (PickupRequestId). Se retira en un despliegue de limpieza aparte.</summary>
    [Obsolete("Sin uso. La parada se liga por PickupRequestId.")]
    public string? SubjectType { get; set; }
    [Obsolete("Sin uso. La parada se liga por PickupRequestId.")]
    public Guid? SubjectId { get; set; }

    public DeliveryRoute? Route { get; set; }
    public Customer? Customer { get; set; }
    public PickupRequest? PickupRequest { get; set; }
    /// <summary>Sin uso: lo declarado vive en PickupRequestLine; copiarlo a la parada crearía una segunda verdad.</summary>
    [Obsolete("Sin uso. Lo declarado vive en PickupRequest.Lines.")]
    public ICollection<RouteStopLine> PlannedLines { get; set; } = new List<RouteStopLine>();
}

public static class RouteStopKinds
{
    public const string Delivery = "delivery";
    public const string Pickup = "pickup";
}
