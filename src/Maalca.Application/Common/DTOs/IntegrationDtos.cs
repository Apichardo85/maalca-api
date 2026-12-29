namespace Maalca.Application.Common.DTOs;

/// <summary>Estado de la conexión de un negocio con un proveedor. Las credenciales nunca salen: solo los últimos 4.</summary>
public record IntegrationConnectionSummaryDto(
    Guid Id,
    string Status,
    bool IsActive,
    string? LastError,
    DateTime? LastSyncAt,
    string? CredentialsLast4,
    string? ExternalName,
    DateTime ConnectedAt,
    int FailedJobs,
    int DeadJobs);

/// <summary>Tarjeta de un proveedor en Integraciones. Connection es null si el negocio no lo ha conectado.</summary>
public record IntegrationProviderCardDto(
    string Key,
    string Name,
    string Category,
    IReadOnlyList<string> Capabilities,
    string AuthKind,
    IntegrationConnectionSummaryDto? Connection);

public record IntegrationOverviewDto(IReadOnlyList<IntegrationProviderCardDto> Providers);

public record IntegrationJobDto(
    Guid Id,
    string ProviderKey,
    string Operation,
    string Capability,
    string Status,
    int Attempts,
    string? LastError,
    DateTime NextAttemptAt,
    DateTime CreatedAt,
    DateTime? CompletedAt);

public record SyncPolicyDto(string Entity, string Mode);

public record UpdateSyncPoliciesRequest(IReadOnlyList<SyncPolicyDto>? Policies);
