using Maalca.Application.Common.DTOs;
using Maalca.Application.Common.Interfaces;
using Maalca.Application.Services;
using Maalca.Domain.Entities;

namespace Maalca.Api.Endpoints;

/// <summary>
/// Extras contratados por negocio (Services/AffiliateAddOnService.cs). Solo el Owner de MaalCa: es cobro,
/// igual que el cotizador y el plan en /ops/negocios/{id}.
/// </summary>
public static class AffiliateAddOnEndpoints
{
    public static void AddAffiliateAddOnServices(IServiceCollection services)
    {
        services.AddScoped<IAffiliateAddOnService, AffiliateAddOnService>();
    }

    public static void MapAffiliateAddOnEndpoints(WebApplication app)
    {
        app.MapGet("/api/ops/affiliates/{affiliateId:guid}/addons", (HttpContext ctx, IAffiliateAddOnService svc, Guid affiliateId) =>
            Owner(ctx, () => svc.GetAsync(affiliateId)));

        app.MapPost("/api/ops/affiliates/{affiliateId:guid}/addons", (HttpContext ctx, IAffiliateAddOnService svc, Guid affiliateId, AddAffiliateAddOnRequest request) =>
            Owner(ctx, () => svc.AddAsync(affiliateId, request, Email(ctx))));

        app.MapPost("/api/ops/affiliates/{affiliateId:guid}/addons/{linkId:guid}/end", (HttpContext ctx, IAffiliateAddOnService svc, Guid affiliateId, Guid linkId) =>
            Owner(ctx, () => svc.EndAsync(affiliateId, linkId, Email(ctx))));
    }

    private static string? Email(HttpContext ctx) => ctx.User.FindFirst("email")?.Value;

    private static Task<IResult> Owner<T>(HttpContext ctx, Func<Task<T>> action)
    {
        if (ctx.User.FindFirst("platform_admin")?.Value != "true") return Task.FromResult(Results.Forbid());
        if (ctx.User.FindFirst("platform_role")?.Value != nameof(PlatformAdminRole.Owner)) return Task.FromResult(Results.Forbid());
        return Execute(action);
    }

    private static async Task<IResult> Execute<T>(Func<Task<T>> action)
    {
        try
        {
            return Results.Ok(await action());
        }
        catch (ArgumentException ex)
        {
            return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } });
        }
        catch (KeyNotFoundException ex)
        {
            return Results.NotFound(new { error = new { code = "NOT_FOUND", message = ex.Message } });
        }
        catch (InvalidOperationException ex)
        {
            return Results.Conflict(new { error = new { code = "CONFLICT", message = ex.Message } });
        }
    }
}
