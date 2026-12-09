using Maalca.Application.Common.DTOs;

namespace Maalca.Application.Common.Interfaces;

public interface IServiceLogService
{
    // Configuración (dueño/gerente)
    Task<IReadOnlyList<ServiceCategoryGroupDto>> GetGroupsAsync(Guid affiliateId);
    Task<ServiceCategoryGroupDto> CreateGroupAsync(Guid affiliateId, UpsertServiceCategoryGroupRequest request);
    Task<ServiceCategoryGroupDto?> UpdateGroupAsync(Guid affiliateId, Guid groupId, UpsertServiceCategoryGroupRequest request);
    Task<bool> DeleteGroupAsync(Guid affiliateId, Guid groupId);

    Task<IReadOnlyList<ServiceTypeDto>> GetTypesAsync(Guid affiliateId, bool activeOnly = false);
    Task<ServiceTypeDto> CreateTypeAsync(Guid affiliateId, UpsertServiceTypeRequest request);
    Task<ServiceTypeDto?> UpdateTypeAsync(Guid affiliateId, Guid typeId, UpsertServiceTypeRequest request);
    Task<bool> DeleteTypeAsync(Guid affiliateId, Guid typeId);
    Task ReorderTypesAsync(Guid affiliateId, IReadOnlyList<Guid> ids);

    // Operación (personal incluido)
    Task<ServiceSessionDto> OpenSessionAsync(Guid affiliateId, OpenServiceSessionRequest request, string? actorSub);
    Task<ServiceSessionDto?> SaveCountsAsync(Guid affiliateId, Guid sessionId, SaveServiceCountsRequest request);
    Task<ServiceSessionDto?> CloseSessionAsync(Guid affiliateId, Guid sessionId, CloseServiceSessionRequest request);
    Task<ServiceSessionDto?> GetSessionAsync(Guid affiliateId, Guid sessionId);
    Task<IReadOnlyList<ServiceSessionDto>> GetSessionsAsync(Guid affiliateId, DateOnly? from, DateOnly? to, Guid? serviceTypeId);
    Task<bool> DeleteSessionAsync(Guid affiliateId, Guid sessionId);

    // Público
    Task<IReadOnlyList<PublicServiceCounterDto>?> GetPublicCountersAsync(string slug);
    /// <summary>Total del mes de los servicios públicos con Unit = meal; null si el negocio no tiene ninguno.</summary>
    Task<int?> GetPublicMealsThisMonthAsync(Guid affiliateId, string? timezone);

    // Demo
    void SeedDemo(Guid affiliateId, string? timezone);
}
