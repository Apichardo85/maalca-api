using Maalca.Application.Common.DTOs;

namespace Maalca.Application.Common.Interfaces;

/// <summary>
/// Página literaria de un autor o un sello y las colecciones del sello. Ver LiteraryProfile.cs.
/// null = no existe o no es de ese negocio (404). ArgumentException = datos inválidos (400).
/// InvalidOperationException = el negocio no es del tipo que pide la operación (403).
/// </summary>
public interface ILiteraryService
{
    Task<LiteraryProfileDto> GetProfileAsync(Guid affiliateId);
    Task<LiteraryProfileDto> UpsertProfileAsync(Guid affiliateId, UpsertLiteraryProfileRequest request);

    Task<IReadOnlyList<ImprintCollectionDto>> GetCollectionsAsync(Guid imprintId);
    Task<ImprintCollectionDto> CreateCollectionAsync(Guid imprintId, UpsertImprintCollectionRequest request);
    Task<ImprintCollectionDto?> UpdateCollectionAsync(Guid imprintId, Guid collectionId, UpsertImprintCollectionRequest request);
    Task<bool> DeleteCollectionAsync(Guid imprintId, Guid collectionId);
    /// <summary>Pone una obra del sello en una colección del sello (o la saca con null). false = la obra no sale con este sello.</summary>
    Task<bool> SetWorkCollectionAsync(Guid imprintId, Guid workId, Guid? collectionId);

    Task<PublicLiteraryDto?> GetPublicAsync(string slug);
}
