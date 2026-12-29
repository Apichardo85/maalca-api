using Maalca.Domain.Common;
using Maalca.Domain.Enums;

namespace Maalca.Domain.Entities;

/// <summary>
/// Catálogo de proveedores con los que MaalCa sabe hablar. Una fila por proveedor, sembrada por migración con ids
/// fijos (WellKnown) para que el código pueda referirlos por llave sin buscar texto. Las conexiones apuntan aquí por FK.
/// </summary>
public class IntegrationProvider : BaseEntity
{
    /// <summary>Llave estable en minúsculas ("clover"). Única. Es la que viaja en la ruta del webhook.</summary>
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public IntegrationCategory Category { get; set; }
    public IntegrationCapability Capabilities { get; set; }
    public IntegrationAuthKind AuthKind { get; set; }
    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }

    /// <summary>Ids fijos de la siembra. Cambiar uno es romper las FKs de las conexiones: no se cambian.</summary>
    public static class WellKnown
    {
        public static readonly Guid Clover = new("6f0a1c2e-0001-4c1e-9a10-000000000001");
        public static readonly Guid UnitedBridge = new("6f0a1c2e-0002-4c1e-9a10-000000000002");
        public static readonly Guid Facebook = new("6f0a1c2e-0003-4c1e-9a10-000000000003");
    }

    public static class Keys
    {
        public const string Clover = "clover";
        public const string UnitedBridge = "unitedbridge";
        public const string Facebook = "facebook";
    }
}

/// <summary>
/// Enlace llave con llave entre una entidad de MaalCa y su par en el sistema externo de una conexión. Exactamente una
/// de las FKs locales va llena (check en la base) y ExternalType dice cuál. Nunca se cruza por teléfono, correo o nombre.
/// </summary>
public class ExternalLink : BaseEntity
{
    public Guid AffiliateId { get; set; }
    public Guid ConnectionId { get; set; }
    public ExternalEntityType ExternalType { get; set; }
    /// <summary>Id del registro en el proveedor (Clover: item id; Square: catalog object id...).</summary>
    public string ExternalId { get; set; } = "";
    /// <summary>Versión o fecha de cambio que mandó el proveedor: si llega la misma, es el eco de lo que MaalCa escribió.</summary>
    public string? ExternalVersion { get; set; }
    public DateTime? LastSyncedAt { get; set; }

    public Guid? OrderId { get; set; }
    public Guid? CatalogItemId { get; set; }
    public Guid? CustomerId { get; set; }
    public Guid? PaymentId { get; set; }
    public Guid? InvoiceId { get; set; }

    public IntegrationConnection? Connection { get; set; }
}

/// <summary>
/// Bandeja de entrada: cada aviso (webhook o lectura programada) que llega de un proveedor, guardado crudo antes de
/// procesarlo. El índice único (ConnectionId, ExternalEventId) hace que un reintento del proveedor no se procese dos veces.
/// </summary>
public class IntegrationEvent : BaseEntity
{
    public Guid AffiliateId { get; set; }
    public Guid ConnectionId { get; set; }
    public string ExternalEventId { get; set; } = "";
    public string EventType { get; set; } = "";
    /// <summary>Cuerpo tal como llegó (texto, no jsonb): la firma se calcula sobre estos bytes exactos.</summary>
    public string Payload { get; set; } = "";
    public IntegrationEventStatus Status { get; set; } = IntegrationEventStatus.Received;
    public int Attempts { get; set; }
    /// <summary>Mientras un worker lo procesa; si el worker muere, al vencer otro lo retoma.</summary>
    public DateTime? LockedUntil { get; set; }
    public DateTime ReceivedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ProcessedAt { get; set; }
    public string? LastError { get; set; }

    public IntegrationConnection? Connection { get; set; }
}

/// <summary>
/// Bandeja de salida: una operación pendiente contra un proveedor (despachar una entrega, asentar una factura...).
/// Se escribe en la misma transacción que el cambio de negocio y la vacía IntegrationJobWorker con reintentos.
/// IdempotencyKey sale del id local ("order-{id}-dispatch") para que encolar dos veces no duplique nada.
/// </summary>
public class IntegrationJob : BaseEntity
{
    public Guid AffiliateId { get; set; }
    public Guid ConnectionId { get; set; }
    public IntegrationCapability Capability { get; set; }
    /// <summary>Nombre de la operación dentro del conector ("dispatch", "push-invoice").</summary>
    public string Operation { get; set; } = "";
    public string IdempotencyKey { get; set; } = "";
    public string? Payload { get; set; }
    public IntegrationJobStatus Status { get; set; } = IntegrationJobStatus.Pending;
    public int Attempts { get; set; }
    public DateTime NextAttemptAt { get; set; } = DateTime.UtcNow;
    public DateTime? LockedUntil { get; set; }
    public DateTime? CompletedAt { get; set; }
    public string? LastError { get; set; }

    // A lo sumo una entidad local (check en la base); una operación sin sujeto, como un resumen diario, va sin ninguna.
    public ExternalEntityType? SubjectType { get; set; }
    public Guid? OrderId { get; set; }
    public Guid? CatalogItemId { get; set; }
    public Guid? CustomerId { get; set; }
    public Guid? PaymentId { get; set; }
    public Guid? InvoiceId { get; set; }

    public IntegrationConnection? Connection { get; set; }
}

/// <summary>Quién manda en una entidad para una conexión. Sin fila = la política por defecto del proveedor.</summary>
[Versioned("Política de sincronización", "Sync policy")]
public class SyncPolicy : BaseEntity
{
    public Guid AffiliateId { get; set; }
    public Guid ConnectionId { get; set; }
    public SyncEntity Entity { get; set; }
    public SyncMode Mode { get; set; }

    public IntegrationConnection? Connection { get; set; }
}
