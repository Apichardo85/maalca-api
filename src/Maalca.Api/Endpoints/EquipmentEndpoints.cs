using Maalca.Application.Common;
using Maalca.Application.Equipment;
using Maalca.Application.Inventory;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Api.Endpoints;

/// <summary>
/// Equipos, fase E1 (plan "Equipos en venta y renta"). Sedes del cliente: para todos los negocios (sirven también a la
/// sucursal de Nueva Era). Equipos: con el módulo "equipment" activo. Mismo patrón de propiedad que InventoryUnitEndpoints:
/// el token debe ser del negocio y el personal (Staff) solo lee.
/// </summary>
public static class EquipmentEndpoints
{
    public static void MapEquipmentEndpoints(WebApplication app)
    {
        const string b = "/api/affiliates/{id:guid}";

        // ── Sedes del cliente ──
        app.MapGet($"{b}/customers/{{customerId:guid}}/sites", async (HttpContext ctx, EquipmentService svc, Guid id, Guid customerId) =>
            !Owner(ctx, id) ? Results.Forbid() : Found(await svc.ListSitesAsync(id, customerId)));

        app.MapPost($"{b}/customers/{{customerId:guid}}/sites", (HttpContext ctx, EquipmentService svc, Guid id, Guid customerId, UpsertCustomerSiteRequest body) =>
            Write(ctx, id, async () => Found(await svc.CreateSiteAsync(id, customerId, body, Actor(ctx)))));

        app.MapPut($"{b}/customer-sites/{{siteId:guid}}", (HttpContext ctx, EquipmentService svc, Guid id, Guid siteId, UpsertCustomerSiteRequest body) =>
            Write(ctx, id, async () => Found(await svc.UpdateSiteAsync(id, siteId, body, Actor(ctx)))));

        // ── Equipos ──
        app.MapGet($"{b}/assets", (HttpContext ctx, AppDbContext db, EquipmentService svc, Guid id, Guid? customerId, Guid? siteId,
                string? ownership, string? status, string? q, int? page, int? pageSize, string? health) =>
            Read(ctx, db, id, async () =>
            {
                try { return Results.Ok(await svc.ListAsync(id, customerId, siteId, ownership, status, q, page ?? 1, pageSize ?? 50, health)); }
                catch (InventoryRuleException ex) { return Invalid(ex.Message); }
            }));

        app.MapGet($"{b}/assets/{{assetId:guid}}", (HttpContext ctx, AppDbContext db, EquipmentService svc, Guid id, Guid assetId) =>
            Read(ctx, db, id, async () => Found(await svc.GetAsync(id, assetId))));

        app.MapPatch($"{b}/assets/{{assetId:guid}}", (HttpContext ctx, AppDbContext db, EquipmentService svc, Guid id, Guid assetId, UpdateAssetRequest body) =>
            Write(ctx, id, async () => await ModuleOnAsync(db, id) ? Found(await svc.UpdateAsync(id, assetId, body, Actor(ctx))) : ModuleOff()));

        app.MapPost($"{b}/assets/{{assetId:guid}}/notes", (HttpContext ctx, AppDbContext db, EquipmentService svc, Guid id, Guid assetId, AddAssetNoteRequest body) =>
            Write(ctx, id, async () => await ModuleOnAsync(db, id) ? Found(await svc.AddNoteAsync(id, assetId, body, Actor(ctx))) : ModuleOff()));

        // ── Ficha del producto: garantía, instalación y plan de Calidad por defecto ──
        app.MapGet($"{b}/inventory-items/{{itemId:guid}}/equipment", (HttpContext ctx, AppDbContext db, EquipmentService svc, Guid id, Guid itemId) =>
            Read(ctx, db, id, async () => Found(await svc.GetItemSettingsAsync(id, itemId))));

        app.MapPut($"{b}/inventory-items/{{itemId:guid}}/equipment", (HttpContext ctx, AppDbContext db, EquipmentService svc, Guid id, Guid itemId, ItemEquipmentSettingsRequest body) =>
            Write(ctx, id, async () => await ModuleOnAsync(db, id) ? Found(await svc.UpdateItemSettingsAsync(id, itemId, body, Actor(ctx))) : ModuleOff()));

        // ── Carga de equipos por CSV (E6): Preview=true valida sin escribir; false lo guarda todo o nada ──
        app.MapPost($"{b}/equipment-import", (HttpContext ctx, AppDbContext db, EquipmentCsvImport import, Guid id, ImportEquipmentCsvRequest body) =>
            Write(ctx, id, async () =>
            {
                if (!await ModuleOnAsync(db, id)) return ModuleOff();
                if (body.CsvContent is null || body.CsvContent.Length > 2_000_000) return Invalid("El archivo está vacío o pasa de 2 MB.");
                return Found(await import.RunAsync(id, body, Actor(ctx)));
            }));

        // ── Ejemplo (demo) de Equipos: lo carga y lo quita el dueño desde la pantalla de Equipos ──
        app.MapGet($"{b}/equipment-demo", (HttpContext ctx, AppDbContext db, EquipmentDemoService svc, Guid id) =>
            Read(ctx, db, id, async () => Results.Ok(await svc.StatusAsync(id))));

        app.MapPost($"{b}/equipment-demo", (HttpContext ctx, AppDbContext db, EquipmentDemoService svc, Guid id) =>
            Write(ctx, id, async () =>
            {
                if (!await ModuleOnAsync(db, id)) return ModuleOff();
                await svc.LoadAsync(id, Actor(ctx));
                return Results.Ok(await svc.StatusAsync(id));
            }));

        app.MapDelete($"{b}/equipment-demo", (HttpContext ctx, AppDbContext db, EquipmentDemoService svc, Guid id) =>
            Write(ctx, id, async () =>
            {
                if (!await ModuleOnAsync(db, id)) return ModuleOff();
                await svc.ClearAsync(id);
                return Results.Ok(await svc.StatusAsync(id));
            }));
    }

    private static async Task<bool> ModuleOnAsync(AppDbContext db, Guid id)
    {
        var affiliate = await db.Affiliates.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id);
        return affiliate is not null && (await ModuleAccess.GetActiveModulesAsync(db, affiliate)).Contains("equipment");
    }

    private static IResult ModuleOff() => Invalid("Equipos es un módulo que este espacio no tiene activo.");

    private static async Task<IResult> Read(HttpContext ctx, AppDbContext db, Guid id, Func<Task<IResult>> action)
    {
        if (!Owner(ctx, id)) return Results.Forbid();
        return await ModuleOnAsync(db, id) ? await action() : ModuleOff();
    }

    private static async Task<IResult> Write(HttpContext ctx, Guid id, Func<Task<IResult>> action)
    {
        if (!Owner(ctx, id) || Staff(ctx)) return Results.Forbid();
        try { return await action(); }
        catch (InventoryRuleException ex) { return Invalid(ex.Message); }
        catch (DbUpdateException) { return Invalid("No se pudo guardar: revisa que el nombre de la sede no esté repetido y vuelve a intentar."); }
    }

    private static IResult Found(object? value) => value is null ? Results.NotFound() : Results.Ok(value);
    private static string? Actor(HttpContext ctx) => ctx.User.FindFirst("sub")?.Value;
    private static bool Owner(HttpContext ctx, Guid id) => ctx.User.FindFirst("active_affiliate_id")?.Value == id.ToString();
    private static bool Staff(HttpContext ctx) => ctx.User.FindFirst("role")?.Value == "Staff";
    private static IResult Invalid(string message) => Results.BadRequest(new { error = new { code = "INVALID_INPUT", message } });
}
