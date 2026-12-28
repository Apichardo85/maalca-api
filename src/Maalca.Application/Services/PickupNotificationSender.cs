using System.Text;
using System.Text.Json;
using Maalca.Application.Common;
using Maalca.Application.Common.Interfaces;
using Maalca.Domain.Entities;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Maalca.Application.Services;

public interface IPickupNotificationSender
{
    /// <summary>Envía lo que está en cola. Devuelve cuántos salieron.</summary>
    Task<int> ProcessPendingAsync(CancellationToken ct);
}

/// <summary>
/// Manda los avisos de Embarques por maalca-web, que tiene las llaves VAPID y Resend. Un fallo se reintenta cada par de
/// minutos durante media hora; después se abandona: un "voy en camino" que llega una hora tarde es peor que ninguno.
/// </summary>
public class PickupNotificationSender : IPickupNotificationSender
{
    private const int Batch = 50;
    private static readonly TimeSpan RetryEvery = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan GiveUpAfter = TimeSpan.FromMinutes(30);

    private readonly AppDbContext _db;
    private readonly IHttpClientFactory _http;
    private readonly ITestModeHeader _testMode;
    private readonly ILogger<PickupNotificationSender> _logger;

    public PickupNotificationSender(AppDbContext db, IHttpClientFactory http, ITestModeHeader testMode, ILogger<PickupNotificationSender> logger)
    {
        _db = db;
        _http = http;
        _testMode = testMode;
        _logger = logger;
    }

    public async Task<int> ProcessPendingAsync(CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var (oldest, retryBefore) = (now - GiveUpAfter, now - RetryEvery);
        var ids = await _db.NotificationDeliveries.AsNoTracking()
            .Where(d => d.SentAt == null && d.CreatedAt > oldest && (d.UpdatedAt == null || d.UpdatedAt < retryBefore))
            .OrderBy(d => d.CreatedAt).Take(Batch).Select(d => d.Id).ToListAsync(ct);

        var sent = 0;
        foreach (var id in ids)
        {
            // Se aparta antes de enviar: durante un despliegue conviven dos instancias y solo una gana la fila.
            var claimed = await _db.NotificationDeliveries
                .Where(d => d.Id == id && d.SentAt == null && (d.UpdatedAt == null || d.UpdatedAt < retryBefore))
                .ExecuteUpdateAsync(s => s.SetProperty(d => d.UpdatedAt, DateTime.UtcNow), ct);
            if (claimed == 0) continue;

            var error = await SendAsync(id, ct);
            await _db.NotificationDeliveries.Where(d => d.Id == id).ExecuteUpdateAsync(s => s
                .SetProperty(d => d.SentAt, error == null ? DateTime.UtcNow : (DateTime?)null)
                .SetProperty(d => d.Error, error), ct);
            if (error is null) sent++;
            else _logger.LogWarning("[PickupNotification] {Id} no salió: {Error}", id, error);
        }
        return sent;
    }

    /// <summary>Null = enviado; si no, el motivo.</summary>
    private async Task<string?> SendAsync(Guid id, CancellationToken ct)
    {
        try
        {
            var baseUrl = Environment.GetEnvironmentVariable("MAALCA_WEB_URL")?.TrimEnd('/');
            var secret = Environment.GetEnvironmentVariable("INTERNAL_NOTIFICATIONS_SECRET");
            if (string.IsNullOrWhiteSpace(baseUrl) || string.IsNullOrWhiteSpace(secret)) return "MAALCA_WEB_URL/INTERNAL_NOTIFICATIONS_SECRET sin configurar";

            var d = await _db.NotificationDeliveries.AsNoTracking().Include(x => x.RouteStop!.Route)
                .Include(x => x.Subscription!.TrackingLink!.Affiliate).Include(x => x.Subscription!.TrackingLink!.PickupRequest)
                .FirstAsync(x => x.Id == id, ct);
            var (sub, link) = (d.Subscription!, d.Subscription!.TrackingLink!);
            var (a, code) = (link.Affiliate!, Pickups.DisplayCode(link.PickupRequest!.Code));
            var (es, bodyEs, en, bodyEn) = Message(d.EventKind, a.Name, code, d.RouteStop?.Route);

            using var request = sub.Channel == NotificationChannels.WebPush
                ? Post($"{baseUrl}/api/internal/notifications/push", secret, new
                {
                    subscriptions = new[] { new { endpoint = sub.Endpoint, p256dh = sub.P256dh, auth = sub.Auth, lang = sub.Lang } },
                    message = new { type = "pickup-customer", title = es, body = bodyEs, titleEn = en, bodyEn, slug = (string?)null, url = (string?)null, path = $"/t/{link.Token}" },
                })
                : Post($"{baseUrl}/api/internal/notifications/pickup-status", secret, new
                {
                    kind = d.EventKind,
                    code,
                    subject = sub.Lang == "en" ? en : es,
                    body = sub.Lang == "en" ? bodyEn : bodyEs,
                    trackUrl = $"{baseUrl}/t/{link.Token}",
                    businessName = a.Name,
                    slug = a.Slug,
                    logoUrl = string.IsNullOrWhiteSpace(a.LogoUrl) ? a.Logo : a.LogoUrl,
                    brandColor = a.PrimaryColor,
                    customerEmail = sub.Email,
                    language = sub.Lang,
                });
            // Modo prueba: el correo al cliente se redirige al dueño (ver TestModeHeader).
            if (sub.Channel == NotificationChannels.Email) await _testMode.ApplyAsync(request, a.Id);

            var client = _http.CreateClient();
            client.Timeout = TimeSpan.FromSeconds(10);
            using var response = await client.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode) return $"HTTP {(int)response.StatusCode}";
            if (sub.Channel == NotificationChannels.WebPush && await IsExpiredAsync(response, sub.Endpoint, ct))
                await _db.NotificationSubscriptions.Where(s => s.Id == sub.Id)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, DateTime.UtcNow), ct);
            return null;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            return ex.Message.Length > 900 ? ex.Message[..900] : ex.Message;
        }
    }

    private static HttpRequestMessage Post(string url, string secret, object payload)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("X-Internal-Secret", secret);
        return request;
    }

    private static async Task<bool> IsExpiredAsync(HttpResponseMessage response, string? endpoint, CancellationToken ct)
    {
        try
        {
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            return doc.RootElement.TryGetProperty("expired", out var list) && list.ValueKind == JsonValueKind.Array
                && list.EnumerateArray().Any(e => e.GetString() == endpoint);
        }
        catch (JsonException) { return false; }
    }

    private static (string Es, string BodyEs, string En, string BodyEn) Message(string kind, string business, string code, DeliveryRoute? route) => kind switch
    {
        NotificationEventKinds.Scheduled => (
            "Tu recogida ya tiene fecha", $"{business} pasa el {route?.RouteDate:dd/MM/yyyy} · {code}",
            "Your pickup is scheduled", $"{business} is coming on {route?.RouteDate.ToString("MM/dd/yyyy", System.Globalization.CultureInfo.InvariantCulture)} · {code}"),
        NotificationEventKinds.EnRoute => (
            "Vamos en camino", $"{business} va hacia ti: eres la próxima parada · {code}",
            "We're on our way", $"{business} is heading to you: you're the next stop · {code}"),
        _ => (
            "Recogimos tu envío", $"{business} ya tiene tus bultos. Mira tu recibo · {code}",
            "We picked up your shipment", $"{business} has your packages. See your receipt · {code}"),
    };
}
