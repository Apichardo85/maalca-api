namespace Maalca.Application.Common.DTOs;

// ── Solicitud de recogida ────────────────────────────────────────────────────

/// <summary>CargoRateId null = "otra cosa": lleva descripción y la cotiza el negocio. UnitPrice solo lo usa el operador para eso.</summary>
public record PickupLineInput(Guid? CargoRateId, decimal Quantity, string? Description = null, decimal? UnitPrice = null);

/// <summary>
/// Alta de una solicitud, desde el enlace público o cargada por el operador. RouteCode fija zona, fecha y ventana.
/// Website es el campo trampa del formulario público. Channel solo cuenta en la carga del operador.
/// </summary>
public record CreatePickupRequestRequest(
    string? IdempotencyKey,
    string? SenderName, string? SenderPhone, string? SenderAddress, string? SenderEmail,
    string? RecipientName, string? RecipientPhone, string? RecipientIdNumber, Guid? DestinationZoneId,
    IReadOnlyList<PickupLineInput>? Lines,
    string? RouteCode = null, Guid? PickupZoneId = null, DateOnly? PreferredDate = null,
    TimeOnly? WindowStart = null, TimeOnly? WindowEnd = null,
    string? PhotoPath = null, string? Channel = null, string? Website = null);

/// <summary>ClaimToken es privado de quien envía: con él se queda con la solicitud al registrarse. TrackingToken se comparte.</summary>
public record PublicPickupResultDto(
    int Code, string DisplayCode, string TrackingToken, string ClaimToken, decimal EstimatedTotal, bool NeedsQuote);

public record PickupLineDto(
    Guid Id, Guid? CargoRateId, string Description, string? DescriptionEn, string? Unit, decimal Quantity, decimal? UnitPrice);

public record PickupRequestDto(
    Guid Id, int Code, string DisplayCode, string Channel, string Status, DateTime CreatedAt,
    Guid? DeliveryRouteId, string? RouteName, DateOnly? RouteDate,
    Guid? PickupZoneId, string? PickupZone, DateOnly? PreferredDate, TimeOnly? WindowStart, TimeOnly? WindowEnd,
    string SenderName, string SenderPhone, string? SenderEmail, string SenderAddress,
    string RecipientName, string? RecipientPhone, string? RecipientIdNumber, Guid? DestinationZoneId, string? DestinationZone,
    decimal EstimatedTotal, bool NeedsQuote, string? PhotoPath, bool IsRegistered, string? TrackingToken,
    IReadOnlyList<PickupLineDto> Lines);

/// <summary>ByChannel cuenta lo que pasa el filtro: enlace contra cargadas a mano.</summary>
public record PickupRequestListDto(IReadOnlyList<PickupRequestDto> Items, IReadOnlyDictionary<string, int> ByChannel);

public record PickupRequestFilter(Guid? ZoneId = null, string? Status = null, DateOnly? Date = null, bool? HasRoute = null);

/// <summary>Null = dejar igual. Status: "cancelled", o "received" para devolverla al grupo sin ruta. Lines reemplaza lo declarado.</summary>
public record UpdatePickupRequestRequest(
    string? Status = null,
    string? SenderName = null, string? SenderPhone = null, string? SenderAddress = null, string? SenderEmail = null,
    string? RecipientName = null, string? RecipientPhone = null, string? RecipientIdNumber = null,
    Guid? PickupZoneId = null, Guid? DestinationZoneId = null, DateOnly? PreferredDate = null,
    TimeOnly? WindowStart = null, TimeOnly? WindowEnd = null,
    IReadOnlyList<PickupLineInput>? Lines = null);

// ── Formulario público ───────────────────────────────────────────────────────

public record PublicBusinessDto(string Name, string Slug, string? LogoUrl, string? BrandColor, string Language, string Currency);
public record PublicZoneDto(Guid Id, string Name, string? NameEn);
public record PublicCargoRateDto(
    Guid Id, string Name, string? NameEn, string Unit, decimal Price, decimal? RegisteredPrice,
    Guid? DestinationZoneId, string? PromoNote, string? PromoNoteEn);
public record PublicPickupRouteDto(string Code, string Name, DateOnly Date, Guid? PickupZoneId, TimeOnly? WindowStart, TimeOnly? WindowEnd);

/// <summary>SelectedRoute null con un código en el enlace = esa ruta ya no recibe solicitudes; el formulario sigue sirviendo.</summary>
public record PickupFormDto(
    PublicBusinessDto Business, IReadOnlyList<PublicZoneDto> PickupZones, IReadOnlyList<PublicZoneDto> DestinationZones,
    IReadOnlyList<PublicCargoRateDto> Rates, IReadOnlyList<PublicPickupRouteDto> Routes, PublicPickupRouteDto? SelectedRoute,
    bool RecipientIdRequired);

public record PickupEstimateRequest(IReadOnlyList<PickupLineInput>? Lines, Guid? DestinationZoneId = null);

/// <summary>RegisteredTotal solo viene si registrarse baja el precio.</summary>
public record PickupEstimateDto(IReadOnlyList<CargoQuoteLine> Lines, decimal Total, bool NeedsQuote, bool IsValid, decimal? RegisteredTotal);

public record PrivatePhotoRequest(string? ContentType);
/// <summary>La web sube la foto a esta ruta del almacenamiento privado y la manda de vuelta al guardar.</summary>
public record PrivatePhotoPathDto(string Path, int MaxBytes);

public record ClaimPickupRequest(string? ClaimToken);
public record ClaimPickupResultDto(int Code, string DisplayCode, string TrackingToken, decimal EstimatedTotal);

// ── Seguimiento (lo ve también el destinatario: sin nombres, dirección ni teléfono) ──

public record TrackingStepDto(string Key, DateTime? At);
public record TrackingLineDto(string Description, string? DescriptionEn, decimal Quantity);
public record TrackingReceiptDto(
    IReadOnlyList<TrackingLineDto> Lines, IReadOnlyList<string> Pieces, decimal Total, decimal Surcharge,
    string? PaymentMethod, bool PaymentPending);

/// <summary>Status = el de la solicitud. IsNext = "eres la próxima parada"; StopsBefore solo con la ruta en la calle.</summary>
public record PickupTrackingDto(
    PublicBusinessDto Business, string DisplayCode, string Status, IReadOnlyList<TrackingStepDto> Steps, string CurrentStep,
    DateOnly? Date, TimeOnly? WindowStart, TimeOnly? WindowEnd, bool IsNext, int? StopsBefore,
    string? DestinationZone, string? DestinationZoneEn,
    IReadOnlyList<TrackingLineDto> Declared, decimal EstimatedTotal, bool NeedsQuote, TrackingReceiptDto? Receipt);

public record TrackingSubscribeRequest(string? Channel, string? Endpoint = null, string? P256dh = null, string? Auth = null, string? Email = null, string? Lang = null);

// ── Ruta ─────────────────────────────────────────────────────────────────────

public record AddPickupStopsRequest(IReadOnlyList<Guid>? PickupRequestIds);

public record UpdateRouteAnnouncementRequest(
    bool AcceptsPublicRequests, Guid? PickupZoneId = null, TimeOnly? WindowStart = null, TimeOnly? WindowEnd = null, string? PublicCode = null);

/// <summary>Url es también lo que va en el QR (la web lo dibuja). Los textos son null mientras el enlace esté apagado.</summary>
public record RouteAnnouncementDto(
    bool AcceptsPublicRequests, string? PublicCode, Guid? PickupZoneId, TimeOnly? WindowStart, TimeOnly? WindowEnd,
    string? Url, string? TextEs, string? TextEn);

/// <summary>QrValue = el código del bulto, que es lo que se escanea o se escribe a mano.</summary>
public record PieceLabelDto(
    string Code, string QrValue, int Seq, int Of, string Description, string BusinessName, string RecipientName,
    string? DestinationZone, DateTime CollectedAt);

public record NotifyEnRouteResultDto(int Queued);

public record ConfirmPickupPaymentRequest(bool Received);

/// <summary>Pago por Zelle o Cash App del cierre, con su referencia o la ruta privada de la foto.</summary>
public record PickupPaymentDto(
    Guid StopId, string DisplayCode, string SenderName, string Method, decimal Amount,
    string? Reference, string? ProofPath, DateTime? ConfirmedAt);

public record PickupPieceDto(string Code, string Description);

/// <summary>
/// Lo registrado en la puerta. AmountDue = Total + Surcharge. Difference = Total − estimado declarado.
/// PaymentPending = Zelle o Cash App que el dueño todavía no confirma.
/// </summary>
public record PickupResultDto(
    string DisplayCode, decimal Total, decimal Surcharge, decimal AmountDue, decimal EstimatedTotal, decimal Difference,
    string? PaymentMethod, decimal PaymentAmount, bool PaymentPending, string? PaymentReference,
    IReadOnlyList<PickupPieceDto> Pieces);

/// <summary>Lo que el chofer necesita de una recogida, sin más llamadas: sirve sin señal.</summary>
public record DriverPickupDto(
    Guid PickupRequestId, string DisplayCode, IReadOnlyList<PickupLineDto> Lines, decimal EstimatedTotal, bool NeedsQuote,
    string RecipientName, Guid? DestinationZoneId, string? DestinationZone, bool IsRegistered, string? PhotoPath,
    bool EnRouteNotified, PickupResultDto? Result);

/// <summary>Tarifario y formas de cobro para la hoja del chofer. Solo viene si la ruta tiene recogidas.</summary>
public record DriverCargoDto(
    IReadOnlyList<CargoRateDto> Rates, IReadOnlyList<string> PaymentMethods, decimal PayAtDestinationSurcharge,
    string? ZelleContact, string? CashAppTag);
