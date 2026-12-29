using Maalca.Application.Common.DTOs;
using Maalca.Application.Common.Integrations;
using Maalca.Domain.Entities;
using Maalca.Domain.Enums;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Application.Services.Integrations;

/// <summary>
/// Lo que ve y hace el dueño en Integraciones: el catálogo de proveedores con el estado de su conexión, los trabajos
/// que fallaron (y reintentarlos) y quién manda en cada entidad. Más la recepción de webhooks de cualquier proveedor.
/// Conectar o desconectar un proveedor sigue en su servicio propio (CloverService, CarrierService, SocialPublishing).
/// </summary>
public class IntegrationService
{
    private const int MaxWebhookBytes = 512 * 1024;

    private readonly AppDbContext _db;
    private readonly IntegrationInbox _inbox;
    private readonly IEnumerable<IIntegrationWebhookVerifier> _verifiers;

    public IntegrationService(AppDbContext db, IntegrationInbox inbox, IEnumerable<IIntegrationWebhookVerifier> verifiers)
    {
        _db = db;
        _inbox = inbox;
        _verifiers = verifiers;
    }

    public async Task<IntegrationOverviewDto> GetOverviewAsync(Guid affiliateId)
    {
        var providers = await _db.IntegrationProviders.AsNoTracking().Where(p => p.IsActive).OrderBy(p => p.SortOrder).ToListAsync();
        var connections = await _db.IntegrationConnections.AsNoTracking()
            .Where(c => c.AffiliateId == affiliateId && c.ProviderId != null).ToListAsync();
        var jobCounts = await _db.IntegrationJobs.AsNoTracking()
            .Where(j => j.AffiliateId == affiliateId && (j.Status == IntegrationJobStatus.Failed || j.Status == IntegrationJobStatus.Dead))
            .GroupBy(j => new { j.ConnectionId, j.Status })
            .Select(g => new { g.Key.ConnectionId, g.Key.Status, Count = g.Count() })
            .ToListAsync();

        var cards = providers.Select(p =>
        {
            var c = connections.FirstOrDefault(x => x.ProviderId == p.Id);
            IntegrationConnectionSummaryDto? summary = null;
            if (c is not null)
            {
                int Count(IntegrationJobStatus s) => jobCounts.Where(x => x.ConnectionId == c.Id && x.Status == s).Sum(x => x.Count);
                summary = new IntegrationConnectionSummaryDto(c.Id, c.Status, c.IsActive, c.LastError, c.LastSyncAt,
                    c.CredentialsLast4, c.ExternalName, c.CreatedAt, Count(IntegrationJobStatus.Failed), Count(IntegrationJobStatus.Dead));
            }
            return new IntegrationProviderCardDto(p.Key, p.Name, p.Category.ToString(), CapabilityNames(p.Capabilities),
                p.AuthKind.ToString(), summary);
        }).ToList();
        return new IntegrationOverviewDto(cards);
    }

    public async Task<IReadOnlyList<IntegrationJobDto>> ListJobsAsync(Guid affiliateId, string? status, int limit)
    {
        var q = _db.IntegrationJobs.AsNoTracking().Where(j => j.AffiliateId == affiliateId);
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!Enum.TryParse<IntegrationJobStatus>(status, ignoreCase: true, out var st)) throw new ArgumentException("Estado inválido.");
            q = q.Where(j => j.Status == st);
        }
        return await q.OrderByDescending(j => j.CreatedAt).Take(Math.Clamp(limit, 1, 200))
            .Select(j => new IntegrationJobDto(j.Id, j.Connection!.ProviderRef != null ? j.Connection.ProviderRef.Key : j.Connection.Provider,
                j.Operation, j.Capability.ToString(), j.Status.ToString(), j.Attempts, j.LastError, j.NextAttemptAt, j.CreatedAt, j.CompletedAt))
            .ToListAsync();
    }

    /// <summary>Vuelve a poner en cola un trabajo que falló o murió. Cuenta los intentos desde cero.</summary>
    public async Task<IntegrationJobDto> RetryJobAsync(Guid affiliateId, Guid jobId)
    {
        var job = await _db.IntegrationJobs.Include(j => j.Connection!).ThenInclude(c => c.ProviderRef)
            .FirstOrDefaultAsync(j => j.Id == jobId && j.AffiliateId == affiliateId)
            ?? throw new KeyNotFoundException("Trabajo no encontrado.");
        if (job.Status is not (IntegrationJobStatus.Failed or IntegrationJobStatus.Dead))
            throw new ArgumentException("Solo se reintenta un trabajo que falló.");
        job.Status = IntegrationJobStatus.Pending;
        job.Attempts = 0;
        job.NextAttemptAt = DateTime.UtcNow;
        job.LockedUntil = null;
        job.CompletedAt = null;
        job.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        var c = job.Connection!;
        return new IntegrationJobDto(job.Id, c.ProviderRef?.Key ?? c.Provider, job.Operation, job.Capability.ToString(), job.Status.ToString(),
            job.Attempts, job.LastError, job.NextAttemptAt, job.CreatedAt, job.CompletedAt);
    }

    public async Task<IReadOnlyList<SyncPolicyDto>> GetSyncPoliciesAsync(Guid affiliateId, Guid connectionId)
    {
        await EnsureConnectionAsync(affiliateId, connectionId);
        return await _db.SyncPolicies.AsNoTracking().Where(p => p.ConnectionId == connectionId)
            .OrderBy(p => p.Entity).Select(p => new SyncPolicyDto(p.Entity.ToString(), p.Mode.ToString())).ToListAsync();
    }

    /// <summary>Reemplaza las políticas de la conexión por las enviadas. Una entidad que no viene vuelve a su valor por defecto.</summary>
    public async Task<IReadOnlyList<SyncPolicyDto>> UpdateSyncPoliciesAsync(Guid affiliateId, Guid connectionId, UpdateSyncPoliciesRequest request)
    {
        await EnsureConnectionAsync(affiliateId, connectionId);
        var wanted = new Dictionary<SyncEntity, SyncMode>();
        foreach (var p in request.Policies ?? Array.Empty<SyncPolicyDto>())
        {
            if (!Enum.TryParse<SyncEntity>(p.Entity, ignoreCase: true, out var entity) || !Enum.IsDefined(entity))
                throw new ArgumentException($"Entidad inválida: {p.Entity}.");
            if (!Enum.TryParse<SyncMode>(p.Mode, ignoreCase: true, out var mode) || !Enum.IsDefined(mode))
                throw new ArgumentException($"Modo inválido: {p.Mode}.");
            if (!wanted.TryAdd(entity, mode)) throw new ArgumentException($"La entidad {entity} viene dos veces.");
        }
        var current = await _db.SyncPolicies.Where(p => p.ConnectionId == connectionId).ToListAsync();
        foreach (var p in current.Where(p => !wanted.ContainsKey(p.Entity))) _db.SyncPolicies.Remove(p);
        foreach (var (entity, mode) in wanted)
        {
            var row = current.FirstOrDefault(p => p.Entity == entity);
            if (row is null)
                _db.SyncPolicies.Add(new SyncPolicy { AffiliateId = affiliateId, ConnectionId = connectionId, Entity = entity, Mode = mode });
            else if (row.Mode != mode) { row.Mode = mode; row.UpdatedAt = DateTime.UtcNow; }
        }
        await _db.SaveChangesAsync();
        return await GetSyncPoliciesAsync(affiliateId, connectionId);
    }

    /// <summary>
    /// Webhook de un proveedor. Responde lo antes posible: verifica la firma, guarda cada evento en la bandeja de entrada
    /// (deduplicado) y deja el procesamiento al worker. Devuelve false si la firma no sirve o la conexión no existe.
    /// </summary>
    public async Task<WebhookResult> ReceiveWebhookAsync(string providerKey, Guid connectionId, string rawBody,
        IReadOnlyDictionary<string, string> headers, string requestUrl, CancellationToken ct)
    {
        var key = (providerKey ?? "").Trim().ToLowerInvariant();
        var verifier = _verifiers.FirstOrDefault(v => v.ProviderKey == key);
        if (verifier is null) return WebhookResult.NotFound;
        if (rawBody.Length > MaxWebhookBytes) return WebhookResult.Rejected;

        var connection = await _db.IntegrationConnections.AsNoTracking().Include(c => c.ProviderRef)
            .FirstOrDefaultAsync(c => c.Id == connectionId, ct);
        if (connection?.ProviderRef is null || connection.ProviderRef.Key != key || !connection.IsActive) return WebhookResult.NotFound;
        if (!verifier.Verify(connection, rawBody, headers, requestUrl)) return WebhookResult.Rejected;

        foreach (var e in verifier.Parse(rawBody))
            await _inbox.RecordAsync(connection.AffiliateId, connection.Id, e.ExternalEventId, e.EventType, e.Payload, ct);
        return WebhookResult.Accepted;
    }

    private async Task EnsureConnectionAsync(Guid affiliateId, Guid connectionId)
    {
        if (!await _db.IntegrationConnections.AnyAsync(c => c.Id == connectionId && c.AffiliateId == affiliateId))
            throw new KeyNotFoundException("Conexión no encontrada.");
    }

    private static IReadOnlyList<string> CapabilityNames(IntegrationCapability caps) =>
        Enum.GetValues<IntegrationCapability>().Where(c => c != IntegrationCapability.None && caps.HasFlag(c)).Select(c => c.ToString()).ToList();
}

public enum WebhookResult { Accepted, Rejected, NotFound }
