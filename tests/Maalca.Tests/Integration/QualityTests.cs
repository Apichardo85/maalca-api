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

/// <summary>Equipos, fase E2: motor de Calidad genérica (planes, parámetros, inspecciones, lecturas), salud y próximo servicio.</summary>
public class QualityTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    private const string Tz = "America/Santo_Domingo";
    private static DateOnly Today => StockLedger.Today(Tz);

    private record Store(Guid Aid, Guid ItemId, Guid CustomerId, Guid PlanId, Guid TempId, Guid AlarmId);

    /// <summary>Negocio con un monitor por serie, un cliente y un plan "Preventivo" cada 90 días (temperatura 35–39, alarma sí/no).</summary>
    private async Task<Store> NewStoreAsync(params string[] serials)
    {
        await using var db = database.NewContext();
        var a = new Affiliate
        {
            Id = Guid.NewGuid(), Name = "Equipos Médicos Ejemplo", Slug = $"q-{Guid.NewGuid():N}", BusinessType = BusinessType.Retail,
            Published = true, IsActive = true, Settings = "{}", Country = "DO", Currency = "USD", Timezone = Tz,
        };
        var item = new InventoryItem
        {
            AffiliateId = a.Id, Name = "Monitor de signos vitales", Quantity = 0, UnitPrice = 900m, TrackStock = true,
            IsPubliclyVisible = true, Status = "Active", WarrantyMonths = 12,
        };
        var customer = new Customer { AffiliateId = a.Id, Name = "Clínica San Rafael" };
        db.AddRange(a, item, customer);
        await db.SaveChangesAsync();

        var units = new InventoryUnitService(db);
        await units.SetTrackingAsync(a.Id, item.Id, new TrackingRequest(InventoryTrackingModes.Serial), "test");
        if (serials.Length > 0)
            await units.CreateReceiptAsync(a.Id, new CreateReceiptRequest(
                new[] { new ReceiptLineRequest(item.Id, serials.Length, 500m, Serials: serials) }, Reference: "FAC-Q"), "test");

        var quality = new QualityService(db);
        var plan = await quality.CreatePlanAsync(a.Id, new UpsertQualityPlanRequest("Preventivo", "Preventive", IntervalDays: 90, InventoryItemId: item.Id), "test");
        plan = (await quality.SetParametersAsync(a.Id, plan.Id, new[]
        {
            new QualityParameterInput(null, "Temperatura del sensor", Unit: "°C", Min: 35m, Max: 39m),
            new QualityParameterInput(null, "Alarma funciona", Kind: QualityParameterKinds.Check),
        }, "test"))!;
        await new EquipmentService(db).UpdateItemSettingsAsync(a.Id, item.Id, new ItemEquipmentSettingsRequest(12, false, plan.Id), "test");
        return new Store(a.Id, item.Id, customer.Id, plan.Id, plan.Parameters[0].Id, plan.Parameters[1].Id);
    }

    private async Task<Guid> SellAndInstallAsync(Store s, DateOnly installedAt)
    {
        await using var db = database.NewContext();
        var orders = new OrderService(db, Silent<IOrderNotificationService>(), Silent<IOrderRealtimeNotifier>(), Silent<IPaymentProviderResolver>(),
            new CustomerService(db));
        await orders.CreatePosOrderAsync(s.Aid, new CreatePosOrderRequest(
            new[] { new OrderItemDto(s.ItemId.ToString(), "Monitor de signos vitales", 900m, 1) }, 900m, 0m, 900m, null, null, "USD", "Cash",
            CustomerId: s.CustomerId));
        var asset = await db.Assets.AsNoTracking().FirstAsync(x => x.InventoryItemId == s.ItemId && x.Status == AssetStatuses.Sold);
        await new EquipmentService(db).UpdateAsync(s.Aid, asset.Id, new UpdateAssetRequest(InstalledAt: installedAt), "test");
        return asset.Id;
    }

    private static CreateQualityInspectionRequest Inspect(Store s, Guid? assetId, decimal temp, bool alarm, DateOnly? at = null, bool observations = false) =>
        new(at ?? Today, s.PlanId, AssetId: assetId,
            Readings: new[] { new QualityReadingInput(s.TempId, NumericValue: temp), new QualityReadingInput(s.AlarmId, CheckValue: alarm) },
            HasObservations: observations);

    [DbFact]
    public async Task The_result_comes_from_the_readings()
    {
        var s = await NewStoreAsync("Q-1");
        await using var db = database.NewContext();
        var svc = new QualityService(db);

        Assert.Equal(QualityResults.Pass, (await svc.CreateInspectionAsync(s.Aid, Inspect(s, null, 37m, true), "test")).Result);
        var hot = await svc.CreateInspectionAsync(s.Aid, Inspect(s, null, 40.5m, true), "test");
        Assert.Equal(QualityResults.Fail, hot.Result);
        Assert.False(hot.Readings.Single(r => r.ParameterId == s.TempId).Conforms);
        Assert.Equal(QualityResults.Fail, (await svc.CreateInspectionAsync(s.Aid, Inspect(s, null, 37m, false), "test")).Result);
        Assert.Equal(QualityResults.Observations, (await svc.CreateInspectionAsync(s.Aid, Inspect(s, null, 37m, true, observations: true), "test")).Result);
        // Observaciones no tapan una lectura fuera de rango.
        Assert.Equal(QualityResults.Fail, (await svc.CreateInspectionAsync(s.Aid, Inspect(s, null, 20m, true, observations: true), "test")).Result);

        var business = await svc.ListInspectionsAsync(s.Aid, businessOnly: true);
        Assert.Equal(5, business.Count);
        Assert.All(business, i => Assert.Equal(QualitySubjects.Business, i.Subject));
    }

    [DbFact]
    public async Task Inspections_are_validated()
    {
        var s = await NewStoreAsync("Q-2");
        await using var db = database.NewContext();
        var svc = new QualityService(db);

        await Assert.ThrowsAsync<InventoryRuleException>(() => svc.CreateInspectionAsync(s.Aid, new CreateQualityInspectionRequest(Today, s.PlanId,
            Readings: new[] { new QualityReadingInput(s.TempId, NumericValue: 37m) }), "test"));
        await Assert.ThrowsAsync<InventoryRuleException>(() => svc.CreateInspectionAsync(s.Aid, new CreateQualityInspectionRequest(Today, s.PlanId,
            Readings: new[] { new QualityReadingInput(s.TempId, NumericValue: 37m), new QualityReadingInput(s.AlarmId, CheckValue: true),
                new QualityReadingInput(Guid.NewGuid(), NumericValue: 1m) }), "test"));
        await Assert.ThrowsAsync<InventoryRuleException>(() => svc.CreateInspectionAsync(s.Aid, Inspect(s, null, 37m, true, at: Today.AddDays(2)), "test"));
        await Assert.ThrowsAsync<InventoryRuleException>(() => svc.CreateInspectionAsync(s.Aid, new CreateQualityInspectionRequest(Today), "test"));
        await Assert.ThrowsAsync<InventoryRuleException>(() => svc.CreateInspectionAsync(s.Aid,
            new CreateQualityInspectionRequest(Today, Result: QualityResults.Pass, CertificateUrl: "http://inseguro.test/cert.pdf"), "test"));

        var lot = new InventoryLot { AffiliateId = s.Aid, InventoryItemId = s.ItemId, LotNumber = "L-1" };
        db.InventoryLots.Add(lot);
        await db.SaveChangesAsync();
        var asset = await db.Assets.AsNoTracking().FirstAsync(x => x.InventoryItemId == s.ItemId);
        await Assert.ThrowsAsync<InventoryRuleException>(() => svc.CreateInspectionAsync(s.Aid,
            new CreateQualityInspectionRequest(Today, Result: QualityResults.Pass, AssetId: asset.Id, InventoryLotId: lot.Id), "test"));

        var loose = await svc.CreateInspectionAsync(s.Aid,
            new CreateQualityInspectionRequest(Today, Result: QualityResults.Observations, InventoryLotId: lot.Id, Notes: "Empaque golpeado"), "test");
        Assert.Equal(QualitySubjects.Lot, loose.Subject);
        Assert.Null(loose.QualityPlanId);
    }

    [DbFact]
    public async Task The_database_refuses_an_inspection_with_two_subjects()
    {
        var s = await NewStoreAsync("Q-3");
        await using var db = database.NewContext();
        var asset = await db.Assets.AsNoTracking().FirstAsync(x => x.InventoryItemId == s.ItemId);
        var lot = new InventoryLot { AffiliateId = s.Aid, InventoryItemId = s.ItemId, LotNumber = "L-2" };
        db.InventoryLots.Add(lot);
        await db.SaveChangesAsync();
        db.QualityInspections.Add(new QualityInspection
        {
            AffiliateId = s.Aid, InspectedAt = Today, Result = QualityResults.Pass, AssetId = asset.Id, InventoryLotId = lot.Id,
        });
        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Contains("CK_QualityInspection_OneSubject", ex.InnerException?.Message);
    }

    [DbFact]
    public async Task Parameters_are_replaced_and_old_ones_are_deactivated()
    {
        var s = await NewStoreAsync();
        await using var db = database.NewContext();
        var svc = new QualityService(db);
        await svc.CreateInspectionAsync(s.Aid, Inspect(s, null, 37m, true), "test");

        await Assert.ThrowsAsync<InventoryRuleException>(() => svc.SetParametersAsync(s.Aid, s.PlanId,
            new[] { new QualityParameterInput(null, "Presión", Min: 10m, Max: 5m) }, "test"));
        await Assert.ThrowsAsync<InventoryRuleException>(() => svc.SetParametersAsync(s.Aid, s.PlanId,
            new[] { new QualityParameterInput(null, "Presión"), new QualityParameterInput(null, "presión") }, "test"));

        var plan = await svc.SetParametersAsync(s.Aid, s.PlanId, new[]
        {
            new QualityParameterInput(s.AlarmId, "Alarma sonora funciona", Kind: QualityParameterKinds.Check),
            new QualityParameterInput(null, "Batería", Unit: "%", Min: 80m, IsRequired: false),
        }, "test");
        Assert.Equal(new[] { "Alarma sonora funciona", "Batería" }, plan!.Parameters.Select(p => p.Name));
        var old = await db.QualityParameters.AsNoTracking().SingleAsync(p => p.Id == s.TempId);
        Assert.False(old.IsActive);

        // Batería es opcional: basta la alarma.
        var ok = await svc.CreateInspectionAsync(s.Aid, new CreateQualityInspectionRequest(Today, s.PlanId,
            Readings: new[] { new QualityReadingInput(s.AlarmId, CheckValue: true) }), "test");
        Assert.Equal(QualityResults.Pass, ok.Result);
    }

    [DbFact]
    public async Task Health_and_next_service_follow_the_inspections()
    {
        var s = await NewStoreAsync("Q-5");
        var assetId = await SellAndInstallAsync(s, Today.AddDays(-100));
        await using var db = database.NewContext();
        var equipment = new EquipmentService(db);
        var quality = new QualityService(db);

        var detail = (await equipment.GetAsync(s.Aid, assetId))!;
        Assert.Equal(AssetHealthStates.Attention, detail.Asset.Health);
        Assert.Equal(Today.AddDays(-10), detail.Asset.NextServiceDue);
        Assert.True(detail.ServiceOverdue);
        Assert.Contains(AssetHealthCalculator.Reasons.ServiceOverdue, detail.HealthReasons!);
        Assert.Equal("Preventivo", detail.QualityPlanName);
        Assert.False(detail.QualityPlanIsOwn);

        await quality.CreateInspectionAsync(s.Aid, Inspect(s, assetId, 37m, true), "test");
        detail = (await equipment.GetAsync(s.Aid, assetId))!;
        Assert.Equal(AssetHealthStates.Ok, detail.Asset.Health);
        Assert.Equal(Today.AddDays(90), detail.Asset.NextServiceDue);
        Assert.Single(detail.Inspections!);

        await quality.CreateInspectionAsync(s.Aid, Inspect(s, assetId, 41m, true), "test");
        Assert.Equal(AssetHealthStates.Down, (await equipment.GetAsync(s.Aid, assetId))!.Asset.Health);

        await equipment.UpdateAsync(s.Aid, assetId, new UpdateAssetRequest(HealthOverride: AssetHealthStates.OutOfService), "test");
        Assert.Equal(AssetHealthStates.OutOfService, (await equipment.GetAsync(s.Aid, assetId))!.Asset.Health);
    }

    [DbFact]
    public async Task Assets_can_be_filtered_by_health_and_use_their_own_plan()
    {
        var s = await NewStoreAsync("Q-6", "Q-7");
        var overdue = await SellAndInstallAsync(s, Today.AddDays(-200));
        await using var db = database.NewContext();
        var equipment = new EquipmentService(db);
        var quality = new QualityService(db);

        var attention = await equipment.ListAsync(s.Aid, health: AssetHealthStates.Attention);
        Assert.Equal(1, attention.Total);
        Assert.Equal(overdue, attention.Items.Single().Id);
        Assert.Equal(1, (await equipment.ListAsync(s.Aid, health: AssetHealthStates.Ok)).Total);
        await Assert.ThrowsAsync<InventoryRuleException>(() => equipment.ListAsync(s.Aid, health: "rota"));

        // Un plan propio más largo saca al equipo del vencido.
        var yearly = await quality.CreatePlanAsync(s.Aid, new UpsertQualityPlanRequest("Anual", IntervalDays: 365), "test");
        var detail = (await equipment.UpdateAsync(s.Aid, overdue, new UpdateAssetRequest(QualityPlanId: yearly.Id), "test"))!;
        Assert.True(detail.QualityPlanIsOwn);
        Assert.Equal(Today.AddDays(165), detail.Asset.NextServiceDue);
        Assert.Equal(AssetHealthStates.Ok, detail.Asset.Health);

        var back = (await equipment.UpdateAsync(s.Aid, overdue, new UpdateAssetRequest(ClearQualityPlan: true), "test"))!;
        Assert.Equal("Preventivo", back.QualityPlanName);
    }

    [DbFact]
    public async Task Item_settings_are_saved_and_validated()
    {
        var s = await NewStoreAsync();
        await using var db = database.NewContext();
        var equipment = new EquipmentService(db);
        var settings = await equipment.UpdateItemSettingsAsync(s.Aid, s.ItemId, new ItemEquipmentSettingsRequest(24, true, s.PlanId), "test");
        Assert.Equal(24, settings!.WarrantyMonths);
        Assert.True(settings.RequiresInstallation);
        Assert.Equal("Preventivo", settings.DefaultQualityPlanName);
        await Assert.ThrowsAsync<InventoryRuleException>(() =>
            equipment.UpdateItemSettingsAsync(s.Aid, s.ItemId, new ItemEquipmentSettingsRequest(500, false, null), "test"));
        await Assert.ThrowsAsync<InventoryRuleException>(() =>
            equipment.UpdateItemSettingsAsync(s.Aid, s.ItemId, new ItemEquipmentSettingsRequest(12, false, Guid.NewGuid()), "test"));
        Assert.Null((await equipment.UpdateItemSettingsAsync(s.Aid, s.ItemId, new ItemEquipmentSettingsRequest(0, false, null), "test"))!.WarrantyMonths);
    }

    [Fact]
    public void Calculator_covers_each_reason()
    {
        var today = new DateOnly(2027, 3, 1);
        AssetHealthFacts F(string? overrideState = null, bool needsInstall = false, DateOnly? installed = null, DateOnly? warranty = null,
            int? interval = null, DateOnly? lastPlan = null, string? last = null, string ownership = AssetOwnerships.Customer) =>
            new(overrideState, ownership, needsInstall, installed, warranty, interval is null ? null : Guid.NewGuid(), interval, lastPlan, last);

        Assert.Equal(AssetHealthStates.Ok, AssetHealthCalculator.Compute(F(), today).Health);
        Assert.Null(AssetHealthCalculator.Compute(F(interval: 30), today).NextServiceDue);
        Assert.Equal(AssetHealthStates.OutOfService, AssetHealthCalculator.Compute(F(AssetHealthStates.OutOfService, last: QualityResults.Fail), today).Health);
        Assert.Equal(AssetHealthStates.Down, AssetHealthCalculator.Compute(F(last: QualityResults.Fail), today).Health);
        Assert.Equal(AssetHealthStates.Attention, AssetHealthCalculator.Compute(F(last: QualityResults.Observations), today).Health);
        Assert.Contains(AssetHealthCalculator.Reasons.WarrantyExpiring, AssetHealthCalculator.Compute(F(warranty: today.AddDays(10)), today).Reasons);
        Assert.Equal(AssetHealthStates.Ok, AssetHealthCalculator.Compute(F(warranty: today.AddDays(-1)), today).Health);
        Assert.Contains(AssetHealthCalculator.Reasons.PendingInstallation, AssetHealthCalculator.Compute(F(needsInstall: true), today).Reasons);
        Assert.Equal(AssetHealthStates.Ok, AssetHealthCalculator.Compute(F(needsInstall: true, ownership: AssetOwnerships.Own), today).Health);
        var due = AssetHealthCalculator.Compute(F(installed: today.AddDays(-20), interval: 30), today);
        Assert.Equal(today.AddDays(10), due.NextServiceDue);
        Assert.False(due.ServiceOverdue);
        Assert.True(AssetHealthCalculator.Compute(F(installed: today.AddDays(-60), interval: 30, lastPlan: today.AddDays(-31)), today).ServiceOverdue);
    }

    private static T Silent<T>() where T : class => DispatchProxy.Create<T, StockLedgerTests.SilentProxy>();
}
