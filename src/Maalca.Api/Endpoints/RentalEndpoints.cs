using Maalca.Application.Common;
using Maalca.Application.Equipment;
using Maalca.Application.Inventory;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Api.Endpoints;

/// <summary>
/// Rentas de equipos (Equipos E4), con el módulo "equipment" activo. Dueño y gerente crean, terminan, anulan y facturan;
/// el personal solo lee. El técnico no llega aquí: su perfil no incluye asset-rentals (ProfileAccessMiddleware).
/// </summary>
public static class RentalEndpoints
{
    public static void MapRentalEndpoints(WebApplication app)
    {
        const string b = "/api/affiliates/{id:guid}";

        app.MapGet($"{b}/asset-rentals", (HttpContext ctx, AppDbContext db, RentalService svc, Guid id, string? status, Guid? assetId, Guid? customerId) =>
            Guard(ctx, db, id, write: false, async () => Results.Ok(await svc.ListAsync(id, status, assetId, customerId))));

        app.MapGet($"{b}/asset-rentals/unbilled", (HttpContext ctx, AppDbContext db, RentalService svc, Guid id) =>
            Guard(ctx, db, id, write: false, async () => Results.Ok(await svc.UnbilledAsync(id))));

        app.MapGet($"{b}/asset-rentals/{{rentalId:guid}}", (HttpContext ctx, AppDbContext db, RentalService svc, Guid id, Guid rentalId) =>
            Guard(ctx, db, id, write: false, async () => Found(await svc.GetAsync(id, rentalId))));

        app.MapPost($"{b}/asset-rentals", (HttpContext ctx, AppDbContext db, RentalService svc, Guid id, CreateAssetRentalRequest body) =>
            Guard(ctx, db, id, write: true, async () => Results.Ok(await svc.CreateAsync(id, body, Actor(ctx)))));

        app.MapPost($"{b}/asset-rentals/{{rentalId:guid}}/end", (HttpContext ctx, AppDbContext db, RentalService svc, Guid id, Guid rentalId, EndAssetRentalRequest body) =>
            Guard(ctx, db, id, write: true, async () => Found(await svc.EndAsync(id, rentalId, body, Actor(ctx)))));

        app.MapPost($"{b}/asset-rentals/{{rentalId:guid}}/cancel", (HttpContext ctx, AppDbContext db, RentalService svc, Guid id, Guid rentalId) =>
            Guard(ctx, db, id, write: true, async () => Found(await svc.CancelAsync(id, rentalId, Actor(ctx)))));

        app.MapPost($"{b}/asset-rentals/bill", (HttpContext ctx, AppDbContext db, RentalService svc, Guid id, BillRentalsRequest body) =>
            Guard(ctx, db, id, write: true, async () =>
                Results.Ok(await svc.BillAsync(id, body, Actor(ctx), ctx.User.FindFirst("email")?.Value))));
    }

    private static async Task<IResult> Guard(HttpContext ctx, AppDbContext db, Guid id, bool write, Func<Task<IResult>> action)
    {
        if (!Owner(ctx, id) || (write && Staff(ctx))) return Results.Forbid();
        var affiliate = await db.Affiliates.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id);
        if (affiliate is null || !(await ModuleAccess.GetActiveModulesAsync(db, affiliate)).Contains("equipment"))
            return Invalid("Equipos es un módulo que este espacio no tiene activo.");
        try { return await action(); }
        catch (InventoryRuleException ex) { return Invalid(ex.Message); }
        catch (DbUpdateException) { return Invalid("No se pudo guardar: el equipo ya tiene una renta activa o ese periodo ya está facturado. Recarga y vuelve a intentar."); }
    }

    private static IResult Found(object? value) => value is null ? Results.NotFound() : Results.Ok(value);
    private static string? Actor(HttpContext ctx) => ctx.User.FindFirst("sub")?.Value;
    private static bool Owner(HttpContext ctx, Guid id) => ctx.User.FindFirst("active_affiliate_id")?.Value == id.ToString();
    private static bool Staff(HttpContext ctx) => ctx.User.FindFirst("role")?.Value == "Staff";
    private static IResult Invalid(string message) => Results.BadRequest(new { error = new { code = "INVALID_INPUT", message } });
}
