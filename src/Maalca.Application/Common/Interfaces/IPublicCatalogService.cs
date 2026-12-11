using Maalca.Application.Common.DTOs;

namespace Maalca.Application.Common.Interfaces;

public interface IPublicCatalogService
{
    Task<AffiliatePublicDto?> GetAffiliateBySlugAsync(string slug);
    /// <summary>El mismo perfil que la página pública, sin exigir Published: para el panel del dueño.</summary>
    Task<AffiliatePublicDto?> GetAffiliateProfileForOwnerAsync(Guid affiliateId);
    Task<PublicCatalogResponse?> GetCatalogAsync(string slug, Guid? screenId = null);
    Task<List<FeaturedAffiliateDto>> GetFeaturedAffiliatesAsync();
}
