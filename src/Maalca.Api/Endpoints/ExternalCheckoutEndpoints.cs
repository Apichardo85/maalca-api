using Maalca.Application.Common.Payments;
using Maalca.Application.Services;
using Maalca.Application.Services.Payments;

namespace Maalca.Api.Endpoints;

/// <summary>
/// Cobro externo (Zeffy primero) del botón de donar de Community. Vive fuera de Program.cs como FiscalEndpoints:
/// Program.cs solo llama a AddExternalCheckoutServices y MapExternalCheckoutEndpoints.
/// Agregar un proveedor = registrar otra implementación de IExternalCheckoutProvider aquí (es la lista blanca).
/// </summary>
public static class ExternalCheckoutEndpoints
{
    public static void AddExternalCheckoutServices(IServiceCollection services)
    {
        services.AddSingleton<IExternalCheckoutProvider, ZeffyCheckoutProvider>();
        services.AddScoped<IExternalCheckoutService, ExternalCheckoutService>();
    }

    public static void MapExternalCheckoutEndpoints(WebApplication app)
    {
        var g = "/api/affiliates/{affiliateId:guid}";

        // Vista previa del dashboard: limpia y reconoce el link sin guardar nada.
        app.MapPost($"{g}/external-checkouts/validate", (HttpContext ctx, IExternalCheckoutService svc, Guid affiliateId, ExternalCheckoutValidateRequest body) =>
        {
            if (!Allowed(ctx, affiliateId)) return Results.Forbid();
            try
            {
                return Results.Ok(svc.Validate(body.Url));
            }
            catch (ArgumentException ex)
            {
                return BadRequest(ex);
            }
        }).RequireAuthorization();

        app.MapGet($"{g}/donation-checkout", async (HttpContext ctx, IExternalCheckoutService svc, Guid affiliateId) =>
        {
            if (!Owner(ctx, affiliateId)) return Results.Forbid();
            var result = await svc.GetDonationCheckoutAsync(affiliateId);
            return result is null ? Results.NoContent() : Results.Ok(result);
        }).RequireAuthorization();

        app.MapPut($"{g}/donation-checkout", async (HttpContext ctx, IExternalCheckoutService svc, Guid affiliateId, DonationCheckoutRequest body) =>
        {
            if (!Allowed(ctx, affiliateId)) return Results.Forbid();
            try
            {
                return Results.Ok(await svc.SetDonationCheckoutAsync(affiliateId, body));
            }
            catch (KeyNotFoundException)
            {
                return Results.NotFound();
            }
            catch (ArgumentException ex)
            {
                return BadRequest(ex);
            }
        }).RequireAuthorization();

        app.MapDelete($"{g}/donation-checkout", async (HttpContext ctx, IExternalCheckoutService svc, Guid affiliateId) =>
        {
            if (!Allowed(ctx, affiliateId)) return Results.Forbid();
            return await svc.ClearDonationCheckoutAsync(affiliateId) ? Results.NoContent() : Results.NotFound();
        }).RequireAuthorization();

        // Página pública: 204 = sin cobro externo, la web sigue la cadena de siempre (Stripe → WhatsApp).
        app.MapGet("/api/public/affiliates/{slug}/donation-checkout", async (IExternalCheckoutService svc, string slug, HttpResponse response) =>
        {
            var result = await svc.GetPublicDonationCheckoutAsync(slug);
            response.Headers.CacheControl = "public, max-age=60";
            return result is null ? Results.NoContent() : Results.Ok(result);
        }).AllowAnonymous();
    }

    // Mismo gating que /causas: cualquier rol del negocio lee; Staff no cambia la configuración.
    private static bool Owner(HttpContext ctx, Guid id) =>
        ctx.User.FindFirst("active_affiliate_id")?.Value == id.ToString();

    private static bool Allowed(HttpContext ctx, Guid id) =>
        Owner(ctx, id) && ctx.User.FindFirst("role")?.Value != "Staff";

    private static IResult BadRequest(ArgumentException ex) =>
        Results.BadRequest(new
        {
            error = new
            {
                code = ex is ExternalCheckoutLinkException link ? link.Code : "INVALID_INPUT",
                message = ex.Message,
            },
        });
}
