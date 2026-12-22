using Maalca.Domain.Common;

namespace Maalca.Domain.Entities;

// Embarques, etapa 1: una compañía de envíos recibe solicitudes de recogida, arma la ruta y cuenta lo real en la puerta.
// Lo declarado vive en PickupRequest/PickupRequestLine; lo contado, en Delivery/DeliveryItem, ligado por FK.

/// <summary>Zona donde el negocio recoge ("pickup": Elmira) o entrega ("destination": Santiago).</summary>
[Versioned("Zona de servicio", "Service zone")]
public class ServiceZone : BaseEntity
{
    public Guid AffiliateId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? NameEn { get; set; }
    public string Purpose { get; set; } = ServiceZonePurposes.Pickup;
    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }

    public Affiliate? Affiliate { get; set; }
}

public static class ServiceZonePurposes
{
    public const string Pickup = "pickup";
    public const string Destination = "destination";
}

/// <summary>
/// Una línea del tarifario ("Caja 18x18x28, $75"). No se llama ShippingRate para no confundirla con el módulo
/// "shipping" (Envíos), que es el despacho de pedidos de la tienda.
/// </summary>
[Versioned("Tarifa de carga", "Cargo rate")]
public class CargoRate : BaseEntity
{
    public Guid AffiliateId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? NameEn { get; set; }
    public string Unit { get; set; } = CargoRateUnits.Piece;
    public decimal Price { get; set; }
    /// <summary>Precio para clientes registrados. Null = cobra lo mismo.</summary>
    public decimal? RegisteredPrice { get; set; }
    /// <summary>Null = aplica a todas las zonas de destino.</summary>
    public Guid? DestinationZoneId { get; set; }
    public string? PromoNote { get; set; }
    public string? PromoNoteEn { get; set; }
    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }

    public Affiliate? Affiliate { get; set; }
    public ServiceZone? DestinationZone { get; set; }
}

public static class CargoRateUnits
{
    public const string Piece = "piece";
    public const string CubicFoot = "cubic_foot";
    /// <summary>Se cotiza viendo la foto.</summary>
    public const string Photo = "photo";
}

/// <summary>
/// Solicitud de recogida: lo que el remitente declara, con o sin cuenta. Crearla NO crea un Customer; el cliente se liga
/// solo cuando la persona se registra con su token de reclamo.
/// </summary>
public class PickupRequest : BaseEntity
{
    public Guid AffiliateId { get; set; }
    /// <summary>Número correlativo por negocio. Se muestra "EMB-4821".</summary>
    public int Code { get; set; }
    public string Channel { get; set; } = PickupRequestChannels.Link;
    public string Status { get; set; } = PickupRequestStatuses.Received;

    /// <summary>Ruta elegida o asignada. Null = en el grupo sin ruta.</summary>
    public Guid? DeliveryRouteId { get; set; }
    /// <summary>Null solo si llegó por el enlace de una ruta que no tiene zona.</summary>
    public Guid? PickupZoneId { get; set; }
    public DateOnly? PreferredDate { get; set; }
    public TimeOnly? WindowStart { get; set; }
    public TimeOnly? WindowEnd { get; set; }

    public string SenderName { get; set; } = string.Empty;
    public string SenderPhone { get; set; } = string.Empty;
    public string? SenderEmail { get; set; }
    public string SenderAddress { get; set; } = string.Empty;

    public string RecipientName { get; set; } = string.Empty;
    public string? RecipientPhone { get; set; }
    /// <summary>Cédula del destinatario. Cuándo es obligatoria lo decide cada negocio en sus ajustes.</summary>
    public string? RecipientIdNumber { get; set; }
    public Guid? DestinationZoneId { get; set; }

    public decimal EstimatedTotal { get; set; }
    /// <summary>Ruta del archivo en el bucket PRIVADO, nunca una URL pública.</summary>
    public string? PhotoPath { get; set; }

    /// <summary>Null hasta que el remitente se registra y reclama la solicitud.</summary>
    public Guid? CustomerId { get; set; }
    /// <summary>Quién la cargó desde el dashboard. Null si la envió el propio remitente.</summary>
    public Guid? CreatedByMapId { get; set; }
    /// <summary>
    /// Hash del token de reclamo, privado del remitente y de un solo uso. Es distinto del token de seguimiento, que se
    /// comparte con el destinatario y por eso no puede servir para quedarse con la solicitud.
    /// </summary>
    public string? ClaimTokenHash { get; set; }
    public DateTime? ClaimedAt { get; set; }
    /// <summary>Evita duplicar la solicitud con un doble clic o un reintento. Única por negocio.</summary>
    public string? IdempotencyKey { get; set; }

    public Affiliate? Affiliate { get; set; }
    public DeliveryRoute? DeliveryRoute { get; set; }
    public ServiceZone? PickupZone { get; set; }
    public ServiceZone? DestinationZone { get; set; }
    public Customer? Customer { get; set; }
    public UserAffiliateMap? CreatedByMap { get; set; }
    public ICollection<PickupRequestLine> Lines { get; set; } = new List<PickupRequestLine>();
}

public static class PickupRequestChannels
{
    public const string Link = "link";
    public const string Phone = "phone";
    public const string Counter = "counter";
    public const string Operator = "operator";
}

public static class PickupRequestStatuses
{
    public const string Received = "received";
    public const string Scheduled = "scheduled";
    public const string PickedUp = "picked_up";
    public const string Skipped = "skipped";
    public const string Cancelled = "cancelled";
}

/// <summary>Un bulto declarado. Lo que se cuenta en la puerta es <see cref="DeliveryItem"/>.</summary>
public class PickupRequestLine : BaseEntity
{
    public Guid PickupRequestId { get; set; }
    /// <summary>Null = "otra cosa", se cotiza con la foto.</summary>
    public Guid? CargoRateId { get; set; }
    public string Description { get; set; } = string.Empty;
    public decimal DeclaredQty { get; set; } = 1;
    /// <summary>Null = sin precio hasta que el negocio lo cotice.</summary>
    public decimal? EstimatedUnitPrice { get; set; }
    public int SortOrder { get; set; }

    public PickupRequest? PickupRequest { get; set; }
    public CargoRate? CargoRate { get; set; }
}

/// <summary>Un bulto físico recogido, con su código impreso ("4821-1").</summary>
public class ShipmentPiece : BaseEntity
{
    public Guid AffiliateId { get; set; }
    public Guid PickupRequestId { get; set; }
    public Guid DeliveryItemId { get; set; }
    public int Seq { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Status { get; set; } = ShipmentPieceStatuses.Collected;

    public PickupRequest? PickupRequest { get; set; }
    public DeliveryItem? DeliveryItem { get; set; }
}

public static class ShipmentPieceStatuses
{
    public const string Collected = "collected";
}

/// <summary>
/// Enlace público de seguimiento. Un sujeto por enlace, cada tipo con su propia FK (hoy solo la solicitud); un check en
/// la base exige exactamente una.
/// </summary>
public class TrackingLink : BaseEntity
{
    public Guid AffiliateId { get; set; }
    public string Token { get; set; } = string.Empty;
    public Guid? PickupRequestId { get; set; }

    public Affiliate? Affiliate { get; set; }
    public PickupRequest? PickupRequest { get; set; }
}

/// <summary>A quién avisar cuando avanza un enlace de seguimiento. Los pedidos siguen con OrderPushSubscription.</summary>
public class NotificationSubscription : BaseEntity
{
    public Guid TrackingLinkId { get; set; }
    public string Channel { get; set; } = NotificationChannels.Email;
    /// <summary>Datos de push web (mismo formato que OrderPushSubscription: la web envía con sus llaves VAPID).</summary>
    public string? Endpoint { get; set; }
    public string? P256dh { get; set; }
    public string? Auth { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string Lang { get; set; } = "es";
    public DateTime? RevokedAt { get; set; }

    public TrackingLink? TrackingLink { get; set; }
}

public static class NotificationChannels
{
    public const string WebPush = "webpush";
    public const string Email = "email";
    public const string WhatsApp = "whatsapp";
}

/// <summary>Un aviso enviado. Es la guarda contra duplicados: reenviar la cola sin señal no avisa dos veces.</summary>
public class NotificationDelivery : BaseEntity
{
    public Guid SubscriptionId { get; set; }
    public string EventKind { get; set; } = string.Empty;
    public Guid? RouteStopId { get; set; }
    public DateTime? SentAt { get; set; }
    public string? Error { get; set; }

    public NotificationSubscription? Subscription { get; set; }
    public RouteStop? RouteStop { get; set; }
}

public static class NotificationEventKinds
{
    public const string Scheduled = "scheduled";
    public const string EnRoute = "en_route";
    public const string PickedUp = "picked_up";
}
