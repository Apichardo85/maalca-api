namespace Maalca.Application.Common.DTOs;

// ── Venta directa de obras (ver Domain/Entities/WorkPurchase.cs) ──────────────────

/// <summary>
/// Ajustes de venta directa de una obra, vistos por quien vende. CanSell: este negocio es quien vende (el sello si
/// la obra sale con sello, si no el autor). ChargesEnabled: su cuenta Stripe Connect ya cobra. Ready/Issues: el EPUB
/// en español pasa la revisión (sin eso no se puede activar la venta).
/// </summary>
public record WorkDirectSaleDto(
    Guid WorkId,
    bool CanSell,
    string SellerName,
    bool ChargesEnabled,
    decimal? EbookPriceUsd,
    bool Ready,
    IReadOnlyList<string> Issues,
    IReadOnlyList<string> Languages,
    int PaidCount,
    decimal PaidTotal);

/// <summary>PriceUsd null = deja de venderse directo.</summary>
public record UpdateWorkDirectSaleRequest(decimal? EbookPriceUsd);

public record WorkPurchaseDto(
    Guid Id,
    Guid WorkId,
    string WorkTitle,
    string Status,
    decimal Amount,
    string Currency,
    string? BuyerName,
    string BuyerEmail,
    string Language,
    DateTime CreatedAt,
    DateTime? PaidAt,
    int DownloadCount,
    DateTime? LastDownloadAt,
    string Format = "ebook",
    int Quantity = 1,
    string? ShipCity = null,
    string? ShipCountry = null,
    string? LuluStatus = null,
    string? TrackingUrl = null,
    string? FulfillmentError = null,
    // Reparto al momento: "direct" | "split"; partes y estado de las transferencias.
    string PaymentMode = "direct",
    decimal? SplitNetUsd = null,
    decimal? AuthorShareUsd = null,
    decimal? ImprintShareUsd = null,
    string? SplitStatus = null);

/// <summary>Una venta directa vista por el autor: lo que le llegó a su cuenta al momento.</summary>
public record AuthorDirectShareDto(
    Guid PurchaseId, Guid WorkId, string WorkTitle, string Format, DateTime? PaidAt,
    decimal Gross, decimal? Net, decimal? Percent, decimal Amount, string Status, string? Error, string ImprintName);

/// <summary>Lo que la página pública necesita para mostrar "Comprar EPUB".</summary>
public record PublicEbookSaleDto(decimal PriceUsd, string Currency);

public record CreateWorkCheckoutRequest(string? BuyerName, string BuyerEmail, string? Language, string SuccessUrl, string CancelUrl);

public record CreateWorkCheckoutResponse(Guid PurchaseId, string CheckoutUrl);

/// <summary>
/// Una compra vista por el comprador. Status "pending" mientras Stripe confirma; con "paid" trae DownloadToken
/// (va en el enlace de descarga) y los idiomas listos para descargar.
/// </summary>
public record WorkPurchaseAccessDto(
    string Status,
    string? DownloadToken,
    string WorkTitle,
    string AuthorName,
    string AuthorSlug,
    string WorkSlug,
    string? CoverUrl,
    string? BuyerName,
    IReadOnlyList<string> Languages,
    int DownloadsLeft,
    string Format = "ebook",
    int Quantity = 1,
    string? ShipCity = null,
    string? ShipCountry = null,
    string? LuluStatus = null,
    string? TrackingUrl = null,
    string? Carrier = null);
