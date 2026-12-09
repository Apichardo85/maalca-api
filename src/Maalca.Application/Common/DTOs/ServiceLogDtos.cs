namespace Maalca.Application.Common.DTOs;

// ── Registro de servicios (ver Domain/Entities/ServiceLog.cs) ──

public record ServiceCategoryDto(Guid Id, string Name, string? NameEn, int SortOrder, bool IsActive);

public record ServiceCategoryGroupDto(Guid Id, string Name, string? NameEn, int SortOrder, bool IsDemo, IReadOnlyList<ServiceCategoryDto> Categories);

/// <summary>Categoría dentro del request de un grupo: Id null = nueva; una existente que no venga se desactiva.</summary>
public record UpsertServiceCategoryRequest(Guid? Id, string Name, string? NameEn);

public record UpsertServiceCategoryGroupRequest(string Name, string? NameEn, List<UpsertServiceCategoryRequest> Categories);

public record ServiceTypeDto(
    Guid Id, string Name, string? NameEn, string Unit,
    Guid? CategoryGroupId, Guid? CommunityProgramId,
    bool TracksRepeats, bool IsPublicCounter, int SortOrder, bool IsActive, bool IsDemo);

public record UpsertServiceTypeRequest(
    string Name, string? NameEn, string Unit,
    Guid? CategoryGroupId, Guid? CommunityProgramId,
    bool TracksRepeats, bool IsPublicCounter, bool IsActive = true);

public record ReorderServiceTypesRequest(List<Guid> Ids);

/// <summary>Abre (o devuelve) la sesión de hoy de un servicio. ServiceDate null = hoy en la zona del negocio.</summary>
public record OpenServiceSessionRequest(Guid ServiceTypeId, DateOnly? ServiceDate = null);

public record ServiceCountDto(Guid? CategoryId, int Count, int Repeats, DateTime ClientUpdatedAt);

public record ServiceSessionDto(
    Guid Id, Guid ServiceTypeId, string ServiceName, string? ServiceNameEn, DateOnly ServiceDate,
    DateTime OpenedAt, DateTime? ClosedAt, string? Notes, string? OpenedByEmail, bool IsDemo,
    int Total, int TotalRepeats, IReadOnlyList<ServiceCountDto> Counts);

/// <summary>Conteos en valor absoluto. Gana, por categoría, el de ClientUpdatedAt más reciente.</summary>
public record SaveServiceCountsRequest(List<ServiceCountDto> Counts);

public record CloseServiceSessionRequest(string? Notes);

/// <summary>Cifra pública del mes de un servicio marcado como público (solo si pasa del umbral).</summary>
public record PublicServiceCounterDto(Guid ServiceTypeId, string Name, string? NameEn, string Unit, int TotalThisMonth);
