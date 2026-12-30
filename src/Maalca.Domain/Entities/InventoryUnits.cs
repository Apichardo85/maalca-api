using Maalca.Domain.Common;

namespace Maalca.Domain.Entities;

/// <summary>
/// Inventario por unidad (plan "Inventario por unidad: lotes, series y vencimientos", aprobado 2026-12-29).
/// Un producto (InventoryItem) se lleva sin rastreo (solo cantidad, como siempre), por lote o por número de serie.
/// Toda entrada y salida de existencia pasa por Application/Inventory/StockLedger, que deja en InventoryMovement la
/// llave de lo que la causó y, cuando aplica, el lote o la unidad.
/// </summary>
public static class InventoryTrackingModes
{
    public const string None = "none";
    public const string Lot = "lot";
    public const string Serial = "serial";

    public static bool IsValid(string? mode) => mode is None or Lot or Serial;
}

/// <summary>Por qué se movió la existencia. Nulo en movimientos anteriores a 2026-12-29.</summary>
public static class InventoryMovementReasons
{
    public const string Sale = "sale";
    public const string PosInvoice = "pos_invoice";
    public const string RouteDelivery = "route_delivery";
    public const string Community = "community";
    public const string Receipt = "receipt";
    public const string Adjustment = "adjustment";
    public const string Reversal = "reversal";
    public const string Recall = "recall";
    /// <summary>Pieza usada en una orden de servicio (lleva WorkOrderId).</summary>
    public const string WorkOrder = "work_order";
    /// <summary>Equipo que sale rentado o vuelve de una renta (lleva AssetRentalId).</summary>
    public const string Rental = "rental";
}

/// <summary>Proveedor de mercancía. Ficha mínima: la orden de compra queda para después, sobre la misma recepción.</summary>
public class Supplier : AuditableEntity
{
    public Guid AffiliateId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Rnc { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Notes { get; set; }
    public bool IsActive { get; set; } = true;
    public bool IsDemo { get; set; }
    public Affiliate? Affiliate { get; set; }
}

public static class InventoryReceiptStatuses
{
    public const string Posted = "posted";
    public const string Voided = "voided";
}

/// <summary>Recepción de mercancía: aquí nacen los lotes con su vencimiento y las unidades con su serie.</summary>
public class InventoryReceipt : AuditableEntity
{
    public Guid AffiliateId { get; set; }
    public Guid? SupplierId { get; set; }
    public DateTime ReceivedAt { get; set; } = DateTime.UtcNow;
    /// <summary>Factura o NCF del proveedor, conduce, etc. Texto libre de referencia, no una relación.</summary>
    public string? Reference { get; set; }
    public string? Notes { get; set; }
    public string Status { get; set; } = InventoryReceiptStatuses.Posted;
    public DateTime? VoidedAt { get; set; }
    public bool IsDemo { get; set; }
    public Affiliate? Affiliate { get; set; }
    public Supplier? Supplier { get; set; }
    public ICollection<InventoryReceiptLine> Lines { get; set; } = new List<InventoryReceiptLine>();
}

public class InventoryReceiptLine : BaseEntity
{
    public Guid ReceiptId { get; set; }
    public Guid InventoryItemId { get; set; }
    /// <summary>Lote al que entró la línea; null si el producto no se lleva por lote.</summary>
    public Guid? InventoryLotId { get; set; }
    public decimal Quantity { get; set; }
    public decimal UnitCost { get; set; }
    public InventoryReceipt? Receipt { get; set; }
    public InventoryItem? InventoryItem { get; set; }
    public InventoryLot? InventoryLot { get; set; }
}

public static class InventoryLotStatuses
{
    public const string Available = "available";
    /// <summary>No se vende; se puede liberar.</summary>
    public const string Quarantine = "quarantine";
    /// <summary>No se vende; definitivo.</summary>
    public const string Recalled = "recalled";
}

/// <summary>
/// Lote de un producto. "Vencido" NO es un estado guardado: se calcula con ExpiresAt contra la fecha de hoy, así nunca
/// queda desfasado. AlertStage sí se guarda (0 sin aviso, 1 avisado por vencer, 2 avisado vencido) para no repetir
/// el aviso diario.
/// </summary>
public class InventoryLot : AuditableEntity
{
    public Guid AffiliateId { get; set; }
    public Guid InventoryItemId { get; set; }
    public string LotNumber { get; set; } = string.Empty;
    public DateOnly? ExpiresAt { get; set; }
    public DateOnly? ManufacturedAt { get; set; }
    public DateTime ReceivedAt { get; set; } = DateTime.UtcNow;
    public decimal QuantityOnHand { get; set; }
    public string Status { get; set; } = InventoryLotStatuses.Available;
    public short AlertStage { get; set; }
    public string? Notes { get; set; }
    public bool IsDemo { get; set; }
    public Affiliate? Affiliate { get; set; }
    public InventoryItem? InventoryItem { get; set; }
}

public static class AssetOwnerships
{
    public const string Own = "own";
    public const string Customer = "customer";
    public const string Rented = "rented";
    public static bool IsValid(string? v) => v is Own or Customer or Rented;
}

public static class AssetEventTypes
{
    public const string Received = "received";
    public const string Sold = "sold";
    public const string Returned = "returned";
    public const string Assigned = "assigned";
    public const string Moved = "moved";
    public const string Installed = "installed";
    public const string Retired = "retired";
    public const string Note = "note";
    /// <summary>Orden de servicio terminada sobre el equipo (lleva su WorkOrderId).</summary>
    public const string Serviced = "serviced";
    public const string Rented = "rented";
    /// <summary>Llegó al cliente en una entrega de ruta (DeliveryId).</summary>
    public const string Delivered = "delivered";
}

public static class AssetStatuses
{
    public const string InStock = "in_stock";
    public const string Allocated = "allocated";
    public const string Sold = "sold";
    public const string Rented = "rented";
    public const string Returned = "returned";
    public const string Retired = "retired";
}

/// <summary>
/// Una unidad física con número de serie. Nace aquí, mínima, para el inventario por serie; la fase de Equipos le suma
/// cliente, sede, instalación, garantía, renta y mantenimiento sobre esta misma fila.
/// </summary>
public class Asset : AuditableEntity
{
    public Guid AffiliateId { get; set; }
    public Guid InventoryItemId { get; set; }
    public string SerialNumber { get; set; } = string.Empty;
    public string Status { get; set; } = AssetStatuses.InStock;
    public Guid? ReceiptLineId { get; set; }
    /// <summary>Pedido en el que salió vendida.</summary>
    public Guid? OrderId { get; set; }
    /// <summary>Factura del punto de venta con la que salió vendida (venta a crédito del POS).</summary>
    public Guid? InvoiceId { get; set; }
    public string? Notes { get; set; }
    public bool IsDemo { get; set; }

    // ── Equipos (fase E1 del plan de equipos) ────────────────────────────────
    /// <summary>De quién es: own (del negocio), customer (vendido), rented (del negocio, en renta). Ver AssetOwnerships.</summary>
    public string Ownership { get; set; } = AssetOwnerships.Own;
    /// <summary>Cliente que lo tiene (comprado o rentado). Null = en el negocio.</summary>
    public Guid? CustomerId { get; set; }
    /// <summary>Sede del cliente donde está. Debe ser del mismo cliente (lo valida el servicio).</summary>
    public Guid? CustomerSiteId { get; set; }
    /// <summary>Miembro del equipo responsable del equipo (vendedor o técnico asignado).</summary>
    public Guid? ResponsibleTeamMemberId { get; set; }
    /// <summary>Dónde está dentro de la sede: "Sala 3, segundo piso".</summary>
    public string? LocationNote { get; set; }
    public DateOnly? InstalledAt { get; set; }
    public DateOnly? WarrantyUntil { get; set; }
    /// <summary>Marca a mano del dueño: "out_of_service" lo deja caído aunque las inspecciones digan otra cosa. Null = calculada.</summary>
    public string? HealthOverride { get; set; }
    /// <summary>Plan de Calidad propio de este equipo; null = el plan por defecto de su producto.</summary>
    public Guid? QualityPlanId { get; set; }

    public Affiliate? Affiliate { get; set; }
    public InventoryItem? InventoryItem { get; set; }
    public Customer? Customer { get; set; }
    public CustomerSite? CustomerSite { get; set; }
    public InventoryReceiptLine? ReceiptLine { get; set; }
    public Order? Order { get; set; }
}
