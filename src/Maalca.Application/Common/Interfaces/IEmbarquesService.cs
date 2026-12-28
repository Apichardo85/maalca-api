using Maalca.Application.Common.DTOs;

namespace Maalca.Application.Common.Interfaces;

/// <summary>Zonas, tarifario y ajustes del módulo Embarques. Null = no existe en ese negocio.</summary>
public interface IEmbarquesService
{
    /// <summary>¿El negocio tiene el módulo activo (complemento contratado o cortesía)?</summary>
    Task<bool> IsEnabledAsync(Guid affiliateId);

    Task<List<ServiceZoneDto>> GetZonesAsync(Guid affiliateId);
    Task<ServiceZoneDto> CreateZoneAsync(Guid affiliateId, UpsertServiceZoneRequest request);
    Task<ServiceZoneDto?> UpdateZoneAsync(Guid affiliateId, Guid id, UpsertServiceZoneRequest request);
    Task<EmbarquesDeleteResultDto?> DeleteZoneAsync(Guid affiliateId, Guid id);

    Task<List<CargoRateDto>> GetRatesAsync(Guid affiliateId);
    Task<CargoRateDto> CreateRateAsync(Guid affiliateId, UpsertCargoRateRequest request);
    Task<CargoRateDto?> UpdateRateAsync(Guid affiliateId, Guid id, UpsertCargoRateRequest request);
    Task<EmbarquesDeleteResultDto?> DeleteRateAsync(Guid affiliateId, Guid id);

    Task<EmbarquesSettingsDto?> GetSettingsAsync(Guid affiliateId);
    Task<EmbarquesSettingsDto?> UpdateSettingsAsync(Guid affiliateId, UpdateEmbarquesSettingsRequest request);
}
