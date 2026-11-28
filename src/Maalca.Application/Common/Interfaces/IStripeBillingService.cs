using Maalca.Application.Common.DTOs;

namespace Maalca.Application.Common.Interfaces;

public interface IStripeBillingService
{
    Task<CheckoutSessionResponseDto> CreateCheckoutSessionAsync(Guid affiliateId, CreateCheckoutSessionRequest request);

    /// <summary>
    /// Sesión del Stripe Billing Portal — self-service para que el dueño actualice su método
    /// de pago o vea sus facturas. Requiere que el afiliado ya tenga StripeCustomerId (es decir,
    /// haya pasado por checkout al menos una vez); si no, lanza KeyNotFoundException.
    /// </summary>
    Task<PortalSessionResponseDto> CreatePortalSessionAsync(Guid affiliateId, string returnUrl);

    Task HandleWebhookEventAsync(string json, string signatureHeader);

    /// <summary>Plan, estado, pantallas y precios vigentes para el dashboard.</summary>
    Task<BillingSummaryDto> GetSummaryAsync(Guid affiliateId);

    /// <summary>
    /// Ajusta la quantity del item de pantallas extra en la suscripción activa, cobrando el
    /// prorrateo al momento. Lanza InvalidOperationException(NoSubscriptionMessage) si no hay
    /// suscripción, ArgumentException si dejaría más pantallas en uso que las permitidas.
    /// </summary>
    Task<BillingSummaryDto> UpdateExtraScreensAsync(Guid affiliateId, int extraScreens);

    /// <summary>
    /// MRR real de las suscripciones de Stripe de esos ids (Affiliate.StripeSubscriptionId): suma lo que cobra
    /// cada una (precio × cantidad, anual ÷ 12), con el precio que tenga cada cliente, viejo o nuevo. Solo
    /// active y past_due. Null si Stripe no responde o no hay llave (el llamador cae a un estimado).
    /// No resta cupones.
    /// </summary>
    Task<StripeMrrDto?> GetSubscriptionsMrrAsync(IReadOnlyCollection<string> subscriptionIds);
}
