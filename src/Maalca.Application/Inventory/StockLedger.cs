using Maalca.Domain.Entities;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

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
    Guid? ReceiptLineId = null,
    // Cliente que se lleva lo vendido: una unidad con serie queda a su nombre (equipos). No va al movimiento.
    Guid? CustomerId = null,
    Guid? WorkOrderId = null,
    Guid? AssetRentalId = null)
{
    public static StockSource Sale(Guid orderId, Guid? customerId = null) => new(InventoryMovementReasons.Sale, OrderId: orderId, CustomerId: customerId);
    public static StockSource PosInvoice(Guid invoiceId, Guid? customerId = null) => new(InventoryMovementReasons.PosInvoice, InvoiceId: invoiceId, CustomerId: customerId);
    public static StockSource RouteDelivery(Guid deliveryId) => new(InventoryMovementReasons.RouteDelivery, DeliveryId: deliveryId);
    public static StockSource Community(Guid comboServingId) => new(InventoryMovementReasons.Community, ComboServingId: comboServingId);
    public static StockSource Receipt(Guid receiptLineId) => new(InventoryMovementReasons.Receipt, ReceiptLineId: receiptLineId);
    public static StockSource Adjustment() => new(InventoryMovementReasons.Adjustment);
    public static StockSource Recall() => new(InventoryMovementReasons.Recall);
    public static StockSource Rental(Guid assetRentalId, Guid? customerId = null) =>
        new(InventoryMovementReasons.Rental, CustomerId: customerId, AssetRentalId: assetRentalId);
    public static StockSource WorkOrder(Guid workOrderId, Guid? customerId = null) =>
        new(InventoryMovementReasons.WorkOrder, CustomerId: customerId, WorkOrderId: workOrderId);
}

/// <summary>Qué hacer cuando la salida pide más de lo que hay. Cada camino conserva la regla que ya tenía.</summary>
public enum StockShortage
{
    /// <summary>La existencia queda en 0 y el movimiento guarda lo pedido (pedidos, POS, ruta, salida manual).</summary>
    ClampAndRecordRequested,
    /// <summary>Solo se descuenta lo que hay y el movimiento guarda eso (Comunidad, que anota el faltante aparte).</summary>
    DeductAvailable,
}

/// <summary>Resultado de una salida: los movimientos escritos y lo que faltó (0 si alcanzó).</summary>
public sealed record StockIssueResult(IReadOnlyList<InventoryMovement> Movements, decimal Shortage);

/// <summary>
/// La única puerta de entrada y salida de existencia (plan "Inventario por unidad"). Todos los caminos que tocan
/// existencia pasan por aquí y el movimiento queda con su negocio, su motivo y la llave de lo que lo causó.
///
/// - Sin rastreo: se comporta EXACTAMENTE como el código anterior (mismas cantidades, mismo clamp a 0, mismas notas).
/// - Por lote: FEFO. Toma primero el lote vendible que vence antes (los sin fecha al final; empate: el que llegó antes),
///   salta cuarentena, retirados, vencidos y pasados de su fecha de retiro, y parte la cantidad entre lotes.
/// - Por serie: toma las unidades en bodega que llegaron antes y las marca vendidas; bodega puede cambiarlas luego.
///
/// Lotes y series bloquean sus filas con FOR UPDATE, así que esos caminos exigen una transacción abierta (BeginAsync).
/// InventoryItem.Quantity se mantiene en la misma transacción como total en existencia (lotes de todo estado, o unidades
/// en bodega), para que el panel, el CSV y TrackStock sigan leyendo el mismo campo.
///
/// No guarda: deja todo agregado al contexto para que el llamador guarde dentro de su propia transacción.
/// </summary>
public static class StockLedger
{
    // ── Transacción ──────────────────────────────────────────────────────────

    /// <summary>
    /// Abre una transacción si no hay una (si ya la hay, la deja al dueño de esa). Uso:
    /// <c>await using var stock = await StockLedger.BeginAsync(db); … await db.SaveChangesAsync(); await stock.CommitAsync();</c>
    /// </summary>
    public static async Task<StockScope> BeginAsync(AppDbContext db) =>
        db.Database.CurrentTransaction is null
            ? new StockScope(await db.Database.BeginTransactionAsync())
            : new StockScope(null);

    public sealed class StockScope(IDbContextTransaction? transaction) : IAsyncDisposable
    {
        public async Task CommitAsync()
        {
            if (transaction is not null) await transaction.CommitAsync();
        }

        public async ValueTask DisposeAsync()
        {
            if (transaction is not null) await transaction.DisposeAsync();
        }
    }

    // ── Salidas ──────────────────────────────────────────────────────────────

    /// <summary>Saca existencia de un producto sin rastreo. Devuelve el movimiento agregado al contexto.</summary>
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

    /// <summary>
    /// Saca existencia según el rastreo del producto. preferredLotId: el lote que bodega eligió a mano (si es vendible va
    /// primero). Lo que falte se registra como un movimiento sin lote (solo en ClampAndRecordRequested) para que el dueño
    /// lo vea: el pedido ya está cobrado y no se puede rechazar aquí; la tienda ya filtra antes con existencia vendible.
    /// </summary>
    public static async Task<StockIssueResult> IssueAsync(
        AppDbContext db, InventoryItem item, decimal quantity, StockSource source, string? notes,
        StockShortage shortage = StockShortage.ClampAndRecordRequested, DateTime? at = null, Guid? preferredLotId = null)
    {
        switch (item.TrackingMode)
        {
            case InventoryTrackingModes.Lot:
                RequireTransaction(db);
                return await IssueFromLotsAsync(db, item, quantity, source, notes, shortage, at, preferredLotId);
            case InventoryTrackingModes.Serial:
                RequireTransaction(db);
                return await IssueUnitsAsync(db, item, quantity, source, notes, shortage, at);
            default:
                var before = item.Quantity;
                var movement = Issue(db, item, quantity, source, notes, shortage, at);
                return new StockIssueResult(new[] { movement }, Math.Max(0, quantity - before));
        }
    }

    private static async Task<StockIssueResult> IssueFromLotsAsync(
        AppDbContext db, InventoryItem item, decimal quantity, StockSource source, string? notes,
        StockShortage shortage, DateTime? at, Guid? preferredLotId)
    {
        var movements = new List<InventoryMovement>();
        if (quantity <= 0) return new StockIssueResult(movements, 0);

        var rules = await RulesAsync(db, item);
        var lots = await db.InventoryLots
            .FromSqlInterpolated($@"SELECT * FROM ""InventoryLots""
                WHERE ""InventoryItemId"" = {item.Id} AND ""QuantityOnHand"" > 0 AND ""Status"" = 'available'
                FOR UPDATE")
            .ToListAsync();
        var ordered = lots
            .Where(l => IsSellable(l, rules.RemovalDays, rules.Today))
            .OrderBy(l => l.Id == preferredLotId ? 0 : 1)
            .ThenBy(l => l.ExpiresAt is null ? 1 : 0)
            .ThenBy(l => l.ExpiresAt)
            .ThenBy(l => l.ReceivedAt)
            .ToList();

        var remaining = quantity;
        foreach (var lot in ordered)
        {
            if (remaining <= 0) break;
            var take = Math.Min(lot.QuantityOnHand, remaining);
            lot.QuantityOnHand -= take;
            lot.UpdatedAt = DateTime.UtcNow;
            item.Quantity = Math.Max(0, item.Quantity - take);
            var movement = NewMovement(item, "out", take, source, notes, at);
            movement.InventoryLotId = lot.Id;
            db.InventoryMovements.Add(movement);
            movements.Add(movement);
            remaining -= take;
        }

        if (remaining > 0 && shortage == StockShortage.ClampAndRecordRequested)
        {
            var missing = NewMovement(item, "out", remaining, source, Shortfall(notes), at);
            db.InventoryMovements.Add(missing);
            movements.Add(missing);
        }
        return new StockIssueResult(movements, Math.Max(0, remaining));
    }

    private static async Task<StockIssueResult> IssueUnitsAsync(
        AppDbContext db, InventoryItem item, decimal quantity, StockSource source, string? notes,
        StockShortage shortage, DateTime? at)
    {
        var movements = new List<InventoryMovement>();
        var wanted = (int)Math.Floor(quantity);
        if (wanted <= 0) return new StockIssueResult(movements, 0);

        var units = await db.Assets
            .FromSqlInterpolated($@"SELECT * FROM ""Assets""
                WHERE ""InventoryItemId"" = {item.Id} AND ""Status"" = 'in_stock'
                ORDER BY ""CreatedAt"", ""SerialNumber""
                LIMIT {wanted}
                FOR UPDATE")
            .ToListAsync();
        DateOnly? warrantyUntil = null;
        if (units.Count > 0 && item.WarrantyMonths is > 0)
            warrantyUntil = (await RulesAsync(db, item)).Today.AddMonths(item.WarrantyMonths.Value);
        foreach (var unit in units)
        {
            unit.Status = AssetStatuses.Sold;
            unit.OrderId = source.OrderId;
            unit.InvoiceId = source.InvoiceId;
            // Vendida: deja de ser del negocio. Queda a nombre del cliente si se sabe; si no, se asigna en su ficha.
            unit.Ownership = AssetOwnerships.Customer;
            unit.CustomerId = source.CustomerId;
            unit.CustomerSiteId = null;
            unit.WarrantyUntil = warrantyUntil;
            unit.UpdatedAt = DateTime.UtcNow;
            db.AssetEvents.Add(new AssetEvent
            {
                AffiliateId = item.AffiliateId, AssetId = unit.Id, Type = AssetEventTypes.Sold, OccurredAt = at ?? DateTime.UtcNow,
                CustomerId = source.CustomerId, OrderId = source.OrderId,
                InvoiceId = source.OrderId is null ? source.InvoiceId : null,
                WorkOrderId = source.OrderId is null && source.InvoiceId is null ? source.WorkOrderId : null,
                Notes = notes,
            });
            // Vendido y su producto pide instalación: nace la orden de instalación sin asignar (Equipos E3).
            if (item.RequiresInstallation && (source.OrderId is not null || source.InvoiceId is not null))
                db.WorkOrders.Add(new WorkOrder
                {
                    AffiliateId = item.AffiliateId, Type = WorkOrderTypes.Installation, Status = WorkOrderStatuses.Unassigned,
                    AssetId = unit.Id, CustomerId = source.CustomerId, Title = $"Instalar {item.Name} · {unit.SerialNumber}",
                    CreatedBy = "system",
                });
            item.Quantity = Math.Max(0, item.Quantity - 1);
            var movement = NewMovement(item, "out", 1, source, notes, at);
            movement.AssetId = unit.Id;
            db.InventoryMovements.Add(movement);
            movements.Add(movement);
        }

        var remaining = wanted - units.Count;
        if (remaining > 0 && shortage == StockShortage.ClampAndRecordRequested)
        {
            var missing = NewMovement(item, "out", remaining, source, Shortfall(notes), at);
            db.InventoryMovements.Add(missing);
            movements.Add(missing);
        }
        return new StockIssueResult(movements, remaining);
    }

    // ── Entradas ─────────────────────────────────────────────────────────────

    /// <summary>Mete existencia a un producto sin rastreo. Devuelve el movimiento agregado al contexto.</summary>
    public static InventoryMovement Receive(AppDbContext db, InventoryItem item, decimal quantity, StockSource source, string? notes, DateTime? at = null)
    {
        item.Quantity += quantity;
        var movement = NewMovement(item, "in", quantity, source, notes, at);
        db.InventoryMovements.Add(movement);
        return movement;
    }

    /// <summary>Mete existencia a un lote (ya agregado o cargado en el contexto).</summary>
    public static InventoryMovement ReceiveIntoLot(AppDbContext db, InventoryItem item, InventoryLot lot, decimal quantity, StockSource source, string? notes)
    {
        lot.QuantityOnHand += quantity;
        lot.UpdatedAt = DateTime.UtcNow;
        item.Quantity += quantity;
        var movement = NewMovement(item, "in", quantity, source, notes, null);
        movement.InventoryLotId = lot.Id;
        db.InventoryMovements.Add(movement);
        return movement;
    }

    /// <summary>Mete a bodega una unidad con serie (ya agregada o cargada en el contexto).</summary>
    public static InventoryMovement ReceiveUnit(AppDbContext db, InventoryItem item, Asset unit, StockSource source, string? notes)
    {
        var wasOut = unit.Status is AssetStatuses.Sold or AssetStatuses.Rented or AssetStatuses.Returned || unit.CustomerId is not null;
        unit.Status = AssetStatuses.InStock;
        unit.OrderId = null;
        unit.InvoiceId = null;
        // De vuelta en bodega: es del negocio otra vez, sin cliente, sede ni garantía.
        unit.Ownership = AssetOwnerships.Own;
        unit.CustomerId = null;
        unit.CustomerSiteId = null;
        unit.WarrantyUntil = null;
        unit.InstalledAt = null;
        unit.UpdatedAt = DateTime.UtcNow;
        db.AssetEvents.Add(new AssetEvent
        {
            AffiliateId = item.AffiliateId, AssetId = unit.Id, Notes = notes,
            Type = wasOut || source.Reason != InventoryMovementReasons.Receipt ? AssetEventTypes.Returned : AssetEventTypes.Received,
            OrderId = source.OrderId, InvoiceId = source.OrderId is null ? source.InvoiceId : null,
            AssetRentalId = source.OrderId is null && source.InvoiceId is null ? source.AssetRentalId : null,
        });
        item.Quantity += 1;
        var movement = NewMovement(item, "in", 1, source, notes, null);
        movement.AssetId = unit.Id;
        db.InventoryMovements.Add(movement);
        return movement;
    }

    /// <summary>Cancela las instalaciones abiertas de equipos que volvieron a bodega (no guarda).</summary>
    public static async Task CancelOpenInstallationsAsync(AppDbContext db, IReadOnlyCollection<Guid> assetIds, string reason)
    {
        if (assetIds.Count == 0) return;
        var open = await db.WorkOrders
            .Where(w => w.AssetId != null && assetIds.Contains(w.AssetId.Value) && w.Type == WorkOrderTypes.Installation
                        && (w.Status == WorkOrderStatuses.Unassigned || w.Status == WorkOrderStatuses.Assigned || w.Status == WorkOrderStatuses.InProgress))
            .ToListAsync();
        foreach (var w in open)
        {
            w.Status = WorkOrderStatuses.Canceled;
            w.CanceledAt = DateTime.UtcNow;
            w.CancelReason = reason;
            w.UpdatedAt = DateTime.UtcNow;
        }
    }

    /// <summary>
    /// Escribe un movimiento sin tocar cantidades: para quien ya movió el lote, la unidad o la existencia por su cuenta
    /// dentro de la misma transacción (anular una recepción, cambiar una serie).
    /// </summary>
    public static InventoryMovement Record(AppDbContext db, InventoryItem item, string type, decimal quantity, StockSource source, string? notes)
    {
        var movement = NewMovement(item, type, quantity, source, notes, null);
        db.InventoryMovements.Add(movement);
        return movement;
    }

    /// <summary>Ajuste de un lote a un conteo físico: un movimiento por la diferencia. Null si no cambia.</summary>
    public static InventoryMovement? AdjustLot(AppDbContext db, InventoryItem item, InventoryLot lot, decimal countedQuantity, StockSource source, string? notes)
    {
        var diff = countedQuantity - lot.QuantityOnHand;
        if (diff == 0) return null;
        lot.QuantityOnHand = countedQuantity;
        lot.UpdatedAt = DateTime.UtcNow;
        item.Quantity = Math.Max(0, item.Quantity + diff);
        var movement = NewMovement(item, diff > 0 ? "in" : "out", Math.Abs(diff), source, notes, null);
        movement.InventoryLotId = lot.Id;
        db.InventoryMovements.Add(movement);
        return movement;
    }

    // ── Devolución ───────────────────────────────────────────────────────────

    /// <summary>
    /// Devuelve a sus mismos lotes y unidades lo que salió por un pedido (al cancelarlo). Cada salida se devuelve una
    /// sola vez (ReversesMovementId); una salida que solo registró faltante en un producto con rastreo no devuelve nada,
    /// porque nada salió. En productos sin rastreo devuelve lo registrado, igual que una entrada manual.
    /// </summary>
    public static async Task<IReadOnlyList<InventoryMovement>> ReverseOrderAsync(AppDbContext db, Guid affiliateId, Guid orderId)
    {
        RequireTransaction(db);
        var outs = await db.InventoryMovements
            .Where(m => m.AffiliateId == affiliateId && m.OrderId == orderId && m.Type == "out")
            .ToListAsync();
        if (outs.Count == 0) return Array.Empty<InventoryMovement>();
        var outIds = outs.Select(m => m.Id).ToList();
        var already = await db.InventoryMovements
            .Where(m => m.ReversesMovementId != null && outIds.Contains(m.ReversesMovementId.Value))
            .Select(m => m.ReversesMovementId!.Value)
            .ToListAsync();
        var pending = outs.Where(m => !already.Contains(m.Id)).ToList();
        if (pending.Count == 0) return Array.Empty<InventoryMovement>();

        var itemIds = pending.Select(m => m.InventoryItemId).Distinct().ToList();
        var items = await db.InventoryItems.Where(i => itemIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id);
        var lotIds = pending.Where(m => m.InventoryLotId != null).Select(m => m.InventoryLotId!.Value).Distinct().ToArray();
        var lots = lotIds.Length == 0
            ? new Dictionary<Guid, InventoryLot>()
            : await db.InventoryLots
                .FromSqlInterpolated($@"SELECT * FROM ""InventoryLots"" WHERE ""Id"" = ANY({lotIds}) FOR UPDATE")
                .ToDictionaryAsync(l => l.Id);
        var assetIds = pending.Where(m => m.AssetId != null).Select(m => m.AssetId!.Value).Distinct().ToList();
        var units = await db.Assets.Where(a => assetIds.Contains(a.Id)).ToDictionaryAsync(a => a.Id);

        var source = new StockSource(InventoryMovementReasons.Reversal, OrderId: orderId);
        const string note = "Devolución por cancelación";
        var written = new List<InventoryMovement>();
        foreach (var o in pending)
        {
            if (!items.TryGetValue(o.InventoryItemId, out var item)) continue;
            var tracked = item.TrackingMode != InventoryTrackingModes.None;
            if (tracked && o.InventoryLotId is null && o.AssetId is null) continue;

            InventoryMovement back;
            if (o.InventoryLotId is { } lotId && lots.TryGetValue(lotId, out var lot))
                back = ReceiveIntoLot(db, item, lot, o.Quantity, source, note);
            else if (o.AssetId is { } assetId && units.TryGetValue(assetId, out var unit))
                back = ReceiveUnit(db, item, unit, source, note);
            else
                back = Receive(db, item, o.Quantity, source, note);
            back.ReversesMovementId = o.Id;
            written.Add(back);
        }
        await CancelOpenInstallationsAsync(db, assetIds, "Equipo devuelto a bodega");
        return written;
    }

    // ── Existencia vendible ──────────────────────────────────────────────────

    /// <summary>
    /// Cuánto de la existencia registrada (InventoryItem.Quantity) NO se puede vender, por producto: lotes en cuarentena,
    /// retirados, vencidos o pasados de su fecha de retiro. Solo aparecen productos por lote. La tienda, la cotización y
    /// el POS lo restan de Quantity.
    /// </summary>
    public static async Task<Dictionary<Guid, decimal>> UnsellableAsync(AppDbContext db, Guid affiliateId, IReadOnlyCollection<Guid> itemIds)
    {
        if (itemIds.Count == 0) return new();
        var affiliate = await db.Affiliates.AsNoTracking().Where(a => a.Id == affiliateId)
            .Select(a => new { a.InventoryRemovalDays, a.Timezone }).FirstOrDefaultAsync();
        if (affiliate is null) return new();
        var today = Today(affiliate.Timezone);
        var lots = await db.InventoryLots.AsNoTracking()
            .Where(l => l.AffiliateId == affiliateId && itemIds.Contains(l.InventoryItemId) && l.QuantityOnHand > 0
                        && l.InventoryItem!.TrackingMode == InventoryTrackingModes.Lot)
            .Select(l => new { Lot = l, l.InventoryItem!.RemovalDays })
            .ToListAsync();
        return lots
            .Where(x => !IsSellable(x.Lot, x.RemovalDays ?? affiliate.InventoryRemovalDays, today))
            .GroupBy(x => x.Lot.InventoryItemId)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.Lot.QuantityOnHand));
    }

    /// <summary>Vendible: disponible y hoy no pasa de (vence − días de retiro). Sin fecha de vencimiento, siempre.</summary>
    public static bool IsSellable(InventoryLot lot, int removalDays, DateOnly today) =>
        lot.Status == InventoryLotStatuses.Available
        && (lot.ExpiresAt is not DateOnly expires || today <= expires.AddDays(-Math.Max(0, removalDays)));

    public static bool IsExpired(InventoryLot lot, DateOnly today) => lot.ExpiresAt is DateOnly expires && today > expires;

    /// <summary>La fecha de hoy en la zona del negocio (America/New_York si no tiene; UTC si no se reconoce).</summary>
    public static DateOnly Today(string? timezone, DateTime? utcNow = null) => DateOnly.FromDateTime(LocalNow(timezone, utcNow));

    /// <summary>Hora local del negocio (America/New_York si no tiene zona; UTC si la zona no existe en el servidor).</summary>
    public static DateTime LocalNow(string? timezone, DateTime? utcNow = null)
    {
        TimeZoneInfo tz;
        try { tz = TimeZoneInfo.FindSystemTimeZoneById(string.IsNullOrWhiteSpace(timezone) ? "America/New_York" : timezone); }
        catch (Exception) { tz = TimeZoneInfo.Utc; }
        return TimeZoneInfo.ConvertTimeFromUtc(utcNow ?? DateTime.UtcNow, tz);
    }

    // ── Internos ─────────────────────────────────────────────────────────────

    private sealed record StockRules(int RemovalDays, DateOnly Today);

    private static async Task<StockRules> RulesAsync(AppDbContext db, InventoryItem item)
    {
        var affiliate = await db.Affiliates.AsNoTracking().Where(a => a.Id == item.AffiliateId)
            .Select(a => new { a.InventoryRemovalDays, a.Timezone }).FirstOrDefaultAsync();
        return new StockRules(item.RemovalDays ?? affiliate?.InventoryRemovalDays ?? 0, Today(affiliate?.Timezone));
    }

    private static void RequireTransaction(AppDbContext db)
    {
        if (db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("StockLedger: lotes y series necesitan una transacción abierta (StockLedger.BeginAsync).");
    }

    private static string Shortfall(string? notes) =>
        string.IsNullOrWhiteSpace(notes) ? "Faltante: sin existencia vendible" : $"{notes} (faltante: sin existencia vendible)";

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
            WorkOrderId = source.WorkOrderId,
            AssetRentalId = source.AssetRentalId,
        };
        if (at is DateTime when) movement.CreatedAt = when;
        return movement;
    }
}
