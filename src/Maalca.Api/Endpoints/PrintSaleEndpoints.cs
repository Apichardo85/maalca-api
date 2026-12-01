using Maalca.Application.Common.DTOs;
using Maalca.Application.Common.Interfaces;
using Maalca.Application.Creator;
using Maalca.Domain.Entities;

namespace Maalca.Api.Endpoints;

/// <summary>
/// Venta impresa directa con Lulu (Creator/PrintSales.cs): edición impresa en el panel (autor o sello; solo quien
/// vende cambia), cotización y pago públicos, avisos de Lulu y estado de la conexión en /ops.
/// </summary>
public static class PrintSaleEndpoints
{
    public static void AddPrintSaleServices(IServiceCollection services)
    {
        services.AddSingleton<LuluClient>();
        services.AddScoped<IPrintSalesService, PrintSalesService>();
    }

    public static void MapPrintSaleEndpoints(WebApplication app)
    {
        // ── Panel ──
        app.MapGet("/api/affiliates/{id:guid}/works/{workId:guid}/print-edition", async (HttpContext ctx, IPrintSalesService svc, Guid id, Guid workId, CancellationToken ct) =>
        {
            if (!Active(ctx, id)) return Results.Forbid();
            return await Guard(async () =>
            {
                var r = await svc.GetEditionAsync(id, workId, ct);
                return r is null ? NotFound() : Results.Ok(r);
            });
        }).RequireAuthorization();

        app.MapPut("/api/affiliates/{id:guid}/works/{workId:guid}/print-edition", async (HttpContext ctx, IPrintSalesService svc, Guid id, Guid workId, UpdatePrintEditionRequest request, CancellationToken ct) =>
        {
            if (!Writer(ctx, id)) return Results.Forbid();
            return await Guard(async () =>
            {
                var r = await svc.UpdateEditionAsync(id, workId, request, ct);
                return r is null ? NotFound() : Results.Ok(r);
            });
        }).RequireAuthorization();

        // Ruta donde la web sube el PDF (subida firmada directa al almacenamiento privado).
        app.MapPost("/api/affiliates/{id:guid}/works/{workId:guid}/print-edition/file-path", async (HttpContext ctx, IPrintSalesService svc, Guid id, Guid workId, PrintFilePathRequest request) =>
        {
            if (!Writer(ctx, id)) return Results.Forbid();
            var path = await svc.FilePathForAsync(id, workId, request.Kind);
            return path is null ? Results.Forbid() : Results.Ok(new { path });
        }).RequireAuthorization();

        app.MapPost("/api/affiliates/{id:guid}/works/purchases/{purchaseId:guid}/fulfill", async (HttpContext ctx, IPrintSalesService svc, Guid id, Guid purchaseId) =>
        {
            if (!Writer(ctx, id)) return Results.Forbid();
            return await svc.RetryFulfillAsync(id, purchaseId)
                ? Results.Ok(new { sent = true })
                : Results.Json(new { error = new { code = "NOT_SENT", message = "No se pudo mandar a imprimir. Revisa el error de la compra." } }, statusCode: 409);
        }).RequireAuthorization();

        // ── Público ──
        app.MapPost("/api/public/affiliates/{slug}/works/{workSlug}/print-quote", async (IPrintSalesService svc, string slug, string workSlug, PrintQuoteRequest request, CancellationToken ct) =>
            await Guard(async () =>
            {
                var r = await svc.QuoteAsync(slug, workSlug, request, ct);
                return r is null ? NotFound() : Results.Ok(r);
            }));

        app.MapPost("/api/public/affiliates/{slug}/works/{workSlug}/print-checkout", async (IPrintSalesService svc, string slug, string workSlug, PrintCheckoutRequest request, CancellationToken ct) =>
            await Guard(async () =>
            {
                var r = await svc.CreateCheckoutAsync(slug, workSlug, request, ct);
                return r is null ? NotFound() : Results.Ok(r);
            }));

        // ── Avisos de Lulu (PRINT_JOB_STATUS_CHANGED), firmados con el secreto de la API ──
        app.MapPost("/api/webhooks/lulu", async (HttpContext ctx, IPrintSalesService svc) =>
        {
            using var reader = new StreamReader(ctx.Request.Body);
            var raw = await reader.ReadToEndAsync();
            if (!LuluClient.VerifySignature(raw, ctx.Request.Headers["Lulu-HMAC-SHA256"].FirstOrDefault()))
                return Results.Unauthorized();
            await svc.ApplyLuluUpdateAsync(raw);
            return Results.Ok();
        });

        // ── /ops: estado de la conexión y registro del aviso ──
        app.MapGet("/api/ops/lulu", async (HttpContext ctx, IPrintSalesService svc, CancellationToken ct) =>
        {
            if (ctx.User.FindFirst("platform_admin")?.Value != "true") return Results.Forbid();
            return Results.Ok(await svc.GetLuluStatusAsync(ct));
        }).RequireAuthorization();

        app.MapPost("/api/ops/lulu/webhook", async (HttpContext ctx, IPrintSalesService svc, CancellationToken ct) =>
        {
            if (ctx.User.FindFirst("platform_admin")?.Value != "true") return Results.Forbid();
            if (ctx.User.FindFirst("platform_role")?.Value != nameof(PlatformAdminRole.Owner)) return Results.Forbid();
            var url = $"https://{ctx.Request.Host}/api/webhooks/lulu";
            try
            {
                return Results.Ok(await svc.RegisterWebhookAsync(url, ct));
            }
            catch (LuluException ex)
            {
                return Results.BadRequest(new { error = new { code = "LULU", message = ex.Message } });
            }
        }).RequireAuthorization();
    }

    private static bool Active(HttpContext ctx, Guid id) =>
        ctx.User.FindFirst("active_affiliate_id")?.Value == id.ToString();

    // Igual que CanWrite de WorkEndpoints: el negocio activo y no Staff.
    private static bool Writer(HttpContext ctx, Guid id) =>
        Active(ctx, id) && !string.Equals(ctx.User.FindFirst("role")?.Value, "Staff", StringComparison.OrdinalIgnoreCase);

    private static IResult NotFound() => Results.NotFound(new { error = new { code = "NOT_FOUND", message = "No encontrado" } });

    private static async Task<IResult> Guard(Func<Task<IResult>> action)
    {
        try { return await action(); }
        catch (ArgumentException ex) { return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } }); }
        catch (InvalidOperationException ex) { return Results.Conflict(new { error = new { code = "CONFLICT", message = ex.Message } }); }
        catch (LuluException ex) { return Results.Json(new { error = new { code = "LULU", message = ex.Message } }, statusCode: 502); }
    }
}

public record PrintFilePathRequest(string Kind);
