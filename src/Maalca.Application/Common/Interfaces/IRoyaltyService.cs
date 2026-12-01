using Maalca.Application.Common.DTOs;

namespace Maalca.Application.Common.Interfaces;

/// <summary>
/// Libro de ventas del sello y regalías de sus autores. Rangos por mes "yyyy-MM" (inclusive); null = sin límite.
/// ArgumentException = 400. Las obras propias del sello no generan regalías.
/// </summary>
public interface IRoyaltyService
{
    Task<IReadOnlyList<RoyaltyWorkOptionDto>> GetWorkOptionsAsync(Guid imprintId);
    Task<IReadOnlyList<WorkSaleDto>> GetSalesAsync(Guid imprintId, string? from, string? to);
    Task<WorkSaleDto> AddSaleAsync(Guid imprintId, UpsertWorkSaleRequest request);
    Task<bool> DeleteSaleAsync(Guid imprintId, Guid saleId);
    Task<ImportWorkSalesResult> ImportSalesAsync(Guid imprintId, ImportWorkSalesRequest request);
    /// <summary>Deshace una importación completa (por si se subió el archivo equivocado o dos veces).</summary>
    Task<int> DeleteImportAsync(Guid imprintId, Guid batchId);

    Task<IReadOnlyList<RoyaltyStatementDto>> GetStatementsAsync(Guid imprintId, string? from, string? to);
    Task<RoyaltyPaymentDto> AddPaymentAsync(Guid imprintId, CreateRoyaltyPaymentRequest request);
    Task<bool> DeletePaymentAsync(Guid imprintId, Guid paymentId);

    /// <summary>El autor ve sus estados de cuenta con cada sello (solo lectura).</summary>
    Task<IReadOnlyList<RoyaltyStatementDto>> GetAuthorStatementsAsync(Guid authorId, string? from, string? to);
}
