using Maalca.Application.Common;
using Maalca.Application.Common.DTOs;
using Maalca.Domain.Entities;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Api.Endpoints;

public record ProductDocumentRequest(
    string Kind,
    string Name,
    string Url,
    string? NameEn = null,
    DateOnly? ExpiresAt = null,
    bool IsPublic = true,
    int SortOrder = 0);

/// <summary>
/// Documentos de un producto del catálogo (ficha técnica, registro sanitario, certificado, manual). El archivo se sube
/// con la subida de media de siempre; aquí solo se guarda la URL. Pieza de cualquier tipo de negocio con InventoryItem.
/// Rutas del dueño bajo /api/affiliates/{id}/inventory-items/{itemId}/documents; lo público sale con el catálogo.
/// </summary>
public static class ProductDocumentEndpoints
{
    public const int MaxPerItem = 20;

    public static void MapProductDocumentEndpoints(WebApplication app)
    {
        var g = "/api/affiliates/{id:guid}/inventory-items/{itemId:guid}/documents";

        app.MapGet(g, async (HttpContext ctx, AppDbContext db, Guid id, Guid itemId) =>
        {
            if (!Owner(ctx, id)) return Results.Forbid();
            var docs = await db.ProductDocuments.AsNoTracking()
                .Where(d => d.AffiliateId == id && d.InventoryItemId == itemId)
                .OrderBy(d => d.SortOrder).ThenBy(d => d.Name)
                .ToListAsync();
            return Results.Ok(docs.Select(ProductDocumentMapper.ToDto));
        });

        app.MapPost(g, async (HttpContext ctx, AppDbContext db, Guid id, Guid itemId, ProductDocumentRequest body) =>
        {
            if (!Owner(ctx, id) || Staff(ctx)) return Results.Forbid();
            if (!await db.InventoryItems.AnyAsync(i => i.Id == itemId && i.AffiliateId == id)) return Results.NotFound();
            if (await db.ProductDocuments.CountAsync(d => d.InventoryItemId == itemId) >= MaxPerItem)
                return Invalid($"Máximo {MaxPerItem} documentos por producto.");
            var doc = new ProductDocument { AffiliateId = id, InventoryItemId = itemId };
            if (Apply(doc, body) is { } error) return Invalid(error);
            db.ProductDocuments.Add(doc);
            await db.SaveChangesAsync();
            return Results.Ok(ProductDocumentMapper.ToDto(doc));
        });

        app.MapPut($"{g}/{{docId:guid}}", async (HttpContext ctx, AppDbContext db, Guid id, Guid itemId, Guid docId, ProductDocumentRequest body) =>
        {
            if (!Owner(ctx, id) || Staff(ctx)) return Results.Forbid();
            var doc = await db.ProductDocuments.FirstOrDefaultAsync(d => d.Id == docId && d.AffiliateId == id && d.InventoryItemId == itemId);
            if (doc is null) return Results.NotFound();
            if (Apply(doc, body) is { } error) return Invalid(error);
            doc.IsDemo = false;
            doc.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Results.Ok(ProductDocumentMapper.ToDto(doc));
        });

        app.MapDelete($"{g}/{{docId:guid}}", async (HttpContext ctx, AppDbContext db, Guid id, Guid itemId, Guid docId) =>
        {
            if (!Owner(ctx, id) || Staff(ctx)) return Results.Forbid();
            var doc = await db.ProductDocuments.FirstOrDefaultAsync(d => d.Id == docId && d.AffiliateId == id && d.InventoryItemId == itemId);
            if (doc is null) return Results.NotFound();
            db.ProductDocuments.Remove(doc);
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        // Registros sanitarios y certificados que vencen pronto (para el aviso del dashboard).
        app.MapGet("/api/affiliates/{id:guid}/product-documents/expiring", async (HttpContext ctx, AppDbContext db, Guid id, int? days) =>
        {
            if (!Owner(ctx, id)) return Results.Forbid();
            var limit = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(Math.Clamp(days ?? 60, 1, 365)));
            var rows = await db.ProductDocuments.AsNoTracking()
                .Where(d => d.AffiliateId == id && d.ExpiresAt != null && d.ExpiresAt <= limit)
                .OrderBy(d => d.ExpiresAt)
                .Select(d => new { Document = d, ItemName = d.InventoryItem!.Name })
                .ToListAsync();
            return Results.Ok(rows.Select(r => new { document = ProductDocumentMapper.ToDto(r.Document), itemName = r.ItemName }));
        });
    }

    /// <summary>Valida y copia. Devuelve el motivo si algo no es válido.</summary>
    private static string? Apply(ProductDocument doc, ProductDocumentRequest r)
    {
        var kind = r.Kind?.Trim().ToLowerInvariant();
        if (kind is null || !ProductDocumentMapper.Kinds.Contains(kind)) return "Tipo de documento inválido.";
        var name = r.Name?.Trim();
        if (string.IsNullOrEmpty(name)) return "El documento necesita un nombre.";
        var url = r.Url?.Trim();
        // Solo enlaces https (la subida de media devuelve https). Nada de javascript:, data: ni http plano.
        if (string.IsNullOrEmpty(url) || !Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps || url.Length > 1000)
            return "El enlace del documento debe ser https.";
        doc.Kind = kind;
        doc.Name = name.Length > 200 ? name[..200] : name;
        var nameEn = r.NameEn?.Trim();
        doc.NameEn = string.IsNullOrEmpty(nameEn) ? null : nameEn.Length > 200 ? nameEn[..200] : nameEn;
        doc.Url = url;
        doc.ExpiresAt = r.ExpiresAt;
        doc.IsPublic = r.IsPublic;
        doc.SortOrder = Math.Clamp(r.SortOrder, 0, 1000);
        return null;
    }

    private static bool Owner(HttpContext ctx, Guid id) => ctx.User.FindFirst("active_affiliate_id")?.Value == id.ToString();
    private static bool Staff(HttpContext ctx) => ctx.User.FindFirst("role")?.Value == "Staff";
    private static IResult Invalid(string message) => Results.BadRequest(new { error = new { code = "INVALID_INPUT", message } });
}
