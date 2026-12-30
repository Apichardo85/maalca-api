using System.Reflection;
using Maalca.Application.Equipment;
using Maalca.Application.Inventory;
using Maalca.Domain.Entities;
using Maalca.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Tests.Integration;

/// <summary>Equipos, fase E5: el ejemplo se carga y se quita entero, enseña cada pantalla y nunca se factura.</summary>
public class EquipmentDemoTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    private const string Tz = "America/Santo_Domingo";

    private async Task<Guid> NewStoreAsync()
    {
        await using var db = database.NewContext();
        var a = new Affiliate
        {
            Id = Guid.NewGuid(), Name = "Demo Equipos", Slug = $"eqdemo-{Guid.NewGuid():N}", BusinessType = BusinessType.Retail,
            Published = true, IsActive = true, Settings = "{}", Country = "DO", Currency = "USD", Timezone = Tz,
            ModulosActivos = "catalog,inventory,equipment", ModulosCortesia = "equipment",
        };
        db.Add(a);
        await db.SaveChangesAsync();
        return a.Id;
    }

    [DbFact]
    public async Task Demo_shows_every_screen_and_is_removed_whole()
    {
        var aid = await NewStoreAsync();
        await using var db = database.NewContext();
        var demo = new EquipmentDemoService(db);
        await demo.LoadAsync(aid, "test");
        await Assert.ThrowsAsync<InventoryRuleException>(() => demo.LoadAsync(aid, "test"));

        var item = await db.InventoryItems.AsNoTracking().SingleAsync(i => i.AffiliateId == aid && i.IsDemo);
        Assert.Equal(1, item.Quantity);
        var list = await new EquipmentService(db).ListAsync(aid, null, null, null, null, null, 1, 50, null);
        Assert.Equal(3, list.Total);
        var preventive = await db.WorkOrders.AsNoTracking().SingleAsync(w => w.AffiliateId == aid && w.Type == WorkOrderTypes.Preventive);
        Assert.True(preventive.IsDemo);

        var rentals = new RentalService(db);
        var period = Assert.Single(await rentals.UnbilledAsync(aid));
        Assert.True(period.IsDemo);
        Assert.Empty(await rentals.BillAsync(aid, new BillRentalsRequest(null), "test", "test"));
        await Assert.ThrowsAsync<InventoryRuleException>(() =>
            rentals.BillAsync(aid, new BillRentalsRequest(new[] { new BillRentalPeriod(period.AssetRentalId, period.PeriodStart) }), "test", "test"));
        Assert.False(await db.Invoices.AnyAsync(i => i.AffiliateId == aid));

        // El ciclo diario no toca equipos de ejemplo.
        Assert.Empty(await new EquipmentMaintenanceNotifier(db, DispatchProxy.Create<Maalca.Application.Common.Interfaces.IOwnerNotificationService, StockLedgerTests.SilentProxy>(), null, null).ProcessAsync());

        db.ChangeTracker.Clear();
        await demo.ClearAsync(aid);
        Assert.False((await demo.StatusAsync(aid)).Loaded);
        Assert.False(await db.Assets.AnyAsync(a => a.AffiliateId == aid));
        Assert.False(await db.InventoryItems.AnyAsync(i => i.AffiliateId == aid));
        Assert.False(await db.QualityPlans.AnyAsync(p => p.AffiliateId == aid));
        Assert.False(await db.WorkOrders.AnyAsync(w => w.AffiliateId == aid));
        Assert.False(await db.AssetRentals.AnyAsync(r => r.AffiliateId == aid));
        Assert.False(await db.Customers.AnyAsync(c => c.AffiliateId == aid));
        Assert.False(await db.InventoryMovements.AnyAsync(m => m.AffiliateId == aid));
    }
}
