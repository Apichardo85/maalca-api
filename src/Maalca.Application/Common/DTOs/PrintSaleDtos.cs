namespace Maalca.Application.Common.DTOs;

// ── Venta impresa directa (Lulu imprime y envía) ────────────────────────────────

/// <summary>
/// Edición impresa vista por quien vende. Ready: interior VALIDATED y portada NORMALIZED. UnitCostUsd: lo que cobra
/// Lulu por imprimir un ejemplar (sin envío), para poner un precio con margen. CoverWidthIn/HeightIn: medidas de la
/// portada completa (contra + lomo + portada, con sangrado) para este número de páginas.
/// </summary>
public record PrintEditionDto(
    Guid WorkId,
    bool CanSell,
    string SellerName,
    bool ChargesEnabled,
    bool LuluConfigured,
    bool LuluSandbox,
    string Trim,
    string Paper,
    string Finish,
    string PodPackageId,
    int? PageCount,
    decimal? PriceUsd,
    bool Enabled,
    bool InteriorUploaded,
    bool CoverUploaded,
    string? InteriorStatus,
    string? CoverStatus,
    IReadOnlyList<string> Errors,
    bool Ready,
    decimal? UnitCostUsd,
    decimal? CoverWidthIn,
    decimal? CoverHeightIn);

/// <summary>Cambios de la edición impresa. Rutas: las devuelve la subida firmada al almacenamiento privado.</summary>
public record UpdatePrintEditionRequest(
    string? Trim,
    string? Paper,
    string? Finish,
    decimal? PriceUsd,
    bool Enabled,
    string? InteriorPath,
    string? CoverPath);

public record PrintShippingAddressDto(
    string? Name,
    string Street1,
    string? Street2,
    string City,
    string? State,
    string Postcode,
    string Country,
    string? Phone);

public record PrintQuoteRequest(PrintShippingAddressDto Address, int Quantity);

/// <summary>Una opción de envío con el total que paga el lector (libros + envío).</summary>
public record PrintQuoteOptionDto(string Level, decimal BooksUsd, decimal ShippingUsd, decimal TotalUsd, string? MinDeliveryDate, string? MaxDeliveryDate);

public record PrintCheckoutRequest(
    string? BuyerName,
    string BuyerEmail,
    string? Language,
    PrintShippingAddressDto Address,
    string Level,
    int Quantity,
    string SuccessUrl,
    string CancelUrl);

public record PublicPrintSaleDto(decimal PriceUsd, string Currency);
