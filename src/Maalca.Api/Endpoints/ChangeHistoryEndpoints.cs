using Maalca.Application.Common.DTOs;
using Maalca.Application.Common.Interfaces;
using System.Reflection;
using Maalca.Application.Services;
using Maalca.Domain.Common;
using Maalca.Domain.Impact;

namespace Maalca.Api.Endpoints;

/// <summary>
/// Historial de configuración (Fase 2 del helpdesk) — ver Services/ChangeHistoryService.cs.
/// - /api/affiliates/{id}/changes: el negocio ve quién cambió qué (dueño y gerente); revertir, solo el dueño
///   (o soporte en modo soporte, que entra con rol de dueño).
/// - /api/ops/changes y /api/ops/support/tickets/{id}/changes: cualquier colaborador de MaalCa.
/// </summary>
public static class ChangeHistoryEndpoints
{
    public static void AddChangeHistoryServices(IServiceCollection services)
    {
        services.AddScoped<IChangeHistoryService, ChangeHistoryService>();
    }

    public static void MapChangeHistoryEndpoints(WebApplication app)
    {
        app.MapGet("/api/affiliates/{id:guid}/changes", (HttpContext ctx, IChangeHistoryService svc, Guid id, int? take, DateTime? before) =>
            Space(ctx, id, ownerOnly: false, () => svc.ListAsync(id, take ?? 30, before))).RequireAuthorization();

        app.MapPost("/api/affiliates/{id:guid}/changes/{changeSetId:guid}/revert", (HttpContext ctx, IChangeHistoryService svc, Guid id, Guid changeSetId, RevertChangeSetRequest? body) =>
            Space(ctx, id, ownerOnly: true, () => svc.RevertAsync(changeSetId, id, Email(ctx), body?.Force == true))).RequireAuthorization();

        app.MapGet("/api/ops/changes", (HttpContext ctx, IChangeHistoryService svc, Guid affiliateId, int? take, DateTime? before) =>
            Ops(ctx, () => svc.ListAsync(affiliateId, take ?? 30, before)));

        app.MapGet("/api/ops/support/tickets/{ticketId:guid}/changes", (HttpContext ctx, IChangeHistoryService svc, Guid ticketId) =>
            Ops(ctx, () => svc.ListForTicketAsync(ticketId)));

        // Mapa de impacto (referencia para soporte): qué implica cambiar cada dato y dónde se ve.
        app.MapGet("/api/ops/support/impact-map", (HttpContext ctx) =>
            Ops(ctx, () => Task.FromResult(ImpactMap())));

        app.MapPost("/api/ops/changes/{changeSetId:guid}/revert", (HttpContext ctx, IChangeHistoryService svc, Guid changeSetId, RevertChangeSetRequest? body) =>
            Ops(ctx, () => svc.RevertAsync(changeSetId, null, Email(ctx), body?.Force == true)));
    }

    private static IReadOnlyList<ImpactEntityDto> ImpactMap()
    {
        static ImpactRuleDto Rule(ImpactRule r) =>
            new(Maalca.Infrastructure.Data.ChangeHistory.ChangeHistoryInterceptor.LevelKey(r.Level), r.SurfacesEs, r.SurfacesEn, r.NoteEs, r.NoteEn);

        var labels = typeof(Maalca.Domain.Entities.Affiliate).Assembly.GetTypes()
            .Select(t => (t.Name, Attr: t.GetCustomAttribute<VersionedAttribute>(inherit: false)))
            .Where(x => x.Attr != null)
            .GroupBy(x => x.Name)
            .ToDictionary(g => g.Key, g => g.First().Attr!);

        return ImpactRegistry.Map
            .Select(kv => new ImpactEntityDto(
                kv.Key,
                labels.TryGetValue(kv.Key, out var l) ? l.LabelEs : kv.Key,
                labels.TryGetValue(kv.Key, out var l2) ? l2.LabelEn : kv.Key,
                Rule(kv.Value.Default),
                kv.Value.Fields.OrderByDescending(f => f.Value.Level).ThenBy(f => f.Key)
                    .Select(f => new ImpactFieldDto(f.Key, Rule(f.Value))).ToList()))
            .OrderBy(e => e.LabelEs)
            .ToList();
    }

    private static string? Email(HttpContext ctx) => ctx.User.FindFirst("email")?.Value;

    private static Task<IResult> Space<T>(HttpContext ctx, Guid id, bool ownerOnly, Func<Task<T>> action)
    {
        if (ctx.User.FindFirst("active_affiliate_id")?.Value != id.ToString()) return Task.FromResult(Results.Forbid());
        var role = ctx.User.FindFirst("role")?.Value;
        if (ownerOnly ? role != "Owner" : role == "Staff") return Task.FromResult(Results.Forbid());
        return Execute(action);
    }

    private static Task<IResult> Ops<T>(HttpContext ctx, Func<Task<T>> action)
    {
        if (ctx.User.FindFirst("platform_admin")?.Value != "true") return Task.FromResult(Results.Forbid());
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
    }
}
