using Maalca.Application.Common.DTOs;
using Maalca.Application.Common.Interfaces;
using Maalca.Application.Services;

namespace Maalca.Api.Endpoints;

/// <summary>
/// Embarques: zonas, tarifario y ajustes que usa el dashboard. Lee cualquiera del negocio activo; escribe solo quien no
/// es Staff. El módulo es un complemento de pago, así que sin él responde 403 MODULE_INACTIVE: esconder la pestaña en la
/// web no basta para cobrarlo.
/// </summary>
public static class EmbarquesEndpoints
{
    public static void AddEmbarquesServices(IServiceCollection services)
    {
        services.AddScoped<IEmbarquesService, EmbarquesService>();
    }

    public static void MapEmbarquesEndpoints(WebApplication app)
    {
        var group = app.MapGroup("/api/affiliates/{id:guid}/embarques")
            .RequireAuthorization()
            .AddEndpointFilter(RequireOwnActiveModule);

        group.MapGet("/zones", async (IEmbarquesService svc, Guid id) => Results.Ok(await svc.GetZonesAsync(id)));
        group.MapPost("/zones", (IEmbarquesService svc, Guid id, UpsertServiceZoneRequest request) => Execute(async () =>
        {
            var zone = await svc.CreateZoneAsync(id, request);
            return Results.Created($"/api/affiliates/{id}/embarques/zones/{zone.Id}", zone);
        }));
        group.MapPut("/zones/{zoneId:guid}", (IEmbarquesService svc, Guid id, Guid zoneId, UpsertServiceZoneRequest request) =>
            Execute(async () => OkOrNotFound(await svc.UpdateZoneAsync(id, zoneId, request))));
        group.MapDelete("/zones/{zoneId:guid}", (IEmbarquesService svc, Guid id, Guid zoneId) =>
            Execute(async () => OkOrNotFound(await svc.DeleteZoneAsync(id, zoneId))));

        group.MapGet("/cargo-rates", async (IEmbarquesService svc, Guid id) => Results.Ok(await svc.GetRatesAsync(id)));
        group.MapPost("/cargo-rates", (IEmbarquesService svc, Guid id, UpsertCargoRateRequest request) => Execute(async () =>
        {
            var rate = await svc.CreateRateAsync(id, request);
            return Results.Created($"/api/affiliates/{id}/embarques/cargo-rates/{rate.Id}", rate);
        }));
        group.MapPut("/cargo-rates/{rateId:guid}", (IEmbarquesService svc, Guid id, Guid rateId, UpsertCargoRateRequest request) =>
            Execute(async () => OkOrNotFound(await svc.UpdateRateAsync(id, rateId, request))));
        group.MapDelete("/cargo-rates/{rateId:guid}", (IEmbarquesService svc, Guid id, Guid rateId) =>
            Execute(async () => OkOrNotFound(await svc.DeleteRateAsync(id, rateId))));

        group.MapGet("/settings", async (IEmbarquesService svc, Guid id) => OkOrNotFound(await svc.GetSettingsAsync(id)));
        group.MapPut("/settings", (IEmbarquesService svc, Guid id, UpdateEmbarquesSettingsRequest request) =>
            Execute(async () => OkOrNotFound(await svc.UpdateSettingsAsync(id, request))));
    }

    internal static async ValueTask<object?> RequireOwnActiveModule(EndpointFilterInvocationContext efc, EndpointFilterDelegate next)
    {
        var ctx = efc.HttpContext;
        if (!Guid.TryParse(ctx.Request.RouteValues["id"]?.ToString(), out var id)
            || !Guid.TryParse(ctx.User.FindFirst("active_affiliate_id")?.Value, out var active) || active != id)
            return Results.Forbid();
        if (!HttpMethods.IsGet(ctx.Request.Method) && ctx.User.FindFirst("role")?.Value == "Staff")
            return Results.Forbid();
        if (!await ctx.RequestServices.GetRequiredService<IEmbarquesService>().IsEnabledAsync(id))
            return Results.Json(new { error = new { code = "MODULE_INACTIVE", message = "Embarques no está activo en este negocio." } },
                statusCode: StatusCodes.Status403Forbidden);
        return await next(efc);
    }

    private static IResult OkOrNotFound<T>(T? value) where T : class => value is null ? Results.NotFound() : Results.Ok(value);

    private static async Task<IResult> Execute(Func<Task<IResult>> action)
    {
        try
        {
            return await action();
        }
        catch (ArgumentException ex)
        {
            return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } });
        }
        catch (InvalidOperationException ex)
        {
            return Results.Conflict(new { error = new { code = "IN_USE", message = ex.Message } });
        }
    }
}
