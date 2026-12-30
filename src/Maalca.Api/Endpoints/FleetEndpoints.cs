using Maalca.Application.Common.Interfaces;
using Maalca.Application.Quality;
using Maalca.Application.Services;
using Maalca.Domain.Entities;

namespace Maalca.Api.Endpoints;

/// <summary>
/// Flota y costo (R2 de Rutas y flota). El chofer registra el combustible de SU ruta (routes/{rid}/fuel, mismo filtro
/// por conductor y tripulación que el resto de la ruta). Dueño y gerente ven y corrigen las cargas por vehículo y el
/// reporte de rentabilidad; el personal no entra a esas partes.
/// </summary>
public static class FleetEndpoints
{
    public static void MapFleetEndpoints(WebApplication app)
    {
        const string b = "/api/affiliates/{id:guid}";

        app.MapGet($"{b}/routes/{{routeId:guid}}/fuel", async (HttpContext ctx, IRouteService routes, FleetService svc, Guid id, Guid routeId) =>
        {
            if (!Owner(ctx, id)) return Results.Forbid();
            var scope = await ScopeAsync(ctx, routes, id);
            if (Staff(ctx) && scope is null) return Results.NotFound();
            if (await routes.GetRouteAsync(id, routeId, scope) is null) return Results.NotFound();
            return Results.Ok(await svc.ListFuelAsync(id, null, routeId, null, null));
        });

        app.MapPost($"{b}/routes/{{routeId:guid}}/fuel", async (HttpContext ctx, IRouteService routes, FleetService svc, Guid id, Guid routeId, AddFuelEntryRequest body) =>
        {
            if (!Owner(ctx, id)) return Results.Forbid();
            var scope = await ScopeAsync(ctx, routes, id);
            if (Staff(ctx) && scope is null) return Results.NotFound();
            if (await routes.GetRouteAsync(id, routeId, scope) is null) return Results.NotFound();
            // El chofer registra a su nombre; no puede cargar a nombre de otro.
            if (Staff(ctx)) body = body with { TeamMemberId = null };
            return await Run(async () => Results.Ok(await svc.AddFuelAsync(id, null, routeId, body, scope, Actor(ctx))));
        });

        app.MapGet($"{b}/fleet/fuel", async (HttpContext ctx, FleetService svc, Guid id, Guid? vehicleId, DateOnly? from, DateOnly? to) =>
            Admin(ctx, id) ? Results.Ok(await svc.ListFuelAsync(id, vehicleId, null, from, to)) : Results.Forbid());

        app.MapPost($"{b}/vehicles/{{vehicleId:guid}}/fuel", async (HttpContext ctx, FleetService svc, Guid id, Guid vehicleId, AddFuelEntryRequest body) =>
            Admin(ctx, id) ? await Run(async () => Results.Ok(await svc.AddFuelAsync(id, vehicleId, null, body, null, Actor(ctx)))) : Results.Forbid());

        app.MapDelete($"{b}/fuel-entries/{{fuelEntryId:guid}}", async (HttpContext ctx, FleetService svc, Guid id, Guid fuelEntryId) =>
            !Admin(ctx, id) ? Results.Forbid()
            : await svc.DeleteFuelAsync(id, fuelEntryId, Actor(ctx)) ? Results.NoContent() : Results.NotFound());

        // by = route | driver | vehicle; unit = km (por defecto) | mi; format=csv para descargar.
        app.MapGet($"{b}/fleet/profitability", async (HttpContext ctx, FleetService svc, Guid id, string? by, DateOnly? from, DateOnly? to, string? unit, string? format) =>
        {
            if (!Admin(ctx, id)) return Results.Forbid();
            var end = to ?? DateOnly.FromDateTime(DateTime.UtcNow);
            var start = from ?? end.AddDays(-30);
            return await Run(async () =>
            {
                var report = await svc.ProfitabilityAsync(id, by, start, end, unit);
                if (!string.Equals(format, "csv", StringComparison.OrdinalIgnoreCase)) return Results.Ok(report);
                var bytes = System.Text.Encoding.UTF8.GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(FleetService.ToCsv(report))).ToArray();
                return Results.File(bytes, "text/csv; charset=utf-8", $"rentabilidad-{report.By}-{start:yyyyMMdd}-{end:yyyyMMdd}.csv");
            });
        });
    }

    /// <summary>R3: habilidades del equipo, requisitos del cliente, chequeo de la tripulación e inspección antes de salir.</summary>
    public static void MapCrewSkillEndpoints(WebApplication app)
    {
        const string b = "/api/affiliates/{id:guid}";

        app.MapGet($"{b}/skills", async (HttpContext ctx, CrewSkillService svc, Guid id, bool? includeInactive) =>
            Admin(ctx, id) ? Results.Ok(await svc.ListSkillsAsync(id, includeInactive ?? false)) : Results.Forbid());
        app.MapPost($"{b}/skills", async (HttpContext ctx, CrewSkillService svc, Guid id, UpsertSkillRequest body) =>
            Admin(ctx, id) ? await Run(async () => Results.Ok(await svc.CreateSkillAsync(id, body, Actor(ctx)))) : Results.Forbid());
        app.MapPut($"{b}/skills/{{skillId:guid}}", async (HttpContext ctx, CrewSkillService svc, Guid id, Guid skillId, UpsertSkillRequest body) =>
            Admin(ctx, id) ? await Run(async () => Found(await svc.UpdateSkillAsync(id, skillId, body, Actor(ctx)))) : Results.Forbid());

        app.MapGet($"{b}/team/{{memberId:guid}}/skills", async (HttpContext ctx, CrewSkillService svc, Guid id, Guid memberId) =>
            Admin(ctx, id) ? Found(await svc.GetMemberSkillsAsync(id, memberId)) : Results.Forbid());
        app.MapPut($"{b}/team/{{memberId:guid}}/skills", async (HttpContext ctx, CrewSkillService svc, Guid id, Guid memberId, SetMemberSkillsRequest body) =>
            Admin(ctx, id) ? await Run(async () => Found(await svc.SetMemberSkillsAsync(id, memberId, body))) : Results.Forbid());

        app.MapGet($"{b}/customers/{{customerId:guid}}/requirements", async (HttpContext ctx, CrewSkillService svc, Guid id, Guid customerId) =>
            Admin(ctx, id) ? Found(await svc.GetCustomerRequirementsAsync(id, customerId)) : Results.Forbid());
        app.MapPut($"{b}/customers/{{customerId:guid}}/requirements", async (HttpContext ctx, CrewSkillService svc, Guid id, Guid customerId, SetCustomerRequirementsRequest body) =>
            Admin(ctx, id) ? await Run(async () => Found(await svc.SetCustomerRequirementsAsync(id, customerId, body))) : Results.Forbid());

        app.MapGet($"{b}/routes/{{routeId:guid}}/crew-check", async (HttpContext ctx, CrewSkillService svc, Guid id, Guid routeId) =>
            Admin(ctx, id) ? Found(await svc.CheckRouteAsync(id, routeId)) : Results.Forbid());

        // El chofer (o la tripulación) inspecciona su vehículo antes de salir. No cumplir avisa al dueño; no bloquea la ruta.
        app.MapPost($"{b}/routes/{{routeId:guid}}/inspection", async (HttpContext ctx, IRouteService routes, CrewSkillService svc,
            IOwnerNotificationService owner, Guid id, Guid routeId, PreDepartureInspectionRequest body) =>
        {
            if (!Owner(ctx, id)) return Results.Forbid();
            var scope = await ScopeAsync(ctx, routes, id);
            if (Staff(ctx) && scope is null) return Results.NotFound();
            var route = await routes.GetRouteAsync(id, routeId, scope);
            if (route is null) return Results.NotFound();
            return await Run(async () =>
            {
                var result = await svc.InspectBeforeDepartureAsync(id, routeId, body, scope, Actor(ctx));
                if (result is null) return Results.NotFound();
                if (result.Result == QualityResults.Fail)
                {
                    try
                    {
                        await owner.NotifyAsync(id, "vehicle_inspection_failed",
                            $"Vehículo {route.VehiclePlate}: la inspección no cumple", $"Ruta {route.Name}. Revisa las lecturas antes de que siga.",
                            $"Vehicle {route.VehiclePlate}: inspection failed", $"Route {route.Name}. Check the readings before it continues.",
                            "routes", routeId);
                    }
                    catch (Exception) { /* El aviso no deshace la inspección guardada. */ }
                }
                return Results.Ok(result);
            });
        });
    }

    /// <summary>R4: transportistas del negocio y envíos por pedido. Dueño y gerente.</summary>
    public static void MapShipmentEndpoints(WebApplication app)
    {
        const string b = "/api/affiliates/{id:guid}";

        app.MapGet($"{b}/carriers", async (HttpContext ctx, ShipmentService svc, Guid id, bool? includeInactive) =>
            Admin(ctx, id) ? Results.Ok(await svc.ListCarriersAsync(id, includeInactive ?? false)) : Results.Forbid());
        app.MapPost($"{b}/carriers", async (HttpContext ctx, ShipmentService svc, Guid id, UpsertCarrierRequest body) =>
            Admin(ctx, id) ? await Run(async () => Results.Ok(await svc.CreateCarrierAsync(id, body, Actor(ctx)))) : Results.Forbid());
        app.MapPut($"{b}/carriers/{{carrierId:guid}}", async (HttpContext ctx, ShipmentService svc, Guid id, Guid carrierId, UpsertCarrierRequest body) =>
            Admin(ctx, id) ? await Run(async () => Found(await svc.UpdateCarrierAsync(id, carrierId, body, Actor(ctx)))) : Results.Forbid());

        app.MapGet($"{b}/shipments", async (HttpContext ctx, ShipmentService svc, Guid id, string? status, DateOnly? from, DateOnly? to) =>
            Admin(ctx, id) ? Results.Ok(await svc.ListAsync(id, null, status, from, to)) : Results.Forbid());
        app.MapGet($"{b}/orders/{{orderId:guid}}/shipments", async (HttpContext ctx, ShipmentService svc, Guid id, Guid orderId) =>
            Admin(ctx, id) ? Results.Ok(await svc.ListAsync(id, orderId, null, null, null)) : Results.Forbid());
        app.MapPost($"{b}/orders/{{orderId:guid}}/shipments", async (HttpContext ctx, ShipmentService svc, Guid id, Guid orderId, CreateShipmentRequest body) =>
            Admin(ctx, id) ? await Run(async () => Found(await svc.CreateAsync(id, orderId, body, Actor(ctx)))) : Results.Forbid());
        app.MapPatch($"{b}/shipments/{{shipmentId:guid}}", async (HttpContext ctx, ShipmentService svc, Guid id, Guid shipmentId, UpdateShipmentRequest body) =>
            Admin(ctx, id) ? await Run(async () => Found(await svc.UpdateAsync(id, shipmentId, body, Actor(ctx)))) : Results.Forbid());
    }

    private static IResult Found(object? value) => value is null ? Results.NotFound() : Results.Ok(value);

    private static async Task<IResult> Run(Func<Task<IResult>> action)
    {
        try { return await action(); }
        catch (ArgumentException ex) { return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } }); }
    }

    /// <summary>Staff = solo sus rutas (como chofer o en la tripulación). Dueño y gerente: sin filtro.</summary>
    private static async Task<Guid?> ScopeAsync(HttpContext ctx, IRouteService routes, Guid id) =>
        Staff(ctx) ? await routes.FindDriverIdAsync(id, ctx.User.FindFirst("sub")?.Value, ctx.User.FindFirst("email")?.Value) : null;

    private static bool Admin(HttpContext ctx, Guid id) => Owner(ctx, id) && !Staff(ctx);
    private static bool Owner(HttpContext ctx, Guid id) => ctx.User.FindFirst("active_affiliate_id")?.Value == id.ToString();
    private static bool Staff(HttpContext ctx) => ctx.User.FindFirst("role")?.Value == "Staff";
    private static string? Actor(HttpContext ctx) => ctx.User.FindFirst("sub")?.Value;
}
