using Maalca.Domain.Common;

namespace Maalca.Domain.Entities;

/// <summary>
/// Compra directa de una obra en su página pública (por ahora el EPUB). El cobro es un cargo directo en la cuenta
/// Stripe Connect de quien vende (SellerAffiliateId: el sello si la obra sale con sello, si no el autor), igual que
/// pedidos y donaciones: el dinero nunca pasa por MaalCa. El webhook de Connect confirma el pago.
///
/// La descarga es un enlace firmado (sin tabla de tokens) que lleva el id de la compra; cada EPUB descargado
/// lleva el nombre del comprador en la página de créditos. Una compra da la obra en todos los idiomas que estén
/// listos para exportar. AuthorAffiliateId queda congelado al comprar: es la base de las regalías.
/// </summary>
public class WorkPurchase : BaseEntity
{
    public Guid WorkId { get; set; }
    public Work Work { get; set; } = null!;

    public Guid SellerAffiliateId { get; set; }
    public Affiliate Seller { get; set; } = null!;

    /// <summary>Autor de la obra al momento de la compra (Work.AffiliateId).</summary>
    public Guid AuthorAffiliateId { get; set; }

    /// <summary>"ebook" (EPUB). Reservado "print" para la venta impresa directa.</summary>
    public string Format { get; set; } = "ebook";

    /// <summary>"pending" | "paid" | "refunded". Solo "paid" descarga.</summary>
    public string Status { get; set; } = "pending";

    public decimal Amount { get; set; }
    public string Currency { get; set; } = "USD";

    public string? BuyerName { get; set; }
    public string BuyerEmail { get; set; } = string.Empty;
    /// <summary>Idioma del correo y del primer EPUB ("es" | "en").</summary>
    public string Language { get; set; } = "es";

    public string? StripeCheckoutSessionId { get; set; }
    public string? StripePaymentIntentId { get; set; }
    public DateTime? PaidAt { get; set; }
    public DateTime? RefundedAt { get; set; }

    public int DownloadCount { get; set; }
    public DateTime? LastDownloadAt { get; set; }

    // ── Venta impresa (Format = "print"): Lulu imprime y envía ──────────────────
    public int Quantity { get; set; } = 1;
    public string? ShipName { get; set; }
    public string? ShipStreet1 { get; set; }
    public string? ShipStreet2 { get; set; }
    public string? ShipCity { get; set; }
    public string? ShipState { get; set; }
    public string? ShipPostcode { get; set; }
    /// <summary>ISO 3166-1 alfa-2.</summary>
    public string? ShipCountry { get; set; }
    public string? ShipPhone { get; set; }
    /// <summary>MAIL | PRIORITY_MAIL | GROUND_HD | GROUND_BUS | GROUND | EXPEDITED | EXPRESS.</summary>
    public string? ShippingLevel { get; set; }
    /// <summary>Envío cobrado al lector (lo que cotizó Lulu, con impuesto).</summary>
    public decimal? ShippingUsd { get; set; }
    /// <summary>Costo total de Lulu (impresión + envío + impuestos): MaalCa lo paga a Lulu y lo cobra como comisión del cargo.</summary>
    public decimal? PrintCostUsd { get; set; }
    public string? LuluPrintJobId { get; set; }
    /// <summary>Estado del trabajo en Lulu: CREATED, UNPAID, PRODUCTION_READY, IN_PRODUCTION, SHIPPED, REJECTED, CANCELED, ERROR.</summary>
    public string? LuluStatus { get; set; }
    public string? TrackingUrl { get; set; }
    public string? Carrier { get; set; }
    /// <summary>Por qué no se pudo mandar a imprimir (para reintentar desde el panel).</summary>
    public string? FulfillmentError { get; set; }
    public DateTime? ShippedAt { get; set; }

    // ── Reparto al momento (ventas de obras de un sello) ─────────────────────────
    /// <summary>
    /// "direct": cobro directo en la cuenta de Stripe de quien vende (como siempre). "split": el cobro entra a la
    /// plataforma a nombre del sello (on_behalf_of) y al pagarse se reparte: al autor su % del contrato y al sello
    /// el resto, cada uno a su cuenta conectada (WorkPurchaseSplit). Se decide al crear el checkout.
    /// </summary>
    public string PaymentMode { get; set; } = "direct";
    public string? StripeChargeId { get; set; }
    /// <summary>Comisión de Stripe del cobro (split: la paga la plataforma y sale del neto).</summary>
    public decimal? StripeFeeUsd { get; set; }
    /// <summary>Base del reparto: cobrado − comisión de Stripe − costo de Lulu (impreso).</summary>
    public decimal? SplitNetUsd { get; set; }
}


/// <summary>
/// Una parte del reparto al momento de una venta (WorkPurchase con PaymentMode "split"): lo que le toca al autor o
/// al sello y la transferencia de Stripe que se lo llevó a su cuenta conectada. Si la transferencia al autor falla,
/// su parte se le transfiere al sello y la regalía queda pendiente en el estado de cuenta (como una venta de tienda).
/// </summary>
public class WorkPurchaseSplit : BaseEntity
{
    public Guid PurchaseId { get; set; }
    public WorkPurchase Purchase { get; set; } = null!;
    /// <summary>"author" | "imprint".</summary>
    public string Party { get; set; } = "author";
    public Guid AffiliateId { get; set; }
    public Affiliate Affiliate { get; set; } = null!;
    public decimal Amount { get; set; }
    /// <summary>% del contrato aplicado (solo autor).</summary>
    public decimal? Percent { get; set; }
    /// <summary>"pending" | "sent" | "failed" | "reversed".</summary>
    public string Status { get; set; } = "pending";
    public string? StripeTransferId { get; set; }
    public string? Error { get; set; }
    public DateTime? SentAt { get; set; }
    public DateTime? ReversedAt { get; set; }
}
