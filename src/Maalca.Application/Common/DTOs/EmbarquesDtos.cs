namespace Maalca.Application.Common.DTOs;

/// <summary>Zona de recogida ("pickup") o de entrega ("destination").</summary>
public record ServiceZoneDto(Guid Id, string Name, string? NameEn, string Purpose, bool IsActive, int SortOrder);

public record UpsertServiceZoneRequest(string? Name, string? NameEn, string? Purpose, bool IsActive = true, int SortOrder = 0);

/// <summary>Unit: "piece" | "cubic_foot" | "photo" (se cotiza con la foto, sin precio). Zona null = aplica a todas.</summary>
public record CargoRateDto(
    Guid Id, string Name, string? NameEn, string Unit, decimal Price, decimal? RegisteredPrice,
    Guid? DestinationZoneId, string? PromoNote, string? PromoNoteEn, bool IsActive, int SortOrder);

public record UpsertCargoRateRequest(
    string? Name, string? NameEn, string? Unit, decimal Price = 0m, decimal? RegisteredPrice = null,
    Guid? DestinationZoneId = null, string? PromoNote = null, string? PromoNoteEn = null,
    bool IsActive = true, int SortOrder = 0);

/// <summary>Result: "deleted", o "deactivated" si algo ya la usa y borrarla rompería ese registro.</summary>
public record EmbarquesDeleteResultDto(string Result);

/// <summary>
/// Ajustes del módulo (Affiliate.Settings -> "embarques"). El dueño los decide en el dashboard.
///   PayAtDestinationSurcharge  recargo por bulto cuando paga en RD, en la moneda del negocio
///   RecipientIdPolicy          cédula del destinatario: "before_container" (opcional al pedir) | "at_request"
///   PaymentMethods             "cash" | "transfer" | "zelle" | "cashapp" | "pay_at_destination"
///   HidePhoneOnClose           al cerrar la parada el chofer deja de ver el teléfono completo
///   AutoNotifyNextStop         al cerrar una parada avisa solo a la siguiente
///   WhatsAppEnabled            siempre false hasta que exista el canal
/// </summary>
public record EmbarquesSettingsDto(
    decimal PayAtDestinationSurcharge,
    string RecipientIdPolicy,
    IReadOnlyList<string> PaymentMethods,
    string? ZelleContact,
    string? CashAppTag,
    bool HidePhoneOnClose,
    bool AutoNotifyNextStop,
    bool WhatsAppEnabled);

/// <summary>
/// Null = dejar como está. Así un cliente viejo que no conoce un campo no lo apaga sin querer. Para borrar el contacto de
/// Zelle o el $Cashtag se manda "".
/// </summary>
public record UpdateEmbarquesSettingsRequest(
    decimal? PayAtDestinationSurcharge = null,
    string? RecipientIdPolicy = null,
    IReadOnlyList<string>? PaymentMethods = null,
    string? ZelleContact = null,
    string? CashAppTag = null,
    bool? HidePhoneOnClose = null,
    bool? AutoNotifyNextStop = null,
    bool? WhatsAppEnabled = null);
