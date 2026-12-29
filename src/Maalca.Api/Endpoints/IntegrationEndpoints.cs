using Maalca.Application.Common.DTOs;
using Maalca.Application.Services.Integrations;

namespace Maalca.Api.Endpoints;

/// <summary>
/// Capa común de integraciones (F0). Vive fuera de Program.cs; Program.cs solo llama a AddIntegrationServices y
/// MapIntegrationEndpoints. Cada proveedor nuevo registra aquí sus IIntegrationWebhookVerifier, IIntegrationEventHandler
/// e IIntegrationJobHandler. Conectar un proveedor sigue en su propio endpoint (Clover, carrier-account, Facebook).
/// </summary>
public static class IntegrationEndpoints
{
    public static void AddIntegrationServices(IServiceCollection services)
    {
        services.AddScoped<IntegrationInbox>();
        services.AddScoped<IntegrationOutbox>();
        services.AddScoped<IntegrationService>();
        services.AddSingleton<IntegrationJobRunner>();
        services.AddHostedService<Workers.IntegrationJobWorker>();
    }

    public static void MapIntegrationEndpoints(WebApplication app)
    {
        var g = "/api/affiliates/{id:guid}/integrations";

        // Catálogo + estado de cada conexión. Soporte puede verlo; no puede cambiar nada.
        app.MapGet(g, async (HttpContext ctx, IntegrationService svc, Guid id) =>
            !CanRead(ctx, id) ? Results.Forbid() : Results.Ok(await svc.GetOverviewAsync(id)));

        app.MapGet($"{g}/jobs", (HttpContext ctx, IntegrationService svc, Guid id, string? status, int? limit) =>
            Run(ctx, id, write: false, () => svc.ListJobsAsync(id, status, limit ?? 50)));

        app.MapPost($"{g}/jobs/{{jobId:guid}}/retry", (HttpContext ctx, IntegrationService svc, Guid id, Guid jobId) =>
            Run(ctx, id, write: true, () => svc.RetryJobAsync(id, jobId)));

        app.MapGet($"{g}/connections/{{connectionId:guid}}/sync-policies", (HttpContext ctx, IntegrationService svc, Guid id, Guid connectionId) =>
            Run(ctx, id, write: false, () => svc.GetSyncPoliciesAsync(id, connectionId)));

        app.MapPut($"{g}/connections/{{connectionId:guid}}/sync-policies", (HttpContext ctx, IntegrationService svc, Guid id, Guid connectionId, UpdateSyncPoliciesRequest body) =>
            Run(ctx, id, write: true, () => svc.UpdateSyncPoliciesAsync(id, connectionId, body)));

        // Webhook de cualquier proveedor con verificador registrado. Anónimo: se autentica con la firma del proveedor
        // sobre el cuerpo crudo. Responde 200 en cuanto el evento está guardado; el worker lo procesa después.
        app.MapPost("/api/webhooks/integrations/{providerKey}/{connectionId:guid}", async (HttpContext ctx, IntegrationService svc, string providerKey, Guid connectionId) =>
        {
            using var reader = new StreamReader(ctx.Request.Body);
            var raw = await reader.ReadToEndAsync(ctx.RequestAborted);
            var headers = ctx.Request.Headers.ToDictionary(h => h.Key.ToLowerInvariant(), h => h.Value.ToString());
            var url = $"https://{ctx.Request.Host}{ctx.Request.Path}{ctx.Request.QueryString}";
            var result = await svc.ReceiveWebhookAsync(providerKey, connectionId, raw, headers, url, ctx.RequestAborted);
            return result switch
            {
                WebhookResult.Accepted => Results.Ok(),
                WebhookResult.Rejected => Results.Unauthorized(),
                _ => Results.NotFound(),
            };
        }).AllowAnonymous();
    }

    private static bool CanRead(HttpContext ctx, Guid id) => ctx.User.FindFirst("active_affiliate_id")?.Value == id.ToString();

    private static bool CanWrite(HttpContext ctx, Guid id) => CanRead(ctx, id) && ctx.User.FindFirst("role")?.Value != "Staff";

    private static async Task<IResult> Run<T>(HttpContext ctx, Guid id, bool write, Func<Task<T>> action)
    {
        if (!(write ? CanWrite(ctx, id) : CanRead(ctx, id))) return Results.Forbid();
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
