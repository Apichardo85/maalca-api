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
}
