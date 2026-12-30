using Maalca.Application.Common;
using Maalca.Application.Common.Interfaces;
using Maalca.Application.Equipment;
using Maalca.Application.Inventory;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Api.Endpoints;

/// <summary>
/// Órdenes de servicio (Equipos E3), con el módulo "equipment" activo. Dueño y gerente manejan el tablero. El técnico
/// (perfil technician) solo ve "mine" y trabaja (empezar, terminar) las órdenes asignadas a él; su miembro del equipo se
/// busca por la llave de su cuenta (UserAffiliateMap.TeamMemberId). El personal sin perfil solo lee.
/// </summary>
public static class WorkOrderEndpoints
{
    public static void MapWorkOrderEndpoints(WebApplication app)
    {
        const string b = "/api/affiliates/{id:guid}";

        app.MapGet($"{b}/work-orders", (HttpContext ctx, AppDbContext db, WorkOrderService svc, Guid id, string? status, string? type,
                Guid? assignedTo, Guid? assetId, Guid? customerId, bool? open, int? take) =>
            Board(ctx, db, id, write: false, async () =>
                Results.Ok(await svc.ListAsync(id, status, type, assignedTo, assetId, customerId, open ?? false, take ?? 200))));

        app.MapGet($"{b}/work-orders/mine", (HttpContext ctx, AppDbContext db, IRouteService routes, WorkOrderService svc, Guid id) =>
            Module(ctx, db, id, async () =>
                await MemberAsync(ctx, routes, id) is { } me ? Results.Ok(await svc.ListMineAsync(id, me)) : Results.Ok(Array.Empty<WorkOrderDto>())));

        app.MapGet($"{b}/work-orders/parts", (HttpContext ctx, AppDbContext db, WorkOrderService svc, Guid id, string? q) =>
            Module(ctx, db, id, async () => Results.Ok(await svc.PartsCatalogAsync(id, q))));

        app.MapGet($"{b}/work-orders/settings", (HttpContext ctx, AppDbContext db, WorkOrderService svc, Guid id) =>
            Board(ctx, db, id, write: false, async () => Found(await svc.GetSettingsAsync(id))));

        app.MapPut($"{b}/work-orders/settings", (HttpContext ctx, AppDbContext db, WorkOrderService svc, Guid id, EquipmentSettingsDto body) =>
            Board(ctx, db, id, write: true, async () => Found(await svc.UpdateSettingsAsync(id, body))));

        app.MapGet($"{b}/work-orders/{{workOrderId:guid}}", (HttpContext ctx, AppDbContext db, IRouteService routes, WorkOrderService svc, Guid id, Guid workOrderId) =>
            Module(ctx, db, id, async () =>
            {
                if (!Technician(ctx)) return Found(await svc.GetAsync(id, workOrderId));
                return await MemberAsync(ctx, routes, id) is { } me ? Found(await svc.GetAsync(id, workOrderId, me)) : Results.NotFound();
            }));

        app.MapPost($"{b}/work-orders", (HttpContext ctx, AppDbContext db, WorkOrderService svc, Guid id, CreateWorkOrderRequest body) =>
            Board(ctx, db, id, write: true, async () => Results.Ok(await svc.CreateAsync(id, body, Actor(ctx)))));

        app.MapPatch($"{b}/work-orders/{{workOrderId:guid}}", (HttpContext ctx, AppDbContext db, WorkOrderService svc, Guid id, Guid workOrderId, UpdateWorkOrderRequest body) =>
            Board(ctx, db, id, write: true, async () => Found(await svc.UpdateAsync(id, workOrderId, body, Actor(ctx)))));

        app.MapPost($"{b}/work-orders/{{workOrderId:guid}}/cancel", (HttpContext ctx, AppDbContext db, WorkOrderService svc, Guid id, Guid workOrderId, CancelWorkOrderRequest body) =>
            Board(ctx, db, id, write: true, async () => Found(await svc.CancelAsync(id, workOrderId, body, Actor(ctx)))));

        app.MapPost($"{b}/work-orders/{{workOrderId:guid}}/start", (HttpContext ctx, AppDbContext db, IRouteService routes, WorkOrderService svc, Guid id, Guid workOrderId) =>
            Work(ctx, db, routes, id, async techId => Found(await svc.StartAsync(id, workOrderId, techId, Actor(ctx)))));

        app.MapPost($"{b}/work-orders/{{workOrderId:guid}}/complete", (HttpContext ctx, AppDbContext db, IRouteService routes, WorkOrderService svc, Guid id, Guid workOrderId, CompleteWorkOrderRequest body) =>
            Work(ctx, db, routes, id, async techId => Found(await svc.CompleteAsync(id, workOrderId, body, techId, Actor(ctx)))));
    }

    /// <summary>Tablero y ajustes: dueño y gerente; personal sin perfil solo lee; el técnico no entra.</summary>
    private static Task<IResult> Board(HttpContext ctx, AppDbContext db, Guid id, bool write, Func<Task<IResult>> action)
    {
        if (Technician(ctx) || (write && Staff(ctx))) return Task.FromResult(Results.Forbid());
        return Module(ctx, db, id, action);
    }

    /// <summary>Empezar y terminar: dueño y gerente cualquiera; técnico solo las suyas; personal sin perfil no.</summary>
    private static Task<IResult> Work(HttpContext ctx, AppDbContext db, IRouteService routes, Guid id, Func<Guid?, Task<IResult>> action) =>
        Module(ctx, db, id, async () =>
        {
            if (Technician(ctx))
                return await MemberAsync(ctx, routes, id) is { } me ? await action(me) : Results.NotFound();
            return Staff(ctx) ? Results.Forbid() : await action(null);
        });

    private static async Task<IResult> Module(HttpContext ctx, AppDbContext db, Guid id, Func<Task<IResult>> action)
    {
        if (!Owner(ctx, id)) return Results.Forbid();
        var affiliate = await db.Affiliates.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id);
        if (affiliate is null || !(await ModuleAccess.GetActiveModulesAsync(db, affiliate)).Contains("equipment"))
            return Invalid("Equipos es un módulo que este espacio no tiene activo.");
        try { return await action(); }
        catch (InventoryRuleException ex) { return Invalid(ex.Message); }
        catch (DbUpdateException) { return Invalid("No se pudo guardar: este equipo ya tiene una orden de ese tipo abierta, o los datos chocan. Revisa y vuelve a intentar."); }
    }

    private static Task<Guid?> MemberAsync(HttpContext ctx, IRouteService routes, Guid id) =>
        routes.FindDriverIdAsync(id, ctx.User.FindFirst("sub")?.Value, ctx.User.FindFirst("email")?.Value);

    private static IResult Found(object? value) => value is null ? Results.NotFound() : Results.Ok(value);
    private static string? Actor(HttpContext ctx) => ctx.User.FindFirst("sub")?.Value;
    private static bool Owner(HttpContext ctx, Guid id) => ctx.User.FindFirst("active_affiliate_id")?.Value == id.ToString();
    private static bool Staff(HttpContext ctx) => ctx.User.FindFirst("role")?.Value == "Staff";
    private static bool Technician(HttpContext ctx) =>
        ctx.User.FindFirst("profile")?.Value == AccessProfiles.Technician && ctx.User.FindFirst("role")?.Value != "Owner";
    private static IResult Invalid(string message) => Results.BadRequest(new { error = new { code = "INVALID_INPUT", message } });
}
