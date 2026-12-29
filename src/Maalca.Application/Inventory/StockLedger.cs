using Maalca.Domain.Entities;
using Maalca.Infrastructure.Data;

namespace Maalca.Application.Inventory;

/// <summary>
/// Lo que causó un movimiento de existencia: el motivo y, como mucho, UNA llave de origen (la base lo exige con
/// CK_InventoryMovement_OneSource). Nunca SourceType + SourceId: cada origen tiene su columna con llave foránea.
/// </summary>
public sealed record StockSource(
    string Reason,
    Guid? OrderId = null,
    Guid? InvoiceId = null,
    Guid? DeliveryId = null,
    Guid? ComboServingId = null,
    Guid? ReceiptLineId = null)
{
    public static StockSource Sale(Guid orderId) => new(InventoryMovementReasons.Sale, OrderId: orderId);
    public static StockSource PosInvoice(Guid invoiceId) => new(InventoryMovementReasons.PosInvoice, InvoiceId: invoiceId);
    public static StockSource RouteDelivery(Guid deliveryId) => new(InventoryMovementReasons.RouteDelivery, DeliveryId: deliveryId);
    public static StockSource Community(Guid comboServingId) => new(InventoryMovementReasons.Community, ComboServingId: comboServingId);
    public static StockSource Adjustment() => new(InventoryMovementReasons.Adjustment);
}

/// <summary>Qué hacer cuando la salida pide más de lo que hay. Cada camino conserva la regla que ya tenía.</summary>
public enum StockShortage
{
    /// <summary>La existencia queda en 0 y el movimiento guarda lo pedido (pedidos, POS, ruta, salida manual).</summary>
    ClampAndRecordRequested,
    /// <summary>Solo se descuenta lo que hay y el movimiento guarda eso (Comunidad, que anota el faltante aparte).</summary>
    DeductAvailable,
}

/// <summary>
/// La única puerta de entrada y salida de existencia (plan "Inventario por unidad", F1). Antes había seis caminos que
/// tocaban InventoryItem.Quantity cada uno por su lado y dejaban solo un texto en Notes; ahora todos pasan por aquí y el
/// movimiento queda con su negocio, su motivo y la llave de lo que lo causó.
///
/// F1 cubre productos sin rastreo y debe comportarse EXACTAMENTE como el código anterior (mismas cantidades, mismo
/// clamp a 0, mismas notas). Los productos por lote y por serie llegan en F2; mientras tanto nadie puede activarlos
/// (ningún endpoint escribe TrackingMode), así que caen en el mismo camino.
///
/// No guarda: lo deja agregado al contexto para que el llamador guarde dentro de su propia transacción.
/// </summary>
public static class StockLedger
{
    /// <summary>Saca existencia. Devuelve el movimiento agregado al contexto.</summary>
    public static InventoryMovement Issue(
        AppDbContext db, InventoryItem item, decimal quantity, StockSource source, string? notes,
        StockShortage shortage = StockShortage.ClampAndRecordRequested, DateTime? at = null)
    {
        // Sin guardia de cantidad <= 0 a propósito: cada llamador conserva la suya, igual que antes.
        var deducted = Math.Min(item.Quantity, quantity);
        var recorded = shortage == StockShortage.DeductAvailable ? deducted : quantity;
        item.Quantity = Math.Max(0, item.Quantity - quantity);
        var movement = NewMovement(item, "out", recorded, source, notes, at);
        db.InventoryMovements.Add(movement);
        return movement;
    }

    /// <summary>Mete existencia. Devuelve el movimiento agregado al contexto.</summary>
    public static InventoryMovement Receive(AppDbContext db, InventoryItem item, decimal quantity, StockSource source, string? notes, DateTime? at = null)
    {
        item.Quantity += quantity;
        var movement = NewMovement(item, "in", quantity, source, notes, at);
        db.InventoryMovements.Add(movement);
        return movement;
    }

    private static InventoryMovement NewMovement(InventoryItem item, string type, decimal quantity, StockSource source, string? notes, DateTime? at)
    {
        var movement = new InventoryMovement
        {
            Id = Guid.NewGuid(),
            AffiliateId = item.AffiliateId,
            InventoryItemId = item.Id,
            Type = type,
            Quantity = quantity,
            Notes = notes,
            Reason = source.Reason,
            OrderId = source.OrderId,
            InvoiceId = source.InvoiceId,
            DeliveryId = source.DeliveryId,
            ComboServingId = source.ComboServingId,
            ReceiptLineId = source.ReceiptLineId,
        };
        if (at is DateTime when) movement.CreatedAt = when;
        return movement;
    }
}
