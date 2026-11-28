using Maalca.Application.Common.DTOs;
using Maalca.Application.Common.Interfaces;
using Maalca.Application.Services;
using Maalca.Domain.Entities;

namespace Maalca.Api.Endpoints;

/// <summary>
/// Helpdesk de soporte (ver Services/SupportService.cs).
/// - /api/affiliates/{id}/support/*: el negocio pide ayuda y conversa. Cualquier usuario del negocio activo.
/// - /api/ops/support/*: bandeja de MaalCa. Cualquier colaborador (Owner o Support); el catálogo, los topes
///   y aprobar que baje un peso son solo del Owner.
/// </summary>
public static class SupportEndpoints
{
    public static void AddSupportServices(IServiceCollection services)
    {
        services.AddScoped<ISupportService, SupportService>();
    }

    public static void MapSupportEndpoints(WebApplication app)
    {
        // ── Negocio ──
        var s = "/api/affiliates/{id:guid}/support";

        app.MapGet(s, (HttpContext ctx, ISupportService svc, Guid id) =>
            Space(ctx, id, () => svc.GetSpaceOverviewAsync(id))).RequireAuthorization();

        app.MapPost($"{s}/tickets", (HttpContext ctx, ISupportService svc, Guid id, CreateSupportTicketRequest body) =>
            Space(ctx, id, () => svc.CreateFromSpaceAsync(id, Sub(ctx)!, Email(ctx), body))).RequireAuthorization();

        app.MapGet($"{s}/tickets/{{ticketId:guid}}", (HttpContext ctx, ISupportService svc, Guid id, Guid ticketId) =>
            Space(ctx, id, () => svc.GetForAffiliateAsync(id, ticketId))).RequireAuthorization();

        app.MapPost($"{s}/tickets/{{ticketId:guid}}/messages", (HttpContext ctx, ISupportService svc, Guid id, Guid ticketId, SupportMessageRequest body) =>
            Space(ctx, id, () => svc.AddCustomerMessageAsync(id, ticketId, Sub(ctx)!, Email(ctx), body))).RequireAuthorization();

        app.MapPost($"{s}/tickets/{{ticketId:guid}}/cancel", (HttpContext ctx, ISupportService svc, Guid id, Guid ticketId) =>
            Space(ctx, id, () => svc.CancelFromSpaceAsync(id, ticketId, Sub(ctx)!, Email(ctx)))).RequireAuthorization();

        // ── MaalCa (/ops) ──
        var o = "/api/ops/support";

        app.MapGet($"{o}/tickets", (HttpContext ctx, ISupportService svc, string? status, bool? mine, Guid? affiliateId) =>
            Ops(ctx, () => svc.ListAsync(Sub(ctx)!, status, mine == true, affiliateId)));

        app.MapPost($"{o}/tickets", (HttpContext ctx, ISupportService svc, OpsCreateSupportTicketRequest body) =>
            Ops(ctx, () => svc.CreateFromOpsAsync(Sub(ctx)!, Email(ctx), body)));

        app.MapGet($"{o}/tickets/{{ticketId:guid}}", (HttpContext ctx, ISupportService svc, Guid ticketId) =>
            Ops(ctx, () => svc.GetAsync(ticketId)));

        app.MapPost($"{o}/tickets/{{ticketId:guid}}/messages", (HttpContext ctx, ISupportService svc, Guid ticketId, SupportMessageRequest body) =>
            Ops(ctx, () => svc.AddStaffMessageAsync(ticketId, Sub(ctx)!, Email(ctx), body)));

        app.MapPost($"{o}/tickets/{{ticketId:guid}}/status", (HttpContext ctx, ISupportService svc, Guid ticketId, SupportStatusRequest body) =>
            Ops(ctx, () => svc.SetStatusAsync(ticketId, Sub(ctx)!, Email(ctx), body)));

        app.MapPost($"{o}/tickets/{{ticketId:guid}}/assign", (HttpContext ctx, ISupportService svc, Guid ticketId, SupportAssignRequest body) =>
            Ops(ctx, () => svc.AssignAsync(ticketId, Sub(ctx)!, Email(ctx), body)));

        app.MapPost($"{o}/tickets/{{ticketId:guid}}/priority", (HttpContext ctx, ISupportService svc, Guid ticketId, SupportPriorityRequest body) =>
            Ops(ctx, () => svc.SetPriorityAsync(ticketId, Email(ctx), body)));

        app.MapPost($"{o}/tickets/{{ticketId:guid}}/weight", (HttpContext ctx, ISupportService svc, Guid ticketId, SupportWeightRequest body) =>
            Ops(ctx, () => svc.SetWeightAsync(ticketId, Email(ctx), IsOwner(ctx), body)));

        app.MapPost($"{o}/tickets/{{ticketId:guid}}/weight/approve", (HttpContext ctx, ISupportService svc, Guid ticketId) =>
            Ops(ctx, () => svc.ResolveWeightProposalAsync(ticketId, Email(ctx), approve: true), ownerOnly: true));

        app.MapPost($"{o}/tickets/{{ticketId:guid}}/weight/reject", (HttpContext ctx, ISupportService svc, Guid ticketId) =>
            Ops(ctx, () => svc.ResolveWeightProposalAsync(ticketId, Email(ctx), approve: false), ownerOnly: true));

        app.MapPost($"{o}/tickets/{{ticketId:guid}}/escalation/clear", (HttpContext ctx, ISupportService svc, Guid ticketId) =>
            Ops(ctx, () => svc.ClearEscalationAsync(ticketId, Email(ctx)), ownerOnly: true));

        app.MapGet($"{o}/usage/{{affiliateId:guid}}", (HttpContext ctx, ISupportService svc, Guid affiliateId) =>
            Ops(ctx, () => svc.GetUsageAsync(affiliateId)));

        app.MapGet($"{o}/catalog", (HttpContext ctx, ISupportService svc) =>
            Ops(ctx, () => svc.GetCatalogAsync()));

        app.MapPut($"{o}/types", (HttpContext ctx, ISupportService svc, SupportTypeUpsertRequest body) =>
            Ops(ctx, () => svc.UpsertTypeAsync(Email(ctx), body), ownerOnly: true));

        app.MapPut($"{o}/quotas", (HttpContext ctx, ISupportService svc, SupportQuotasUpdateRequest body) =>
            Ops(ctx, () => svc.UpdateQuotasAsync(Email(ctx), body), ownerOnly: true));

        app.MapPost($"{o}/push-subscriptions", (HttpContext ctx, ISupportService svc, AdminPushSubscribeRequest body) =>
            Ops(ctx, async () => { await svc.SubscribeAdminPushAsync(Sub(ctx)!, body); return new { ok = true }; }));

        app.MapPost($"{o}/push-subscriptions/remove", (HttpContext ctx, ISupportService svc, AdminPushUnsubscribeRequest body) =>
            Ops(ctx, async () => { await svc.UnsubscribeAdminPushAsync(body.Endpoint); return new { ok = true }; }));
    }

    private static string? Sub(HttpContext ctx) => ctx.User.FindFirst("sub")?.Value;
    private static string? Email(HttpContext ctx) => ctx.User.FindFirst("email")?.Value;
    private static bool IsOwner(HttpContext ctx) => ctx.User.FindFirst("platform_role")?.Value == nameof(PlatformAdminRole.Owner);

    private static Task<IResult> Space<T>(HttpContext ctx, Guid id, Func<Task<T>> action)
    {
        if (string.IsNullOrEmpty(Sub(ctx))) return Task.FromResult(Results.Unauthorized());
        if (ctx.User.FindFirst("active_affiliate_id")?.Value != id.ToString()) return Task.FromResult(Results.Forbid());
        return Execute(action);
    }

    private static Task<IResult> Ops<T>(HttpContext ctx, Func<Task<T>> action, bool ownerOnly = false)
    {
        if (ctx.User.FindFirst("platform_admin")?.Value != "true") return Task.FromResult(Results.Forbid());
        if (string.IsNullOrEmpty(Sub(ctx))) return Task.FromResult(Results.Unauthorized());
        if (ownerOnly && !IsOwner(ctx)) return Task.FromResult(Results.Forbid());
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
        catch (UnauthorizedAccessException)
        {
            return Results.Forbid();
        }
    }
}
