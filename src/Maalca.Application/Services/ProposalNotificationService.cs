using System.Text;
using System.Text.Json;
using Maalca.Application.Common.Interfaces;
using Maalca.Domain.Entities;
using Microsoft.Extensions.Logging;

namespace Maalca.Application.Services;

/// <summary>
/// Ver IProposalNotificationService. Falla en silencio (log + return) — un email que no salió
/// nunca debe tumbar el "Enviar" de la propuesta, mismo criterio que InvoiceNotificationService.
/// </summary>
public class ProposalNotificationService : IProposalNotificationService
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ITestModeHeader _testMode;
    private readonly ILogger<ProposalNotificationService> _logger;
    private readonly IAffiliateBrandResolver _brand;
    private readonly IOwnerNotificationService _owner;

    public ProposalNotificationService(IHttpClientFactory httpClientFactory, ILogger<ProposalNotificationService> logger, IAffiliateBrandResolver brand, IOwnerNotificationService owner, ITestModeHeader testMode)
    {
        _testMode = testMode;
        _httpClientFactory = httpClientFactory;
        _logger = logger;
        _brand = brand;
        _owner = owner;
    }

    public async Task NotifyProposalSentAsync(Proposal proposal, string businessName, string proposalLink)
    {
        if (string.IsNullOrWhiteSpace(proposal.CustomerEmail))
            return; // sin correo del cliente no hay a quien notificar — el link se copia/manda por WhatsApp igual

        var baseUrl = Environment.GetEnvironmentVariable("MAALCA_WEB_URL");
        var secret = Environment.GetEnvironmentVariable("INTERNAL_NOTIFICATIONS_SECRET");
        if (string.IsNullOrWhiteSpace(baseUrl) || string.IsNullOrWhiteSpace(secret))
        {
            _logger.LogInformation("[ProposalNotification] Skipped — MAALCA_WEB_URL/INTERNAL_NOTIFICATIONS_SECRET not set");
            return;
        }

        try
        {
            var brand = await _brand.GetAsync(proposal.AffiliateId);
            var payload = new
            {
                logoUrl = brand.LogoUrl,
                brandColor = brand.Color,
                customerEmail = proposal.CustomerEmail,
                customerName = proposal.CustomerName,
                // Saludo: la persona si la cotización es a nombre de una empresa.
                greetingName = string.IsNullOrWhiteSpace(proposal.ContactName) ? proposal.CustomerName : proposal.ContactName,
                businessName,
                businessCountry = proposal.Affiliate?.Country,
                businessLanguage = proposal.Affiliate?.Language,
                title = proposal.Title,
                description = proposal.Description,
                amount = proposal.Amount,
                currency = proposal.Currency,
                expiresAt = proposal.ExpiresAt,
                proposalLink,
            };

            var client = _httpClientFactory.CreateClient();
            client.Timeout = TimeSpan.FromSeconds(10);

            using var content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
            using var request = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl.TrimEnd('/')}/api/internal/notifications/proposal")
            {
                Content = content,
            };
            request.Headers.Add("X-Internal-Secret", secret);
            // Modo prueba: el correo al cliente se redirige al dueño (ver TestModeHeader).
            await _testMode.ApplyAsync(request, proposal.AffiliateId);

            var response = await client.SendAsync(request);
            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync();
                _logger.LogWarning("[ProposalNotification] Failed ({Status}): {Body}", response.StatusCode, body);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[ProposalNotification] Threw");
        }
    }

    public async Task NotifyProposalAcceptedAsync(Proposal proposal, Affiliate affiliate)
    {
        // Aviso al dueño (badge + push): propuesta aceptada. Antes del early-return del correo de contacto.
        var accepter = string.IsNullOrWhiteSpace(proposal.AcceptedByName) ? proposal.CustomerName : proposal.AcceptedByName;
        await _owner.NotifyAsync(
            affiliate.Id, "proposal_accepted",
            "Propuesta aceptada",
            $"{proposal.Title} · {accepter}",
            "Proposal accepted",
            $"{proposal.Title} · {accepter}",
            "proposals", proposal.Id);

        // Al correo de avisos del dueño, no al que se publica (antes iba a ContactEmail y una prueba le llegaba al cliente real).
        var ownerEmail = OwnerEmail.Resolve(affiliate);
        if (string.IsNullOrWhiteSpace(ownerEmail))
            return; // sin correo de avisos ni de contacto no hay a quien avisar

        var baseUrl = Environment.GetEnvironmentVariable("MAALCA_WEB_URL");
        var secret = Environment.GetEnvironmentVariable("INTERNAL_NOTIFICATIONS_SECRET");
        if (string.IsNullOrWhiteSpace(baseUrl) || string.IsNullOrWhiteSpace(secret))
        {
            _logger.LogInformation("[ProposalNotification] Accepted-notify skipped — MAALCA_WEB_URL/INTERNAL_NOTIFICATIONS_SECRET not set");
            return;
        }

        try
        {
            var payload = new
            {
                businessEmail = ownerEmail,
                businessName = affiliate.Name,
                title = proposal.Title,
                amount = proposal.Amount,
                currency = proposal.Currency,
                acceptedByName = proposal.AcceptedByName,
                acceptedAt = proposal.AcceptedAt,
                customerEmail = proposal.CustomerEmail,
                customerPhone = proposal.CustomerPhone,
            };

            var client = _httpClientFactory.CreateClient();
            client.Timeout = TimeSpan.FromSeconds(10);

            using var content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
            using var request = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl.TrimEnd('/')}/api/internal/notifications/proposal-accepted")
            {
                Content = content,
            };
            request.Headers.Add("X-Internal-Secret", secret);

            var response = await client.SendAsync(request);
            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync();
                _logger.LogWarning("[ProposalNotification] Accepted-notify failed ({Status}): {Body}", response.StatusCode, body);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[ProposalNotification] Accepted-notify threw");
        }
    }
}
