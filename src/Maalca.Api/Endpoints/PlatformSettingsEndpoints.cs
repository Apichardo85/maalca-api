using Maalca.Application.Common.DTOs;
using Maalca.Application.Common.Interfaces;
using Maalca.Application.Services;
using Maalca.Domain.Entities;

namespace Maalca.Api.Endpoints;

/// <summary>Ajustes de la plataforma (/ops). Leer: admins de plataforma. Cambiar: solo el Owner.</summary>
public static class PlatformSettingsEndpoints
{
    public static void AddPlatformSettingsServices(IServiceCollection services)
    {
        services.AddScoped<IPlatformSettingsService, PlatformSettingsService>();
    }

    public static void MapPlatformSettingsEndpoints(WebApplication app)
    {
        app.MapGet("/api/ops/platform/settings", async (HttpContext ctx, IPlatformSettingsService svc) =>
        {
            if (ctx.User.FindFirst("platform_admin")?.Value != "true") return Results.Forbid();
            return Results.Ok(await svc.GetAsync());
        }).RequireAuthorization();

        app.MapPut("/api/ops/platform/settings/editorial-imprint", async (HttpContext ctx, IPlatformSettingsService svc, SetEditorialImprintRequest request) =>
        {
            if (ctx.User.FindFirst("platform_admin")?.Value != "true") return Results.Forbid();
            if (ctx.User.FindFirst("platform_role")?.Value != nameof(PlatformAdminRole.Owner)) return Results.Forbid();
            try
            {
                return Results.Ok(await svc.SetEditorialImprintAsync(request.AffiliateId, ctx.User.FindFirst("email")?.Value));
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } });
            }
        }).RequireAuthorization();

        // Público: qué sello muestra maalca.com/editorial (y su correo para manuscritos).
        app.MapGet("/api/public/platform/editorial", async (HttpContext ctx, IPlatformSettingsService svc) =>
        {
            ctx.Response.Headers.CacheControl = "public, max-age=60";
            var result = await svc.GetPublicEditorialAsync();
            return result is null
                ? Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Sin sello configurado" } })
                : Results.Ok(result);
        });
    }
}
