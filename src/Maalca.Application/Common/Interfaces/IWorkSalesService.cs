using Maalca.Application.Common.DTOs;

namespace Maalca.Application.Common.Interfaces;

/// <summary>
/// Venta directa de obras (EPUB). Dashboard: lo ve el autor y el sello; solo quien vende cambia el precio.
/// Público: checkout en la cuenta Connect de quien vende, confirmación (webhook o regreso de Stripe) y descarga
/// con enlace firmado. ArgumentException = 400; InvalidOperationException = 409.
/// </summary>
public interface IWorkSalesService
{
    Task<WorkDirectSaleDto?> GetSettingsAsync(Guid affiliateId, Guid workId, CancellationToken ct = default);
    Task<WorkDirectSaleDto?> UpdateSettingsAsync(Guid affiliateId, Guid workId, UpdateWorkDirectSaleRequest request, CancellationToken ct = default);
    /// <summary>Compras de las obras que vende este negocio (workId null = todas). Las pendientes de más de un día no salen.</summary>
    Task<IReadOnlyList<WorkPurchaseDto>> ListPurchasesAsync(Guid affiliateId, Guid? workId);
    /// <summary>Vuelve a mandar el enlace de descarga (y le devuelve las descargas al comprador).</summary>
    Task<bool> ResendAsync(Guid affiliateId, Guid purchaseId);

    /// <summary>null = la obra no existe o no se vende directo.</summary>
    Task<PublicEbookSaleDto?> GetPublicSaleAsync(Guid workId);
    Task<CreateWorkCheckoutResponse?> CreateCheckoutAsync(string authorSlug, string workSlug, CreateWorkCheckoutRequest request, CancellationToken ct = default);
    /// <summary>Reembolso desde el panel de quien vende (revierte el reparto al momento si lo hubo).</summary>
    Task<bool> RefundAsync(Guid affiliateId, Guid purchaseId, CancellationToken ct = default);

    Task ConfirmFromWebhookAsync(string checkoutSessionId, string? paymentIntentId, string? buyerName, string? buyerEmail);
    Task RefundFromWebhookAsync(string paymentIntentId);
    Task<WorkPurchaseAccessDto?> GetBySessionAsync(string checkoutSessionId);
    Task<WorkPurchaseAccessDto?> GetByTokenAsync(string token);
    Task<WorkExportFileDto?> DownloadAsync(string token, string? language, CancellationToken ct = default);
}
