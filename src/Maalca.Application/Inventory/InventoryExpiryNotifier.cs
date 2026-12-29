using System.Net.Http.Json;
using Maalca.Application.Common.Interfaces;
using Maalca.Domain.Entities;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Maalca.Application.Inventory;

public record ExpiryAlertLine(string Kind, Guid Id, Guid InventoryItemId, string ItemName, string Name, DateOnly ExpiresAt, int DaysToExpiry, bool Expired, decimal? Quantity);
public record ExpiryDigest(Guid AffiliateId, IReadOnlyList<ExpiryAlertLine> Lines);

/// <summary>
/// Aviso diario de vencimientos (plan "Inventario por unidad", F3). Para cada negocio cuya hora local ya pasó las 7:00,
/// junta lo que ENTRÓ hoy en la ventana de aviso o venció: lotes con existencia (por producto: ExpiryAlertDays, o el del
/// negocio) y documentos de producto (registros sanitarios, certificados) con el aviso del negocio. Manda un solo resumen:
/// campana y push del dueño, y correo por el endpoint interno de maalca-web (inventory-expiry).
///
/// Cada lote y documento se avisa una vez por etapa (AlertStage: 1 por vencer, 2 vencido), así que correrlo cada hora no
/// repite nada: un negocio solo recibe resumen cuando algo cruzó una etapa. Lo retirado y lo que no tiene existencia no
/// se avisa.
/// </summary>
public class InventoryExpiryNotifier(
    AppDbContext db, IOwnerNotificationService owner, IHttpClientFactory? http, ILogger<InventoryExpiryNotifier>? logger)
{
    public const int SendFromLocalHour = 7;

    /// <summary>Corre un ciclo. Devuelve los resúmenes enviados (uno por negocio con novedades).</summary>
    public async Task<IReadOnlyList<ExpiryDigest>> ProcessAsync(DateTime? utcNow = null, CancellationToken ct = default)
    {
        var now = utcNow ?? DateTime.UtcNow;
        var lotAffiliates = db.InventoryLots
            .Where(l => l.QuantityOnHand > 0 && l.ExpiresAt != null && l.AlertStage < 2 && l.Status != InventoryLotStatuses.Recalled && !l.IsDemo
                        && l.InventoryItem!.TrackingMode == InventoryTrackingModes.Lot)
            .Select(l => l.AffiliateId);
        var docAffiliates = db.ProductDocuments.Where(d => d.ExpiresAt != null && d.AlertStage < 2 && !d.IsDemo).Select(d => d.AffiliateId);
        var candidates = await db.Affiliates.AsNoTracking()
            .Where(a => a.IsActive && (lotAffiliates.Contains(a.Id) || docAffiliates.Contains(a.Id)))
            .Select(a => new { a.Id, a.Name, a.Slug, a.Timezone, a.InventoryExpiryAlertDays, a.NotificationEmail, a.ContactEmail })
            .ToListAsync(ct);

        var sent = new List<ExpiryDigest>();
        foreach (var a in candidates)
        {
            if (LocalHour(a.Timezone, now) < SendFromLocalHour) continue;
            var today = StockLedger.Today(a.Timezone, now);
            var lines = new List<ExpiryAlertLine>();

            var lots = await db.InventoryLots
                .Where(l => l.AffiliateId == a.Id && l.QuantityOnHand > 0 && l.ExpiresAt != null && l.AlertStage < 2
                            && l.Status != InventoryLotStatuses.Recalled && !l.IsDemo && l.InventoryItem!.TrackingMode == InventoryTrackingModes.Lot)
                .Include(l => l.InventoryItem)
                .ToListAsync(ct);
            foreach (var lot in lots)
            {
                var stage = Stage(lot.ExpiresAt!.Value, today, lot.InventoryItem!.ExpiryAlertDays ?? a.InventoryExpiryAlertDays);
                if (stage <= lot.AlertStage) continue;
                lot.AlertStage = stage;
                lines.Add(new ExpiryAlertLine("lot", lot.Id, lot.InventoryItemId, lot.InventoryItem.Name, lot.LotNumber, lot.ExpiresAt.Value,
                    lot.ExpiresAt.Value.DayNumber - today.DayNumber, stage == 2, lot.QuantityOnHand));
            }

            var docs = await db.ProductDocuments
                .Where(d => d.AffiliateId == a.Id && d.ExpiresAt != null && d.AlertStage < 2 && !d.IsDemo)
                .Include(d => d.InventoryItem)
                .ToListAsync(ct);
            foreach (var doc in docs)
            {
                var stage = Stage(doc.ExpiresAt!.Value, today, a.InventoryExpiryAlertDays);
                if (stage <= doc.AlertStage) continue;
                doc.AlertStage = stage;
                lines.Add(new ExpiryAlertLine("document", doc.Id, doc.InventoryItemId, doc.InventoryItem?.Name ?? "", doc.Name, doc.ExpiresAt.Value,
                    doc.ExpiresAt.Value.DayNumber - today.DayNumber, stage == 2, null));
            }

            if (lines.Count == 0) continue;
            await db.SaveChangesAsync(ct);
            var ordered = lines.OrderBy(l => l.ExpiresAt).ToList();
            var digest = new ExpiryDigest(a.Id, ordered);
            sent.Add(digest);

            var (title, titleEn) = Titles(ordered);
            var body = string.Join(" · ", ordered.Take(5).Select(l => $"{l.ItemName} {l.Name}: {(l.Expired ? "vencido" : $"vence {l.ExpiresAt:dd/MM/yyyy}")}"));
            var bodyEn = string.Join(" · ", ordered.Take(5).Select(l => $"{l.ItemName} {l.Name}: {(l.Expired ? "expired" : $"expires {l.ExpiresAt:MM/dd/yyyy}")}"));
            if (ordered.Count > 5) { body += $" · y {ordered.Count - 5} más"; bodyEn += $" · and {ordered.Count - 5} more"; }
            try
            {
                await owner.NotifyAsync(a.Id, "inventory_expiry", title, body, titleEn, bodyEn, "inventory", null);
            }
            catch (Exception ex) { logger?.LogWarning(ex, "[InventoryExpiry] campana/push falló para {AffiliateId}", a.Id); }

            await EmailAsync(a.Name, a.Slug, string.IsNullOrWhiteSpace(a.NotificationEmail) ? a.ContactEmail : a.NotificationEmail, ordered, ct);
        }
        return sent;
    }

    /// <summary>0 nada, 1 entró en la ventana de aviso, 2 vencido. Con 0 días de aviso solo se avisa al vencer.</summary>
    public static short Stage(DateOnly expiresAt, DateOnly today, int alertDays)
    {
        if (today > expiresAt) return 2;
        if (alertDays > 0 && expiresAt.DayNumber - today.DayNumber <= alertDays) return 1;
        return 0;
    }

    private static (string, string) Titles(IReadOnlyList<ExpiryAlertLine> lines)
    {
        var expired = lines.Count(l => l.Expired);
        var soon = lines.Count - expired;
        var es = (soon, expired) switch
        {
            (> 0, > 0) => $"{soon} por vencer y {expired} vencido{(expired == 1 ? "" : "s")}",
            (> 0, 0) => $"{soon} por vencer",
            _ => $"{expired} vencido{(expired == 1 ? "" : "s")}",
        };
        var en = (soon, expired) switch
        {
            (> 0, > 0) => $"{soon} expiring soon and {expired} expired",
            (> 0, 0) => $"{soon} expiring soon",
            _ => $"{expired} expired",
        };
        return ($"Inventario: {es}", $"Inventory: {en}");
    }

    private async Task EmailAsync(string businessName, string? slug, string? to, IReadOnlyList<ExpiryAlertLine> lines, CancellationToken ct)
    {
        var baseUrl = Environment.GetEnvironmentVariable("MAALCA_WEB_URL");
        var secret = Environment.GetEnvironmentVariable("INTERNAL_NOTIFICATIONS_SECRET");
        if (http is null || string.IsNullOrWhiteSpace(to) || string.IsNullOrWhiteSpace(baseUrl) || string.IsNullOrWhiteSpace(secret)) return;
        try
        {
            var client = http.CreateClient();
            client.Timeout = TimeSpan.FromSeconds(10);
            using var request = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl.TrimEnd('/')}/api/internal/notifications/inventory-expiry")
            {
                Content = JsonContent.Create(new
                {
                    to,
                    businessName,
                    slug,
                    lines = lines.Select(l => new { l.Kind, l.ItemName, l.Name, expiresAt = l.ExpiresAt.ToString("yyyy-MM-dd"), l.DaysToExpiry, l.Expired, l.Quantity }),
                }),
            };
            request.Headers.Add("X-Internal-Secret", secret);
            var response = await client.SendAsync(request, ct);
            // El endpoint de la web llega con la fase de pantallas (F4): mientras no exista, solo queda en el log.
            if (!response.IsSuccessStatusCode)
                logger?.LogInformation("[InventoryExpiry] correo no enviado ({Status})", response.StatusCode);
        }
        catch (Exception ex) { logger?.LogWarning(ex, "[InventoryExpiry] correo falló"); }
    }

    private static int LocalHour(string? timezone, DateTime utcNow) => StockLedger.LocalNow(timezone, utcNow).Hour;
}
