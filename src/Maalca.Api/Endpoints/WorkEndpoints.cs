using Maalca.Application.Common;
using Maalca.Application.Common.DTOs;
using Maalca.Application.Common.Interfaces;
using Maalca.Application.Creator;
using Maalca.Application.Services;

namespace Maalca.Api.Endpoints;

/// <summary>
/// Espacio de autor (BusinessType.Creator): obras y capítulos. Fuera de Program.cs a propósito;
/// Program.cs solo llama a AddWorkServices y MapWorkEndpoints. Ver Work.cs para la regla de lectura.
/// </summary>
public static class WorkEndpoints
{
    public static void AddWorkServices(IServiceCollection services)
    {
        services.AddScoped<IWorkService, WorkService>();
        // Traducción de obras: el panel pide borradores, el worker los hace (WorkTranslationService).
        services.AddScoped<IWorkTranslationService, WorkTranslationService>();
        services.AddHostedService<Maalca.Api.Workers.WorkTranslationWorker>();
        // Sello editorial (contratos autor ↔ sello) y exportación de libros (EPUB).
        services.AddScoped<IImprintService, ImprintService>();
        services.AddScoped<IImprintContractService, ImprintContractService>();
        services.AddScoped<ITranslationReviewService, TranslationReviewService>();
        services.AddScoped<IWorkExportService, WorkExportService>();
        services.AddScoped<ILiteraryService, LiteraryService>();
        // Venta directa de obras (EPUB): checkout en la cuenta Connect de quien vende y descarga firmada.
        services.AddSingleton<Maalca.Application.Creator.SignedIdTokens>();
        services.AddScoped<IWorkSalesService, Maalca.Application.Creator.WorkSalesService>();
        services.AddScoped<Maalca.Application.Creator.IWorkSplitService, Maalca.Application.Creator.WorkSplitService>();
        services.AddScoped<IRoyaltyService, Maalca.Application.Creator.RoyaltyService>();
        services.AddScoped<IWorkMetadataService, Maalca.Application.Creator.WorkMetadataService>();
        services.AddHttpClient(WorkExportService.HttpClientName, c =>
        {
            c.Timeout = TimeSpan.FromSeconds(20);
            c.DefaultRequestHeaders.UserAgent.ParseAdd("MaalCa-Export/1.0");
        });
    }

    public static void MapWorkEndpoints(WebApplication app)
    {
        // ── Dashboard del dueño (/space/[slug]/works) ─────────────────────────────
        // Leer: cualquier usuario del negocio activo. Escribir: dueño/gerente (Staff no).

        app.MapGet("/api/affiliates/{id:guid}/works", async (HttpContext ctx, IWorkService svc, Guid id) =>
        {
            if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
            return Results.Ok(await svc.GetAsync(id));
        }).RequireAuthorization();

        app.MapGet("/api/affiliates/{id:guid}/works/{workId:guid}", async (HttpContext ctx, IWorkService svc, Guid id, Guid workId) =>
        {
            if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
            var result = await svc.GetDetailAsync(id, workId);
            return result is null ? Results.NotFound() : Results.Ok(result);
        }).RequireAuthorization();

        app.MapPost("/api/affiliates/{id:guid}/works", async (HttpContext ctx, IWorkService svc, Guid id, UpsertWorkRequest request) =>
        {
            if (!CanWrite(ctx, id)) return Results.Forbid();
            return await Guard(async () =>
            {
                var result = await svc.CreateAsync(id, request);
                return Results.Created($"/api/affiliates/{id}/works/{result.Id}", result);
            });
        }).RequireAuthorization();

        app.MapPut("/api/affiliates/{id:guid}/works/{workId:guid}", async (HttpContext ctx, IWorkService svc, Guid id, Guid workId, UpsertWorkRequest request) =>
        {
            if (!CanWrite(ctx, id)) return Results.Forbid();
            return await Guard(async () =>
            {
                var result = await svc.UpdateAsync(id, workId, request);
                return result is null ? Results.NotFound() : Results.Ok(result);
            });
        }).RequireAuthorization();

        app.MapDelete("/api/affiliates/{id:guid}/works/{workId:guid}", async (HttpContext ctx, IWorkService svc, Guid id, Guid workId) =>
        {
            if (!CanWrite(ctx, id)) return Results.Forbid();
            return await svc.DeleteAsync(id, workId) ? Results.NoContent() : Results.NotFound();
        }).RequireAuthorization();

        app.MapGet("/api/affiliates/{id:guid}/works/{workId:guid}/chapters/{chapterId:guid}", async (HttpContext ctx, IWorkService svc, Guid id, Guid workId, Guid chapterId) =>
        {
            if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
            var result = await svc.GetChapterAsync(id, workId, chapterId);
            return result is null ? Results.NotFound() : Results.Ok(result);
        }).RequireAuthorization();

        app.MapPost("/api/affiliates/{id:guid}/works/{workId:guid}/chapters", async (HttpContext ctx, IWorkService svc, Guid id, Guid workId, UpsertWorkChapterRequest request) =>
        {
            if (!CanWrite(ctx, id)) return Results.Forbid();
            return await Guard(async () =>
            {
                var result = await svc.CreateChapterAsync(id, workId, request);
                return result is null ? Results.NotFound() : Results.Created($"/api/affiliates/{id}/works/{workId}/chapters/{result.Id}", result);
            });
        }).RequireAuthorization();

        app.MapPut("/api/affiliates/{id:guid}/works/{workId:guid}/chapters/{chapterId:guid}", async (HttpContext ctx, IWorkService svc, Guid id, Guid workId, Guid chapterId, UpsertWorkChapterRequest request) =>
        {
            if (!CanWrite(ctx, id)) return Results.Forbid();
            return await Guard(async () =>
            {
                var result = await svc.UpdateChapterAsync(id, workId, chapterId, request);
                return result is null ? Results.NotFound() : Results.Ok(result);
            });
        }).RequireAuthorization();

        app.MapDelete("/api/affiliates/{id:guid}/works/{workId:guid}/chapters/{chapterId:guid}", async (HttpContext ctx, IWorkService svc, Guid id, Guid workId, Guid chapterId) =>
        {
            if (!CanWrite(ctx, id)) return Results.Forbid();
            return await svc.DeleteChapterAsync(id, workId, chapterId) ? Results.NoContent() : Results.NotFound();
        }).RequireAuthorization();

        app.MapPost("/api/affiliates/{id:guid}/works/{workId:guid}/chapters-import", async (HttpContext ctx, IWorkService svc, Guid id, Guid workId, ImportWorkChaptersRequest request) =>
        {
            if (!CanWrite(ctx, id)) return Results.Forbid();
            return await Guard(async () =>
            {
                var result = await svc.ImportChaptersAsync(id, workId, request);
                return result is null ? Results.NotFound() : Results.Ok(result);
            });
        }).RequireAuthorization();

        app.MapPut("/api/affiliates/{id:guid}/works/{workId:guid}/chapters-order", async (HttpContext ctx, IWorkService svc, Guid id, Guid workId, ReorderWorkChaptersRequest request) =>
        {
            if (!CanWrite(ctx, id)) return Results.Forbid();
            return await Guard(async () =>
            {
                var result = await svc.ReorderChaptersAsync(id, workId, request);
                return result is null ? Results.NotFound() : Results.Ok(result);
            });
        }).RequireAuthorization();

        // ── Traducción (WorkTranslationService) ───────────────────────────────────
        // Mismas reglas: leer cualquiera del negocio; pedir borradores, editar y publicar solo dueño/gerente.
        const string tr = "/api/affiliates/{id:guid}/works/{workId:guid}/translations/{lang}";

        app.MapGet(tr, async (HttpContext ctx, IWorkTranslationService svc, Guid id, Guid workId, string lang) =>
        {
            if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
            return await Guard(async () =>
            {
                var result = await svc.GetOverviewAsync(id, workId, lang);
                return result is null ? NotFound() : Results.Ok(result);
            });
        }).RequireAuthorization();

        app.MapPut(tr + "/settings", async (HttpContext ctx, IWorkTranslationService svc, Guid id, Guid workId, string lang, UpsertWorkTranslationSettingsRequest request) =>
        {
            if (!CanWrite(ctx, id)) return Results.Forbid();
            return await Guard(async () =>
            {
                var result = await svc.SaveSettingsAsync(id, workId, lang, request);
                return result is null ? NotFound() : Results.Ok(result);
            });
        }).RequireAuthorization();

        app.MapPost(tr + "/queue", async (HttpContext ctx, IWorkTranslationService svc, Guid id, Guid workId, string lang, QueueWorkTranslationRequest request) =>
        {
            if (!CanWrite(ctx, id)) return Results.Forbid();
            return await Guard(async () =>
            {
                var result = await svc.QueueAsync(id, workId, lang, request);
                return result is null ? NotFound() : Results.Ok(result);
            });
        }).RequireAuthorization();

        app.MapGet(tr + "/chapters/{chapterId:guid}", async (HttpContext ctx, IWorkTranslationService svc, Guid id, Guid workId, string lang, Guid chapterId) =>
        {
            if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
            return await Guard(async () =>
            {
                var result = await svc.GetChapterAsync(id, workId, lang, chapterId);
                return result is null ? NotFound() : Results.Ok(result);
            });
        }).RequireAuthorization();

        app.MapPut(tr + "/chapters/{chapterId:guid}", async (HttpContext ctx, IWorkTranslationService svc, Guid id, Guid workId, string lang, Guid chapterId, UpdateWorkChapterTranslationRequest request) =>
        {
            if (!CanWrite(ctx, id)) return Results.Forbid();
            return await Guard(async () =>
            {
                var result = await svc.UpdateChapterAsync(id, workId, lang, chapterId, request);
                return result is null ? NotFound() : Results.Ok(result);
            });
        }).RequireAuthorization();

        app.MapPost(tr + "/chapters/{chapterId:guid}/publish", async (HttpContext ctx, IWorkTranslationService svc, Guid id, Guid workId, string lang, Guid chapterId, PublishWorkChapterTranslationRequest request) =>
        {
            if (!CanWrite(ctx, id)) return Results.Forbid();
            return await Guard(async () =>
            {
                var result = await svc.SetPublishedAsync(id, workId, lang, chapterId, request.Published);
                return result is null ? NotFound() : Results.Ok(result);
            });
        }).RequireAuthorization();

        // ── Página pública del autor ──────────────────────────────────────────────
        // Borradores y capítulos cerrados nunca salen. Caché corta: la ventana gratis abre y cierra sola.

        // Con X-Reader-Token (sesión del club) la respuesta depende del lector: nunca se cachea en público.

        // ── Exportar (autor dueño o sello con el que sale la obra) ──────────────────
        app.MapGet("/api/affiliates/{id:guid}/works/{workId:guid}/export/preflight", async (HttpContext ctx, IWorkExportService svc, Guid id, Guid workId, string? lang, CancellationToken ct) =>
        {
            if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
            var result = await svc.PreflightAsync(id, workId, lang, ct);
            return result is null ? NotFound() : Results.Ok(result);
        }).RequireAuthorization();

        app.MapGet("/api/affiliates/{id:guid}/works/{workId:guid}/export/epub", async (HttpContext ctx, IWorkExportService svc, Guid id, Guid workId, string? lang, CancellationToken ct) =>
        {
            if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
            return await Guard(async () =>
            {
                var file = await svc.BuildEpubAsync(id, workId, lang, ct);
                if (file is null) return NotFound();
                ctx.Response.Headers.CacheControl = "no-store";
                return Results.File(file.Bytes, file.ContentType, file.FileName);
            });
        }).RequireAuthorization();

        // ── Metadatos de tienda (autor o sello de la obra) ──────────────────────────
        app.MapGet("/api/affiliates/{id:guid}/works/{workId:guid}/metadata", async (HttpContext ctx, IWorkMetadataService svc, Guid id, Guid workId) =>
        {
            if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
            var r = await svc.GetAsync(id, workId);
            return r is null ? NotFound() : Results.Ok(r);
        }).RequireAuthorization();

        app.MapPut("/api/affiliates/{id:guid}/works/{workId:guid}/metadata", async (HttpContext ctx, IWorkMetadataService svc, Guid id, Guid workId, UpdateWorkMetadataRequest request) =>
        {
            if (!CanWrite(ctx, id)) return Results.Forbid();
            return await SaleGuard(async () =>
            {
                var r = await svc.UpdateAsync(id, workId, request);
                return r is null ? NotFound() : Results.Ok(r);
            });
        }).RequireAuthorization();

        app.MapPost("/api/affiliates/{id:guid}/works/{workId:guid}/metadata/suggest", async (HttpContext ctx, IWorkMetadataService svc, Guid id, Guid workId, CancellationToken ct) =>
        {
            if (!CanWrite(ctx, id)) return Results.Forbid();
            return await SaleGuard(async () =>
            {
                var r = await svc.SuggestAsync(id, workId, ct);
                return r is null ? NotFound() : Results.Ok(r);
            });
        }).RequireAuthorization();

        // ── Venta directa (EPUB) ────────────────────────────────────────────────────
        // Ver: autor o sello. Cambiar el precio: solo quien vende (el servicio lo decide) y no Staff.
        app.MapGet("/api/affiliates/{id:guid}/works/{workId:guid}/direct-sale", async (HttpContext ctx, IWorkSalesService svc, Guid id, Guid workId, CancellationToken ct) =>
        {
            if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
            var result = await svc.GetSettingsAsync(id, workId, ct);
            return result is null ? NotFound() : Results.Ok(result);
        }).RequireAuthorization();

        app.MapPut("/api/affiliates/{id:guid}/works/{workId:guid}/direct-sale", async (HttpContext ctx, IWorkSalesService svc, Guid id, Guid workId, UpdateWorkDirectSaleRequest request, CancellationToken ct) =>
        {
            if (!CanWrite(ctx, id)) return Results.Forbid();
            return await SaleGuard(async () =>
            {
                var result = await svc.UpdateSettingsAsync(id, workId, request, ct);
                return result is null ? NotFound() : Results.Ok(result);
            });
        }).RequireAuthorization();

        app.MapGet("/api/affiliates/{id:guid}/works/purchases", async (HttpContext ctx, IWorkSalesService svc, Guid id, Guid? workId) =>
        {
            if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
            return Results.Ok(await svc.ListPurchasesAsync(id, workId));
        }).RequireAuthorization();

        app.MapPost("/api/affiliates/{id:guid}/works/purchases/{purchaseId:guid}/resend", async (HttpContext ctx, IWorkSalesService svc, Guid id, Guid purchaseId) =>
        {
            if (!CanWrite(ctx, id)) return Results.Forbid();
            return await svc.ResendAsync(id, purchaseId)
                ? Results.Ok(new { sent = true })
                : Results.Json(new { error = new { code = "NOT_SENT", message = "No se pudo reenviar (compra no pagada o correo sin configurar)." } }, statusCode: 409);
        }).RequireAuthorization();

        app.MapPost("/api/affiliates/{id:guid}/works/purchases/{purchaseId:guid}/refund", async (HttpContext ctx, IWorkSalesService svc, Guid id, Guid purchaseId, CancellationToken ct) =>
        {
            if (!CanWrite(ctx, id)) return Results.Forbid();
            return await SaleGuard(async () => await svc.RefundAsync(id, purchaseId, ct) ? Results.Ok(new { refunded = true }) : NotFound());
        }).RequireAuthorization();

        // Público: comprar, volver de Stripe, ver la compra y descargar.
        app.MapPost("/api/public/affiliates/{slug}/works/{workSlug}/checkout", async (IWorkSalesService svc, string slug, string workSlug, CreateWorkCheckoutRequest request, CancellationToken ct) =>
            await SaleGuard(async () =>
            {
                var result = await svc.CreateCheckoutAsync(slug, workSlug, request, ct);
                return result is null ? NotFound() : Results.Ok(result);
            }));

        app.MapGet("/api/public/ebook-purchases/session/{sessionId}", async (HttpContext ctx, IWorkSalesService svc, string sessionId) =>
        {
            ctx.Response.Headers.CacheControl = "private, no-store";
            var result = await svc.GetBySessionAsync(sessionId);
            return result is null ? NotFound() : Results.Ok(result);
        });

        app.MapGet("/api/public/ebook-purchases/{token}", async (HttpContext ctx, IWorkSalesService svc, string token) =>
        {
            ctx.Response.Headers.CacheControl = "private, no-store";
            var result = await svc.GetByTokenAsync(token);
            return result is null ? NotFound() : Results.Ok(result);
        });

        app.MapGet("/api/public/ebook-purchases/{token}/epub", async (HttpContext ctx, IWorkSalesService svc, string token, string? lang, CancellationToken ct) =>
            await SaleGuard(async () =>
            {
                var file = await svc.DownloadAsync(token, lang, ct);
                if (file is null) return NotFound();
                ctx.Response.Headers.CacheControl = "private, no-store";
                return Results.File(file.Bytes, file.ContentType, file.FileName);
            }));

        // ── Sello editorial: lado del sello (el negocio activo es Publisher) ────────
        app.MapGet("/api/affiliates/{id:guid}/imprint/authors", async (HttpContext ctx, IImprintService svc, Guid id) =>
        {
            if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
            return await ImprintGuard(async () => Results.Ok(await svc.GetAuthorsAsync(id)));
        }).RequireAuthorization();

        app.MapPost("/api/affiliates/{id:guid}/imprint/authors", async (HttpContext ctx, IImprintService svc, Guid id, InviteImprintAuthorRequest request) =>
        {
            if (!CanWrite(ctx, id)) return Results.Forbid();
            return await ImprintGuard(async () =>
            {
                var result = await svc.InviteAsync(id, request);
                return Results.Created($"/api/affiliates/{id}/imprint/authors/{result.Id}", result);
            });
        }).RequireAuthorization();

        app.MapPut("/api/affiliates/{id:guid}/imprint/authors/{contractId:guid}", async (HttpContext ctx, IImprintService svc, Guid id, Guid contractId, UpdateImprintContractRequest request) =>
        {
            if (!CanWrite(ctx, id)) return Results.Forbid();
            return await ImprintGuard(async () =>
            {
                var result = await svc.UpdateTermsAsync(id, contractId, request);
                return result is null ? NotFound() : Results.Ok(result);
            });
        }).RequireAuthorization();

        app.MapPost("/api/affiliates/{id:guid}/imprint/authors/{contractId:guid}/end", async (HttpContext ctx, IImprintService svc, Guid id, Guid contractId) =>
        {
            if (!CanWrite(ctx, id)) return Results.Forbid();
            return await ImprintGuard(async () =>
            {
                var result = await svc.EndAsync(id, contractId);
                return result is null ? NotFound() : Results.Ok(result);
            });
        }).RequireAuthorization();

        // Invitación por correo (autor sin espacio todavía).
        app.MapGet("/api/affiliates/{id:guid}/imprint/invitations", async (HttpContext ctx, IImprintService svc, Guid id) =>
        {
            if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
            return await ImprintGuard(async () => Results.Ok(await svc.GetInvitationsAsync(id)));
        }).RequireAuthorization();

        app.MapPost("/api/affiliates/{id:guid}/imprint/invitations", async (HttpContext ctx, IImprintService svc, Guid id, InviteImprintByEmailRequest request) =>
        {
            if (!CanWrite(ctx, id)) return Results.Forbid();
            return await ImprintGuard(async () => Results.Ok(await svc.InviteByEmailAsync(id, request)));
        }).RequireAuthorization();

        app.MapPost("/api/affiliates/{id:guid}/imprint/invitations/{invitationId:guid}/resend", async (HttpContext ctx, IImprintService svc, Guid id, Guid invitationId) =>
        {
            if (!CanWrite(ctx, id)) return Results.Forbid();
            return await ImprintGuard(async () =>
            {
                var result = await svc.ResendInvitationAsync(id, invitationId);
                return result is null ? NotFound() : Results.Ok(result);
            });
        }).RequireAuthorization();

        app.MapPost("/api/affiliates/{id:guid}/imprint/invitations/{invitationId:guid}/revoke", async (HttpContext ctx, IImprintService svc, Guid id, Guid invitationId) =>
        {
            if (!CanWrite(ctx, id)) return Results.Forbid();
            return await ImprintGuard(async () => await svc.RevokeInvitationAsync(id, invitationId) ? Results.NoContent() : NotFound());
        }).RequireAuthorization();

        // ── Ventas por canal y regalías (lado del sello) ────────────────────────────
        app.MapGet("/api/affiliates/{id:guid}/imprint/royalties/works", async (HttpContext ctx, IRoyaltyService svc, Guid id) =>
        {
            if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
            return await ImprintGuard(async () => Results.Ok(await svc.GetWorkOptionsAsync(id)));
        }).RequireAuthorization();

        app.MapGet("/api/affiliates/{id:guid}/imprint/royalties/sales", async (HttpContext ctx, IRoyaltyService svc, Guid id, string? from, string? to) =>
        {
            if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
            return await ImprintGuard(async () => Results.Ok(await svc.GetSalesAsync(id, from, to)));
        }).RequireAuthorization();

        app.MapPost("/api/affiliates/{id:guid}/imprint/royalties/sales", async (HttpContext ctx, IRoyaltyService svc, Guid id, UpsertWorkSaleRequest request) =>
        {
            if (!CanWrite(ctx, id)) return Results.Forbid();
            return await ImprintGuard(async () => Results.Ok(await svc.AddSaleAsync(id, request)));
        }).RequireAuthorization();

        app.MapDelete("/api/affiliates/{id:guid}/imprint/royalties/sales/{saleId:guid}", async (HttpContext ctx, IRoyaltyService svc, Guid id, Guid saleId) =>
        {
            if (!CanWrite(ctx, id)) return Results.Forbid();
            return await svc.DeleteSaleAsync(id, saleId) ? Results.NoContent() : NotFound();
        }).RequireAuthorization();

        app.MapPost("/api/affiliates/{id:guid}/imprint/royalties/import", async (HttpContext ctx, IRoyaltyService svc, Guid id, ImportWorkSalesRequest request) =>
        {
            if (!CanWrite(ctx, id)) return Results.Forbid();
            return await ImprintGuard(async () => Results.Ok(await svc.ImportSalesAsync(id, request)));
        }).RequireAuthorization();

        app.MapDelete("/api/affiliates/{id:guid}/imprint/royalties/import/{batchId:guid}", async (HttpContext ctx, IRoyaltyService svc, Guid id, Guid batchId) =>
        {
            if (!CanWrite(ctx, id)) return Results.Forbid();
            return Results.Ok(new { deleted = await svc.DeleteImportAsync(id, batchId) });
        }).RequireAuthorization();

        app.MapGet("/api/affiliates/{id:guid}/imprint/royalties/statements", async (HttpContext ctx, IRoyaltyService svc, Guid id, string? from, string? to) =>
        {
            if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
            return await ImprintGuard(async () => Results.Ok(await svc.GetStatementsAsync(id, from, to)));
        }).RequireAuthorization();

        app.MapPost("/api/affiliates/{id:guid}/imprint/royalties/payments", async (HttpContext ctx, IRoyaltyService svc, Guid id, CreateRoyaltyPaymentRequest request) =>
        {
            if (!CanWrite(ctx, id)) return Results.Forbid();
            return await ImprintGuard(async () => Results.Ok(await svc.AddPaymentAsync(id, request)));
        }).RequireAuthorization();

        app.MapDelete("/api/affiliates/{id:guid}/imprint/royalties/payments/{paymentId:guid}", async (HttpContext ctx, IRoyaltyService svc, Guid id, Guid paymentId) =>
        {
            if (!CanWrite(ctx, id)) return Results.Forbid();
            return await svc.DeletePaymentAsync(id, paymentId) ? Results.NoContent() : NotFound();
        }).RequireAuthorization();

        // Público: lo que ve quien abre el enlace del correo.
        // ── Contrato de edición (plantilla del sello, documento, firma del autor) ──────
        app.MapGet("/api/affiliates/{id:guid}/imprint/contract-template", async (HttpContext ctx, IImprintContractService svc, Guid id) =>
        {
            if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
            return await ImprintGuard(async () => Results.Ok(await svc.GetTemplateAsync(id)));
        }).RequireAuthorization();

        app.MapPut("/api/affiliates/{id:guid}/imprint/contract-template", async (HttpContext ctx, IImprintContractService svc, Guid id, SaveImprintContractTemplateRequest request) =>
        {
            if (!CanWrite(ctx, id)) return Results.Forbid();
            return await ImprintGuard(async () => Results.Ok(await svc.SaveTemplateAsync(id, request)));
        }).RequireAuthorization();

        app.MapDelete("/api/affiliates/{id:guid}/imprint/contract-template", async (HttpContext ctx, IImprintContractService svc, Guid id) =>
        {
            if (!CanWrite(ctx, id)) return Results.Forbid();
            return await ImprintGuard(async () => Results.Ok(await svc.ResetTemplateAsync(id)));
        }).RequireAuthorization();

        app.MapGet("/api/affiliates/{id:guid}/imprint/authors/{contractId:guid}/document", async (HttpContext ctx, IImprintContractService svc, Guid id, Guid contractId, string? lang) =>
        {
            if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
            ctx.Response.Headers.CacheControl = "private, no-store";
            var result = await svc.GetForImprintAsync(id, contractId, lang);
            return result is null ? NotFound() : Results.Ok(result);
        }).RequireAuthorization();

        app.MapGet("/api/affiliates/{id:guid}/imprint-contracts/{contractId:guid}/document", async (HttpContext ctx, IImprintContractService svc, Guid id, Guid contractId, string? lang) =>
        {
            if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
            ctx.Response.Headers.CacheControl = "private, no-store";
            var result = await svc.GetForAuthorAsync(id, contractId, lang);
            return result is null ? NotFound() : Results.Ok(result);
        }).RequireAuthorization();

        app.MapPost("/api/affiliates/{id:guid}/imprint-contracts/{contractId:guid}/sign", async (HttpContext ctx, IImprintContractService svc, Guid id, Guid contractId, SignImprintContractRequest request) =>
        {
            if (!CanWrite(ctx, id)) return Results.Forbid();
            var ip = ctx.Request.Headers["X-Forwarded-For"].FirstOrDefault()?.Split(',')[0].Trim()
                     ?? ctx.Connection.RemoteIpAddress?.ToString();
            var ua = ctx.Request.Headers["X-Client-User-Agent"].FirstOrDefault() ?? ctx.Request.Headers.UserAgent.ToString();
            return await Guard(async () =>
            {
                var result = await svc.SignAsync(id, contractId, request, ctx.User.FindFirst("email")?.Value, ctx.User.FindFirst("sub")?.Value, ip, ua);
                return result is null ? NotFound() : Results.Ok(result);
            });
        }).RequireAuthorization();

        // ── Revisión humana de traducción: panel del autor ─────────────────────────
        const string rv = "/api/affiliates/{id:guid}/works/{workId:guid}/translations/{lang}/reviewers";
        app.MapGet(rv, async (HttpContext ctx, ITranslationReviewService svc, Guid id, Guid workId, string lang) =>
        {
            if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
            return await Guard(async () =>
            {
                var r = await svc.GetPanelAsync(id, workId, lang);
                return r is null ? NotFound() : Results.Ok(r);
            });
        }).RequireAuthorization();

        app.MapPost(rv, async (HttpContext ctx, ITranslationReviewService svc, Guid id, Guid workId, string lang, AssignTranslationReviewerRequest request) =>
        {
            if (!CanWrite(ctx, id)) return Results.Forbid();
            return await SaleGuard(async () =>
            {
                var r = await svc.AssignAsync(id, workId, lang, request);
                return r is null ? NotFound() : Results.Ok(r);
            });
        }).RequireAuthorization();

        app.MapPost(rv + "/{reviewerId:guid}/resend", async (HttpContext ctx, ITranslationReviewService svc, Guid id, Guid workId, string lang, Guid reviewerId) =>
        {
            if (!CanWrite(ctx, id)) return Results.Forbid();
            return await SaleGuard(async () =>
            {
                var r = await svc.ResendAsync(id, workId, lang, reviewerId);
                return r is null ? NotFound() : Results.Ok(r);
            });
        }).RequireAuthorization();

        app.MapPost(rv + "/{reviewerId:guid}/revoke", async (HttpContext ctx, ITranslationReviewService svc, Guid id, Guid workId, string lang, Guid reviewerId) =>
        {
            if (!CanWrite(ctx, id)) return Results.Forbid();
            return await Guard(async () =>
            {
                var r = await svc.RevokeAsync(id, workId, lang, reviewerId);
                return r is null ? NotFound() : Results.Ok(r);
            });
        }).RequireAuthorization();

        // ── Revisión humana de traducción: la revisora, con su enlace firmado ──────
        app.MapGet("/api/public/translation-review/{token}", async (HttpContext ctx, ITranslationReviewService svc, string token) =>
        {
            ctx.Response.Headers.CacheControl = "private, no-store";
            var r = await svc.GetPublicAsync(token);
            return r is null ? NotFound() : Results.Ok(r);
        });

        app.MapGet("/api/public/translation-review/{token}/chapters/{chapterId:guid}", async (HttpContext ctx, ITranslationReviewService svc, string token, Guid chapterId) =>
        {
            ctx.Response.Headers.CacheControl = "private, no-store";
            var r = await svc.GetPublicChapterAsync(token, chapterId);
            return r is null ? NotFound() : Results.Ok(r);
        });

        app.MapPut("/api/public/translation-review/{token}/chapters/{chapterId:guid}", async (ITranslationReviewService svc, string token, Guid chapterId, SaveReviewChapterRequest request) =>
            await Guard(async () =>
            {
                var r = await svc.SavePublicChapterAsync(token, chapterId, request);
                return r is null ? NotFound() : Results.Ok(r);
            }));

        app.MapPost("/api/public/translation-review/{token}/chapters/{chapterId:guid}/validate", async (ITranslationReviewService svc, string token, Guid chapterId, ValidateReviewChapterRequest request) =>
            await Guard(async () =>
            {
                var r = await svc.ValidatePublicChapterAsync(token, chapterId, request.Validated);
                return r is null ? NotFound() : Results.Ok(r);
            }));

        app.MapGet("/api/public/imprint-invitations/{token}", async (HttpContext ctx, IImprintService svc, string token) =>
        {
            ctx.Response.Headers.CacheControl = "private, no-store";
            var result = await svc.GetPublicInvitationAsync(token);
            return result is null ? NotFound() : Results.Ok(result);
        });

        app.MapGet("/api/affiliates/{id:guid}/imprint/works", async (HttpContext ctx, IImprintService svc, Guid id) =>
        {
            if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
            return await ImprintGuard(async () => Results.Ok(await svc.GetWorksAsync(id)));
        }).RequireAuthorization();

        // ── Sello editorial: lado del autor ─────────────────────────────────────────
        app.MapGet("/api/affiliates/{id:guid}/imprint-contracts", async (HttpContext ctx, IImprintService svc, Guid id) =>
        {
            if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
            return Results.Ok(await svc.GetMyContractsAsync(id));
        }).RequireAuthorization();

        // El autor ve sus estados de cuenta con cada sello (solo lectura).
        // El autor: lo que le llegó al momento por ventas directas de sus obras en un sello (reparto al momento).
        app.MapGet("/api/affiliates/{id:guid}/imprint-contracts/direct-shares", async (HttpContext ctx, Maalca.Application.Creator.IWorkSplitService svc, Guid id, CancellationToken ct) =>
        {
            if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
            return Results.Ok(await svc.ListForAuthorAsync(id, ct));
        }).RequireAuthorization();

        app.MapGet("/api/affiliates/{id:guid}/imprint-contracts/royalties", async (HttpContext ctx, IRoyaltyService svc, Guid id, string? from, string? to) =>
        {
            if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
            return Results.Ok(await svc.GetAuthorStatementsAsync(id, from, to));
        }).RequireAuthorization();

        // El espacio de autor activo reclama una invitación por correo (enlace firmado): nace el contrato "invited".
        app.MapPost("/api/affiliates/{id:guid}/imprint-contracts/claim", async (HttpContext ctx, IImprintService svc, Guid id, ClaimImprintInvitationRequest request) =>
        {
            if (!CanWrite(ctx, id)) return Results.Forbid();
            return await ImprintGuard(async () => Results.Ok(await svc.ClaimInvitationAsync(id, request.Token)));
        }).RequireAuthorization();

        app.MapPost("/api/affiliates/{id:guid}/imprint-contracts/{contractId:guid}/respond", async (HttpContext ctx, IImprintService svc, Guid id, Guid contractId, RespondImprintContractRequest request) =>
        {
            if (!CanWrite(ctx, id)) return Results.Forbid();
            return await ImprintGuard(async () =>
            {
                var result = await svc.RespondAsync(id, contractId, request.Accept);
                return result is null ? NotFound() : Results.Ok(result);
            });
        }).RequireAuthorization();

        app.MapGet("/api/affiliates/{id:guid}/imprint-options", async (HttpContext ctx, IImprintService svc, Guid id) =>
        {
            if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
            return Results.Ok(await svc.GetOptionsAsync(id));
        }).RequireAuthorization();

        // ── Página literaria (autor o sello) y colecciones del sello ───────────────
        app.MapGet("/api/affiliates/{id:guid}/literary-profile", async (HttpContext ctx, ILiteraryService svc, Guid id) =>
        {
            if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
            return Results.Ok(await svc.GetProfileAsync(id));
        }).RequireAuthorization();

        app.MapPut("/api/affiliates/{id:guid}/literary-profile", async (HttpContext ctx, ILiteraryService svc, Guid id, UpsertLiteraryProfileRequest request) =>
        {
            if (!CanWrite(ctx, id)) return Results.Forbid();
            return await ImprintGuard(async () => Results.Ok(await svc.UpsertProfileAsync(id, request)));
        }).RequireAuthorization();

        app.MapGet("/api/affiliates/{id:guid}/imprint/collections", async (HttpContext ctx, ILiteraryService svc, Guid id) =>
        {
            if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
            return await ImprintGuard(async () => Results.Ok(await svc.GetCollectionsAsync(id)));
        }).RequireAuthorization();

        app.MapPost("/api/affiliates/{id:guid}/imprint/collections", async (HttpContext ctx, ILiteraryService svc, Guid id, UpsertImprintCollectionRequest request) =>
        {
            if (!CanWrite(ctx, id)) return Results.Forbid();
            return await ImprintGuard(async () =>
            {
                var result = await svc.CreateCollectionAsync(id, request);
                return Results.Created($"/api/affiliates/{id}/imprint/collections/{result.Id}", result);
            });
        }).RequireAuthorization();

        app.MapPut("/api/affiliates/{id:guid}/imprint/collections/{collectionId:guid}", async (HttpContext ctx, ILiteraryService svc, Guid id, Guid collectionId, UpsertImprintCollectionRequest request) =>
        {
            if (!CanWrite(ctx, id)) return Results.Forbid();
            return await ImprintGuard(async () =>
            {
                var result = await svc.UpdateCollectionAsync(id, collectionId, request);
                return result is null ? NotFound() : Results.Ok(result);
            });
        }).RequireAuthorization();

        app.MapDelete("/api/affiliates/{id:guid}/imprint/collections/{collectionId:guid}", async (HttpContext ctx, ILiteraryService svc, Guid id, Guid collectionId) =>
        {
            if (!CanWrite(ctx, id)) return Results.Forbid();
            return await ImprintGuard(async () => await svc.DeleteCollectionAsync(id, collectionId) ? Results.NoContent() : NotFound());
        }).RequireAuthorization();

        app.MapPut("/api/affiliates/{id:guid}/imprint/works/{workId:guid}/collection", async (HttpContext ctx, ILiteraryService svc, Guid id, Guid workId, SetWorkCollectionRequest request) =>
        {
            if (!CanWrite(ctx, id)) return Results.Forbid();
            return await ImprintGuard(async () => await svc.SetWorkCollectionAsync(id, workId, request.CollectionId) ? Results.NoContent() : NotFound());
        }).RequireAuthorization();

        // Público: foto, texto, fragmento; en un sello, manifiesto, colecciones y autores.
        app.MapGet("/api/public/affiliates/{slug}/literary", async (HttpContext ctx, ILiteraryService svc, string slug) =>
        {
            var result = await svc.GetPublicAsync(slug);
            if (result is null) return NotFound();
            ctx.Response.Headers.CacheControl = "public, max-age=60";
            return Results.Ok(result);
        }).AllowAnonymous();

        // Sitemap de la web: obras publicadas de autores publicados. Público y cacheable (solo slugs y fechas).
        app.MapGet("/api/public/sitemap/works", async (IWorkService svc, HttpResponse response) =>
        {
            response.Headers.CacheControl = "public, max-age=3600";
            return Results.Ok(await svc.GetSitemapAsync());
        }).AllowAnonymous();

        app.MapGet("/api/public/affiliates/{slug}/works", async (HttpContext ctx, IWorkService svc, IReaderClubService club, string slug) =>
        {
            var reader = await ReaderAsync(ctx, club, slug);
            var result = await svc.GetPublicAsync(slug, reader);
            if (result is null) return NotFound();
            Cache(ctx, reader);
            return Results.Ok(result);
        }).AllowAnonymous();

        // ?lang=en: títulos y texto traducidos donde haya traducción publicada; el resto, en español.
        app.MapGet("/api/public/affiliates/{slug}/works/{workSlug}", async (HttpContext ctx, IWorkService svc, IReaderClubService club, string slug, string workSlug, string? lang) =>
        {
            var reader = await ReaderAsync(ctx, club, slug);
            var result = await svc.GetPublicWorkAsync(slug, workSlug, reader, lang);
            if (result is null) return NotFound();
            Cache(ctx, reader);
            return Results.Ok(result);
        }).AllowAnonymous();

        app.MapGet("/api/public/affiliates/{slug}/works/{workSlug}/chapters/{number:int}", async (HttpContext ctx, IWorkService svc, IReaderClubService club, string slug, string workSlug, int number, string? lang) =>
        {
            var reader = await ReaderAsync(ctx, club, slug);
            var result = await svc.GetPublicChapterAsync(slug, workSlug, number, reader, lang);
            if (result is null) return NotFound();
            Cache(ctx, reader);
            return Results.Ok(result);
        }).AllowAnonymous();
    }

    internal static string? ReaderToken(HttpContext ctx)
        => ctx.Request.Headers.TryGetValue("X-Reader-Token", out var v) && !string.IsNullOrWhiteSpace(v) ? v.ToString() : null;

    private static async Task<ReaderContext?> ReaderAsync(HttpContext ctx, IReaderClubService club, string slug)
    {
        var token = ReaderToken(ctx);
        return token is null ? null : await club.ResolveAsync(slug, token);
    }

    private static void Cache(HttpContext ctx, ReaderContext? reader)
    {
        var personal = reader is not null || ReaderToken(ctx) is not null;
        ctx.Response.Headers.CacheControl = personal ? "private, no-store" : "public, max-age=60";
    }

    private static bool IsActiveAffiliate(HttpContext ctx, Guid id)
        => ctx.User.FindFirst("active_affiliate_id")?.Value == id.ToString();

    private static bool CanWrite(HttpContext ctx, Guid id)
        => IsActiveAffiliate(ctx, id) && ctx.User.FindFirst("role")?.Value != "Staff";

    private static IResult NotFound()
        => Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Not found" } });

    // Como Guard, y además: el negocio no es un sello → 403 con el motivo.
    private static async Task<IResult> ImprintGuard(Func<Task<IResult>> action)
    {
        try { return await Guard(action); }
        catch (InvalidOperationException ex) { return Results.Json(new { error = new { code = "NOT_AN_IMPRINT", message = ex.Message } }, statusCode: 403); }
    }

    private static async Task<IResult> SaleGuard(Func<Task<IResult>> action)
    {
        try { return await action(); }
        catch (ArgumentException ex) { return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } }); }
        catch (InvalidOperationException ex) { return Results.Conflict(new { error = new { code = "CONFLICT", message = ex.Message } }); }
    }

    private static async Task<IResult> Guard(Func<Task<IResult>> action)
    {
        try { return await action(); }
        catch (ArgumentException ex) { return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } }); }
        catch (WorkConflictException ex) { return Results.Conflict(new { error = new { code = "STALE_WORK", message = ex.Message, currentRevision = ex.CurrentRevision } }); }
    }
}
