using Maalca.Application.Common.DTOs;

namespace Maalca.Application.Common.Interfaces;

/// <summary>
/// Venta impresa directa: el lector paga en MaalCa (cargo directo en la cuenta Stripe de quien vende), Lulu imprime y
/// envía, y MaalCa recupera el costo de Lulu como comisión del cargo. ArgumentException = 400; InvalidOperationException = 409.
/// </summary>
public interface IPrintSalesService
{
    Task<PrintEditionDto?> GetEditionAsync(Guid affiliateId, Guid workId, CancellationToken ct = default);
    Task<PrintEditionDto?> UpdateEditionAsync(Guid affiliateId, Guid workId, UpdatePrintEditionRequest request, CancellationToken ct = default);
    /// <summary>Ruta donde subir un PDF de esta obra en el almacenamiento privado (solo quien vende). kind: interior | cover.</summary>
    Task<string?> FilePathForAsync(Guid affiliateId, Guid workId, string kind);

    Task<PublicPrintSaleDto?> GetPublicSaleAsync(Guid workId);
    Task<IReadOnlyList<PrintQuoteOptionDto>?> QuoteAsync(string authorSlug, string workSlug, PrintQuoteRequest request, CancellationToken ct = default);
    Task<CreateWorkCheckoutResponse?> CreateCheckoutAsync(string authorSlug, string workSlug, PrintCheckoutRequest request, CancellationToken ct = default);

    /// <summary>Manda a imprimir una compra pagada (o reintenta). Nunca tira: deja el error en la compra.</summary>
    Task FulfillAsync(Guid purchaseId, CancellationToken ct = default);
    /// <summary>Reintento desde el panel de quien vende.</summary>
    Task<bool> RetryFulfillAsync(Guid affiliateId, Guid purchaseId);
    /// <summary>Aviso de Lulu (PRINT_JOB_STATUS_CHANGED) ya verificado.</summary>
    Task ApplyLuluUpdateAsync(string rawJson);
    /// <summary>Consulta el estado en Lulu si el pedido no ha terminado (respaldo si no llegan avisos).</summary>
    Task RefreshAsync(Guid purchaseId, CancellationToken ct = default);
    /// <summary>Reembolso: cancela el trabajo en Lulu si todavía no entró a producción.</summary>
    Task CancelAsync(Guid purchaseId);

    Task<object> GetLuluStatusAsync(CancellationToken ct = default);
    Task<object> RegisterWebhookAsync(string url, CancellationToken ct = default);
}
