using Maalca.Application.Common;
using Maalca.Application.Inventory;
using Maalca.Application.Quality;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Api.Endpoints;

/// <summary>
/// Calidad genérica (Equipos E2): planes con parámetros e inspecciones con lecturas, para un equipo, un vehículo, un lote
/// o el negocio. Abre con el módulo "quality" o con "equipment"; una inspección de un equipo pide "equipment". Mismo patrón
/// de propiedad que EquipmentEndpoints: el token debe ser del negocio y el personal (Staff) solo lee, salvo registrar
/// inspecciones (es su trabajo de campo).
/// </summary>
public static class QualityEndpoints
{
    public static void MapQualityEndpoints(WebApplication app)
    {
        const string b = "/api/affiliates/{id:guid}";

        app.MapGet($"{b}/quality-plans", (HttpContext ctx, AppDbContext db, QualityService svc, Guid id, bool? includeInactive) =>
            Guard(ctx, db, id, write: false, async () => Results.Ok(await svc.ListPlansAsync(id, includeInactive ?? false))));

        app.MapGet($"{b}/quality-plans/{{planId:guid}}", (HttpContext ctx, AppDbContext db, QualityService svc, Guid id, Guid planId) =>
            Guard(ctx, db, id, write: false, async () => Found(await svc.GetPlanAsync(id, planId))));

        app.MapPost($"{b}/quality-plans", (HttpContext ctx, AppDbContext db, QualityService svc, Guid id, UpsertQualityPlanRequest body) =>
            Guard(ctx, db, id, write: true, async () => Results.Ok(await svc.CreatePlanAsync(id, body, Actor(ctx)))));

        app.MapPut($"{b}/quality-plans/{{planId:guid}}", (HttpContext ctx, AppDbContext db, QualityService svc, Guid id, Guid planId, UpsertQualityPlanRequest body) =>
            Guard(ctx, db, id, write: true, async () => Found(await svc.UpdatePlanAsync(id, planId, body, Actor(ctx)))));

        app.MapPut($"{b}/quality-plans/{{planId:guid}}/parameters", (HttpContext ctx, AppDbContext db, QualityService svc, Guid id, Guid planId,
                List<QualityParameterInput> body) =>
            Guard(ctx, db, id, write: true, async () => Found(await svc.SetParametersAsync(id, planId, body, Actor(ctx)))));

        app.MapGet($"{b}/quality-inspections", (HttpContext ctx, AppDbContext db, QualityService svc, Guid id, Guid? assetId, Guid? vehicleId,
                Guid? lotId, bool? business, Guid? planId, int? take) =>
            Guard(ctx, db, id, write: false, async () =>
                Results.Ok(await svc.ListInspectionsAsync(id, assetId, vehicleId, lotId, business ?? false, planId, take ?? 50))));

        app.MapGet($"{b}/quality-inspections/{{inspectionId:guid}}", (HttpContext ctx, AppDbContext db, QualityService svc, Guid id, Guid inspectionId) =>
            Guard(ctx, db, id, write: false, async () => Found(await svc.GetInspectionAsync(id, inspectionId))));

        app.MapPost($"{b}/quality-inspections", (HttpContext ctx, AppDbContext db, QualityService svc, Guid id, CreateQualityInspectionRequest body) =>
            Guard(ctx, db, id, write: false, async () =>
            {
                if (body.AssetId is not null && !(await ModulesAsync(db, id)).Contains("equipment"))
                    return Invalid("Equipos es un módulo que este espacio no tiene activo.");
                return Results.Ok(await svc.CreateInspectionAsync(id, body, Actor(ctx)));
            }));
    }

    private static async Task<IReadOnlyCollection<string>> ModulesAsync(AppDbContext db, Guid id)
    {
        var affiliate = await db.Affiliates.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id);
        return affiliate is null ? Array.Empty<string>() : (await ModuleAccess.GetActiveModulesAsync(db, affiliate)).ToList();
    }

    private static async Task<IResult> Guard(HttpContext ctx, AppDbContext db, Guid id, bool write, Func<Task<IResult>> action)
    {
        if (!Owner(ctx, id) || (write && Staff(ctx))) return Results.Forbid();
        var modules = await ModulesAsync(db, id);
        if (!modules.Contains("quality") && !modules.Contains("equipment"))
            return Invalid("Calidad es un módulo que este espacio no tiene activo.");
        try { return await action(); }
        catch (InventoryRuleException ex) { return Invalid(ex.Message); }
        catch (DbUpdateException) { return Invalid("No se pudo guardar: revisa los datos y vuelve a intentar."); }
    }

    private static IResult Found(object? value) => value is null ? Results.NotFound() : Results.Ok(value);
    private static string? Actor(HttpContext ctx) => ctx.User.FindFirst("sub")?.Value;
    private static bool Owner(HttpContext ctx, Guid id) => ctx.User.FindFirst("active_affiliate_id")?.Value == id.ToString();
    private static bool Staff(HttpContext ctx) => ctx.User.FindFirst("role")?.Value == "Staff";
    private static IResult Invalid(string message) => Results.BadRequest(new { error = new { code = "INVALID_INPUT", message } });
}
