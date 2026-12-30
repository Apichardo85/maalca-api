using Maalca.Application.Common.DTOs;
using Maalca.Application.Services;
using Maalca.Domain.Entities;
using Maalca.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Tests.Integration;

/// <summary>Rutas y flota, R2: odómetro, combustible con su gasto (una sola vez) y rentabilidad por ruta, chofer y vehículo.</summary>
public class FleetTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    private sealed record Fleet(Guid Aid, Guid VehicleId, Guid DriverId, Guid CustomerId, Guid RouteId);

    private async Task<Fleet> NewFleetAsync(string unit = "km", decimal? costPerDistance = null, decimal? hourlyRate = 10m)
    {
        await using var db = database.NewContext();
        var a = new Affiliate
        {
            Id = Guid.NewGuid(), Name = "Flota Ejemplo", Slug = $"fl-{Guid.NewGuid():N}", BusinessType = BusinessType.Retail,
            Published = true, IsActive = true, Settings = "{}", Country = "DO", Currency = "USD", Timezone = "America/Santo_Domingo",
        };
        var driver = new TeamMember { AffiliateId = a.Id, Name = "Chofer Uno", Role = "Staff", JoinDate = DateTime.UtcNow, HourlyRate = hourlyRate };
        var customer = new Customer { AffiliateId = a.Id, Name = "Clínica Norte" };
        db.AddRange(a, driver, customer);
        await db.SaveChangesAsync();
        var routes = TestDatabase.Routes(db);
        var vehicle = await routes.CreateVehicleAsync(a.Id, new UpsertVehicleRequest("A123456", "Camión 1", DriverId: driver.Id,
            OdometerUnit: unit, Odometer: 12_400m, CostPerDistance: costPerDistance), "test");
        var route = await routes.CreateRouteAsync(a.Id, new UpsertRouteRequest("Ruta Norte", DateOnly.FromDateTime(DateTime.UtcNow),
            VehicleId: vehicle.Id, CustomerIds: new[] { customer.Id }), "test");
        return new Fleet(a.Id, vehicle.Id, driver.Id, customer.Id, route.Id);
    }

    [DbFact]
    public async Task Odometer_fuel_and_sales_add_up_in_the_route_report_and_fuel_counts_once_in_expenses()
    {
        var f = await NewFleetAsync();
        await using (var db = database.NewContext())
        {
            var routes = TestDatabase.Routes(db);
            var started = await routes.StartRouteAsync(f.Aid, f.RouteId, new StartRouteRequest(Odometer: 12_500m), "test");
            Assert.Equal(12_500m, started!.OdometerStart);
            var fleet = new FleetService(db);
            var fuel = await fleet.AddFuelAsync(f.Aid, null, f.RouteId, new AddFuelEntryRequest(30m, 40m, "l", Odometer: 12_560m,
                ReceiptUrl: "https://media.test/recibo.jpg"), null, "test");
            Assert.Equal(f.DriverId, fuel.TeamMemberId);
            Assert.NotNull(fuel.ExpenseId);
            db.Expenses.Add(new Expense { AffiliateId = f.Aid, Category = "otro", Description = "Peaje", Amount = 5m,
                ExpenseDate = DateOnly.FromDateTime(DateTime.UtcNow), RouteId = f.RouteId, VehicleId = f.VehicleId });
            await db.SaveChangesAsync();
            var stop = (await routes.GetRouteAsync(f.Aid, f.RouteId))!.Stops.Single();
            await routes.RegisterDeliveryAsync(f.Aid, f.RouteId, stop.Id, new RegisterDeliveryRequest(
                Items: new[] { new DeliveryItemInput(null, "Kit de curas", 2, 100m) }), "test", "Chofer Uno");
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                routes.CloseRouteAsync(f.Aid, f.RouteId, new CloseRouteRequest(Odometer: 12_000m), "test"));
            await routes.CloseRouteAsync(f.Aid, f.RouteId, new CloseRouteRequest(Odometer: 12_620m), "test");
        }

        await using (var db = database.NewContext())
        {
            var report = await new FleetService(db).ProfitabilityAsync(f.Aid, "route", DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-1),
                DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1), "km");
            var row = Assert.Single(report.Rows);
            Assert.Equal(120m, row.Distance);
            Assert.Equal(40m, row.Fuel);
            Assert.Equal(5m, row.Expenses);
            Assert.Equal(200m, row.Revenue);
            Assert.Equal(row.Fuel + row.Expenses + row.Labor + row.FixedCost, row.TotalCost);
            Assert.Equal(row.Revenue - row.TotalCost, row.Margin);
            Assert.Equal(12_620m, (await db.Vehicles.SingleAsync(v => v.Id == f.VehicleId)).Odometer);

            // Gastos y utilidad ve los 40 de combustible una sola vez, y no deja editarlos por fuera de la carga.
            var expenses = await new ExpenseService(db).GetAsync(f.Aid, null, null, "combustible");
            var fuelExpense = Assert.Single(expenses);
            Assert.True(fuelExpense.FromFuelEntry);
            await Assert.ThrowsAsync<ArgumentException>(() => new ExpenseService(db).DeleteAsync(f.Aid, fuelExpense.Id, "test"));

            var byDriver = await new FleetService(db).ProfitabilityAsync(f.Aid, "driver", DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-1),
                DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1), "km");
            Assert.Equal("Chofer Uno", Assert.Single(byDriver.Rows).Label);
            Assert.Contains("Ruta Norte", FleetService.ToCsv(report));
        }
    }

    [DbFact]
    public async Task Miles_convert_to_km_and_the_fixed_cost_uses_the_vehicle_unit()
    {
        var f = await NewFleetAsync("mi", costPerDistance: 0.5m, hourlyRate: null);
        await using (var db = database.NewContext())
        {
            var routes = TestDatabase.Routes(db);
            await routes.StartRouteAsync(f.Aid, f.RouteId, new StartRouteRequest(Odometer: 1_000m), "test");
            await routes.CloseRouteAsync(f.Aid, f.RouteId, new CloseRouteRequest(MarkPendingAsSkipped: true, Odometer: 1_100m), "test");
        }
        await using (var db = database.NewContext())
        {
            var day = DateOnly.FromDateTime(DateTime.UtcNow);
            var row = Assert.Single((await new FleetService(db).ProfitabilityAsync(f.Aid, "vehicle", day.AddDays(-1), day.AddDays(1), "km")).Rows);
            Assert.Equal(160.9m, row.Distance);
            Assert.Equal(50m, row.FixedCost);
            Assert.Equal(1, row.StopsSkipped);
        }
    }

    [DbFact]
    public async Task Deleting_a_fuel_entry_retires_its_expense()
    {
        var f = await NewFleetAsync();
        await using var db = database.NewContext();
        var fleet = new FleetService(db);
        var fuel = await fleet.AddFuelAsync(f.Aid, f.VehicleId, null, new AddFuelEntryRequest(10m, 15m, "gal"), null, "test");
        await Assert.ThrowsAsync<ArgumentException>(() => fleet.AddFuelAsync(f.Aid, f.VehicleId, null,
            new AddFuelEntryRequest(10m, 15m, "l", ReceiptUrl: "javascript:alert(1)"), null, "test"));
        Assert.True(await fleet.DeleteFuelAsync(f.Aid, fuel.Id, "test"));
        await using var check = database.NewContext();
        Assert.False((await check.Expenses.SingleAsync(e => e.Id == fuel.ExpenseId)).IsActive);
        Assert.False(await check.FuelEntries.AnyAsync(x => x.Id == fuel.Id));
    }
}
