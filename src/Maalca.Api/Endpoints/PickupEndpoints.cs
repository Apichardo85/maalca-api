using Maalca.Api.Workers;
using Maalca.Application.Common.DTOs;
using Maalca.Application.Common.Interfaces;
using Maalca.Application.Services;

namespace Maalca.Api.Endpoints;

/// <summary>
/// Solicitudes de recogida: formulario y seguimiento públicos, bandeja del operador y lo que Embarques agrega a la ruta.
/// Público con el módulo apagado = 404. El reclamo va bajo /api/public/store porque es el único prefijo donde
/// SupabaseAuthMiddleware deja pasar a un cliente de la tienda que no tiene negocio propio.
/// </summary>
public static class PickupEndpoints
{
    public static void AddPickupServices(IServiceCollection services)
    {
        services.AddScoped<IPickupRequestService, PickupRequestService>();
        services.AddScoped<IPickupRouteService, PickupRouteService>();
        services.AddScoped<IPickupNotificationSender, PickupNotificationSender>();
        services.AddHostedService<PickupNotificationWorker>();
    }

    public static void MapPickupEndpoints(WebApplication app)
    {
        MapPublic(app);
        MapRequests(app);
        MapRoutes(app);
    }

    private static void MapPublic(WebApplication app)
    {
        var pub = app.MapGroup("/api/public/affiliates/{slug}").AllowAnonymous();
        pub.MapGet("/pickup-form", (IPickupRequestService svc, string slug, string? route) =>
            Execute(async () => OkOrNotFound(await svc.GetFormAsync(slug, route))));
        pub.MapPost("/pickup-estimate", (IPickupRequestService svc, string slug, PickupEstimateRequest request) =>
            Execute(async () => OkOrNotFound(await svc.EstimateAsync(slug, request))));
        pub.MapPost("/pickup-requests/photo", (IPickupRequestService svc, string slug, PrivatePhotoRequest request) =>
            Execute(async () => OkOrNotFound(await svc.NewPhotoPathAsync(slug, request.ContentType))));
        pub.MapPost("/pickup-requests", (IPickupRequestService svc, string slug, CreatePickupRequestRequest request) =>
            Execute(async () =>
            {
                try { return OkOrNotFound(await svc.CreatePublicAsync(slug, request)); }
                // Aquí el único conflicto posible es el tope por hora.
                catch (InvalidOperationException ex) { return Results.Json(Error("RATE_LIMITED", ex.Message), statusCode: StatusCodes.Status429TooManyRequests); }
            }));

        app.MapGet("/api/public/tracking/{token}", (IPickupRequestService svc, string token) =>
            Execute(async () => OkOrNotFound(await svc.GetTrackingAsync(token)))).AllowAnonymous();
        app.MapPost("/api/public/tracking/{token}/subscriptions", (IPickupRequestService svc, string token, TrackingSubscribeRequest request) =>
            Execute(async () => await svc.SubscribeAsync(token, request) ? Results.NoContent() : Results.NotFound())).AllowAnonymous();

        app.MapPost("/api/public/store/{slug}/pickup-requests/claim", (HttpContext ctx, IPickupRequestService svc, string slug, ClaimPickupRequest request) =>
            Execute(async () => Sub(ctx) is { Length: > 0 } sub
                ? OkOrNotFound(await svc.ClaimAsync(slug, sub, request.ClaimToken))
                : Results.Unauthorized())).AllowAnonymous();
    }

    // Bandeja: dueño y gerente. Un chofer (Staff) no la ve: tiene teléfonos y direcciones de paradas que no son suyas.
    private static void MapRequests(WebApplication app)
    {
        var group = app.MapGroup("/api/affiliates/{id:guid}/embarques/pickup-requests").RequireAuthorization()
            .AddEndpointFilter(NotStaff).AddEndpointFilter(EmbarquesEndpoints.RequireOwnActiveModule);
        group.MapGet("/", async (IPickupRequestService svc, Guid id, Guid? zoneId, string? status, DateOnly? date, bool? hasRoute) =>
            Results.Ok(await svc.ListAsync(id, new PickupRequestFilter(zoneId, status, date, hasRoute))));
        group.MapPost("/", (HttpContext ctx, IPickupRequestService svc, Guid id, CreatePickupRequestRequest request) => Execute(async () =>
        {
            var (created, duplicate) = await svc.CreateByOperatorAsync(id, request, Sub(ctx));
            return duplicate ? Results.Ok(created) : Results.Created($"/api/affiliates/{id}/embarques/pickup-requests/{created.Id}", created);
        }));
        group.MapPatch("/{requestId:guid}", (IPickupRequestService svc, Guid id, Guid requestId, UpdatePickupRequestRequest request) =>
            Execute(async () => OkOrNotFound(await svc.UpdateAsync(id, requestId, request))));
    }

    private static void MapRoutes(WebApplication app)
    {
        var planning = app.MapGroup("/api/affiliates/{id:guid}/routes/{routeId:guid}").RequireAuthorization()
            .AddEndpointFilter(NotStaff).AddEndpointFilter(EmbarquesEndpoints.RequireOwnActiveModule);
        planning.MapPost("/pickup-stops", (HttpContext ctx, IPickupRouteService svc, Guid id, Guid routeId, AddPickupStopsRequest request) =>
            Execute(async () => OkOrNotFound(await svc.AddPickupStopsAsync(id, routeId, request, Sub(ctx)))));
        planning.MapGet("/announcement", (IPickupRouteService svc, Guid id, Guid routeId) =>
            Execute(async () => OkOrNotFound(await svc.GetAnnouncementAsync(id, routeId))));
        planning.MapPut("/announcement", (HttpContext ctx, IPickupRouteService svc, Guid id, Guid routeId, UpdateRouteAnnouncementRequest request) =>
            Execute(async () => OkOrNotFound(await svc.UpdateAnnouncementAsync(id, routeId, request, Sub(ctx)))));

        // Lo que sigue no exige el módulo activo: si el complemento termina con el camión en la calle, la ruta se cierra igual.
        app.MapPatch("/api/affiliates/{id:guid}/routes/{routeId:guid}/stops/{stopId:guid}/payment",
            (HttpContext ctx, IPickupRouteService svc, Guid id, Guid routeId, Guid stopId, ConfirmPickupPaymentRequest request) => Execute(async () =>
                !IsOwn(ctx, id) || IsStaff(ctx) ? Results.Forbid()
                    : OkOrNotFound(await svc.ConfirmPaymentAsync(id, routeId, stopId, request.Received, Sub(ctx), Email(ctx)))))
            .RequireAuthorization();

        var stop = app.MapGroup("/api/affiliates/{id:guid}/routes/{routeId:guid}/stops/{stopId:guid}").RequireAuthorization();
        stop.MapPost("/notify-en-route", (HttpContext ctx, IPickupRouteService svc, IRouteService routes, Guid id, Guid routeId, Guid stopId) =>
            AsDriver(ctx, routes, id, async driver => OkOrNotFound(await svc.NotifyEnRouteAsync(id, routeId, stopId, driver))));
        stop.MapGet("/labels", (HttpContext ctx, IPickupRouteService svc, IRouteService routes, Guid id, Guid routeId, Guid stopId) =>
            AsDriver(ctx, routes, id, async driver => OkOrNotFound(await svc.GetLabelsAsync(id, routeId, stopId, driver))));
        stop.MapPost("/payment-proof", (HttpContext ctx, IPickupRouteService svc, IRouteService routes, Guid id, Guid routeId, Guid stopId, PrivatePhotoRequest request) =>
            AsDriver(ctx, routes, id, async driver => OkOrNotFound(await svc.NewPaymentProofPathAsync(id, routeId, stopId, request.ContentType, driver))));
    }

    // ── Permisos y errores ───────────────────────────────────────────────────

    private static string? Sub(HttpContext ctx) => ctx.User.FindFirst("sub")?.Value;
    private static string? Email(HttpContext ctx) => ctx.User.FindFirst("email")?.Value;
    private static bool IsStaff(HttpContext ctx) => ctx.User.FindFirst("role")?.Value == "Staff";
    private static bool IsOwn(HttpContext ctx, Guid id) => ctx.User.FindFirst("active_affiliate_id")?.Value == id.ToString();

    private static async ValueTask<object?> NotStaff(EndpointFilterInvocationContext efc, EndpointFilterDelegate next) =>
        IsStaff(efc.HttpContext) ? Results.Forbid() : await next(efc);

    /// <summary>Misma regla que el resto del reparto: un Staff solo opera las rutas donde es el conductor.</summary>
    private static Task<IResult> AsDriver(HttpContext ctx, IRouteService routes, Guid id, Func<Guid?, Task<IResult>> action) => Execute(async () =>
    {
        if (!IsOwn(ctx, id)) return Results.Forbid();
        if (!IsStaff(ctx)) return await action(null);
        return await routes.FindDriverIdAsync(id, ctx.User.FindFirst("sub")?.Value, Email(ctx)) is { } driver ? await action(driver) : Results.NotFound();
    });

    private static IResult OkOrNotFound<T>(T? value) where T : class => value is null ? Results.NotFound() : Results.Ok(value);

    private static object Error(string code, string message) => new { error = new { code, message } };

    private static async Task<IResult> Execute(Func<Task<IResult>> action)
    {
        try { return await action(); }
        catch (ArgumentException ex) { return Results.BadRequest(Error("INVALID_INPUT", ex.Message)); }
        catch (InvalidOperationException ex) { return Results.Conflict(Error("CONFLICT", ex.Message)); }
        catch (UnauthorizedAccessException ex) { return Results.Json(Error("FORBIDDEN", ex.Message), statusCode: StatusCodes.Status403Forbidden); }
    }
}
