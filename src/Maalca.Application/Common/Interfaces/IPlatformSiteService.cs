using Maalca.Application.Common.DTOs;

namespace Maalca.Application.Common.Interfaces;

/// <summary>
/// Contenido de plataforma de la home de maalca.com (/ops/sitio): medios, tipos de negocio, bloques,
/// preguntas y secciones. Las escrituras lanzan ArgumentException (400), KeyNotFoundException (404)
/// o InvalidOperationException (409).
/// </summary>
public interface IPlatformSiteService
{
    /// <summary>Payload de la home. preview = true no filtra por publicado ni visible (vista previa de /ops).</summary>
    Task<PublicSiteDto> GetSiteAsync(string? lang, string? country, bool preview);

    Task<IReadOnlyList<PlatformMediaDto>> ListMediaAsync();
    Task<PlatformMediaDto> CreateMediaAsync(UpsertPlatformMediaRequest request, string? adminEmail);
    Task<PlatformMediaDto> UpdateMediaAsync(Guid id, UpsertPlatformMediaRequest request, string? adminEmail);
    Task DeleteMediaAsync(Guid id);

    Task<IReadOnlyList<BusinessTypeShowcaseDto>> ListBusinessTypesAsync();
    Task<BusinessTypeShowcaseDto> CreateBusinessTypeAsync(UpsertBusinessTypeShowcaseRequest request, string? adminEmail);
    Task<BusinessTypeShowcaseDto> UpdateBusinessTypeAsync(Guid id, UpsertBusinessTypeShowcaseRequest request, string? adminEmail);
    Task DeleteBusinessTypeAsync(Guid id);

    Task<IReadOnlyList<PlatformFeatureDto>> ListFeaturesAsync();
    Task<PlatformFeatureDto> CreateFeatureAsync(UpsertPlatformFeatureRequest request, string? adminEmail);
    Task<PlatformFeatureDto> UpdateFeatureAsync(Guid id, UpsertPlatformFeatureRequest request, string? adminEmail);
    Task DeleteFeatureAsync(Guid id);

    Task<IReadOnlyList<PlatformFaqDto>> ListFaqsAsync();
    Task<PlatformFaqDto> CreateFaqAsync(UpsertPlatformFaqRequest request, string? adminEmail);
    Task<PlatformFaqDto> UpdateFaqAsync(Guid id, UpsertPlatformFaqRequest request, string? adminEmail);
    Task DeleteFaqAsync(Guid id);

    Task<IReadOnlyList<PlatformSectionDto>> ListSectionsAsync();
    Task<PlatformSectionDto> UpsertSectionAsync(string key, UpsertPlatformSectionRequest request, string? adminEmail);

    Task<IReadOnlyList<PlatformDemoAffiliateDto>> ListDemoAffiliatesAsync();

    /// <summary>Tipos que se pueden crear desde /onboarding, en el orden de la vitrina.</summary>
    Task<IReadOnlyList<PublicSignupTypeDto>> ListSignupTypesAsync(string? lang);
}
