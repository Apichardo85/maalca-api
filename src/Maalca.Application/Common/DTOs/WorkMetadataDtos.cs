namespace Maalca.Application.Common.DTOs;

/// <summary>Categoría BISAC (las más usadas por la editorial; la lista completa tiene miles).</summary>
public record BisacOptionDto(string Code, string Es, string En);

/// <summary>Metadatos de tienda de una obra, más lo necesario para la hoja de KDP / IngramSpark.</summary>
public record WorkMetadataDto(
    Guid WorkId,
    string Title,
    string? Subtitle,
    string Byline,
    string? Imprint,
    string? Isbn,
    string? PrintIsbn,
    string Language,
    IReadOnlyList<string> Keywords,
    IReadOnlyList<string> BisacCodes,
    string? StoreDescription,
    string? StoreDescriptionEn,
    string? AuthorBio,
    decimal? EbookPriceUsd,
    decimal? PrintPriceUsd,
    bool AiAvailable,
    IReadOnlyList<BisacOptionDto> BisacOptions);

public record UpdateWorkMetadataRequest(
    string? Language,
    IReadOnlyList<string>? Keywords,
    IReadOnlyList<string>? BisacCodes,
    string? StoreDescription,
    string? StoreDescriptionEn,
    string? AuthorBio);

/// <summary>Propuesta de la IA (no se guarda sola: el autor la revisa y guarda).</summary>
public record WorkMetadataSuggestionDto(
    IReadOnlyList<string> Keywords,
    IReadOnlyList<string> BisacCodes,
    string? StoreDescription,
    string? StoreDescriptionEn,
    string? AuthorBio,
    decimal CostUsd);
