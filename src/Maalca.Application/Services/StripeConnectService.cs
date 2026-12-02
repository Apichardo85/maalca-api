using Maalca.Application.Common.DTOs;
using Maalca.Application.Common.Interfaces;
using Maalca.Domain.Entities;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Stripe;
using Stripe.Checkout;

namespace Maalca.Application.Services;

/// <summary>
/// Cuenta conectada vía Accounts v2 (configuración "merchant", dashboard "full" — el
/// equivalente v2 de lo que era Standard en v1: menor responsabilidad para MaalCa, el
/// afiliado es el merchant of record de sus propias ventas). Se migró de v1 a v2 el
/// 2026-08-09 porque esta cuenta de Stripe ya no permite crear cuentas conectadas con la API
/// v1 ("Stripe no longer recommends Accounts v1 for new Connect integrations").
///
/// El resto del flujo NO cambió: Account Links (onboarding hospedado) y AccountService.GetAsync
/// (status) siguen siendo v1 — Stripe permite pasar el id de una cuenta v2 a esos endpoints v1
/// sin problema (la respuesta viene con forma v1). Solo la CREACIÓN pasó a v2. Ver
/// docs.stripe.com/connect/accounts-v2/migrate-integration.
///
/// MaalCa nunca toca el dinero del afiliado: no hay transferencias ni application fee en esta
/// primera versión.
/// </summary>
public class StripeConnectService : IStripeConnectService
{
    private readonly AppDbContext _db;
    private readonly IOrderService _orderService;
    private readonly IInvoiceService _invoiceService;
    private readonly IDonationService _donationService;
    private readonly Maalca.Application.Creator.IReaderClubService _readerClub;
    private readonly IWorkSalesService _workSales;

    public StripeConnectService(AppDbContext db, IOrderService orderService, IInvoiceService invoiceService, IDonationService donationService,
        Maalca.Application.Creator.IReaderClubService readerClub, IWorkSalesService workSales)
    {
        _readerClub = readerClub;
        _workSales = workSales;
        _db = db;
        _orderService = orderService;
        _invoiceService = invoiceService;
        _donationService = donationService;
    }

    public async Task<ConnectOnboardingLinkResponseDto> CreateOnboardingLinkAsync(Guid affiliateId, CreateConnectOnboardingLinkRequest request)
    {
        var affiliate = await _db.Affiliates.FindAsync(affiliateId)
            ?? throw new KeyNotFoundException("Affiliate not found");

        var apiKey = Environment.GetEnvironmentVariable("STRIPE_SECRET_KEY") ?? "";
        StripeConfiguration.ApiKey = apiKey;

        if (string.IsNullOrEmpty(affiliate.StripeConnectAccountId))
        {
            // Country viene de Affiliate.Country (ISO alpha-2, configurado por el afiliado en
            // Configuración) — ya NO hay fallback silencioso a "US". Stripe no permite cambiar
            // el país de una cuenta conectada después de creada, así que un fallback mal
            // adivinado dejaría a un afiliado no-estadounidense mal configurado para siempre.
            // El frontend (SettingsContent.tsx) ya guarda el país antes de llegar acá; si de
            // todos modos llega sin país (esa llamada falló, o algo llamó este endpoint
            // directo), es mejor fallar fuerte y visible que crear la cuenta con un país
            // adivinado.
            if (string.IsNullOrEmpty(affiliate.Country))
                throw new InvalidOperationException(
                    "El negocio no tiene país configurado. Guarda el país antes de conectar Stripe.");

            var client = new StripeClient(apiKey);
            var v2Options = new Stripe.V2.Core.AccountCreateOptions
            {
                ContactEmail = string.IsNullOrEmpty(affiliate.ContactEmail) ? null : affiliate.ContactEmail,
                Dashboard = "full",
                Identity = new Stripe.V2.Core.AccountCreateIdentityOptions
                {
                    Country = affiliate.Country,
                },
                // Equivalente v2 de "negative balance liability" en v1 — quién responde por
                // pérdidas y a quién le cobra Stripe sus fees. "stripe" en ambos = mismo
                // comportamiento que Standard en v1 (recomendado para plataformas nuevas con
                // direct charges, ver docs.stripe.com/connect/integration-recommendations).
                Defaults = new Stripe.V2.Core.AccountCreateDefaultsOptions
                {
                    Responsibilities = new Stripe.V2.Core.AccountCreateDefaultsResponsibilitiesOptions
                    {
                        FeesCollector = "stripe",
                        LossesCollector = "stripe",
                    },
                },
                Configuration = new Stripe.V2.Core.AccountCreateConfigurationOptions
                {
                    Merchant = new Stripe.V2.Core.AccountCreateConfigurationMerchantOptions
                    {
                        Capabilities = new Stripe.V2.Core.AccountCreateConfigurationMerchantCapabilitiesOptions
                        {
                            CardPayments = new Stripe.V2.Core.AccountCreateConfigurationMerchantCapabilitiesCardPaymentsOptions { Requested = true },
                        },
                    },
                },
            };
            // Autores y sellos en países donde Stripe transfiere desde EE. UU.: también reciben transferencias
            // (reparto al momento de ventas de un sello).
            if (WantsTransfers(affiliate) && TransfersCountry(affiliate.Country))
            {
                v2Options.Configuration.Recipient = new Stripe.V2.Core.AccountCreateConfigurationRecipientOptions
                {
                    Capabilities = new Stripe.V2.Core.AccountCreateConfigurationRecipientCapabilitiesOptions
                    {
                        StripeBalance = new Stripe.V2.Core.AccountCreateConfigurationRecipientCapabilitiesStripeBalanceOptions
                        {
                            StripeTransfers = new Stripe.V2.Core.AccountCreateConfigurationRecipientCapabilitiesStripeBalanceStripeTransfersOptions { Requested = true },
                        },
                    },
                };
            }
            var account = await client.V2.Core.Accounts.CreateAsync(v2Options);
            affiliate.StripeConnectAccountId = account.Id;
            await _db.SaveChangesAsync();
        }

        var linkOptions = new AccountLinkCreateOptions
        {
            Account = affiliate.StripeConnectAccountId,
            Type = "account_onboarding",
            ReturnUrl = request.ReturnUrl,
            RefreshUrl = request.RefreshUrl,
        };
        var link = await new AccountLinkService().CreateAsync(linkOptions);

        return new ConnectOnboardingLinkResponseDto(link.Url);
    }

    public async Task<ConnectAccountStatusDto> GetStatusAsync(Guid affiliateId)
    {
        var affiliate = await _db.Affiliates.FindAsync(affiliateId)
            ?? throw new KeyNotFoundException("Affiliate not found");

        if (string.IsNullOrEmpty(affiliate.StripeConnectAccountId))
            return new ConnectAccountStatusDto(Connected: false, ChargesEnabled: false, PayoutsEnabled: false, DetailsSubmitted: false, Country: affiliate.Country);

        StripeConfiguration.ApiKey = Environment.GetEnvironmentVariable("STRIPE_SECRET_KEY") ?? "";
        var account = await new AccountService().GetAsync(affiliate.StripeConnectAccountId);

        // Autores y sellos: pedir la capacidad de recibir transferencias (reparto al momento de ventas de un sello).
        // Solo existe para cuentas en EE. UU., Canadá, Reino Unido, EEE y Suiza; si Stripe no la da, la venta se
        // cobra directo como siempre.
        if (WantsTransfers(affiliate) && account.Capabilities?.Transfers is null or "inactive" && TransfersCountry(affiliate.Country))
        {
            await RequestTransfersAsync(affiliate.StripeConnectAccountId);
            account = await new AccountService().GetAsync(affiliate.StripeConnectAccountId);
        }

        ApplyAccountStatus(affiliate, account);
        await _db.SaveChangesAsync();

        return new ConnectAccountStatusDto(
            Connected: true,
            ChargesEnabled: affiliate.StripeConnectChargesEnabled,
            PayoutsEnabled: affiliate.StripeConnectPayoutsEnabled,
            DetailsSubmitted: affiliate.StripeConnectDetailsSubmitted,
            Country: affiliate.Country,
            TransfersEnabled: affiliate.StripeConnectTransfersEnabled
        );
    }

    public async Task HandleWebhookEventAsync(string json, string signatureHeader)
    {
        // Webhook separado del de facturación (distinto secret) — Connect envía eventos de
        // account.* (a nivel plataforma) y ahora también checkout.session.completed (a nivel de
        // cada cuenta conectada, porque el endpoint está suscrito a "eventos en cuentas
        // conectadas" en el Dashboard) a este mismo endpoint.
        var webhookSecret = Environment.GetEnvironmentVariable("STRIPE_CONNECT_WEBHOOK_SECRET") ?? "";
        var stripeEvent = EventUtility.ConstructEvent(json, signatureHeader, webhookSecret);

        if (await _db.StripeProcessedEvents.AnyAsync(e => e.EventId == stripeEvent.Id))
            return;

        if (stripeEvent.Type == "account.updated" && stripeEvent.Data.Object is Account account)
        {
            var affiliate = await _db.Affiliates.FirstOrDefaultAsync(a => a.StripeConnectAccountId == account.Id);
            if (affiliate is not null)
                ApplyAccountStatus(affiliate, account);
        }

        // Red de seguridad para pedidos huérfanos (ver comentario en OrderService): si el cliente
        // paga y nunca vuelve al Success/Cancel URL, esto igual marca el pedido Paid. Solo actúa
        // si el pago ya se completó de verdad — checkout.session.completed puede dispararse con
        // payment_status "unpaid" para métodos de pago asíncronos (ej. transferencias), que no
        // aplican aquí porque el Checkout solo se creó con tarjeta.
        // async_payment_succeeded: los metodos con liquidacion diferida (ACH / debito bancario) cierran el
        // Checkout con payment_status "unpaid" y avisan dias despues con este evento, ya con el dinero
        // confirmado; sin el esos pedidos se quedarian en Pending para siempre.
        if ((stripeEvent.Type == "checkout.session.completed" || stripeEvent.Type == "checkout.session.async_payment_succeeded")
            && stripeEvent.Data.Object is Session session
            && session.PaymentStatus == "paid")
        {
            // Un mismo checkout.session.completed solo le pertenece a Order, Invoice O Donation,
            // nunca a más de uno (ClientReferenceId/StripeCheckoutSessionId son exclusivos por
            // entidad) — cada Confirm...Async es un no-op silencioso si el Session no le
            // pertenece (busca por StripeCheckoutSessionId y no encuentra nada), así que llamar
            // a los tres es seguro.
            await _orderService.ConfirmFromWebhookAsync(session.Id, session.PaymentIntentId,
                session.CustomerDetails?.Name, session.CustomerDetails?.Email, session.CustomerDetails?.Phone);
            await _invoiceService.ConfirmFromWebhookAsync(session.Id, session.PaymentIntentId);
            await _donationService.ConfirmFromWebhookAsync(session.Id, session.PaymentIntentId);
            await _workSales.ConfirmFromWebhookAsync(session.Id, session.PaymentIntentId,
                session.CustomerDetails?.Name, session.CustomerDetails?.Email);
        }

        // Reembolso de una compra de obra: deja de descargar. No-op si el cargo no es de una obra.
        if (stripeEvent.Type == "charge.refunded" && stripeEvent.Data.Object is Charge refunded
            && refunded.Refunded && !string.IsNullOrEmpty(refunded.PaymentIntentId))
        {
            await _workSales.RefundFromWebhookAsync(refunded.PaymentIntentId);
        }

        // Membresía del club de lectores (suscripción en la cuenta del autor). No-op para cualquier otro evento.
        await _readerClub.HandleStripeEventAsync(stripeEvent);

        _db.StripeProcessedEvents.Add(new StripeProcessedEvent
        {
            EventId = stripeEvent.Id,
            ProcessedAt = DateTime.UtcNow
        });
        await _db.SaveChangesAsync();
    }

    private static bool WantsTransfers(Domain.Entities.Affiliate a) =>
        a.BusinessType is Domain.Enums.BusinessType.Creator or Domain.Enums.BusinessType.Publisher;

    /// <summary>Países a los que Stripe transfiere desde una plataforma de EE. UU. (Connect cross-border payouts).</summary>
    private static readonly HashSet<string> TransferCountries = new(StringComparer.OrdinalIgnoreCase)
    {
        "US", "CA", "GB", "CH", "AT", "BE", "BG", "HR", "CY", "CZ", "DK", "EE", "FI", "FR", "DE", "GR", "HU", "IE", "IT",
        "LV", "LI", "LT", "LU", "MT", "NL", "NO", "PL", "PT", "RO", "SK", "SI", "ES", "SE", "IS", "GI",
    };

    private static bool TransfersCountry(string? country) => country is not null && TransferCountries.Contains(country);

    private async Task RequestTransfersAsync(string accountId)
    {
        try
        {
            var client = new StripeClient(Environment.GetEnvironmentVariable("STRIPE_SECRET_KEY") ?? "");
            await client.V2.Core.Accounts.UpdateAsync(accountId, new Stripe.V2.Core.AccountUpdateOptions
            {
                Configuration = new Stripe.V2.Core.AccountUpdateConfigurationOptions
                {
                    Recipient = new Stripe.V2.Core.AccountUpdateConfigurationRecipientOptions
                    {
                        Capabilities = new Stripe.V2.Core.AccountUpdateConfigurationRecipientCapabilitiesOptions
                        {
                            StripeBalance = new Stripe.V2.Core.AccountUpdateConfigurationRecipientCapabilitiesStripeBalanceOptions
                            {
                                StripeTransfers = new Stripe.V2.Core.AccountUpdateConfigurationRecipientCapabilitiesStripeBalanceStripeTransfersOptions { Requested = true },
                            },
                        },
                    },
                },
            });
        }
        catch (StripeException)
        {
            // Cuenta v1 o país sin transferencias: se queda en cobro directo; no bloquea el estado.
        }
    }

    private static void ApplyAccountStatus(Domain.Entities.Affiliate affiliate, Account account)
    {
        affiliate.StripeConnectTransfersEnabled = account.Capabilities?.Transfers == "active";
        affiliate.StripeConnectChargesEnabled = account.ChargesEnabled;
        affiliate.StripeConnectPayoutsEnabled = account.PayoutsEnabled;
        affiliate.StripeConnectDetailsSubmitted = account.DetailsSubmitted;
        affiliate.StripeConnectUpdatedAt = DateTime.UtcNow;
    }
}
