using System.Text;
using System.Text.Json;
using Maalca.Application.Common.Interfaces;
using Maalca.Domain.Entities;
using Maalca.Domain.Enums;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Maalca.Application.Services;

/// <summary>Avisa al negocio que MaalCa lo exoneró del cobro: aviso en su panel y correo a los dueños.</summary>
public interface IBillingExemptNotifier
{
    Task NotifyExemptedAsync(Affiliate affiliate);
}

/// <summary>
/// Mismo patrón que CommunitySignupNotificationService: el API arma los datos y la web
/// (/api/internal/notifications/billing-exempt) manda el correo por Resend. Best-effort: si falla, la
/// exoneración ya quedó guardada y solo se registra en el log.
/// </summary>
public class BillingExemptNotifier : IBillingExemptNotifier
{
    private readonly AppDbContext _db;
    private readonly IHttpClientFactory _http;
    private readonly IOwnerNotificationService _owner;
    private readonly ILogger<BillingExemptNotifier> _logger;

    public BillingExemptNotifier(AppDbContext db, IHttpClientFactory http, IOwnerNotificationService owner, ILogger<BillingExemptNotifier> logger)
    {
        _db = db;
        _http = http;
        _owner = owner;
        _logger = logger;
    }

    public async Task NotifyExemptedAsync(Affiliate affiliate)
    {
        var community = affiliate.BillingExemptReason == BillingExemptReason.Community;
        try
        {
            await _owner.NotifyAsync(
                affiliate.Id, "billing",
                community ? "Tu espacio es parte de MaalCa Comunidad" : "MaalCa te regala tu plan",
                "No se te cobra el plan ni el setup. Mira Facturación para el detalle.",
                community ? "Your space is part of MaalCa Community" : "MaalCa is gifting your plan",
                "You won't be charged for your plan or setup. See Billing for details.",
                "settings", affiliate.Id);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[BillingExempt] Owner notification failed for {AffiliateId}", affiliate.Id);
        }

        var emails = await _db.UserAffiliateMaps
            .Where(m => m.AffiliateId == affiliate.Id && m.Role == AffiliateRole.Owner)
            .Select(m => m.Email)
            .ToListAsync();
        if (emails.Count == 0 && !string.IsNullOrWhiteSpace(affiliate.ContactEmail))
            emails.Add(affiliate.ContactEmail);
        emails = emails.Where(e => !string.IsNullOrWhiteSpace(e)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (emails.Count == 0) return;

        var payload = new
        {
            businessName = affiliate.Name,
            slug = affiliate.Slug,
            logoUrl = string.IsNullOrWhiteSpace(affiliate.LogoUrl) ? affiliate.Logo : affiliate.LogoUrl,
            brandColor = affiliate.PrimaryColor,
            language = affiliate.Language,
            reason = affiliate.BillingExemptReason?.ToString(),
            planName = affiliate.Plan switch { Plan.Enterprise => "Professional", Plan.Entrepreneur => "Growth", _ => "Starter" },
            emails,
        };

        var baseUrl = Environment.GetEnvironmentVariable("MAALCA_WEB_URL");
        var secret = Environment.GetEnvironmentVariable("INTERNAL_NOTIFICATIONS_SECRET");
        if (string.IsNullOrWhiteSpace(baseUrl) || string.IsNullOrWhiteSpace(secret))
        {
            _logger.LogInformation("[BillingExempt] Skipped email — MAALCA_WEB_URL/INTERNAL_NOTIFICATIONS_SECRET not set");
            return;
        }

        try
        {
            var client = _http.CreateClient();
            client.Timeout = TimeSpan.FromSeconds(10);
            using var content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
            using var request = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl.TrimEnd('/')}/api/internal/notifications/billing-exempt")
            {
                Content = content,
            };
            request.Headers.Add("X-Internal-Secret", secret);
            var response = await client.SendAsync(request);
            if (!response.IsSuccessStatusCode)
                _logger.LogWarning("[BillingExempt] Email failed ({Status}): {Body}", response.StatusCode, await response.Content.ReadAsStringAsync());
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[BillingExempt] Email failed for {AffiliateId}", affiliate.Id);
        }
    }
}
