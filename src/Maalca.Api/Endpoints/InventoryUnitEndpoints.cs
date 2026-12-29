using Maalca.Application.Common;
using Maalca.Application.Inventory;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Api.Endpoints;

/// <summary>
/// Inventario por unidad (plan aprobado 2026-12-29, F2): proveedores, recepciones, lotes, series, rastreo por producto,
/// por vencer, trazabilidad y devolución al cancelar. Mismo chequeo de propiedad que ProductDocumentEndpoints: el
/// negocio de la ruta debe ser el active_affiliate_id del usuario; el personal (Staff) solo lee.
/// </summary>
public static class InventoryUnitEndpoints
{
    public static void MapInventoryUnitEndpoints(WebApplication app)
    {
        const string b = "/api/affiliates/{id:guid}";

        // ── Proveedores ──
        app.MapGet($"{b}/suppliers", async (HttpContext ctx, InventoryUnitService svc, Guid id) =>
            !Owner(ctx, id) ? Results.Forbid() : Results.Ok(await svc.ListSuppliersAsync(id)));

        app.MapPost($"{b}/suppliers", (HttpContext ctx, InventoryUnitService svc, Guid id, UpsertSupplierRequest body) =>
            Write(ctx, id, async () => Results.Ok(await svc.CreateSupplierAsync(id, body, Actor(ctx)))));

        app.MapPut($"{b}/suppliers/{{supplierId:guid}}", (HttpContext ctx, InventoryUnitService svc, Guid id, Guid supplierId, UpsertSupplierRequest body) =>
            Write(ctx, id, async () => Found(await svc.UpdateSupplierAsync(id, supplierId, body, Actor(ctx)))));

        // ── Recepciones ──
        app.MapGet($"{b}/inventory-receipts", async (HttpContext ctx, InventoryUnitService svc, Guid id, int? take) =>
            !Owner(ctx, id) ? Results.Forbid() : Results.Ok(await svc.ListReceiptsAsync(id, take ?? 100)));

        app.MapGet($"{b}/inventory-receipts/{{receiptId:guid}}", async (HttpContext ctx, InventoryUnitService svc, Guid id, Guid receiptId) =>
            !Owner(ctx, id) ? Results.Forbid() : Found(await svc.GetReceiptAsync(id, receiptId)));

        app.MapPost($"{b}/inventory-receipts", (HttpContext ctx, InventoryUnitService svc, Guid id, CreateReceiptRequest body) =>
            Write(ctx, id, async () => Results.Ok(await svc.CreateReceiptAsync(id, body, Actor(ctx)))));

        app.MapPost($"{b}/inventory-receipts/{{receiptId:guid}}/void", (HttpContext ctx, InventoryUnitService svc, Guid id, Guid receiptId) =>
            Write(ctx, id, async () => Found(await svc.VoidReceiptAsync(id, receiptId, Actor(ctx)))));

        // ── Rastreo por producto, lotes y unidades ──
        app.MapPut($"{b}/inventory-items/{{itemId:guid}}/tracking", (HttpContext ctx, AppDbContext db, InventoryUnitService svc, Guid id, Guid itemId, TrackingRequest body) =>
            Write(ctx, id, async () =>
            {
                // Lotes y series van con el módulo Inventario (decidido 2026-12-29: plan Growth). Quitar el rastreo siempre se puede.
                if (body.Mode?.Trim().ToLowerInvariant() is not "none")
                {
                    var affiliate = await db.Affiliates.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id);
                    if (affiliate is null) return Results.NotFound();
                    if (!(await ModuleAccess.GetActiveModulesAsync(db, affiliate)).Contains("inventory"))
                        return Invalid("Los lotes y las series vienen con el módulo Inventario, que este espacio no tiene activo.");
                }
                return Found(await svc.SetTrackingAsync(id, itemId, body, Actor(ctx)));
            }));

        app.MapGet($"{b}/inventory-items/{{itemId:guid}}/lots", async (HttpContext ctx, InventoryUnitService svc, Guid id, Guid itemId) =>
            !Owner(ctx, id) ? Results.Forbid() : Found(await svc.ListLotsAsync(id, itemId)));

        app.MapGet($"{b}/inventory-items/{{itemId:guid}}/units", async (HttpContext ctx, InventoryUnitService svc, Guid id, Guid itemId) =>
            !Owner(ctx, id) ? Results.Forbid() : Found(await svc.ListUnitsAsync(id, itemId)));

        app.MapGet($"{b}/inventory-lots/expiring", async (HttpContext ctx, InventoryUnitService svc, Guid id, int? days) =>
            !Owner(ctx, id) ? Results.Forbid() : Results.Ok(await svc.ExpiringAsync(id, days ?? 60)));

        app.MapPatch($"{b}/inventory-lots/{{lotId:guid}}", (HttpContext ctx, InventoryUnitService svc, Guid id, Guid lotId, UpdateLotRequest body) =>
            Write(ctx, id, async () => Found(await svc.UpdateLotAsync(id, lotId, body, Actor(ctx)))));

        app.MapPost($"{b}/inventory-lots/{{lotId:guid}}/adjust", (HttpContext ctx, InventoryUnitService svc, Guid id, Guid lotId, AdjustLotRequest body) =>
            Write(ctx, id, async () => Found(await svc.AdjustLotAsync(id, lotId, body))));

        app.MapGet($"{b}/inventory-lots/{{lotId:guid}}/trace", async (HttpContext ctx, InventoryUnitService svc, Guid id, Guid lotId) =>
            !Owner(ctx, id) ? Results.Forbid() : Found(await svc.TraceLotAsync(id, lotId)));

        app.MapGet($"{b}/inventory-lots/{{lotId:guid}}/trace.csv", async (HttpContext ctx, InventoryUnitService svc, Guid id, Guid lotId) =>
        {
            if (!Owner(ctx, id)) return Results.Forbid();
            var trace = await svc.TraceLotAsync(id, lotId);
            if (trace is null) return Results.NotFound();
            var bytes = System.Text.Encoding.UTF8.GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(InventoryUnitService.TraceCsv(trace))).ToArray();
            var safe = string.Concat(trace.Lot.LotNumber.Where(char.IsLetterOrDigit));
            return Results.File(bytes, "text/csv; charset=utf-8", $"lote-{(safe.Length > 0 ? safe : "trazabilidad")}.csv");
        });

        // ── Pedidos: series y devolución al cancelar ──
        app.MapPost($"{b}/orders/{{orderId:guid}}/serials", (HttpContext ctx, InventoryUnitService svc, Guid id, Guid orderId, SwapSerialsRequest body) =>
            Write(ctx, id, async () => Found(await svc.SwapSerialsAsync(id, orderId, body))));

        app.MapPost($"{b}/orders/{{orderId:guid}}/return-stock", (HttpContext ctx, InventoryUnitService svc, Guid id, Guid orderId) =>
            Write(ctx, id, async () => await svc.ReturnOrderStockAsync(id, orderId) is int n ? Results.Ok(new { returnedMovements = n }) : Results.NotFound()));

        // Carga de existencia por CSV (lote, vencimiento, serie): Preview=true valida sin escribir; false crea UNA recepción.
        app.MapPost($"{b}/inventory-receipts/import", (HttpContext ctx, AppDbContext db, ReceiptCsvImport import, Guid id, ImportReceiptCsvRequest body) =>
            Write(ctx, id, async () =>
            {
                var affiliate = await db.Affiliates.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id);
                if (affiliate is null) return Results.NotFound();
                if (!(await ModuleAccess.GetActiveModulesAsync(db, affiliate)).Contains("inventory"))
                    return Invalid("Los lotes y las series vienen con el módulo Inventario, que este espacio no tiene activo.");
                if (body.CsvContent is null || body.CsvContent.Length > 2_000_000) return Invalid("El archivo está vacío o pasa de 2 MB.");
                return Found(await import.RunAsync(id, body, Actor(ctx)));
            }));

        // ── Ajustes del negocio ──
        app.MapGet($"{b}/inventory-settings", async (HttpContext ctx, InventoryUnitService svc, Guid id) =>
            !Owner(ctx, id) ? Results.Forbid() : Found(await svc.GetSettingsAsync(id)));

        app.MapPut($"{b}/inventory-settings", (HttpContext ctx, InventoryUnitService svc, Guid id, InventorySettingsDto body) =>
            Write(ctx, id, async () => Found(await svc.SaveSettingsAsync(id, body))));
    }

    private static async Task<IResult> Write(HttpContext ctx, Guid id, Func<Task<IResult>> action)
    {
        if (!Owner(ctx, id) || Staff(ctx)) return Results.Forbid();
        try { return await action(); }
        catch (InventoryRuleException ex) { return Invalid(ex.Message); }
        catch (DbUpdateException) { return Invalid("No se pudo guardar: revisa que el lote o la serie no estén repetidos y vuelve a intentar."); }
    }

    private static IResult Found(object? value) => value is null ? Results.NotFound() : Results.Ok(value);
    private static string? Actor(HttpContext ctx) => ctx.User.FindFirst("sub")?.Value;
    private static bool Owner(HttpContext ctx, Guid id) => ctx.User.FindFirst("active_affiliate_id")?.Value == id.ToString();
    private static bool Staff(HttpContext ctx) => ctx.User.FindFirst("role")?.Value == "Staff";
    private static IResult Invalid(string message) => Results.BadRequest(new { error = new { code = "INVALID_INPUT", message } });
}
