using System.Reflection;
using Maalca.Application.Equipment;
using Maalca.Application.Inventory;
using Maalca.Application.Quality;
using Maalca.Domain.Entities;
using Maalca.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Tests.Integration;

/// <summary>Equipos, fase E4: rentas, cobro por periodo vencido en factura aparte, fin con retiro e inspección.</summary>
public class RentalTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    private const string Tz = "America/Santo_Domingo";
    private static DateOnly Today => StockLedger.Today(Tz);

    private record Store(Guid Aid, Guid ItemId, Guid CustomerId, Guid PlanId, Guid ParamId);

    private async Task<Store> NewStoreAsync(params string[] serials)
    {
        await using var db = database.NewContext();
        var a = new Affiliate
        {
            Id = Guid.NewGuid(), Name = "Rentas Médicas Ejemplo", Slug = $"rent-{Guid.NewGuid():N}", BusinessType = BusinessType.Retail,
            Published = true, IsActive = true, Settings = "{}", Country = "DO", Currency = "USD", Timezone = Tz,
            ModulosActivos = "catalog,inventory,equipment", ModulosCortesia = "equipment",
        };
        var item = new InventoryItem
        {
            AffiliateId = a.Id, Name = "Cama de hospital", Quantity = 0, UnitPrice = 2500m, TrackStock = true, IsPubliclyVisible = true, Status = "Active",
        };
        var customer = new Customer { AffiliateId = a.Id, Name = "Clínica Los Pinos", CreditDays = 15 };
        db.AddRange(a, item, customer);
        await db.SaveChangesAsync();
        var units = new InventoryUnitService(db);
        await units.SetTrackingAsync(a.Id, item.Id, new TrackingRequest(InventoryTrackingModes.Serial), "test");
        await units.CreateReceiptAsync(a.Id, new CreateReceiptRequest(
            new[] { new ReceiptLineRequest(item.Id, serials.Length, 1500m, Serials: serials) }, Reference: "FAC-R"), "test");
        var quality = new QualityService(db);
        var plan = await quality.CreatePlanAsync(a.Id, new UpsertQualityPlanRequest("Revisión de retorno", IntervalDays: 180), "test");
        plan = (await quality.SetParametersAsync(a.Id, plan.Id, new[] { new QualityParameterInput(null, "Motor eleva", Kind: QualityParameterKinds.Check) }, "test"))!;
        await new EquipmentService(db).UpdateItemSettingsAsync(a.Id, item.Id, new ItemEquipmentSettingsRequest(null, false, plan.Id), "test");
        return new Store(a.Id, item.Id, customer.Id, plan.Id, plan.Parameters[0].Id);
    }

    private static async Task<Guid> AssetAsync(Maalca.Infrastructure.Data.AppDbContext db, Store s, string serial) =>
        await db.Assets.Where(x => x.InventoryItemId == s.ItemId && x.SerialNumber == serial).Select(x => x.Id).SingleAsync();

    [DbFact]
    public async Task Renting_takes_the_unit_out_of_stock_with_the_rental_key()
    {
        var s = await NewStoreAsync("CAMA-1");
        await using var db = database.NewContext();
        var assetId = await AssetAsync(db, s, "CAMA-1");
        var svc = new RentalService(db);
        var rental = await svc.CreateAsync(s.Aid, new CreateAssetRentalRequest(assetId, s.CustomerId, Today, 300m, Deposit: 500m), "test");

        var asset = await db.Assets.AsNoTracking().SingleAsync(a => a.Id == assetId);
        Assert.Equal(AssetStatuses.Rented, asset.Status);
        Assert.Equal(AssetOwnerships.Rented, asset.Ownership);
        Assert.Equal(s.CustomerId, asset.CustomerId);
        Assert.Equal(0, (await db.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == s.ItemId)).Quantity);
        var move = await db.InventoryMovements.AsNoTracking().SingleAsync(m => m.AssetRentalId == rental.Id);
        Assert.Equal(("out", InventoryMovementReasons.Rental, assetId), (move.Type, move.Reason, move.AssetId!.Value));
        Assert.True(await db.AssetEvents.AnyAsync(e => e.AssetRentalId == rental.Id && e.Type == AssetEventTypes.Rented));
        var delivery = await db.WorkOrders.AsNoTracking().SingleAsync(w => w.AssetRentalId == rental.Id);
        Assert.Equal(WorkOrderTypes.Delivery, delivery.Type);

        await Assert.ThrowsAsync<InventoryRuleException>(() =>
            svc.CreateAsync(s.Aid, new CreateAssetRentalRequest(assetId, s.CustomerId, Today, 300m), "test"));
    }

    [Fact]
    public void Periods_are_billed_in_arrears_and_the_last_one_is_prorated()
    {
        var monthly = new AssetRental { StartsOn = new DateOnly(2027, 1, 1), Rate = 310m, Cycle = AssetRentalCycles.Monthly, Status = AssetRentalStatuses.Active };
        Assert.Empty(RentalService.Pending(monthly, new DateOnly(2027, 1, 31)));
        var first = Assert.Single(RentalService.Pending(monthly, new DateOnly(2027, 2, 1)));
        Assert.Equal((new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 31), 310m, false), (first.Start, first.End, first.Amount, first.Prorated));

        monthly.Charges.Add(new AssetRentalCharge { PeriodStart = new DateOnly(2027, 1, 1) });
        Assert.Empty(RentalService.Pending(monthly, new DateOnly(2027, 2, 15)));

        monthly.Status = AssetRentalStatuses.Ended;
        monthly.EndedOn = new DateOnly(2027, 2, 14);
        var last = Assert.Single(RentalService.Pending(monthly, new DateOnly(2027, 3, 30)));
        Assert.Equal((new DateOnly(2027, 2, 1), new DateOnly(2027, 2, 14), 155m, true), (last.Start, last.End, last.Amount, last.Prorated));

        var weekly = new AssetRental { StartsOn = new DateOnly(2027, 1, 4), Rate = 70m, Cycle = AssetRentalCycles.Weekly, Status = AssetRentalStatuses.Active };
        Assert.Equal(2, RentalService.Pending(weekly, new DateOnly(2027, 1, 18)).Count());
    }

    [DbFact]
    public async Task Each_period_gets_its_own_invoice_and_billing_twice_charges_nothing_more()
    {
        var s = await NewStoreAsync("CAMA-2");
        await using var db = database.NewContext();
        var assetId = await AssetAsync(db, s, "CAMA-2");
        var svc = new RentalService(db);
        var start = Today.AddMonths(-2).AddDays(-3);
        var rental = await svc.CreateAsync(s.Aid, new CreateAssetRentalRequest(assetId, s.CustomerId, start, 450m), "test");

        var unbilled = await svc.UnbilledAsync(s.Aid);
        Assert.Equal(2, unbilled.Count);
        Assert.Equal(start, unbilled[0].PeriodStart);

        var billed = await svc.BillAsync(s.Aid, new BillRentalsRequest(), "test", "test");
        Assert.Equal(2, billed.Count);
        Assert.Equal(2, billed.Select(b => b.InvoiceId).Distinct().Count());
        var invoice = await db.Invoices.AsNoTracking().Include(i => i.Items).SingleAsync(i => i.Id == billed[0].InvoiceId);
        Assert.Equal(("Pending", s.CustomerId), (invoice.Status, invoice.CustomerId));
        Assert.Equal(450m, invoice.Items.Single().Total);
        Assert.NotNull(invoice.DueDate);

        Assert.Empty(await svc.BillAsync(s.Aid, new BillRentalsRequest(), "test", "test"));
        Assert.Empty(await svc.UnbilledAsync(s.Aid));
        Assert.Equal(2, (await svc.GetAsync(s.Aid, rental.Id))!.Charges.Count);
        await Assert.ThrowsAsync<InventoryRuleException>(() => svc.CancelAsync(s.Aid, rental.Id, "test"));
        await Assert.ThrowsAsync<InventoryRuleException>(() =>
            svc.EndAsync(s.Aid, rental.Id, new EndAssetRentalRequest(EndedOn: start.AddDays(10)), "test"));
    }

    [DbFact]
    public async Task Ending_opens_the_removal_and_a_failed_return_inspection_leaves_it_out_of_service()
    {
        var s = await NewStoreAsync("CAMA-3");
        await using var db = database.NewContext();
        var assetId = await AssetAsync(db, s, "CAMA-3");
        var rentals = new RentalService(db);
        var start = Today.AddDays(-40);
        var rental = await rentals.CreateAsync(s.Aid, new CreateAssetRentalRequest(assetId, s.CustomerId, start, 300m, Deposit: 500m), "test");

        var ended = await rentals.EndAsync(s.Aid, rental.Id, new EndAssetRentalRequest(DepositReturned: 400m), "test");
        Assert.Equal(AssetRentalStatuses.Ended, ended!.Status);
        Assert.Equal(400m, ended.DepositReturned);
        var orders = await db.WorkOrders.AsNoTracking().Where(w => w.AssetRentalId == rental.Id).ToListAsync();
        Assert.Equal(WorkOrderStatuses.Canceled, orders.Single(w => w.Type == WorkOrderTypes.Delivery).Status);
        var removal = orders.Single(w => w.Type == WorkOrderTypes.Removal);
        Assert.Equal(s.PlanId, removal.QualityPlanId);

        // Se cobra hasta hoy: el periodo completo y el resto proporcional.
        var periods = await rentals.UnbilledAsync(s.Aid);
        Assert.Equal(2, periods.Count);
        Assert.True(periods[1].Prorated);
        Assert.Equal(Today, periods[1].PeriodEnd);

        await new WorkOrderService(db).CompleteAsync(s.Aid, removal.Id, new CompleteWorkOrderRequest(
            Readings: new[] { new QualityReadingInput(s.ParamId, CheckValue: false) }, ResolutionNotes: "El motor no eleva"), null, "test");
        var asset = await db.Assets.AsNoTracking().SingleAsync(a => a.Id == assetId);
        Assert.Equal((AssetStatuses.InStock, AssetOwnerships.Own, AssetHealthStates.OutOfService), (asset.Status, asset.Ownership, asset.HealthOverride));
        Assert.Null(asset.CustomerId);
        Assert.Equal(1, (await db.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == s.ItemId)).Quantity);
        Assert.Equal(2, await db.InventoryMovements.CountAsync(m => m.AssetRentalId == rental.Id));
        await Assert.ThrowsAsync<InventoryRuleException>(() =>
            rentals.CreateAsync(s.Aid, new CreateAssetRentalRequest(assetId, s.CustomerId, Today, 300m), "test"));
    }

    [DbFact]
    public async Task Ending_without_removal_or_canceling_puts_the_unit_back_at_once()
    {
        var s = await NewStoreAsync("CAMA-4", "CAMA-5");
        await using var db = database.NewContext();
        var rentals = new RentalService(db);
        var a4 = await AssetAsync(db, s, "CAMA-4");
        var a5 = await AssetAsync(db, s, "CAMA-5");
        var r4 = await rentals.CreateAsync(s.Aid, new CreateAssetRentalRequest(a4, s.CustomerId, Today.AddDays(-3), 300m), "test");
        var r5 = await rentals.CreateAsync(s.Aid, new CreateAssetRentalRequest(a5, s.CustomerId, Today, 300m), "test");
        Assert.Equal(0, (await db.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == s.ItemId)).Quantity);

        await rentals.EndAsync(s.Aid, r4.Id, new EndAssetRentalRequest(CreateRemovalOrder: false), "test");
        Assert.Equal(AssetStatuses.InStock, (await db.AssetsAsNoTracking(a4)).Status);
        Assert.False(await db.WorkOrders.AnyAsync(w => w.AssetRentalId == r4.Id && w.Type == WorkOrderTypes.Removal));

        Assert.Equal(AssetRentalStatuses.Canceled, (await rentals.CancelAsync(s.Aid, r5.Id, "test"))!.Status);
        Assert.Equal(AssetStatuses.InStock, (await db.AssetsAsNoTracking(a5)).Status);
        Assert.Equal(2, (await db.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == s.ItemId)).Quantity);
        Assert.Empty((await rentals.UnbilledAsync(s.Aid)).Where(p => p.AssetRentalId == r5.Id));
    }
}

internal static class RentalTestExtensions
{
    public static Task<Asset> AssetsAsNoTracking(this Maalca.Infrastructure.Data.AppDbContext db, Guid id) =>
        db.Assets.AsNoTracking().SingleAsync(a => a.Id == id);
}
