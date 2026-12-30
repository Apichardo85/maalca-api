using Maalca.Application.Common.DTOs;
using Maalca.Application.Common.Interfaces;
using Maalca.Application.Services;
using Maalca.Domain.Entities;
using Maalca.Domain.Enums;
using Maalca.Infrastructure.Data;
using Microsoft.Extensions.Caching.Memory;

namespace Maalca.Api.Endpoints;

/// <summary>
/// Contenido de plataforma de la home nueva de maalca.com (plan del rebrand, 2026-12-29). La web lo lee de
/// GET /api/public/site y MaalCa lo edita en /ops/sitio. Leer y editar: admins de plataforma. Borrar y
/// publicar la home nueva (sección HomeV2): solo el Owner.
/// </summary>
public static class PlatformSiteEndpoints
{
    public static void AddPlatformSiteServices(IServiceCollection services)
    {
        services.AddScoped<IPlatformSiteService>(sp => new PlatformSiteService(
            sp.GetRequiredService<AppDbContext>(),
            sp.GetRequiredService<IMemoryCache>(),
            sp.GetRequiredService<IPlatformContentService>(),
            sp.GetRequiredService<IConfiguration>()["Supabase:ProjectUrl"]));
        services.AddScoped<PlatformDemoSpaceService>();
    }

    public static void MapPlatformSiteEndpoints(WebApplication app)
    {
        // Público: la home de maalca.com. country = código ISO del visitante (filtra bloques por país).
        app.MapGet("/api/public/site", async (HttpContext ctx, IPlatformSiteService svc, string? lang, string? country) =>
        {
            ctx.Response.Headers.CacheControl = "public, max-age=60";
            return Results.Ok(await svc.GetSiteAsync(lang, country, preview: false));
        }).AllowAnonymous();

        // Vista previa de /ops/sitio: lo mismo sin filtrar por publicado ni visible.
        app.MapGet("/api/ops/site/preview", async (HttpContext ctx, IPlatformSiteService svc, string? lang, string? country) =>
            IsAdmin(ctx) ? Results.Ok(await svc.GetSiteAsync(lang, country, preview: true)) : Results.Forbid()
        ).RequireAuthorization();

        app.MapGet("/api/ops/site/demo-affiliates", async (HttpContext ctx, IPlatformSiteService svc) =>
            IsAdmin(ctx) ? Results.Ok(await svc.ListDemoAffiliatesAsync()) : Results.Forbid()
        ).RequireAuthorization();

        // ── Medios ──
        // Espacios demo por tipo (negocios ficticios con movimiento de ejemplo), enlazados a su pestaña si no
        // tiene demo. Idempotente: si ya existe el de un tipo, no se duplica. Solo el Owner.
        app.MapPost("/api/ops/site/demo-spaces", (HttpContext ctx, PlatformDemoSpaceService svc) =>
            Write(ctx, ownerOnly: true, () => svc.EnsureAsync(ctx.RequestAborted))).RequireAuthorization();

        app.MapGet("/api/ops/site/media", async (HttpContext ctx, IPlatformSiteService svc) =>
            IsAdmin(ctx) ? Results.Ok(await svc.ListMediaAsync()) : Results.Forbid()).RequireAuthorization();
        app.MapPost("/api/ops/site/media", (HttpContext ctx, IPlatformSiteService svc, UpsertPlatformMediaRequest request) =>
            Write(ctx, ownerOnly: false, () => svc.CreateMediaAsync(request, Email(ctx)))).RequireAuthorization();
        app.MapPut("/api/ops/site/media/{id:guid}", (HttpContext ctx, IPlatformSiteService svc, Guid id, UpsertPlatformMediaRequest request) =>
            Write(ctx, ownerOnly: false, () => svc.UpdateMediaAsync(id, request, Email(ctx)))).RequireAuthorization();
        app.MapDelete("/api/ops/site/media/{id:guid}", (HttpContext ctx, IPlatformSiteService svc, Guid id) =>
            Delete(ctx, () => svc.DeleteMediaAsync(id))).RequireAuthorization();

        // ── Tipos de negocio ──
        // Tipos que se pueden crear desde /onboarding ("Abierto al registro" de /ops/sitio). Público: el formulario
        // de registro los pide antes de que el visitante entre.
        app.MapGet("/api/public/signup-types", async (HttpContext ctx, IPlatformSiteService svc, string? lang) =>
        {
            ctx.Response.Headers.CacheControl = "public, max-age=60";
            return Results.Ok(await svc.ListSignupTypesAsync(lang));
        }).AllowAnonymous();

        app.MapGet("/api/ops/site/business-types", async (HttpContext ctx, IPlatformSiteService svc) =>
            IsAdmin(ctx) ? Results.Ok(await svc.ListBusinessTypesAsync()) : Results.Forbid()).RequireAuthorization();
        app.MapPost("/api/ops/site/business-types", (HttpContext ctx, IPlatformSiteService svc, UpsertBusinessTypeShowcaseRequest request) =>
            Write(ctx, ownerOnly: false, () => svc.CreateBusinessTypeAsync(request, Email(ctx)))).RequireAuthorization();
        app.MapPut("/api/ops/site/business-types/{id:guid}", (HttpContext ctx, IPlatformSiteService svc, Guid id, UpsertBusinessTypeShowcaseRequest request) =>
            Write(ctx, ownerOnly: false, () => svc.UpdateBusinessTypeAsync(id, request, Email(ctx)))).RequireAuthorization();
        app.MapDelete("/api/ops/site/business-types/{id:guid}", (HttpContext ctx, IPlatformSiteService svc, Guid id) =>
            Delete(ctx, () => svc.DeleteBusinessTypeAsync(id))).RequireAuthorization();

        // ── Bloques (producto, problema → solución, fiscal) ──
        app.MapGet("/api/ops/site/features", async (HttpContext ctx, IPlatformSiteService svc) =>
            IsAdmin(ctx) ? Results.Ok(await svc.ListFeaturesAsync()) : Results.Forbid()).RequireAuthorization();
        app.MapPost("/api/ops/site/features", (HttpContext ctx, IPlatformSiteService svc, UpsertPlatformFeatureRequest request) =>
            Write(ctx, ownerOnly: false, () => svc.CreateFeatureAsync(request, Email(ctx)))).RequireAuthorization();
        app.MapPut("/api/ops/site/features/{id:guid}", (HttpContext ctx, IPlatformSiteService svc, Guid id, UpsertPlatformFeatureRequest request) =>
            Write(ctx, ownerOnly: false, () => svc.UpdateFeatureAsync(id, request, Email(ctx)))).RequireAuthorization();
        app.MapDelete("/api/ops/site/features/{id:guid}", (HttpContext ctx, IPlatformSiteService svc, Guid id) =>
            Delete(ctx, () => svc.DeleteFeatureAsync(id))).RequireAuthorization();

        // ── Preguntas frecuentes ──
        app.MapGet("/api/ops/site/faqs", async (HttpContext ctx, IPlatformSiteService svc) =>
            IsAdmin(ctx) ? Results.Ok(await svc.ListFaqsAsync()) : Results.Forbid()).RequireAuthorization();
        app.MapPost("/api/ops/site/faqs", (HttpContext ctx, IPlatformSiteService svc, UpsertPlatformFaqRequest request) =>
            Write(ctx, ownerOnly: false, () => svc.CreateFaqAsync(request, Email(ctx)))).RequireAuthorization();
        app.MapPut("/api/ops/site/faqs/{id:guid}", (HttpContext ctx, IPlatformSiteService svc, Guid id, UpsertPlatformFaqRequest request) =>
            Write(ctx, ownerOnly: false, () => svc.UpdateFaqAsync(id, request, Email(ctx)))).RequireAuthorization();
        app.MapDelete("/api/ops/site/faqs/{id:guid}", (HttpContext ctx, IPlatformSiteService svc, Guid id) =>
            Delete(ctx, () => svc.DeleteFaqAsync(id))).RequireAuthorization();

        // ── Secciones ── HomeV2 publica o despublica la home nueva entera: solo el Owner.
        app.MapGet("/api/ops/site/sections", async (HttpContext ctx, IPlatformSiteService svc) =>
            IsAdmin(ctx) ? Results.Ok(await svc.ListSectionsAsync()) : Results.Forbid()).RequireAuthorization();
        app.MapPut("/api/ops/site/sections/{key}", (HttpContext ctx, IPlatformSiteService svc, string key, UpsertPlatformSectionRequest request) =>
            Write(ctx, ownerOnly: string.Equals(key, nameof(PlatformSectionKey.HomeV2), StringComparison.OrdinalIgnoreCase),
                () => svc.UpsertSectionAsync(key, request, Email(ctx)))).RequireAuthorization();
    }

    private static bool IsAdmin(HttpContext ctx) => ctx.User.FindFirst("platform_admin")?.Value == "true";

    private static bool IsOwner(HttpContext ctx) =>
        IsAdmin(ctx) && ctx.User.FindFirst("platform_role")?.Value == nameof(PlatformAdminRole.Owner);

    private static string? Email(HttpContext ctx) => ctx.User.FindFirst("email")?.Value;

    private static async Task<IResult> Write<T>(HttpContext ctx, bool ownerOnly, Func<Task<T>> action)
    {
        if (!(ownerOnly ? IsOwner(ctx) : IsAdmin(ctx))) return Results.Forbid();
        try { return Results.Ok(await action()); }
        catch (Exception ex) when (ex is ArgumentException or KeyNotFoundException or InvalidOperationException) { return Error(ex); }
    }

    private static async Task<IResult> Delete(HttpContext ctx, Func<Task> action)
    {
        if (!IsOwner(ctx)) return Results.Forbid();
        try { await action(); return Results.NoContent(); }
        catch (KeyNotFoundException ex) { return Error(ex); }
    }

    private static IResult Error(Exception ex) => ex switch
    {
        KeyNotFoundException => Results.NotFound(new { error = new { code = "NOT_FOUND", message = ex.Message } }),
        InvalidOperationException => Results.Conflict(new { error = new { code = "CONFLICT", message = ex.Message } }),
        _ => Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } }),
    };
}
