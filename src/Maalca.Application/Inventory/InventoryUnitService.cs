using Maalca.Domain.Entities;
using Maalca.Domain.Enums;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Application.Inventory;

// ── Contratos ────────────────────────────────────────────────────────────────

public record SupplierDto(Guid Id, string Name, string? Rnc, string? Phone, string? Email, string? Notes, bool IsActive, bool IsDemo);
public record UpsertSupplierRequest(string Name, string? Rnc = null, string? Phone = null, string? Email = null, string? Notes = null, bool IsActive = true);

public record ReceiptLineRequest(
    Guid InventoryItemId,
    decimal Quantity,
    decimal UnitCost = 0,
    string? LotNumber = null,
    DateOnly? ExpiresAt = null,
    DateOnly? ManufacturedAt = null,
    IReadOnlyList<string>? Serials = null);

public record CreateReceiptRequest(
    IReadOnlyList<ReceiptLineRequest> Lines,
    Guid? SupplierId = null,
    DateTime? ReceivedAt = null,
    string? Reference = null,
    string? Notes = null);

public record ReceiptLineDto(Guid Id, Guid InventoryItemId, string ItemName, decimal Quantity, decimal UnitCost,
    Guid? InventoryLotId, string? LotNumber, DateOnly? ExpiresAt, IReadOnlyList<string> Serials);
public record ReceiptDto(Guid Id, Guid? SupplierId, string? SupplierName, DateTime ReceivedAt, string? Reference, string? Notes,
    string Status, DateTime? VoidedAt, bool IsDemo, IReadOnlyList<ReceiptLineDto> Lines);

public record LotDto(Guid Id, Guid InventoryItemId, string LotNumber, DateOnly? ExpiresAt, DateOnly? ManufacturedAt, DateTime ReceivedAt,
    decimal QuantityOnHand, string Status, bool Sellable, bool Expired, int? DaysToExpiry, string? Notes, bool IsDemo);
public record UpdateLotRequest(string? Status = null, DateOnly? ExpiresAt = null, bool ClearExpiresAt = false, string? Notes = null, string? Reason = null);
public record AdjustLotRequest(decimal CountedQuantity, string? Notes = null);

public record ExpiringLotDto(Guid LotId, Guid InventoryItemId, string ItemName, string LotNumber, DateOnly ExpiresAt, int DaysToExpiry,
    decimal QuantityOnHand, string Status, bool Expired);

public record LotTraceRowDto(Guid MovementId, DateTime At, string Type, decimal Quantity, string? Reason, string? Notes,
    Guid? OrderId, Guid? InvoiceId, string? InvoiceNumber, Guid? DeliveryId, Guid? ReceiptLineId, Guid? CustomerId, string? CustomerName);
public record LotTraceDto(LotDto Lot, string ItemName, IReadOnlyList<LotTraceRowDto> Movements);

public record UnitDto(Guid Id, Guid InventoryItemId, string SerialNumber, string Status, Guid? OrderId, Guid? ReceiptLineId, DateTime CreatedAt, bool IsDemo);
public record SerialSwap(Guid FromAssetId, Guid ToAssetId);
public record SwapSerialsRequest(IReadOnlyList<SerialSwap> Swaps);

public record TrackingRequest(string Mode, int? ExpiryAlertDays = null, int? RemovalDays = null);
public record TrackingDto(Guid InventoryItemId, string Mode, int? ExpiryAlertDays, int? RemovalDays, decimal Quantity);

public record InventorySettingsDto(int ExpiryAlertDays, int RemovalDays);

/// <summary>Error de uso (dato inválido o regla de negocio): el endpoint lo devuelve como 400 con el mensaje.</summary>
public class InventoryRuleException(string message) : Exception(message);

/// <summary>
/// Inventario por unidad (F2): proveedores, recepciones, lotes, unidades por serie, rastreo por producto, por vencer,
/// trazabilidad de un lote, cambio de series de un pedido y devolución al cancelar. Toda existencia se mueve por
/// StockLedger. Pieza genérica: sirve a cualquier negocio que tenga InventoryItem.
/// </summary>
public class InventoryUnitService(AppDbContext db)
{
    public const int MaxLinesPerReceipt = 200;
    public const int MaxSerialsPerLine = 500;

    // ── Proveedores ──────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<SupplierDto>> ListSuppliersAsync(Guid affiliateId) =>
        (await db.Suppliers.AsNoTracking().Where(s => s.AffiliateId == affiliateId).OrderBy(s => s.Name).ToListAsync())
        .Select(ToDto).ToList();

    public async Task<SupplierDto> CreateSupplierAsync(Guid affiliateId, UpsertSupplierRequest r, string? actor)
    {
        var supplier = new Supplier { AffiliateId = affiliateId, CreatedBy = actor };
        Apply(supplier, r);
        db.Suppliers.Add(supplier);
        await db.SaveChangesAsync();
        return ToDto(supplier);
    }

    public async Task<SupplierDto?> UpdateSupplierAsync(Guid affiliateId, Guid supplierId, UpsertSupplierRequest r, string? actor)
    {
        var supplier = await db.Suppliers.FirstOrDefaultAsync(s => s.Id == supplierId && s.AffiliateId == affiliateId);
        if (supplier is null) return null;
        Apply(supplier, r);
        supplier.IsDemo = false;
        supplier.UpdatedAt = DateTime.UtcNow;
        supplier.UpdatedBy = actor;
        await db.SaveChangesAsync();
        return ToDto(supplier);
    }

    private static void Apply(Supplier s, UpsertSupplierRequest r)
    {
        var name = r.Name?.Trim();
        if (string.IsNullOrEmpty(name)) throw new InventoryRuleException("El proveedor necesita un nombre.");
        s.Name = Cut(name, 200)!;
        s.Rnc = Cut(r.Rnc, 20);
        s.Phone = Cut(r.Phone, 40);
        s.Email = Cut(r.Email, 200);
        s.Notes = Cut(r.Notes, 1000);
        s.IsActive = r.IsActive;
    }

    private static SupplierDto ToDto(Supplier s) => new(s.Id, s.Name, s.Rnc, s.Phone, s.Email, s.Notes, s.IsActive, s.IsDemo);

    // ── Rastreo por producto ─────────────────────────────────────────────────

    /// <summary>
    /// Cambia el rastreo de un producto. Sin rastreo → lote: la existencia actual entra a un lote "SIN-LOTE" sin fecha
    /// (no se inventan datos). Sin rastreo → serie: solo con existencia 0 (las series se registran en una recepción).
    /// Lote → sin rastreo: solo si queda un lote con existencia o ninguno. Serie → sin rastreo: sin unidades en bodega.
    /// Entre lote y serie hay que pasar por sin rastreo.
    /// </summary>
    public async Task<TrackingDto?> SetTrackingAsync(Guid affiliateId, Guid itemId, TrackingRequest r, string? actor)
    {
        var mode = r.Mode?.Trim().ToLowerInvariant();
        if (!InventoryTrackingModes.IsValid(mode)) throw new InventoryRuleException("Rastreo inválido: none, lot o serial.");
        if (r.ExpiryAlertDays is < 0 or > 730 || r.RemovalDays is < 0 or > 730)
            throw new InventoryRuleException("Los días de aviso y de retiro van de 0 a 730.");

        await using var stock = await StockLedger.BeginAsync(db);
        var item = (await db.InventoryItems
            .FromSqlInterpolated($@"SELECT * FROM ""InventoryItems"" WHERE ""Id"" = {itemId} AND ""AffiliateId"" = {affiliateId} FOR UPDATE")
            .ToListAsync()).FirstOrDefault();
        if (item is null) return null;

        if (mode != item.TrackingMode)
        {
            switch ((item.TrackingMode, mode))
            {
                case (InventoryTrackingModes.None, InventoryTrackingModes.Lot):
                    if (item.Quantity > 0 && !await db.InventoryLots.AnyAsync(l => l.InventoryItemId == item.Id && l.LotNumber == "SIN-LOTE"))
                        db.InventoryLots.Add(new InventoryLot
                        {
                            AffiliateId = affiliateId, InventoryItemId = item.Id, LotNumber = "SIN-LOTE", QuantityOnHand = item.Quantity,
                            Notes = "Existencia que había al activar el rastreo por lote.", CreatedBy = actor,
                        });
                    break;
                case (InventoryTrackingModes.None, InventoryTrackingModes.Serial):
                    if (item.Quantity > 0)
                        throw new InventoryRuleException("Para llevarlo por serie la existencia debe estar en 0: registra las unidades con sus series en una recepción.");
                    break;
                case (InventoryTrackingModes.Lot, InventoryTrackingModes.None):
                    var withStock = await db.InventoryLots.Where(l => l.InventoryItemId == item.Id && l.QuantityOnHand > 0).ToListAsync();
                    if (withStock.Count > 1)
                        throw new InventoryRuleException("Tiene varios lotes con existencia: déjalo con uno solo (o ninguno) antes de quitar el rastreo.");
                    foreach (var lot in withStock)
                    {
                        lot.Notes = AppendNote(lot.Notes, $"Rastreo quitado: sus {lot.QuantityOnHand:0.###} pasaron a existencia sin lote.");
                        lot.QuantityOnHand = 0;
                        lot.UpdatedAt = DateTime.UtcNow;
                    }
                    break;
                case (InventoryTrackingModes.Serial, InventoryTrackingModes.None):
                    if (await db.Assets.AnyAsync(a => a.InventoryItemId == item.Id && a.Status == AssetStatuses.InStock))
                        throw new InventoryRuleException("Tiene unidades con serie en bodega: no se puede quitar el rastreo.");
                    break;
                default:
                    throw new InventoryRuleException("Para pasar entre lote y serie, quita primero el rastreo.");
            }
            item.TrackingMode = mode!;
        }
        item.ExpiryAlertDays = r.ExpiryAlertDays;
        item.RemovalDays = r.RemovalDays;
        item.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        await stock.CommitAsync();
        return new TrackingDto(item.Id, item.TrackingMode, item.ExpiryAlertDays, item.RemovalDays, item.Quantity);
    }

    // ── Ajustes del negocio ──────────────────────────────────────────────────

    public async Task<InventorySettingsDto?> GetSettingsAsync(Guid affiliateId) =>
        await db.Affiliates.AsNoTracking().Where(a => a.Id == affiliateId)
            .Select(a => new InventorySettingsDto(a.InventoryExpiryAlertDays, a.InventoryRemovalDays)).FirstOrDefaultAsync();

    public async Task<InventorySettingsDto?> SaveSettingsAsync(Guid affiliateId, InventorySettingsDto r)
    {
        if (r.ExpiryAlertDays is < 0 or > 730 || r.RemovalDays is < 0 or > 730)
            throw new InventoryRuleException("Los días de aviso y de retiro van de 0 a 730.");
        var affiliate = await db.Affiliates.FirstOrDefaultAsync(a => a.Id == affiliateId);
        if (affiliate is null) return null;
        affiliate.InventoryExpiryAlertDays = r.ExpiryAlertDays;
        affiliate.InventoryRemovalDays = r.RemovalDays;
        affiliate.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return new InventorySettingsDto(affiliate.InventoryExpiryAlertDays, affiliate.InventoryRemovalDays);
    }

    // ── Recepciones ──────────────────────────────────────────────────────────

    public async Task<ReceiptDto> CreateReceiptAsync(Guid affiliateId, CreateReceiptRequest r, string? actor)
    {
        if (r.Lines is null || r.Lines.Count == 0) throw new InventoryRuleException("La recepción no tiene líneas.");
        if (r.Lines.Count > MaxLinesPerReceipt) throw new InventoryRuleException($"Máximo {MaxLinesPerReceipt} líneas por recepción.");
        if (r.SupplierId is { } sid && !await db.Suppliers.AnyAsync(s => s.Id == sid && s.AffiliateId == affiliateId))
            throw new InventoryRuleException("Proveedor no encontrado.");

        await using var stock = await StockLedger.BeginAsync(db);
        var itemIds = r.Lines.Select(l => l.InventoryItemId).Distinct().ToArray();
        var items = await db.InventoryItems
            .FromSqlInterpolated($@"SELECT * FROM ""InventoryItems"" WHERE ""AffiliateId"" = {affiliateId} AND ""Id"" = ANY({itemIds}) FOR UPDATE")
            .ToDictionaryAsync(i => i.Id);
        var missing = itemIds.FirstOrDefault(id => !items.ContainsKey(id));
        if (missing != Guid.Empty) throw new InventoryRuleException("Hay un producto que no es de este negocio.");

        var receipt = new InventoryReceipt
        {
            AffiliateId = affiliateId,
            SupplierId = r.SupplierId,
            ReceivedAt = (r.ReceivedAt ?? DateTime.UtcNow).ToUniversalTime(),
            Reference = Cut(r.Reference, 100),
            Notes = Cut(r.Notes, 1000),
            CreatedBy = actor,
        };
        db.InventoryReceipts.Add(receipt);

        var newSerials = new HashSet<(Guid, string)>();
        foreach (var l in r.Lines)
        {
            var item = items[l.InventoryItemId];
            if (l.Quantity <= 0) throw new InventoryRuleException($"\"{item.Name}\": la cantidad debe ser mayor que 0.");
            if (l.UnitCost < 0) throw new InventoryRuleException($"\"{item.Name}\": el costo no puede ser negativo.");
            var line = new InventoryReceiptLine { ReceiptId = receipt.Id, InventoryItemId = item.Id, Quantity = l.Quantity, UnitCost = l.UnitCost };
            db.InventoryReceiptLines.Add(line);
            var source = StockSource.Receipt(line.Id);
            var note = string.IsNullOrWhiteSpace(receipt.Reference) ? "Recepción" : $"Recepción {receipt.Reference}";

            switch (item.TrackingMode)
            {
                case InventoryTrackingModes.Lot:
                {
                    var lotNumber = Cut(l.LotNumber, 60);
                    if (string.IsNullOrEmpty(lotNumber)) throw new InventoryRuleException($"\"{item.Name}\" se lleva por lote: escribe el número de lote.");
                    var lot = db.InventoryLots.Local.FirstOrDefault(x => x.InventoryItemId == item.Id && x.LotNumber == lotNumber)
                        ?? (await db.InventoryLots
                            .FromSqlInterpolated($@"SELECT * FROM ""InventoryLots"" WHERE ""InventoryItemId"" = {item.Id} AND ""LotNumber"" = {lotNumber} FOR UPDATE")
                            .ToListAsync()).FirstOrDefault();
                    if (lot is null)
                    {
                        lot = new InventoryLot
                        {
                            AffiliateId = affiliateId, InventoryItemId = item.Id, LotNumber = lotNumber, ExpiresAt = l.ExpiresAt,
                            ManufacturedAt = l.ManufacturedAt, ReceivedAt = receipt.ReceivedAt, CreatedBy = actor,
                        };
                        db.InventoryLots.Add(lot);
                    }
                    else if (l.ExpiresAt is not null && lot.ExpiresAt is not null && l.ExpiresAt != lot.ExpiresAt)
                    {
                        throw new InventoryRuleException($"El lote {lotNumber} de \"{item.Name}\" ya existe con vencimiento {lot.ExpiresAt:yyyy-MM-dd}.");
                    }
                    else if (lot.ExpiresAt is null && l.ExpiresAt is not null)
                    {
                        lot.ExpiresAt = l.ExpiresAt;
                    }
                    if (lot.Status == InventoryLotStatuses.Recalled)
                        throw new InventoryRuleException($"El lote {lotNumber} de \"{item.Name}\" está retirado: no recibe mercancía.");
                    line.InventoryLotId = lot.Id;
                    StockLedger.ReceiveIntoLot(db, item, lot, l.Quantity, source, note);
                    break;
                }
                case InventoryTrackingModes.Serial:
                {
                    if (l.Quantity != Math.Floor(l.Quantity)) throw new InventoryRuleException($"\"{item.Name}\" se lleva por serie: la cantidad va en unidades enteras.");
                    var serials = (l.Serials ?? Array.Empty<string>()).Select(s => Cut(s, 80)).Where(s => !string.IsNullOrEmpty(s)).Select(s => s!).ToList();
                    if (serials.Count != (int)l.Quantity)
                        throw new InventoryRuleException($"\"{item.Name}\": escribe {l.Quantity:0} series, una por unidad (hay {serials.Count}).");
                    if (serials.Count > MaxSerialsPerLine) throw new InventoryRuleException($"Máximo {MaxSerialsPerLine} series por línea.");
                    foreach (var serial in serials)
                        if (!newSerials.Add((item.Id, serial))) throw new InventoryRuleException($"La serie {serial} está repetida.");
                    var taken = await db.Assets.Where(a => a.InventoryItemId == item.Id && serials.Contains(a.SerialNumber)).Select(a => a.SerialNumber).FirstOrDefaultAsync();
                    if (taken is not null) throw new InventoryRuleException($"La serie {taken} de \"{item.Name}\" ya está registrada.");
                    foreach (var serial in serials)
                    {
                        var unit = new Asset { AffiliateId = affiliateId, InventoryItemId = item.Id, SerialNumber = serial, ReceiptLineId = line.Id, CreatedBy = actor };
                        db.Assets.Add(unit);
                        StockLedger.ReceiveUnit(db, item, unit, source, note);
                    }
                    break;
                }
                default:
                    StockLedger.Receive(db, item, l.Quantity, source, note);
                    break;
            }
            item.UpdatedAt = DateTime.UtcNow;
        }

        await db.SaveChangesAsync();
        await stock.CommitAsync();
        return (await GetReceiptAsync(affiliateId, receipt.Id))!;
    }

    public async Task<IReadOnlyList<ReceiptDto>> ListReceiptsAsync(Guid affiliateId, int take = 100)
    {
        var ids = await db.InventoryReceipts.AsNoTracking().Where(x => x.AffiliateId == affiliateId)
            .OrderByDescending(x => x.ReceivedAt).Take(Math.Clamp(take, 1, 500)).Select(x => x.Id).ToListAsync();
        var list = new List<ReceiptDto>(ids.Count);
        foreach (var id in ids) list.Add((await GetReceiptAsync(affiliateId, id))!);
        return list;
    }

    public async Task<ReceiptDto?> GetReceiptAsync(Guid affiliateId, Guid receiptId)
    {
        var receipt = await db.InventoryReceipts.AsNoTracking()
            .Include(x => x.Supplier)
            .Include(x => x.Lines).ThenInclude(l => l.InventoryItem)
            .Include(x => x.Lines).ThenInclude(l => l.InventoryLot)
            .FirstOrDefaultAsync(x => x.Id == receiptId && x.AffiliateId == affiliateId);
        if (receipt is null) return null;
        var lineIds = receipt.Lines.Select(l => l.Id).ToList();
        var serials = await db.Assets.AsNoTracking().Where(a => a.ReceiptLineId != null && lineIds.Contains(a.ReceiptLineId.Value))
            .Select(a => new { a.ReceiptLineId, a.SerialNumber }).ToListAsync();
        return new ReceiptDto(receipt.Id, receipt.SupplierId, receipt.Supplier?.Name, receipt.ReceivedAt, receipt.Reference, receipt.Notes,
            receipt.Status, receipt.VoidedAt, receipt.IsDemo,
            receipt.Lines.OrderBy(l => l.CreatedAt).Select(l => new ReceiptLineDto(
                l.Id, l.InventoryItemId, l.InventoryItem?.Name ?? "", l.Quantity, l.UnitCost, l.InventoryLotId, l.InventoryLot?.LotNumber,
                l.InventoryLot?.ExpiresAt, serials.Where(s => s.ReceiptLineId == l.Id).Select(s => s.SerialNumber).OrderBy(s => s).ToList())).ToList());
    }

    /// <summary>
    /// Anula una recepción: saca lo que metió. Solo si nada de lo recibido ha salido (cada lote conserva al menos lo que
    /// entró por la línea; cada unidad sigue en bodega). Si algo salió, se corrige con un ajuste del lote.
    /// </summary>
    public async Task<ReceiptDto?> VoidReceiptAsync(Guid affiliateId, Guid receiptId, string? actor)
    {
        await using var stock = await StockLedger.BeginAsync(db);
        var receipt = await db.InventoryReceipts.Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == receiptId && x.AffiliateId == affiliateId);
        if (receipt is null) return null;
        if (receipt.Status == InventoryReceiptStatuses.Voided) return await GetReceiptAsync(affiliateId, receiptId);

        var lineIds = receipt.Lines.Select(l => l.Id).ToList();
        var ins = await db.InventoryMovements.Where(m => m.ReceiptLineId != null && lineIds.Contains(m.ReceiptLineId.Value) && m.Type == "in").ToListAsync();
        var itemIds = receipt.Lines.Select(l => l.InventoryItemId).Distinct().ToArray();
        var items = await db.InventoryItems
            .FromSqlInterpolated($@"SELECT * FROM ""InventoryItems"" WHERE ""Id"" = ANY({itemIds}) FOR UPDATE").ToDictionaryAsync(i => i.Id);
        var lotIds = receipt.Lines.Where(l => l.InventoryLotId != null).Select(l => l.InventoryLotId!.Value).Distinct().ToArray();
        var lots = lotIds.Length == 0 ? new Dictionary<Guid, InventoryLot>() : await db.InventoryLots
            .FromSqlInterpolated($@"SELECT * FROM ""InventoryLots"" WHERE ""Id"" = ANY({lotIds}) FOR UPDATE").ToDictionaryAsync(l => l.Id);
        var units = await db.Assets.Where(a => a.ReceiptLineId != null && lineIds.Contains(a.ReceiptLineId.Value)).ToListAsync();

        foreach (var lotGroup in receipt.Lines.Where(l => l.InventoryLotId != null).GroupBy(l => l.InventoryLotId!.Value))
            if (lots[lotGroup.Key].QuantityOnHand < lotGroup.Sum(l => l.Quantity))
                throw new InventoryRuleException($"Ya salió mercancía del lote {lots[lotGroup.Key].LotNumber}: corrígelo con un ajuste del lote.");
        if (units.Any(u => u.Status != AssetStatuses.InStock))
            throw new InventoryRuleException("Ya salió alguna unidad con serie de esta recepción: no se puede anular.");

        var source = new StockSource(InventoryMovementReasons.Reversal);
        const string note = "Recepción anulada";
        foreach (var o in ins)
        {
            var item = items[o.InventoryItemId];
            InventoryMovement back;
            if (o.InventoryLotId is { } lotId)
            {
                var lot = lots[lotId];
                lot.QuantityOnHand -= o.Quantity;
                lot.UpdatedAt = DateTime.UtcNow;
                item.Quantity = Math.Max(0, item.Quantity - o.Quantity);
                back = StockLedger.Record(db, item, "out", o.Quantity, source, note);
                back.InventoryLotId = lotId;
            }
            else if (o.AssetId is { } assetId)
            {
                var unit = units.First(u => u.Id == assetId);
                unit.Status = AssetStatuses.Retired;
                unit.UpdatedAt = DateTime.UtcNow;
                item.Quantity = Math.Max(0, item.Quantity - 1);
                back = StockLedger.Record(db, item, "out", 1, source, note);
                back.AssetId = assetId;
            }
            else
            {
                back = StockLedger.Issue(db, item, o.Quantity, source, note);
            }
            back.ReversesMovementId = o.Id;
        }

        receipt.Status = InventoryReceiptStatuses.Voided;
        receipt.VoidedAt = DateTime.UtcNow;
        receipt.UpdatedAt = DateTime.UtcNow;
        receipt.UpdatedBy = actor;
        await db.SaveChangesAsync();
        await stock.CommitAsync();
        return await GetReceiptAsync(affiliateId, receiptId);
    }

    // ── Lotes ────────────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<LotDto>?> ListLotsAsync(Guid affiliateId, Guid itemId)
    {
        var item = await db.InventoryItems.AsNoTracking().FirstOrDefaultAsync(i => i.Id == itemId && i.AffiliateId == affiliateId);
        if (item is null) return null;
        var (removal, today) = await RulesAsync(affiliateId, item);
        var lots = await db.InventoryLots.AsNoTracking().Where(l => l.InventoryItemId == itemId)
            .OrderBy(l => l.ExpiresAt == null).ThenBy(l => l.ExpiresAt).ThenBy(l => l.ReceivedAt).ToListAsync();
        return lots.Select(l => ToDto(l, removal, today)).ToList();
    }

    public async Task<LotDto?> UpdateLotAsync(Guid affiliateId, Guid lotId, UpdateLotRequest r, string? actor)
    {
        var lot = await db.InventoryLots.Include(l => l.InventoryItem).FirstOrDefaultAsync(l => l.Id == lotId && l.AffiliateId == affiliateId);
        if (lot is null) return null;
        if (r.Status is { } status)
        {
            status = status.Trim().ToLowerInvariant();
            if (status is not (InventoryLotStatuses.Available or InventoryLotStatuses.Quarantine or InventoryLotStatuses.Recalled))
                throw new InventoryRuleException("Estado inválido: available, quarantine o recalled.");
            if (lot.Status == InventoryLotStatuses.Recalled && status != InventoryLotStatuses.Recalled)
                throw new InventoryRuleException("Un lote retirado no vuelve a la venta.");
            if (status != lot.Status)
                lot.Notes = AppendNote(lot.Notes, $"{DateTime.UtcNow:yyyy-MM-dd}: estado {lot.Status} → {status}{Because(r.Reason)}");
            lot.Status = status;
        }
        if (r.ExpiresAt is not null || r.ClearExpiresAt)
        {
            var next = r.ClearExpiresAt ? null : r.ExpiresAt;
            if (next != lot.ExpiresAt)
            {
                if (string.IsNullOrWhiteSpace(r.Reason)) throw new InventoryRuleException("Para corregir la fecha de vencimiento escribe el motivo.");
                lot.Notes = AppendNote(lot.Notes, $"{DateTime.UtcNow:yyyy-MM-dd}: vencimiento {lot.ExpiresAt?.ToString("yyyy-MM-dd") ?? "sin fecha"} → {next?.ToString("yyyy-MM-dd") ?? "sin fecha"}{Because(r.Reason)}");
                lot.ExpiresAt = next;
                lot.AlertStage = 0;
            }
        }
        if (r.Notes is not null) lot.Notes = AppendNote(lot.Notes, Cut(r.Notes, 300)!);
        lot.IsDemo = false;
        lot.UpdatedAt = DateTime.UtcNow;
        lot.UpdatedBy = actor;
        await db.SaveChangesAsync();
        var (removal, today) = await RulesAsync(affiliateId, lot.InventoryItem!);
        return ToDto(lot, removal, today);
    }

    public async Task<LotDto?> AdjustLotAsync(Guid affiliateId, Guid lotId, AdjustLotRequest r)
    {
        if (r.CountedQuantity < 0) throw new InventoryRuleException("El conteo no puede ser negativo.");
        await using var stock = await StockLedger.BeginAsync(db);
        var lot = (await db.InventoryLots
            .FromSqlInterpolated($@"SELECT * FROM ""InventoryLots"" WHERE ""Id"" = {lotId} AND ""AffiliateId"" = {affiliateId} FOR UPDATE")
            .ToListAsync()).FirstOrDefault();
        if (lot is null) return null;
        var item = await db.InventoryItems.FirstAsync(i => i.Id == lot.InventoryItemId);
        var reason = lot.Status == InventoryLotStatuses.Recalled ? StockSource.Recall() : StockSource.Adjustment();
        StockLedger.AdjustLot(db, item, lot, r.CountedQuantity, reason, Cut(r.Notes, 300) ?? "Conteo físico");
        await db.SaveChangesAsync();
        await stock.CommitAsync();
        var (removal, today) = await RulesAsync(affiliateId, item);
        return ToDto(lot, removal, today);
    }

    public async Task<IReadOnlyList<ExpiringLotDto>> ExpiringAsync(Guid affiliateId, int days)
    {
        var tz = await db.Affiliates.AsNoTracking().Where(a => a.Id == affiliateId).Select(a => a.Timezone).FirstOrDefaultAsync();
        var today = StockLedger.Today(tz);
        var limit = today.AddDays(Math.Clamp(days, 0, 730));
        var rows = await db.InventoryLots.AsNoTracking()
            .Where(l => l.AffiliateId == affiliateId && l.QuantityOnHand > 0 && l.ExpiresAt != null && l.ExpiresAt <= limit
                        && l.Status != InventoryLotStatuses.Recalled && l.InventoryItem!.TrackingMode == InventoryTrackingModes.Lot)
            .OrderBy(l => l.ExpiresAt)
            .Select(l => new { Lot = l, ItemName = l.InventoryItem!.Name })
            .ToListAsync();
        return rows.Select(x => new ExpiringLotDto(x.Lot.Id, x.Lot.InventoryItemId, x.ItemName, x.Lot.LotNumber, x.Lot.ExpiresAt!.Value,
            x.Lot.ExpiresAt!.Value.DayNumber - today.DayNumber, x.Lot.QuantityOnHand, x.Lot.Status, StockLedger.IsExpired(x.Lot, today))).ToList();
    }

    /// <summary>Trazabilidad de un lote: cada movimiento con su pedido, factura, entrega o recepción y el cliente.</summary>
    public async Task<LotTraceDto?> TraceLotAsync(Guid affiliateId, Guid lotId)
    {
        var lot = await db.InventoryLots.AsNoTracking().Include(l => l.InventoryItem).FirstOrDefaultAsync(l => l.Id == lotId && l.AffiliateId == affiliateId);
        if (lot is null) return null;
        var rows = await (
            from m in db.InventoryMovements.AsNoTracking()
            where m.InventoryLotId == lotId
            join o in db.Orders on m.OrderId equals o.Id into og from o in og.DefaultIfEmpty()
            join i in db.Invoices on m.InvoiceId equals i.Id into ig from i in ig.DefaultIfEmpty()
            join d in db.Deliveries on m.DeliveryId equals d.Id into dg from d in dg.DefaultIfEmpty()
            orderby m.CreatedAt
            select new
            {
                m.Id, m.CreatedAt, m.Type, m.Quantity, m.Reason, m.Notes, m.OrderId, m.InvoiceId, m.DeliveryId, m.ReceiptLineId,
                InvoiceNumber = i != null ? i.InvoiceNumber : null,
                CustomerId = o != null ? o.CustomerId : i != null ? (Guid?)i.CustomerId : d != null ? d.CustomerId : null,
                OrderCustomerName = o != null ? o.CustomerName : null,
            }).ToListAsync();
        var customerIds = rows.Where(r => r.CustomerId != null).Select(r => r.CustomerId!.Value).Distinct().ToList();
        var names = await db.Customers.AsNoTracking().Where(c => customerIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name);
        var (removal, today) = await RulesAsync(affiliateId, lot.InventoryItem!);
        return new LotTraceDto(ToDto(lot, removal, today), lot.InventoryItem!.Name, rows.Select(r => new LotTraceRowDto(
            r.Id, r.CreatedAt, r.Type, r.Quantity, r.Reason, r.Notes, r.OrderId, r.InvoiceId, r.InvoiceNumber, r.DeliveryId, r.ReceiptLineId,
            r.CustomerId, r.CustomerId is { } cid && names.TryGetValue(cid, out var n) ? n : r.OrderCustomerName)).ToList());
    }

    public static string TraceCsv(LotTraceDto trace)
    {
        static string Q(string? v) => v is null ? "" : $"\"{v.Replace("\"", "\"\"")}\"";
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("fecha,tipo,cantidad,motivo,cliente,pedido,factura,entrega,nota");
        foreach (var r in trace.Movements)
            sb.AppendLine(string.Join(',', r.At.ToString("yyyy-MM-dd HH:mm"), r.Type, r.Quantity.ToString(System.Globalization.CultureInfo.InvariantCulture),
                r.Reason ?? "", Q(Neutralize(r.CustomerName)), r.OrderId?.ToString() ?? "", Q(Neutralize(r.InvoiceNumber)), r.DeliveryId?.ToString() ?? "", Q(Neutralize(r.Notes))));
        return sb.ToString();
    }

    // ── Unidades por serie ───────────────────────────────────────────────────

    public async Task<IReadOnlyList<UnitDto>?> ListUnitsAsync(Guid affiliateId, Guid itemId)
    {
        if (!await db.InventoryItems.AnyAsync(i => i.Id == itemId && i.AffiliateId == affiliateId)) return null;
        return await db.Assets.AsNoTracking().Where(a => a.InventoryItemId == itemId).OrderBy(a => a.SerialNumber)
            .Select(a => new UnitDto(a.Id, a.InventoryItemId, a.SerialNumber, a.Status, a.OrderId, a.ReceiptLineId, a.CreatedAt, a.IsDemo))
            .ToListAsync();
    }

    /// <summary>
    /// Cambia las series que salieron en un pedido (el sistema toma las que llegaron antes; bodega puede despachar otras).
    /// Por cada cambio: la unidad original vuelve a bodega y la nueva sale con el mismo pedido. La existencia no cambia.
    /// </summary>
    public async Task<IReadOnlyList<UnitDto>?> SwapSerialsAsync(Guid affiliateId, Guid orderId, SwapSerialsRequest r)
    {
        if (r.Swaps is null || r.Swaps.Count == 0) throw new InventoryRuleException("No hay cambios de serie.");
        await using var stock = await StockLedger.BeginAsync(db);
        if (!await db.Orders.AnyAsync(o => o.Id == orderId && o.AffiliateId == affiliateId)) return null;
        var ids = r.Swaps.SelectMany(s => new[] { s.FromAssetId, s.ToAssetId }).Distinct().ToArray();
        if (ids.Length != r.Swaps.Count * 2) throw new InventoryRuleException("Cada unidad aparece una sola vez en los cambios.");
        var units = await db.Assets
            .FromSqlInterpolated($@"SELECT * FROM ""Assets"" WHERE ""AffiliateId"" = {affiliateId} AND ""Id"" = ANY({ids}) FOR UPDATE")
            .ToDictionaryAsync(a => a.Id);
        var source = StockSource.Sale(orderId);
        foreach (var s in r.Swaps)
        {
            if (!units.TryGetValue(s.FromAssetId, out var from) || !units.TryGetValue(s.ToAssetId, out var to))
                throw new InventoryRuleException("Unidad no encontrada.");
            if (from.OrderId != orderId || from.Status != AssetStatuses.Sold)
                throw new InventoryRuleException($"La serie {from.SerialNumber} no salió en este pedido.");
            if (to.Status != AssetStatuses.InStock || to.InventoryItemId != from.InventoryItemId)
                throw new InventoryRuleException($"La serie {to.SerialNumber} no está en bodega o es de otro producto.");
            var item = await db.InventoryItems.FirstAsync(i => i.Id == from.InventoryItemId);
            var original = await db.InventoryMovements.Where(m => m.AssetId == from.Id && m.OrderId == orderId && m.Type == "out")
                .OrderByDescending(m => m.CreatedAt).FirstOrDefaultAsync();
            // La unidad nueva hereda cliente, sede y garantía de la que reemplaza (la vieja vuelve a bodega limpia).
            var (customerId, siteId, warranty) = (from.CustomerId, from.CustomerSiteId, from.WarrantyUntil);
            // Las órdenes abiertas del equipo (instalación pendiente, por ejemplo) pasan a la serie nueva.
            foreach (var wo in await db.WorkOrders.Where(w => w.AssetId == from.Id
                         && (w.Status == WorkOrderStatuses.Unassigned || w.Status == WorkOrderStatuses.Assigned || w.Status == WorkOrderStatuses.InProgress)).ToListAsync())
            {
                wo.AssetId = to.Id;
                wo.UpdatedAt = DateTime.UtcNow;
            }
            var back = StockLedger.ReceiveUnit(db, item, from, new StockSource(InventoryMovementReasons.Reversal, OrderId: orderId),
                $"Serie cambiada por {to.SerialNumber}");
            back.ReversesMovementId = original?.Id;
            to.Status = AssetStatuses.Sold;
            to.OrderId = orderId;
            to.Ownership = AssetOwnerships.Customer;
            to.CustomerId = customerId;
            to.CustomerSiteId = siteId;
            to.WarrantyUntil = warranty;
            to.UpdatedAt = DateTime.UtcNow;
            db.AssetEvents.Add(new AssetEvent
            {
                AffiliateId = affiliateId, AssetId = to.Id, Type = AssetEventTypes.Sold, CustomerId = customerId, CustomerSiteId = siteId,
                OrderId = orderId, Notes = $"En lugar de la serie {from.SerialNumber}",
            });
            item.Quantity = Math.Max(0, item.Quantity - 1);
            StockLedger.Record(db, item, "out", 1, source, $"Serie {to.SerialNumber} en lugar de {from.SerialNumber}").AssetId = to.Id;
        }
        await db.SaveChangesAsync();
        await stock.CommitAsync();
        return await db.Assets.AsNoTracking().Where(a => a.OrderId == orderId)
            .Select(a => new UnitDto(a.Id, a.InventoryItemId, a.SerialNumber, a.Status, a.OrderId, a.ReceiptLineId, a.CreatedAt, a.IsDemo))
            .ToListAsync();
    }

    // ── Devolver al cancelar ─────────────────────────────────────────────────

    /// <summary>Devuelve al inventario lo que salió por un pedido cancelado. Repetirlo no devuelve dos veces.</summary>
    public async Task<int?> ReturnOrderStockAsync(Guid affiliateId, Guid orderId)
    {
        await using var stock = await StockLedger.BeginAsync(db);
        var order = await db.Orders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == orderId && o.AffiliateId == affiliateId);
        if (order is null) return null;
        if (order.Status != OrderStatus.Canceled) throw new InventoryRuleException("Solo se devuelve al inventario un pedido cancelado.");
        var written = await StockLedger.ReverseOrderAsync(db, affiliateId, orderId);
        await db.SaveChangesAsync();
        await stock.CommitAsync();
        return written.Count;
    }

    // ── Internos ─────────────────────────────────────────────────────────────

    private async Task<(int Removal, DateOnly Today)> RulesAsync(Guid affiliateId, InventoryItem item)
    {
        var a = await db.Affiliates.AsNoTracking().Where(x => x.Id == affiliateId).Select(x => new { x.InventoryRemovalDays, x.Timezone }).FirstOrDefaultAsync();
        return (item.RemovalDays ?? a?.InventoryRemovalDays ?? 0, StockLedger.Today(a?.Timezone));
    }

    private static LotDto ToDto(InventoryLot l, int removal, DateOnly today) => new(
        l.Id, l.InventoryItemId, l.LotNumber, l.ExpiresAt, l.ManufacturedAt, l.ReceivedAt, l.QuantityOnHand, l.Status,
        StockLedger.IsSellable(l, removal, today), StockLedger.IsExpired(l, today),
        l.ExpiresAt is DateOnly e ? e.DayNumber - today.DayNumber : null, l.Notes, l.IsDemo);

    private static string? Cut(string? value, int max)
    {
        var v = value?.Trim();
        if (string.IsNullOrEmpty(v)) return null;
        return v.Length > max ? v[..max] : v;
    }

    private static string AppendNote(string? notes, string line)
    {
        var next = string.IsNullOrWhiteSpace(notes) ? line : $"{notes}\n{line}";
        return next.Length > 1000 ? next[^1000..] : next;
    }

    private static string Because(string? reason) => string.IsNullOrWhiteSpace(reason) ? "" : $" ({Cut(reason, 200)})";

    /// <summary>Evita que una celda que empieza con =, +, - o @ se ejecute como fórmula al abrir el CSV en Excel.</summary>
    private static string? Neutralize(string? v) => v is { Length: > 0 } && "=+-@".Contains(v[0]) ? "'" + v : v;
}
