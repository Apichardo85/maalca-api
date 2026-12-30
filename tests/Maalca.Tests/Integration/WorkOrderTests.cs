using System.Reflection;
using Maalca.Application.Common;
using Maalca.Application.Common.DTOs;
using Maalca.Application.Common.Interfaces;
using Maalca.Application.Common.Payments;
using Maalca.Application.Equipment;
using Maalca.Application.Inventory;
using Maalca.Application.Quality;
using Maalca.Application.Services;
using Maalca.Domain.Entities;
using Maalca.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Tests.Integration;

/// <summary>Equipos, fase E3: órdenes de servicio, piezas por StockLedger, técnico y aviso diario de preventivos.</summary>
public class WorkOrderTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    private const string Tz = "America/Santo_Domingo";
    private static DateOnly Today => StockLedger.Today(Tz);

    private record Store(Guid Aid, Guid ItemId, Guid CustomerId, Guid PlanId, Guid TempId, Guid TechId, Guid OtherTechId);

    private async Task<Store> NewStoreAsync(bool requiresInstallation, params string[] serials)
    {
        await using var db = database.NewContext();
        var a = new Affiliate
        {
            Id = Guid.NewGuid(), Name = "Servicio Técnico Ejemplo", Slug = $"wo-{Guid.NewGuid():N}", BusinessType = BusinessType.Retail,
            Published = true, IsActive = true, Settings = "{}", Country = "DO", Currency = "USD", Timezone = Tz,
            ModulosActivos = "catalog,inventory,equipment", ModulosCortesia = "equipment",
        };
        var item = new InventoryItem
        {
            AffiliateId = a.Id, Name = "Concentrador de oxígeno", Quantity = 0, UnitPrice = 1500m, TrackStock = true,
            IsPubliclyVisible = true, Status = "Active", WarrantyMonths = 6, RequiresInstallation = requiresInstallation,
        };
        var customer = new Customer { AffiliateId = a.Id, Name = "Hospital del Este" };
        var tech = new TeamMember { AffiliateId = a.Id, Name = "Técnico Uno", Role = "Staff", JoinDate = DateTime.UtcNow };
        var other = new TeamMember { AffiliateId = a.Id, Name = "Técnico Dos", Role = "Staff", JoinDate = DateTime.UtcNow };
        db.AddRange(a, item, customer, tech, other);
        await db.SaveChangesAsync();

        var units = new InventoryUnitService(db);
        await units.SetTrackingAsync(a.Id, item.Id, new TrackingRequest(InventoryTrackingModes.Serial), "test");
        if (serials.Length > 0)
            await units.CreateReceiptAsync(a.Id, new CreateReceiptRequest(
                new[] { new ReceiptLineRequest(item.Id, serials.Length, 800m, Serials: serials) }, Reference: "FAC-WO"), "test");
        var quality = new QualityService(db);
        var plan = await quality.CreatePlanAsync(a.Id, new UpsertQualityPlanRequest("Preventivo trimestral", IntervalDays: 90, InventoryItemId: item.Id), "test");
        plan = (await quality.SetParametersAsync(a.Id, plan.Id, new[] { new QualityParameterInput(null, "Pureza de oxígeno", Unit: "%", Min: 90m) }, "test"))!;
        await new EquipmentService(db).UpdateItemSettingsAsync(a.Id, item.Id, new ItemEquipmentSettingsRequest(6, requiresInstallation, plan.Id), "test");
        return new Store(a.Id, item.Id, customer.Id, plan.Id, plan.Parameters[0].Id, tech.Id, other.Id);
    }

    private static OrderService Orders(Maalca.Infrastructure.Data.AppDbContext db) => new(
        db, Silent<IOrderNotificationService>(), Silent<IOrderRealtimeNotifier>(), Silent<IPaymentProviderResolver>(), new CustomerService(db));

    private async Task<(Guid OrderId, Guid AssetId)> SellAsync(Store s)
    {
        await using var db = database.NewContext();
        var order = await Orders(db).CreatePosOrderAsync(s.Aid, new CreatePosOrderRequest(
            new[] { new OrderItemDto(s.ItemId.ToString(), "Concentrador de oxígeno", 1500m, 1) }, 1500m, 0m, 1500m, null, null, "USD", "Cash",
            CustomerId: s.CustomerId));
        var asset = await db.Assets.AsNoTracking().FirstAsync(x => x.OrderId == order!.Id);
        return (order!.Id, asset.Id);
    }

    private async Task<Guid> NewLotPartAsync(Store s)
    {
        await using var db = database.NewContext();
        var filter = new InventoryItem
        {
            AffiliateId = s.Aid, Name = "Filtro HEPA", Quantity = 0, UnitPrice = 25m, TrackStock = true, IsPubliclyVisible = false, Status = "Active",
        };
        db.InventoryItems.Add(filter);
        await db.SaveChangesAsync();
        var units = new InventoryUnitService(db);
        await units.SetTrackingAsync(s.Aid, filter.Id, new TrackingRequest(InventoryTrackingModes.Lot), "test");
        await units.CreateReceiptAsync(s.Aid, new CreateReceiptRequest(new[]
        {
            new ReceiptLineRequest(filter.Id, 5, 10m, LotNumber: "TARDE", ExpiresAt: Today.AddDays(300)),
            new ReceiptLineRequest(filter.Id, 2, 10m, LotNumber: "PRONTO", ExpiresAt: Today.AddDays(40)),
        }), "test");
        return filter.Id;
    }

    [DbFact]
    public async Task Selling_an_item_that_needs_installation_opens_the_order_and_returning_it_cancels_it()
    {
        var s = await NewStoreAsync(true, "OX-1", "OX-2");
        var (orderId, assetId) = await SellAsync(s);
        await using (var db = database.NewContext())
        {
            var wo = await db.WorkOrders.AsNoTracking().SingleAsync(w => w.AffiliateId == s.Aid);
            Assert.Equal(WorkOrderTypes.Installation, wo.Type);
            Assert.Equal(WorkOrderStatuses.Unassigned, wo.Status);
            Assert.Equal(assetId, wo.AssetId);
            Assert.Equal(s.CustomerId, wo.CustomerId);

            // Cambiar la serie lleva la instalación pendiente a la unidad nueva.
            var spare = await db.Assets.AsNoTracking().SingleAsync(a => a.InventoryItemId == s.ItemId && a.Status == AssetStatuses.InStock);
            await new InventoryUnitService(db).SwapSerialsAsync(s.Aid, orderId, new SwapSerialsRequest(new[] { new SerialSwap(assetId, spare.Id) }));
            Assert.Equal(spare.Id, (await db.WorkOrders.AsNoTracking().SingleAsync(w => w.Id == wo.Id)).AssetId);

            await Orders(db).UpdateStatusAsync(s.Aid, orderId, "Canceled");
            await new InventoryUnitService(db).ReturnOrderStockAsync(s.Aid, orderId);
        }
        await using var check = database.NewContext();
        var after = await check.WorkOrders.AsNoTracking().SingleAsync(w => w.AffiliateId == s.Aid);
        Assert.Equal(WorkOrderStatuses.Canceled, after.Status);
        Assert.Equal("Equipo devuelto a bodega", after.CancelReason);
    }

    [DbFact]
    public async Task Completing_the_installation_installs_the_equipment_and_starts_its_preventive_clock()
    {
        var s = await NewStoreAsync(true, "OX-3");
        var (_, assetId) = await SellAsync(s);
        await using var db = database.NewContext();
        var svc = new WorkOrderService(db);
        var site = await new EquipmentService(db).CreateSiteAsync(s.Aid, s.CustomerId, new UpsertCustomerSiteRequest("Piso 2, UCI"), "test");
        var woId = (await svc.ListAsync(s.Aid)).Single().Id;
        var wo = await svc.UpdateAsync(s.Aid, woId, new UpdateWorkOrderRequest(AssignedTeamMemberId: s.TechId, ScheduledFor: Today, CustomerSiteId: site!.Id), "test");
        Assert.Equal(WorkOrderStatuses.Assigned, wo!.Status);
        Assert.Equal("Técnico Uno", wo.AssignedName);

        var done = await svc.CompleteAsync(s.Aid, woId, new CompleteWorkOrderRequest(SignedByName: "Dra. Pérez",
            SignatureUrl: "https://media.example.test/firma.png", Photos: new[] { "https://media.example.test/f1.jpg" }, ResolutionNotes: "Instalado y probado"),
            s.TechId, "test");
        Assert.Equal(WorkOrderStatuses.Done, done!.Status);
        Assert.Equal(s.TechId, done.DoneByTeamMemberId);
        Assert.Single(done.Photos);

        var asset = (await new EquipmentService(db).GetAsync(s.Aid, assetId))!;
        Assert.Equal(Today, asset.Asset.InstalledAt);
        Assert.Equal("Piso 2, UCI", asset.Asset.SiteName);
        Assert.Equal(Today.AddDays(90), asset.Asset.NextServiceDue);
        Assert.Contains(asset.Events, e => e.Type == AssetEventTypes.Installed);
        Assert.Equal(woId, await db.AssetEvents.Where(e => e.AssetId == assetId && e.Type == AssetEventTypes.Serviced).Select(e => e.WorkOrderId).SingleAsync());
    }

    [DbFact]
    public async Task Parts_leave_by_FEFO_with_the_order_key_and_a_shortage_saves_nothing()
    {
        var s = await NewStoreAsync(false, "OX-4");
        var (_, assetId) = await SellAsync(s);
        var filterId = await NewLotPartAsync(s);
        await using var db = database.NewContext();
        var svc = new WorkOrderService(db);
        var wo = await svc.CreateAsync(s.Aid, new CreateWorkOrderRequest(WorkOrderTypes.Corrective, assetId, AssignedTeamMemberId: s.TechId), "test");

        await Assert.ThrowsAsync<InventoryRuleException>(() => svc.CompleteAsync(s.Aid, wo.Id,
            new CompleteWorkOrderRequest(Parts: new[] { new WorkOrderPartInput(filterId, 50) }), null, "test"));
        Assert.Equal(7, (await db.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == filterId)).Quantity);
        Assert.Equal(WorkOrderStatuses.Assigned, (await svc.GetAsync(s.Aid, wo.Id))!.Status);

        var done = await svc.CompleteAsync(s.Aid, wo.Id, new CompleteWorkOrderRequest(Parts: new[] { new WorkOrderPartInput(filterId, 3) }), null, "test");
        Assert.Equal(3, done!.Parts.Single().Quantity);
        var moves = await db.InventoryMovements.AsNoTracking().Include(m => m.InventoryLot)
            .Where(m => m.WorkOrderId == wo.Id).OrderBy(m => m.CreatedAt).ToListAsync();
        Assert.Equal(new[] { "PRONTO", "TARDE" }, moves.Select(m => m.InventoryLot!.LotNumber).ToArray());
        Assert.Equal(new[] { 2m, 1m }, moves.Select(m => m.Quantity).ToArray());
        Assert.All(moves, m => Assert.Equal(InventoryMovementReasons.WorkOrder, m.Reason));
        Assert.Equal(4, (await db.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == filterId)).Quantity);
    }

    [DbFact]
    public async Task A_preventive_needs_its_readings_and_moves_the_next_service()
    {
        var s = await NewStoreAsync(false, "OX-5");
        var (_, assetId) = await SellAsync(s);
        await using var db = database.NewContext();
        await new EquipmentService(db).UpdateAsync(s.Aid, assetId, new UpdateAssetRequest(InstalledAt: Today.AddDays(-95)), "test");
        var svc = new WorkOrderService(db);
        var wo = await svc.CreateAsync(s.Aid, new CreateWorkOrderRequest(WorkOrderTypes.Preventive, assetId), "test");
        Assert.Equal(s.PlanId, wo.QualityPlanId);
        Assert.Single(wo.Parameters);
        await Assert.ThrowsAsync<InventoryRuleException>(() => svc.CreateAsync(s.Aid, new CreateWorkOrderRequest(WorkOrderTypes.Preventive, assetId), "test"));

        await Assert.ThrowsAsync<InventoryRuleException>(() => svc.CompleteAsync(s.Aid, wo.Id, new CompleteWorkOrderRequest(), null, "test"));
        var done = await svc.CompleteAsync(s.Aid, wo.Id, new CompleteWorkOrderRequest(
            Readings: new[] { new QualityReadingInput(s.TempId, NumericValue: 95m) }), null, "test");
        Assert.Equal(QualityResults.Pass, done!.InspectionResult);
        var asset = (await new EquipmentService(db).GetAsync(s.Aid, assetId))!;
        Assert.Equal(Today.AddDays(90), asset.Asset.NextServiceDue);
        Assert.Equal(AssetHealthStates.Ok, asset.Asset.Health);
        Assert.Equal(wo.Id, asset.Inspections!.Single().Id == done.InspectionId ? wo.Id : Guid.Empty);
    }

    [DbFact]
    public async Task An_open_corrective_with_the_equipment_down_brings_its_health_down()
    {
        var s = await NewStoreAsync(false, "OX-6");
        var (_, assetId) = await SellAsync(s);
        await using var db = database.NewContext();
        var svc = new WorkOrderService(db);
        var equipment = new EquipmentService(db);
        var wo = await svc.CreateAsync(s.Aid, new CreateWorkOrderRequest(WorkOrderTypes.Corrective, assetId, AssetDown: true, Description: "No enciende"), "test");
        var detail = (await equipment.GetAsync(s.Aid, assetId))!;
        Assert.Equal(AssetHealthStates.Down, detail.Asset.Health);
        Assert.Contains(AssetHealthCalculator.Reasons.OpenCorrectiveDown, detail.HealthReasons!);

        await svc.CompleteAsync(s.Aid, wo.Id, new CompleteWorkOrderRequest(ResolutionNotes: "Placa dañada, hay que reemplazarla", AssetWorking: false), null, "test");
        Assert.Equal(AssetHealthStates.OutOfService, (await equipment.GetAsync(s.Aid, assetId))!.Asset.Health);
    }

    [DbFact]
    public async Task A_technician_only_sees_and_works_their_own_orders()
    {
        var s = await NewStoreAsync(false, "OX-7");
        var (_, assetId) = await SellAsync(s);
        await using var db = database.NewContext();
        var svc = new WorkOrderService(db);
        var mine = await svc.CreateAsync(s.Aid, new CreateWorkOrderRequest(WorkOrderTypes.Inspection, assetId, AssignedTeamMemberId: s.TechId), "test");
        var theirs = await svc.CreateAsync(s.Aid, new CreateWorkOrderRequest(WorkOrderTypes.Corrective, assetId, AssignedTeamMemberId: s.OtherTechId), "test");

        Assert.Equal(new[] { mine.Id }, (await svc.ListMineAsync(s.Aid, s.TechId)).Select(w => w.Id));
        Assert.Null(await svc.GetAsync(s.Aid, theirs.Id, s.TechId));
        Assert.Null(await svc.StartAsync(s.Aid, theirs.Id, s.TechId, "test"));
        Assert.Null(await svc.CompleteAsync(s.Aid, theirs.Id, new CompleteWorkOrderRequest(), s.TechId, "test"));
        Assert.Equal(WorkOrderStatuses.InProgress, (await svc.StartAsync(s.Aid, mine.Id, s.TechId, "test"))!.Status);
        await Assert.ThrowsAsync<InventoryRuleException>(() => svc.CompleteAsync(s.Aid, mine.Id,
            new CompleteWorkOrderRequest(Readings: new[] { new QualityReadingInput(s.TempId, NumericValue: 95m) }, SignatureUrl: "javascript:alert(1)"), s.TechId, "test"));

        Assert.True(AccessProfiles.IsAllowed(AccessProfiles.Technician, "work-orders", "POST"));
        Assert.True(AccessProfiles.IsAllowed(AccessProfiles.Technician, "quality-plans", "GET"));
        Assert.False(AccessProfiles.IsAllowed(AccessProfiles.Technician, "inventory", "GET"));
        Assert.False(AccessProfiles.IsAllowed(AccessProfiles.Technician, "customers", "GET"));
        Assert.False(AccessProfiles.IsAllowed(AccessProfiles.Technician, "assets", "GET"));
    }

    [DbFact]
    public async Task The_daily_notice_creates_one_preventive_per_equipment()
    {
        var s = await NewStoreAsync(false, "OX-8", "OX-9");
        var (_, dueSoon) = await SellAsync(s);
        var (_, later) = await SellAsync(s);
        await using (var db = database.NewContext())
        {
            var equipment = new EquipmentService(db);
            await equipment.UpdateAsync(s.Aid, dueSoon, new UpdateAssetRequest(InstalledAt: Today.AddDays(-80)), "test");
            await equipment.UpdateAsync(s.Aid, later, new UpdateAssetRequest(InstalledAt: Today.AddDays(-10)), "test");
        }

        // 11:00 en Santo Domingo.
        var noon = DateTime.SpecifyKind(Today.ToDateTime(new TimeOnly(15, 0)), DateTimeKind.Utc);
        var early = DateTime.SpecifyKind(Today.ToDateTime(new TimeOnly(9, 0)), DateTimeKind.Utc);
        await using (var db = database.NewContext())
            Assert.DoesNotContain(await Notifier(db).ProcessAsync(early), c => c.AffiliateId == s.Aid);

        await using (var db = database.NewContext())
        {
            var created = (await Notifier(db).ProcessAsync(noon)).Single(c => c.AffiliateId == s.Aid);
            var wo = await db.WorkOrders.AsNoTracking().SingleAsync(w => w.Id == created.WorkOrderIds.Single());
            Assert.Equal(WorkOrderTypes.Preventive, wo.Type);
            Assert.Equal(dueSoon, wo.AssetId);
            Assert.Equal(Today.AddDays(10), wo.ScheduledFor);
            Assert.Equal(s.PlanId, wo.QualityPlanId);
        }
        await using (var db = database.NewContext())
            Assert.DoesNotContain(await Notifier(db).ProcessAsync(noon.AddHours(1)), c => c.AffiliateId == s.Aid);
        await using var check = database.NewContext();
        Assert.Equal(1, await check.WorkOrders.CountAsync(w => w.AffiliateId == s.Aid && w.Type == WorkOrderTypes.Preventive));
    }

    [DbFact]
    public async Task The_database_refuses_a_movement_with_two_sources()
    {
        var s = await NewStoreAsync(false, "OX-10");
        var (orderId, assetId) = await SellAsync(s);
        await using var db = database.NewContext();
        var wo = await new WorkOrderService(db).CreateAsync(s.Aid, new CreateWorkOrderRequest(WorkOrderTypes.Corrective, assetId), "test");
        db.InventoryMovements.Add(new InventoryMovement
        {
            AffiliateId = s.Aid, InventoryItemId = s.ItemId, Type = "out", Quantity = 1, Reason = InventoryMovementReasons.WorkOrder,
            OrderId = orderId, WorkOrderId = wo.Id,
        });
        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Contains("CK_InventoryMovement_OneSource", ex.InnerException?.Message);
    }

    private static EquipmentMaintenanceNotifier Notifier(Maalca.Infrastructure.Data.AppDbContext db) => new(db, Silent<IOwnerNotificationService>(), null, null);

    private static T Silent<T>() where T : class => DispatchProxy.Create<T, StockLedgerTests.SilentProxy>();
}
