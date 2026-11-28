using Maalca.Application.Common.DTOs;

namespace Maalca.Application.Common.Interfaces;

public interface IAffiliateAddOnService
{
    /// <summary>Extras del negocio (activos primero) y el catálogo de los que se le pueden contratar.</summary>
    Task<AffiliateAddOnsDto> GetAsync(Guid affiliateId);

    /// <summary>Contrata un extra. InvalidOperationException si ya lo tiene activo.</summary>
    Task<AffiliateAddOnsDto> AddAsync(Guid affiliateId, AddAffiliateAddOnRequest request, string? email);

    /// <summary>Termina un extra (EndedAt). No borra: queda en el historial.</summary>
    Task<AffiliateAddOnsDto> EndAsync(Guid affiliateId, Guid affiliateAddOnId, string? email);

    /// <summary>Suma mensual de los extras activos de todos los negocios.</summary>
    Task<decimal> ActiveMonthlyTotalAsync();
}
