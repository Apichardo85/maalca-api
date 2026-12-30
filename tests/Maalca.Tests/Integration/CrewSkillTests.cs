using Maalca.Application.Common.DTOs;
using Maalca.Application.Quality;
using Maalca.Application.Services;
using Maalca.Domain.Entities;
using Maalca.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Tests.Integration;

/// <summary>Rutas y flota, R3: habilidades del equipo, requisitos del cliente y de su sede, y la inspección del vehículo al salir.</summary>
public class CrewSkillTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    private sealed record Setup(Guid Aid, Guid DriverId, Guid MedicId, Guid CustomerId, Guid SiteId, Guid OtherSiteId, Guid VehicleId, Guid RouteId);

    private async Task<Setup> NewAsync()
    {
        await using var db = database.NewContext();
        var a = new Affiliate
        {
            Id = Guid.NewGuid(), Name = "Brechen Ejemplo", Slug = $"cs-{Guid.NewGuid():N}", BusinessType = BusinessType.Retail,
            Published = true, IsActive = true, Settings = "{}", Country = "DO", Currency = "USD", Timezone = "America/Santo_Domingo",
        };
        var driver = new TeamMember { AffiliateId = a.Id, Name = "Chofer Uno", Role = "Staff", JoinDate = DateTime.UtcNow };
        var medic = new TeamMember { AffiliateId = a.Id, Name = "Técnica Médica", Role = "Staff", JoinDate = DateTime.UtcNow };
        var customer = new Customer { AffiliateId = a.Id, Name = "Hospital Central" };
        db.AddRange(a, driver, medic, customer);
        var site = new CustomerSite { AffiliateId = a.Id, CustomerId = customer.Id, Name = "Quirófanos" };
        var other = new CustomerSite { AffiliateId = a.Id, CustomerId = customer.Id, Name = "Farmacia" };
        db.AddRange(site, other);
        await db.SaveChangesAsync();
        var routes = TestDatabase.Routes(db);
        var vehicle = await routes.CreateVehicleAsync(a.Id, new UpsertVehicleRequest("B998877", DriverId: driver.Id), "test");
        var route = await routes.CreateRouteAsync(a.Id, new UpsertRouteRequest("Ruta Hospital", DateOnly.FromDateTime(DateTime.UtcNow),
            VehicleId: vehicle.Id, CustomerIds: new[] { customer.Id }), "test");
        return new Setup(a.Id, driver.Id, medic.Id, customer.Id, site.Id, other.Id, vehicle.Id, route.Id);
    }

    [DbFact]
    public async Task The_route_warns_what_the_crew_does_not_cover_and_suggests_who_does()
    {
        var s = await NewAsync();
        await using var db = database.NewContext();
        var svc = new CrewSkillService(db);
        var medical = await svc.CreateSkillAsync(s.Aid, new UpsertSkillRequest("Equipo médico", "Medical equipment"), "test");
        var sterile = await svc.CreateSkillAsync(s.Aid, new UpsertSkillRequest("Área estéril"), "test");
        await Assert.ThrowsAsync<ArgumentException>(() => svc.CreateSkillAsync(s.Aid, new UpsertSkillRequest("equipo MÉDICO"), "test"));
        await svc.SetMemberSkillsAsync(s.Aid, s.MedicId, new SetMemberSkillsRequest(new[] { medical.Id, sterile.Id }));
        // Todo el cliente pide equipo médico; solo los quirófanos piden área estéril.
        await svc.SetCustomerRequirementsAsync(s.Aid, s.CustomerId, new SetCustomerRequirementsRequest(new[]
        {
            new CustomerRequirementInput(medical.Id), new CustomerRequirementInput(sterile.Id, s.SiteId),
        }));
        await Assert.ThrowsAsync<ArgumentException>(() => svc.SetCustomerRequirementsAsync(s.Aid, s.CustomerId,
            new SetCustomerRequirementsRequest(new[] { new CustomerRequirementInput(medical.Id, Guid.NewGuid()) })));

        var check = await svc.CheckRouteAsync(s.Aid, s.RouteId);
        Assert.False(check!.Covered);
        var stop = Assert.Single(check.Stops);
        Assert.Equal("Equipo médico", Assert.Single(stop.Missing).Name); // parada sin sede: el área estéril no aplica
        Assert.Equal(s.MedicId, check.Suggestions.First().TeamMemberId);

        await TestDatabase.Routes(db).SetCrewAsync(s.Aid, s.RouteId, new SetRouteCrewRequest(new[]
            { new RouteCrewInput(s.DriverId, "driver"), new RouteCrewInput(s.MedicId, "technician") }), "test");
        Assert.True((await svc.CheckRouteAsync(s.Aid, s.RouteId))!.Covered);
    }

    [DbFact]
    public async Task A_failed_vehicle_inspection_is_kept_on_the_route_and_does_not_block_departure()
    {
        var s = await NewAsync();
        await using var db = database.NewContext();
        var plan = new QualityPlan { AffiliateId = s.Aid, Name = "Salida del camión" };
        var tires = new QualityParameter { QualityPlanId = plan.Id, Name = "Presión de llantas", Unit = "psi", Kind = QualityParameterKinds.Number, Min = 30, Max = 40 };
        plan.Parameters.Add(tires);
        db.QualityPlans.Add(plan);
        await db.SaveChangesAsync();
        var routes = TestDatabase.Routes(db);
        await routes.UpdateVehicleAsync(s.Aid, s.VehicleId, new UpsertVehicleRequest("B998877", DriverId: s.DriverId, InspectionPlanId: plan.Id), "test");

        // El chofer no lee Calidad: el plan y sus parámetros le llegan en la hoja de ruta.
        var fleet = (await routes.GetDriverSheetAsync(s.Aid, s.RouteId))!.Fleet!;
        Assert.Equal(plan.Id, fleet.InspectionPlanId);
        Assert.Equal("Presión de llantas", Assert.Single(fleet.InspectionParameters).Name);
        Assert.Null(fleet.PreDepartureInspectionId);

        var svc = new CrewSkillService(db);
        var result = await svc.InspectBeforeDepartureAsync(s.Aid, s.RouteId, new PreDepartureInspectionRequest(
            new[] { new QualityReadingInput(tires.Id, NumericValue: 22) }), null, "test");
        Assert.Equal(QualityResults.Fail, result!.Result);
        Assert.Equal(s.VehicleId, result.VehicleId);
        Assert.Equal(s.DriverId, result.DoneByTeamMemberId);

        var started = await routes.StartRouteAsync(s.Aid, s.RouteId, new StartRouteRequest(), "test");
        Assert.Equal("in_progress", started!.Status);
        Assert.Equal(result.Id, started.PreDepartureInspectionId);
    }
}
