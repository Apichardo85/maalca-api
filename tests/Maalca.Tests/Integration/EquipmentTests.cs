using System.Reflection;
using Maalca.Application.Common;
using Maalca.Application.Common.DTOs;
using Maalca.Application.Common.Interfaces;
using Maalca.Application.Common.Payments;
using Maalca.Application.Equipment;
using Maalca.Application.Inventory;
using Maalca.Application.Services;
using Maalca.Domain.Entities;
using Maalca.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Tests.Integration;

/// <summary>Equipos, fase E1: venta a nombre del cliente con garantía, devolución, sedes, ficha, bitácora y chofer por llave.</summary>
public class EquipmentTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    private async Task<(Guid Aid, Guid ItemId, Guid CustomerId)> NewStoreAsync(int? warrantyMonths = 12, params string[] serials)
    {
        await using var db = database.NewContext();
        var a = new Affiliate
        {
            Id = Guid.NewGuid(), Name = "Brechen Ejemplo", Slug = $"eq-{Guid.NewGuid():N}", BusinessType = BusinessType.Retail,
            Published = true, IsActive = true, Settings = "{}", Country = "DO", Currency = "USD", Timezone = "America/Santo_Domingo",
        };
        var item = new InventoryItem
        {
            AffiliateId = a.Id, Name = "Monitor de signos vitales", Quantity = 0, UnitPrice = 900m, TrackStock = true,
            IsPubliclyVisible = true, Status = "Active", WarrantyMonths = warrantyMonths,
        };
        var customer = new Customer { AffiliateId = a.Id, Name = "Clínica San Rafael" };
        db.AddRange(a, item, customer);
        await db.SaveChangesAsync();
        var units = new InventoryUnitService(db);
        await units.SetTrackingAsync(a.Id, item.Id, new TrackingRequest(InventoryTrackingModes.Serial), "test");
        if (serials.Length > 0)
            await units.CreateReceiptAsync(a.Id, new CreateReceiptRequest(
                new[] { new ReceiptLineRequest(item.Id, serials.Length, 500m, Serials: serials) }, Reference: "FAC-EQ"), "test");
        return (a.Id, item.Id, customer.Id);
    }

    private async Task<Guid> SellAsync(Guid aid, Guid itemId, Guid? customerId)
    {
        await using var db = database.NewContext();
        var dto = await Orders(db).CreatePosOrderAsync(aid, new CreatePosOrderRequest(
            new[] { new OrderItemDto(itemId.ToString(), "Monitor de signos vitales", 900m, 1) }, 900m, 0m, 900m, null, null, "USD", "Cash",
            CustomerId: customerId));
        return dto!.Id;
    }

    [DbFact]
    public async Task Selling_a_serial_puts_it_in_the_customers_name_with_warranty()
    {
        var (aid, itemId, customerId) = await NewStoreAsync(12, "SN-100");
        var orderId = await SellAsync(aid, itemId, customerId);

        await using var db = database.NewContext();
        var asset = await db.Assets.SingleAsync(x => x.InventoryItemId == itemId);
        Assert.Equal(AssetStatuses.Sold, asset.Status);
        Assert.Equal(AssetOwnerships.Customer, asset.Ownership);
        Assert.Equal(customerId, asset.CustomerId);
        Assert.Equal(orderId, asset.OrderId);
        var today = StockLedger.Today("America/Santo_Domingo");
        Assert.Equal(today.AddMonths(12), asset.WarrantyUntil);

        var events = await db.AssetEvents.Where(e => e.AssetId == asset.Id).OrderBy(e => e.OccurredAt).Select(e => e.Type).ToListAsync();
        Assert.Equal(new[] { AssetEventTypes.Received, AssetEventTypes.Sold }, events);

        var detail = await new EquipmentService(db).GetAsync(aid, asset.Id);
        Assert.True(detail!.Asset.UnderWarranty);
        Assert.Equal("Clínica San Rafael", detail.Asset.CustomerName);
    }

    [DbFact]
    public async Task A_sale_without_a_known_customer_still_leaves_the_business()
    {
        var (aid, itemId, _) = await NewStoreAsync(null, "SN-200");
        await SellAsync(aid, itemId, null);

        await using var db = database.NewContext();
        var asset = await db.Assets.SingleAsync(x => x.InventoryItemId == itemId);
        Assert.Equal(AssetOwnerships.Customer, asset.Ownership);
        Assert.Null(asset.CustomerId);
        Assert.Null(asset.WarrantyUntil);
    }

    [DbFact]
    public async Task Cancel_and_return_brings_the_unit_back_clean()
    {
        var (aid, itemId, customerId) = await NewStoreAsync(12, "SN-300");
        var orderId = await SellAsync(aid, itemId, customerId);
        await using (var db = database.NewContext())
        {
            await Orders(db).UpdateStatusAsync(aid, orderId, "Canceled");
            Assert.Equal(1, await new InventoryUnitService(db).ReturnOrderStockAsync(aid, orderId));
        }

        await using var check = database.NewContext();
        var asset = await check.Assets.SingleAsync(x => x.InventoryItemId == itemId);
        Assert.Equal(AssetStatuses.InStock, asset.Status);
        Assert.Equal(AssetOwnerships.Own, asset.Ownership);
        Assert.Null(asset.CustomerId);
        Assert.Null(asset.WarrantyUntil);
        Assert.Equal(AssetEventTypes.Returned,
            await check.AssetEvents.Where(e => e.AssetId == asset.Id).OrderByDescending(e => e.OccurredAt).Select(e => e.Type).FirstAsync());
    }

    [DbFact]
    public async Task Sites_are_unique_per_customer_and_must_match_the_assets_customer()
    {
        var (aid, itemId, customerId) = await NewStoreAsync(12, "SN-400");
        await SellAsync(aid, itemId, customerId);
        Guid otherCustomerSite;
        await using (var db = database.NewContext())
        {
            var other = new Customer { AffiliateId = aid, Name = "Hospital del Este" };
            db.Customers.Add(other);
            await db.SaveChangesAsync();
            otherCustomerSite = (await new EquipmentService(db).CreateSiteAsync(aid, other.Id, new UpsertCustomerSiteRequest("Sede central"), "test"))!.Id;
        }

        await using var ctx = database.NewContext();
        var svc = new EquipmentService(ctx);
        var site = await svc.CreateSiteAsync(aid, customerId, new UpsertCustomerSiteRequest("Sucursal Naco", "Av. Tiradentes 10", 18.48m, -69.93m), "test");
        await Assert.ThrowsAsync<InventoryRuleException>(() => svc.CreateSiteAsync(aid, customerId, new UpsertCustomerSiteRequest("Sucursal Naco"), "test"));
        Assert.Single((await svc.ListSitesAsync(aid, customerId))!);

        var asset = await ctx.Assets.AsNoTracking().SingleAsync(x => x.InventoryItemId == itemId);
        await Assert.ThrowsAsync<InventoryRuleException>(() =>
            svc.UpdateAsync(aid, asset.Id, new UpdateAssetRequest(CustomerSiteId: otherCustomerSite), "test"));

        var installed = StockLedger.Today("America/Santo_Domingo");
        var detail = await svc.UpdateAsync(aid, asset.Id, new UpdateAssetRequest(CustomerSiteId: site!.Id, LocationNote: "Sala 3", InstalledAt: installed), "test");
        Assert.Equal("Sucursal Naco", detail!.Asset.SiteName);
        Assert.Equal("Sala 3", detail.Asset.LocationNote);
        Assert.Contains(detail.Events, e => e.Type == AssetEventTypes.Moved && e.SiteName == "Sucursal Naco");
        Assert.Contains(detail.Events, e => e.Type == AssetEventTypes.Installed);
    }

    [DbFact]
    public async Task A_unit_in_stock_cannot_be_given_a_customer_by_hand_and_the_list_filters()
    {
        var (aid, itemId, customerId) = await NewStoreAsync(12, "SN-500", "SN-501");
        await SellAsync(aid, itemId, customerId);
        await using var ctx = database.NewContext();
        var svc = new EquipmentService(ctx);
        var inStock = await ctx.Assets.AsNoTracking().SingleAsync(x => x.InventoryItemId == itemId && x.Status == AssetStatuses.InStock);
        await Assert.ThrowsAsync<InventoryRuleException>(() => svc.UpdateAsync(aid, inStock.Id, new UpdateAssetRequest(CustomerId: customerId), "test"));

        var mine = await svc.ListAsync(aid, customerId: customerId);
        Assert.Equal(1, mine.Total);
        Assert.Equal(2, (await svc.ListAsync(aid, q: "monitor")).Total);
        Assert.Equal(1, (await svc.ListAsync(aid, q: "san rafael")).Total);
        Assert.Equal(1, (await svc.ListAsync(aid, ownership: AssetOwnerships.Own)).Total);

        var noted = await svc.AddNoteAsync(aid, inStock.Id, new AddAssetNoteRequest("Revisado al llegar"), "test");
        Assert.Equal("Revisado al llegar", noted!.Events.First().Notes);
    }

    [DbFact]
    public async Task Swapping_a_serial_moves_the_customer_and_warranty_to_the_new_unit()
    {
        var (aid, itemId, customerId) = await NewStoreAsync(6, "SN-600", "SN-601");
        var orderId = await SellAsync(aid, itemId, customerId);
        await using var db = database.NewContext();
        var sold = await db.Assets.AsNoTracking().SingleAsync(x => x.InventoryItemId == itemId && x.Status == AssetStatuses.Sold);
        var spare = await db.Assets.AsNoTracking().SingleAsync(x => x.InventoryItemId == itemId && x.Status == AssetStatuses.InStock);
        await new InventoryUnitService(db).SwapSerialsAsync(aid, orderId, new SwapSerialsRequest(new[] { new SerialSwap(sold.Id, spare.Id) }));

        await using var check = database.NewContext();
        var now = await check.Assets.SingleAsync(x => x.Id == spare.Id);
        var back = await check.Assets.SingleAsync(x => x.Id == sold.Id);
        Assert.Equal(customerId, now.CustomerId);
        Assert.Equal(sold.WarrantyUntil, now.WarrantyUntil);
        Assert.Null(back.CustomerId);
        Assert.Equal(AssetOwnerships.Own, back.Ownership);
    }

    [DbFact]
    public async Task Driver_is_found_by_the_account_key_before_the_email()
    {
        var (aid, _, _) = await NewStoreAsync(null);
        await using var db = database.NewContext();
        var member = new TeamMember { AffiliateId = aid, Name = "Técnico Uno", Email = "viejo@ejemplo.test", Role = "Staff", JoinDate = DateTime.UtcNow };
        var byEmail = new TeamMember { AffiliateId = aid, Name = "Chofer Dos", Email = "chofer@ejemplo.test", Role = "Staff", JoinDate = DateTime.UtcNow };
        db.TeamMembers.AddRange(member, byEmail);
        db.UserAffiliateMaps.Add(new UserAffiliateMap
        {
            SupabaseUserId = "user-tecnico", Email = "nuevo@ejemplo.test", AffiliateId = aid, Role = AffiliateRole.Staff, TeamMemberId = member.Id,
            CreatedAt = DateTime.UtcNow,
        });
        await db.SaveChangesAsync();

        var routes = new RouteService(db, null!, null!);
        Assert.Equal(member.Id, await routes.FindDriverIdAsync(aid, "user-tecnico", "nuevo@ejemplo.test"));
        Assert.Equal(byEmail.Id, await routes.FindDriverIdAsync(aid, "otra-cuenta", "chofer@ejemplo.test"));
        Assert.Null(await routes.FindDriverIdAsync(aid, null, "nadie@ejemplo.test"));
    }

    [Fact]
    public void Equipment_module_is_off_until_someone_turns_it_on()
    {
        Assert.DoesNotContain("equipment", ModuleCatalog.FilterActive(null, "retail"));
        Assert.Contains("equipment", ModuleCatalog.FilterActive("catalog,equipment", "retail"));
        Assert.Contains("inventory", ModuleCatalog.FilterActive(null, "retail"));
    }

    private static OrderService Orders(Maalca.Infrastructure.Data.AppDbContext db) => new(
        db, Silent<IOrderNotificationService>(), Silent<IOrderRealtimeNotifier>(), Silent<IPaymentProviderResolver>(), new CustomerService(db));

    private static T Silent<T>() where T : class => DispatchProxy.Create<T, StockLedgerTests.SilentProxy>();
}
