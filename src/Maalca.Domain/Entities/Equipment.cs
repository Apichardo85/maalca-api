using Maalca.Domain.Common;

namespace Maalca.Domain.Entities;

/// <summary>
/// Sede de un cliente (clínica, hospital, sucursal) con su dirección y GPS. Un cliente puede tener varias; los equipos,
/// las rentas y las órdenes de servicio apuntan a una sede. Pieza genérica: sirve a cualquier negocio con clientes.
/// </summary>
public class CustomerSite : AuditableEntity
{
    public Guid AffiliateId { get; set; }
    public Guid CustomerId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Address { get; set; }
    public decimal? GpsLat { get; set; }
    public decimal? GpsLng { get; set; }
    public string? ContactName { get; set; }
    public string? ContactPhone { get; set; }
    public string? Notes { get; set; }
    public bool IsActive { get; set; } = true;
    public bool IsDemo { get; set; }
    public Affiliate? Affiliate { get; set; }
    public Customer? Customer { get; set; }
}

/// <summary>
/// Bitácora de un equipo: recibido, vendido, devuelto, asignado, movido, instalado, retirado o nota. Cada evento guarda la
/// llave de lo que lo causó (pedido o factura por ahora; órdenes de servicio y rentas llegan en E3 y E4), como mucho una.
/// </summary>
public class AssetEvent : BaseEntity
{
    public Guid AffiliateId { get; set; }
    public Guid AssetId { get; set; }
    public string Type { get; set; } = AssetEventTypes.Note;
    public DateTime OccurredAt { get; set; } = DateTime.UtcNow;
    public string? Notes { get; set; }
    public string? CreatedBy { get; set; }
    /// <summary>Cliente y sede en el momento del evento (para leer la historia sin reconstruirla).</summary>
    public Guid? CustomerId { get; set; }
    public Guid? CustomerSiteId { get; set; }
    public Guid? OrderId { get; set; }
    public Guid? InvoiceId { get; set; }
    public Guid? WorkOrderId { get; set; }
    public Asset? Asset { get; set; }
}

/// <summary>Tipo de orden de servicio.</summary>
public static class WorkOrderTypes
{
    public const string Installation = "installation";
    public const string Preventive = "preventive";
    public const string Corrective = "corrective";
    public const string Inspection = "inspection";
    public const string Removal = "removal";

    public static bool IsValid(string? v) => v is Installation or Preventive or Corrective or Inspection or Removal;
}

/// <summary>Estado de una orden de servicio. Abiertas: sin asignar, asignada y en curso.</summary>
public static class WorkOrderStatuses
{
    public const string Unassigned = "unassigned";
    public const string Assigned = "assigned";
    public const string InProgress = "in_progress";
    public const string Done = "done";
    public const string Canceled = "canceled";

    public static bool IsValid(string? v) => v is Unassigned or Assigned or InProgress or Done or Canceled;
    public static bool IsOpen(string? v) => v is Unassigned or Assigned or InProgress;
}

/// <summary>
/// Orden de servicio (Equipos E3): instalación, preventivo, correctivo, inspección o retiro. Pieza genérica: sirve a
/// cualquier negocio que da servicio en el sitio del cliente, con o sin equipo con serie. Las piezas usadas salen del
/// inventario por StockLedger con la llave de la orden; las lecturas quedan en una inspección de Calidad con su llave.
/// La firma se guarda como nombre e imagen (URL https de la subida de media), nunca HTML.
/// </summary>
public class WorkOrder : AuditableEntity
{
    public Guid AffiliateId { get; set; }
    public string Type { get; set; } = WorkOrderTypes.Corrective;
    public string Status { get; set; } = WorkOrderStatuses.Unassigned;
    public string? Title { get; set; }
    public string? Description { get; set; }
    public Guid? AssetId { get; set; }
    public Guid? CustomerId { get; set; }
    public Guid? CustomerSiteId { get; set; }
    public Guid? AssignedTeamMemberId { get; set; }
    public Guid? DoneByTeamMemberId { get; set; }
    /// <summary>Plan de Calidad a aplicar al terminar (preventivo e inspección toman el del equipo).</summary>
    public Guid? QualityPlanId { get; set; }
    public DateOnly? ScheduledFor { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? DoneAt { get; set; }
    public DateTime? CanceledAt { get; set; }
    public string? CancelReason { get; set; }
    /// <summary>Correctivo con el equipo sin funcionar: mientras esté abierta, la salud del equipo es caída.</summary>
    public bool AssetDown { get; set; }
    public string? SignedByName { get; set; }
    public string? SignatureUrl { get; set; }
    /// <summary>JSON: lista de URLs https de fotos (máximo 10).</summary>
    public string? PhotosJson { get; set; }
    public string? ResolutionNotes { get; set; }
    public bool IsDemo { get; set; }

    public Asset? Asset { get; set; }
    public Customer? Customer { get; set; }
    public CustomerSite? CustomerSite { get; set; }
    public QualityPlan? QualityPlan { get; set; }
    public ICollection<WorkOrderPart> Parts { get; set; } = new List<WorkOrderPart>();
}

/// <summary>Pieza usada en una orden. La salida de inventario queda en InventoryMovement con WorkOrderId.</summary>
public class WorkOrderPart : BaseEntity
{
    public Guid WorkOrderId { get; set; }
    public Guid InventoryItemId { get; set; }
    /// <summary>Lote que eligió el técnico; null = el que vence primero (FEFO).</summary>
    public Guid? InventoryLotId { get; set; }
    public decimal Quantity { get; set; }
    public string? Notes { get; set; }

    public InventoryItem? InventoryItem { get; set; }
}
