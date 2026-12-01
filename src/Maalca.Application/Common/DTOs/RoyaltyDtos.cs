namespace Maalca.Application.Common.DTOs;

// ── Ventas por canal y regalías del sello (ver Domain/Entities/Royalties.cs) ─────────

/// <summary>
/// Una línea del libro de ventas. Source "direct" = venta directa de MaalCa (sale de WorkPurchase, no se edita);
/// "manual" | "import" = cargada por el sello.
/// </summary>
public record WorkSaleDto(
    Guid Id,
    Guid WorkId,
    string WorkTitle,
    Guid AuthorAffiliateId,
    string AuthorName,
    string Channel,
    string Format,
    string Period,
    int Quantity,
    decimal? GrossAmount,
    decimal NetAmount,
    string Currency,
    string Source,
    string? Note);

public record UpsertWorkSaleRequest(
    Guid WorkId,
    string Channel,
    string Format,
    string Period,
    int Quantity,
    decimal? GrossAmount,
    decimal NetAmount,
    string? Currency,
    string? Note);

/// <summary>Una fila del CSV ya leída en el navegador. Se busca la obra por ISBN (ebook o impreso) o, si no hay, por título exacto.</summary>
public record ImportWorkSaleRow(
    string? Isbn,
    string? Title,
    string Period,
    string? Format,
    int Quantity,
    decimal? GrossAmount,
    decimal NetAmount,
    string? Currency);

public record ImportWorkSalesRequest(string Channel, IReadOnlyList<ImportWorkSaleRow> Rows);

public record ImportWorkSalesResult(Guid BatchId, int Imported, IReadOnlyList<ImportUnmatchedRow> Unmatched);

public record ImportUnmatchedRow(int Row, string? Isbn, string? Title, string Reason);

/// <summary>Regalía de una obra en un canal y formato dentro del rango pedido.</summary>
public record RoyaltyLineDto(
    Guid WorkId,
    string WorkTitle,
    string Channel,
    string Format,
    int Quantity,
    decimal NetAmount,
    decimal RatePercent,
    decimal Royalty);

/// <summary>
/// Estado de cuenta de un autor con el sello (en una moneda). Accrued = regalías del rango; Paid = pagos del rango;
/// Balance = todo lo devengado menos todo lo pagado desde siempre (lo que se le debe hoy).
/// </summary>
public record RoyaltyStatementDto(
    Guid ImprintId,
    string ImprintName,
    Guid AuthorAffiliateId,
    string AuthorName,
    string Currency,
    decimal RateEbookPercent,
    decimal RatePrintPercent,
    bool HasContract,
    IReadOnlyList<RoyaltyLineDto> Lines,
    decimal Accrued,
    decimal Paid,
    decimal Balance,
    IReadOnlyList<RoyaltyPaymentDto> Payments);

public record RoyaltyPaymentDto(
    Guid Id,
    Guid AuthorAffiliateId,
    decimal Amount,
    string Currency,
    DateTime PaidAt,
    string? Method,
    string? Reference,
    string? Note);

public record CreateRoyaltyPaymentRequest(
    Guid AuthorAffiliateId,
    decimal Amount,
    string? Currency,
    DateTime PaidAt,
    string? Method,
    string? Reference,
    string? Note);

/// <summary>Obra del catálogo del sello que puede llevar ventas (para el formulario).</summary>
public record RoyaltyWorkOptionDto(Guid WorkId, string Title, Guid AuthorAffiliateId, string AuthorName, string? Isbn, string? PrintIsbn);
