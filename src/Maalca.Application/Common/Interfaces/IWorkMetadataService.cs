using Maalca.Application.Common.DTOs;

namespace Maalca.Application.Common.Interfaces;

/// <summary>Metadatos de tienda (Creator/WorkMetadata.cs). Lo editan el autor y el sello de la obra. ArgumentException = 400.</summary>
public interface IWorkMetadataService
{
    Task<WorkMetadataDto?> GetAsync(Guid affiliateId, Guid workId);
    Task<WorkMetadataDto?> UpdateAsync(Guid affiliateId, Guid workId, UpdateWorkMetadataRequest request);
    /// <summary>La IA lee la ficha y el comienzo del libro y propone palabras clave, categorías, descripción y biografía.</summary>
    Task<WorkMetadataSuggestionDto?> SuggestAsync(Guid affiliateId, Guid workId, CancellationToken ct = default);
}
