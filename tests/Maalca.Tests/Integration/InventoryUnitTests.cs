using System.Reflection;
using Maalca.Application.Common.DTOs;
using Maalca.Application.Common.Interfaces;
using Maalca.Application.Common.Payments;
using Maalca.Application.Inventory;
using Maalca.Application.Services;
using Maalca.Domain.Entities;
using Maalca.Domain.Enums;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Tests.Integration;

/// <summary>
/// Inventario por unidad, F2: lotes con FEFO, series, recepciones, cuarentena, fecha de retiro, faltantes, devolución al
/// cancelar, anular recepciones y concurrencia. Contra Postgres de verdad (FOR UPDATE, llaves y checks).
/// </summary>
public class InventoryUnitTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    private static readonly DateOnly Today = StockLedger.Today(null);

    private async Task<(Guid Aid, Guid ItemId)> NewStoreAsync(string mode = InventoryTrackingModes.Lot, decimal startQuantity = 0)
    {
        await using var db = database.NewContext();
        var a = new Affiliate
        {
            Id = Guid.NewGuid(), Name = "Brechen Ejemplo", Slug = $"b-{Guid.NewGuid():N}", BusinessType = BusinessType.Retail,
            Published = true, IsActive = true, Settings = "{}", Country = "DO", Currency = "USD",
        };
        var item = new InventoryItem
        {
            AffiliateId = a.Id, Name = "Jeringas 5 ml", Quantity = startQuantity, UnitPrice = 25m, TrackStock = true,
            IsPubliclyVisible = true, Status = "Active",
        };
        db.AddRange(a, item);
        await db.SaveChangesAsync();
        if (mode != InventoryTrackingModes.None)
            await new InventoryUnitService(db).SetTrackingAsync(a.Id, item.Id, new TrackingRequest(mode), "test");
        return (a.Id, item.Id);
    }

    private async Task ReceiveLotsAsync(Guid aid, Guid itemId, params (string Lot, int DaysToExpiry, decimal Qty)[] lots)
    {
        await using var db = database.NewContext();
        await new InventoryUnitService(db).CreateReceiptAsync(aid, new CreateReceiptRequest(
            lots.Select(l => new ReceiptLineRequest(itemId, l.Qty, 2m, l.Lot, Today.AddDays(l.DaysToExpiry))).ToList(), Reference: "FAC-1"), "test");
    }

    private async Task<Guid> SellAsync(Guid aid, Guid itemId, int qty)
    {
        await using var db = database.NewContext();
        var dto = await Orders(db).CreatePosOrderAsync(aid, new CreatePosOrderRequest(
            new[] { new OrderItemDto(itemId.ToString(), "Jeringas 5 ml", 25m, qty) }, qty * 25m, 0m, qty * 25m, null, null, "USD", "Cash"));
        return dto!.Id;
    }

    [DbFact]
    public async Task Sale_takes_the_lot_that_expires_first_and_splits_across_lots()
    {
        var (aid, itemId) = await NewStoreAsync();
        await ReceiveLotsAsync(aid, itemId, ("L-2402", 270, 200m), ("L-2401", 90, 100m));
        var orderId = await SellAsync(aid, itemId, 150);

        await using var db = database.NewContext();
        var lots = await db.InventoryLots.Where(l => l.InventoryItemId == itemId).ToDictionaryAsync(l => l.LotNumber);
        Assert.Equal(0m, lots["L-2401"].QuantityOnHand);
        Assert.Equal(150m, lots["L-2402"].QuantityOnHand);
        Assert.Equal(150m, (await db.InventoryItems.SingleAsync(i => i.Id == itemId)).Quantity);
        var outs = await db.InventoryMovements.Where(m => m.OrderId == orderId).ToListAsync();
        Assert.Equal(2, outs.Count);
        Assert.Equal(100m, outs.Single(m => m.InventoryLotId == lots["L-2401"].Id).Quantity);
        Assert.Equal(50m, outs.Single(m => m.InventoryLotId == lots["L-2402"].Id).Quantity);
    }

    [DbFact]
    public async Task Quarantine_and_removal_days_keep_a_lot_out_of_sale()
    {
        var (aid, itemId) = await NewStoreAsync();
        await ReceiveLotsAsync(aid, itemId, ("CERCA", 20, 30m), ("CUARENTENA", 200, 40m), ("BUENO", 300, 50m));
        await using (var db = database.NewContext())
        {
            var service = new InventoryUnitService(db);
            await service.SetTrackingAsync(aid, itemId, new TrackingRequest(InventoryTrackingModes.Lot, RemovalDays: 30), "test");
            var quarantine = await db.InventoryLots.SingleAsync(l => l.InventoryItemId == itemId && l.LotNumber == "CUARENTENA");
            await service.UpdateLotAsync(aid, quarantine.Id, new UpdateLotRequest(Status: InventoryLotStatuses.Quarantine, Reason: "Revisión"), "test");
            var unsellable = await StockLedger.UnsellableAsync(db, aid, new[] { itemId });
            Assert.Equal(70m, unsellable[itemId]); // 30 que pasan su fecha de retiro + 40 en cuarentena
        }

        var orderId = await SellAsync(aid, itemId, 10);
        await using var check = database.NewContext();
        var movement = await check.InventoryMovements.Include(m => m.InventoryLot).SingleAsync(m => m.OrderId == orderId);
        Assert.Equal("BUENO", movement.InventoryLot!.LotNumber);
    }

    [DbFact]
    public async Task The_store_does_not_sell_unsellable_stock()
    {
        var (aid, itemId) = await NewStoreAsync();
        await ReceiveLotsAsync(aid, itemId, ("L1", 200, 5m));
        await using var db = database.NewContext();
        var lot = await db.InventoryLots.SingleAsync(l => l.InventoryItemId == itemId);
        await new InventoryUnitService(db).UpdateLotAsync(aid, lot.Id, new UpdateLotRequest(Status: InventoryLotStatuses.Recalled), "test");
        var slug = (await db.Affiliates.SingleAsync(a => a.Id == aid)).Slug!;
        var error = await Assert.ThrowsAsync<ArgumentException>(() => Orders(db).CreateOrderAsync(slug, new CreateOrderRequest(
            new[] { new OrderItemDto(itemId.ToString(), "Jeringas 5 ml", 25m, 1) }, 25m, 0m, 25m, "Clínica", "8095550101", null, null,
            "USD", "https://x.test/ok", "https://x.test/cancel", PayAtPickup: true)));
        Assert.Contains("agotado", error.Message);
    }

    [DbFact]
    public async Task Shortage_is_recorded_without_a_lot_and_stock_never_goes_negative()
    {
        var (aid, itemId) = await NewStoreAsync();
        await ReceiveLotsAsync(aid, itemId, ("L1", 200, 4m));
        var orderId = await SellAsync(aid, itemId, 10);

        await using var db = database.NewContext();
        var outs = await db.InventoryMovements.Where(m => m.OrderId == orderId).ToListAsync();
        Assert.Equal(4m, outs.Single(m => m.InventoryLotId != null).Quantity);
        var shortage = outs.Single(m => m.InventoryLotId == null);
        Assert.Equal(6m, shortage.Quantity);
        Assert.Contains("faltante", shortage.Notes);
        Assert.Equal(0m, (await db.InventoryLots.SingleAsync(l => l.InventoryItemId == itemId)).QuantityOnHand);
        Assert.Equal(0m, (await db.InventoryItems.SingleAsync(i => i.Id == itemId)).Quantity);
    }

    [DbFact]
    public async Task Cancel_returns_to_the_same_lots_once()
    {
        var (aid, itemId) = await NewStoreAsync();
        await ReceiveLotsAsync(aid, itemId, ("A", 90, 100m), ("B", 270, 200m));
        var orderId = await SellAsync(aid, itemId, 150);
        await using (var db = database.NewContext())
        {
            var order = await db.Orders.SingleAsync(o => o.Id == orderId);
            order.Status = OrderStatus.Canceled;
            await db.SaveChangesAsync();
            Assert.Equal(2, await new InventoryUnitService(db).ReturnOrderStockAsync(aid, orderId));
        }
        await using (var db = database.NewContext())
            Assert.Equal(0, await new InventoryUnitService(db).ReturnOrderStockAsync(aid, orderId));

        await using var check = database.NewContext();
        var lots = await check.InventoryLots.Where(l => l.InventoryItemId == itemId).ToDictionaryAsync(l => l.LotNumber, l => l.QuantityOnHand);
        Assert.Equal(100m, lots["A"]);
        Assert.Equal(200m, lots["B"]);
        Assert.Equal(300m, (await check.InventoryItems.SingleAsync(i => i.Id == itemId)).Quantity);
    }

    [DbFact]
    public async Task Return_is_refused_for_an_order_that_is_not_canceled()
    {
        var (aid, itemId) = await NewStoreAsync();
        await ReceiveLotsAsync(aid, itemId, ("A", 90, 10m));
        var orderId = await SellAsync(aid, itemId, 2);
        await using var db = database.NewContext();
        await Assert.ThrowsAsync<InventoryRuleException>(() => new InventoryUnitService(db).ReturnOrderStockAsync(aid, orderId));
    }

    [DbFact]
    public async Task Serial_units_are_received_sold_oldest_first_and_can_be_swapped()
    {
        var (aid, itemId) = await NewStoreAsync(InventoryTrackingModes.Serial);
        await using (var db = database.NewContext())
            await new InventoryUnitService(db).CreateReceiptAsync(aid, new CreateReceiptRequest(new[]
                { new ReceiptLineRequest(itemId, 3, 1500m, Serials: new[] { "SN-001", "SN-002", "SN-003" }) }), "test");
        var orderId = await SellAsync(aid, itemId, 1);

        await using (var db = database.NewContext())
        {
            var units = await db.Assets.Where(a => a.InventoryItemId == itemId).ToDictionaryAsync(a => a.SerialNumber);
            var sold = units.Values.Single(u => u.Status == AssetStatuses.Sold);
            Assert.Equal(orderId, sold.OrderId);
            Assert.Equal(2m, (await db.InventoryItems.SingleAsync(i => i.Id == itemId)).Quantity);
            var target = units.Values.First(u => u.Status == AssetStatuses.InStock);
            var after = await new InventoryUnitService(db).SwapSerialsAsync(aid, orderId, new SwapSerialsRequest(new[] { new SerialSwap(sold.Id, target.Id) }));
            Assert.Equal(target.SerialNumber, Assert.Single(after!).SerialNumber);
        }

        await using var check = database.NewContext();
        Assert.Equal(2m, (await check.InventoryItems.SingleAsync(i => i.Id == itemId)).Quantity);
        Assert.Equal(2, await check.Assets.CountAsync(a => a.InventoryItemId == itemId && a.Status == AssetStatuses.InStock));
    }

    [DbFact]
    public async Task Serials_must_match_the_quantity_and_be_new()
    {
        var (aid, itemId) = await NewStoreAsync(InventoryTrackingModes.Serial);
        await using var db = database.NewContext();
        var service = new InventoryUnitService(db);
        await Assert.ThrowsAsync<InventoryRuleException>(() => service.CreateReceiptAsync(aid, new CreateReceiptRequest(new[]
            { new ReceiptLineRequest(itemId, 2, Serials: new[] { "SN-9" }) }), "test"));
        await service.CreateReceiptAsync(aid, new CreateReceiptRequest(new[] { new ReceiptLineRequest(itemId, 1, Serials: new[] { "SN-9" }) }), "test");
        await using var db2 = database.NewContext();
        await Assert.ThrowsAsync<InventoryRuleException>(() => new InventoryUnitService(db2).CreateReceiptAsync(aid, new CreateReceiptRequest(new[]
            { new ReceiptLineRequest(itemId, 1, Serials: new[] { "SN-9" }) }), "test"));
    }

    [DbFact]
    public async Task Turning_on_lots_keeps_current_stock_in_a_lot_without_a_number()
    {
        var (aid, itemId) = await NewStoreAsync(InventoryTrackingModes.None, startQuantity: 37m);
        await using var db = database.NewContext();
        var result = await new InventoryUnitService(db).SetTrackingAsync(aid, itemId, new TrackingRequest(InventoryTrackingModes.Lot), "test");
        Assert.Equal(InventoryTrackingModes.Lot, result!.Mode);
        var lot = await db.InventoryLots.SingleAsync(l => l.InventoryItemId == itemId);
        Assert.Equal("SIN-LOTE", lot.LotNumber);
        Assert.Null(lot.ExpiresAt);
        Assert.Equal(37m, lot.QuantityOnHand);
        await Assert.ThrowsAsync<InventoryRuleException>(() =>
            new InventoryUnitService(db).SetTrackingAsync(aid, itemId, new TrackingRequest(InventoryTrackingModes.Serial), "test"));
    }

    [DbFact]
    public async Task A_receipt_can_be_voided_only_while_nothing_left()
    {
        var (aid, itemId) = await NewStoreAsync();
        Guid first, second;
        await using (var db = database.NewContext())
        {
            var service = new InventoryUnitService(db);
            first = (await service.CreateReceiptAsync(aid, new CreateReceiptRequest(new[] { new ReceiptLineRequest(itemId, 10, 1m, "V1", Today.AddDays(100)) }), "t")).Id;
            second = (await service.CreateReceiptAsync(aid, new CreateReceiptRequest(new[] { new ReceiptLineRequest(itemId, 10, 1m, "V2", Today.AddDays(50)) }), "t")).Id;
        }
        await SellAsync(aid, itemId, 3); // sale de V2, que vence antes

        await using var db2 = database.NewContext();
        var service2 = new InventoryUnitService(db2);
        Assert.Equal(InventoryReceiptStatuses.Voided, (await service2.VoidReceiptAsync(aid, first, "t"))!.Status);
        await Assert.ThrowsAsync<InventoryRuleException>(() => service2.VoidReceiptAsync(aid, second, "t"));
        await using var check = database.NewContext();
        Assert.Equal(7m, (await check.InventoryItems.SingleAsync(i => i.Id == itemId)).Quantity);
        Assert.Equal(0m, (await check.InventoryLots.SingleAsync(l => l.LotNumber == "V1" && l.InventoryItemId == itemId)).QuantityOnHand);
    }

    [DbFact]
    public async Task Two_simultaneous_sales_never_take_the_same_units()
    {
        var (aid, itemId) = await NewStoreAsync();
        await ReceiveLotsAsync(aid, itemId, ("ULTIMO", 200, 10m));
        var orders = await Task.WhenAll(SellAsync(aid, itemId, 10), SellAsync(aid, itemId, 10));

        await using var db = database.NewContext();
        Assert.Equal(0m, (await db.InventoryLots.SingleAsync(l => l.InventoryItemId == itemId)).QuantityOnHand);
        var fromLot = await db.InventoryMovements.Where(m => orders.Contains(m.OrderId!.Value) && m.InventoryLotId != null).SumAsync(m => m.Quantity);
        var shortage = await db.InventoryMovements.Where(m => orders.Contains(m.OrderId!.Value) && m.InventoryLotId == null).SumAsync(m => m.Quantity);
        Assert.Equal(10m, fromLot);
        Assert.Equal(10m, shortage);
    }

    [DbFact]
    public async Task Trace_shows_every_customer_that_got_the_lot()
    {
        var (aid, itemId) = await NewStoreAsync();
        await ReceiveLotsAsync(aid, itemId, ("TRAZA", 200, 50m));
        var orderId = await SellAsync(aid, itemId, 5);
        await using var db = database.NewContext();
        var service = new InventoryUnitService(db);
        var lot = await db.InventoryLots.SingleAsync(l => l.InventoryItemId == itemId);
        var trace = await service.TraceLotAsync(aid, lot.Id);
        Assert.Equal(2, trace!.Movements.Count);
        Assert.Contains(trace.Movements, m => m.OrderId == orderId && m.Type == "out" && m.Quantity == 5m);
        Assert.Contains("fecha,tipo,cantidad", InventoryUnitService.TraceCsv(trace));
        var expiring = await service.ExpiringAsync(aid, 365);
        Assert.Equal(45m, Assert.Single(expiring).QuantityOnHand);
    }

    [DbFact]
    public async Task Manual_quantity_edits_and_movements_are_blocked_for_tracked_products()
    {
        var (aid, itemId) = await NewStoreAsync();
        await ReceiveLotsAsync(aid, itemId, ("M", 200, 8m));
        await using var db = database.NewContext();
        var inventory = new InventoryService(db, null!);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            inventory.CreateMovementAsync(aid, new InventoryMovement { InventoryItemId = itemId, Type = "in", Quantity = 5 }));
        var current = await db.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == itemId);
        current.Quantity = 999;
        await inventory.UpdateInventoryItemAsync(aid, itemId, current);
        Assert.Equal(8m, (await database.NewContext().InventoryItems.SingleAsync(i => i.Id == itemId)).Quantity);
        Assert.True(await inventory.DeleteInventoryItemAsync(aid, itemId));
        Assert.Equal("Archived", (await database.NewContext().InventoryItems.SingleAsync(i => i.Id == itemId)).Status);
    }

    private static OrderService Orders(AppDbContext db) => new(
        db, Silent<IOrderNotificationService>(), Silent<IOrderRealtimeNotifier>(), Silent<IPaymentProviderResolver>(), new CustomerService(db));

    private static T Silent<T>() where T : class => DispatchProxy.Create<T, StockLedgerTests.SilentProxy>();
}
