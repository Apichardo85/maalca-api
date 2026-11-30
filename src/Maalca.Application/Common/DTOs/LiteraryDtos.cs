namespace Maalca.Application.Common.DTOs;

// ── Página literaria (autor / sello). Ver LiteraryProfile.cs ─────────────────────────────────

/// <summary>Lo que el dueño edita en el panel. Los campos de sello solo se usan si el espacio es Publisher.</summary>
public record LiteraryProfileDto(
    string? PhotoUrl,
    string? Bio,
    string? BioEn,
    string? FragmentText,
    string? FragmentTextEn,
    Guid? FragmentWorkId,
    string? Manifesto,
    string? ManifestoEn,
    string? SubmissionsText,
    string? SubmissionsTextEn,
    string? SubmissionsEmail);

public record UpsertLiteraryProfileRequest(
    string? PhotoUrl,
    string? Bio,
    string? BioEn,
    string? FragmentText,
    string? FragmentTextEn,
    Guid? FragmentWorkId,
    string? Manifesto,
    string? ManifestoEn,
    string? SubmissionsText,
    string? SubmissionsTextEn,
    string? SubmissionsEmail);

// ── Colecciones del sello ────────────────────────────────────────────────────────

public record ImprintCollectionDto(
    Guid Id,
    string Name,
    string? NameEn,
    string Slug,
    string? Genre,
    string? GenreEn,
    string? Description,
    string? DescriptionEn,
    string Color,
    int SortOrder,
    int WorkCount);

public record UpsertImprintCollectionRequest(
    string Name,
    string? NameEn,
    string? Genre,
    string? GenreEn,
    string? Description,
    string? DescriptionEn,
    string? Color,
    int? SortOrder);

/// <summary>La colección de una obra del sello. null = ninguna.</summary>
public record SetWorkCollectionRequest(Guid? CollectionId);

// ── Lo que lee la página pública ─────────────────────────────────────────────────

public record PublicFragmentDto(string? Text, string? TextEn, string? WorkTitle, string? WorkTitleEn, string? WorkSlug);

/// <summary>Un autor del sello (contrato activo, espacio publicado) o un sello del autor.</summary>
public record PublicLiteraryLinkDto(string Name, string? Slug, string? LogoUrl, string? PhotoUrl, int WorkCount);

public record PublicLiteraryDto(
    string Kind, // "author" | "imprint"
    string? PhotoUrl,
    string? Bio,
    string? BioEn,
    PublicFragmentDto? Fragment,
    string? Manifesto,
    string? ManifestoEn,
    string? SubmissionsText,
    string? SubmissionsTextEn,
    string? SubmissionsEmail,
    IReadOnlyList<ImprintCollectionDto> Collections,
    // En un sello: sus autores. En un autor: los sellos con los que publica.
    IReadOnlyList<PublicLiteraryLinkDto> Authors,
    IReadOnlyList<PublicLiteraryLinkDto> Imprints);
