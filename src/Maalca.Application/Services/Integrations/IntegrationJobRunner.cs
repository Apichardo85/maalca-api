using System.Collections.Concurrent;
using Maalca.Application.Common.Integrations;
using Maalca.Domain.Entities;
using Maalca.Domain.Enums;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Maalca.Application.Services.Integrations;

/// <summary>
/// Vacía las dos bandejas de la capa de integraciones. Lo llama IntegrationJobWorker en cada vuelta.
///
/// - Reclama con UPDATE ... FOR UPDATE SKIP LOCKED: con dos réplicas del API, cada fila la toma una sola. El reclamo
///   deja LockedUntil; si el proceso muere a mitad, la fila vuelve a estar disponible al vencer.
/// - Los límites de los proveedores son por app, no por negocio (Clover: 50 req/s por app), así que la concurrencia
///   se limita por proveedor con un semáforo compartido por todo el proceso.
/// - Reintentos exponenciales (30 s, 1 min, 2 min... hasta 1 h). Al agotarlos, o ante una falla no transitoria, el
///   trabajo queda Dead y el error se ve en la conexión del negocio, que lo puede reintentar desde Integraciones.
/// </summary>
public class IntegrationJobRunner
{
    public const int MaxAttempts = 8;
    public const int MaxEventAttempts = 5;
    private const int PerProviderConcurrency = 2;
    private static readonly TimeSpan Lease = TimeSpan.FromMinutes(5);
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> Gates = new();

    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<IntegrationJobRunner> _logger;

    public IntegrationJobRunner(IServiceScopeFactory scopes, ILogger<IntegrationJobRunner> logger)
    {
        _scopes = scopes;
        _logger = logger;
    }

    public static TimeSpan Backoff(int attempts) =>
        TimeSpan.FromSeconds(Math.Min(3600, 30 * Math.Pow(2, Math.Max(0, attempts - 1))));

    /// <summary>Procesa hasta <paramref name="take"/> trabajos vencidos. Devuelve cuántos tomó.</summary>
    public async Task<int> RunJobsAsync(int take, CancellationToken ct)
    {
        List<Guid> ids;
        using (var scope = _scopes.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var now = DateTime.UtcNow;
            var until = now + Lease;
            ids = await db.Database.SqlQuery<Guid>($@"
                UPDATE ""IntegrationJobs"" SET ""Status"" = 'Running', ""LockedUntil"" = {until}, ""Attempts"" = ""Attempts"" + 1, ""UpdatedAt"" = {now}
                WHERE ""Id"" IN (
                    SELECT ""Id"" FROM ""IntegrationJobs""
                    WHERE (""Status"" IN ('Pending', 'Failed') AND ""NextAttemptAt"" <= {now})
                       OR (""Status"" = 'Running' AND ""LockedUntil"" < {now})
                    ORDER BY ""NextAttemptAt""
                    LIMIT {take}
                    FOR UPDATE SKIP LOCKED)
                RETURNING ""Id"" AS ""Value""").ToListAsync(ct);
        }
        await Task.WhenAll(ids.Select(id => RunOneJobAsync(id, ct)));
        return ids.Count;
    }

    private async Task RunOneJobAsync(Guid jobId, CancellationToken ct)
    {
        using var scope = _scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var job = await db.IntegrationJobs.Include(j => j.Connection!).ThenInclude(c => c.ProviderRef)
            .FirstOrDefaultAsync(j => j.Id == jobId, ct);
        if (job?.Connection is null) return;
        var connection = job.Connection;
        var providerKey = connection.ProviderRef?.Key ?? connection.Provider;

        var handler = scope.ServiceProvider.GetServices<IIntegrationJobHandler>()
            .FirstOrDefault(h => h.ProviderKey == providerKey && h.Operation == job.Operation);
        if (handler is null)
        {
            await FinishAsync(db, job, connection, new IntegrationException($"No hay manejador para {providerKey}/{job.Operation}.", transient: false), ct);
            return;
        }
        if (!connection.IsActive)
        {
            await FinishAsync(db, job, connection, new IntegrationException("La conexión está desactivada.", transient: false), ct);
            return;
        }

        var gate = Gates.GetOrAdd(providerKey, _ => new SemaphoreSlim(PerProviderConcurrency));
        await gate.WaitAsync(ct);
        try
        {
            await handler.HandleAsync(job, connection, ct);
            await FinishAsync(db, job, connection, null, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw; // el lease vence y otra vuelta lo retoma
        }
        catch (IntegrationException ex)
        {
            await FinishAsync(db, job, connection, ex, ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Integración {Provider}/{Operation}: trabajo {JobId} falló sin clasificar", providerKey, job.Operation, job.Id);
            await FinishAsync(db, job, connection, new IntegrationException("Error inesperado al llamar al proveedor.", transient: true, ex), ct);
        }
        finally
        {
            gate.Release();
        }
    }

    private static async Task FinishAsync(AppDbContext db, IntegrationJob job, IntegrationConnection connection, IntegrationException? error, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        job.LockedUntil = null;
        job.UpdatedAt = now;
        if (error is null)
        {
            job.Status = IntegrationJobStatus.Succeeded;
            job.CompletedAt = now;
            job.LastError = null;
            connection.LastSyncAt = now;
        }
        else if (error.Transient && job.Attempts < MaxAttempts)
        {
            job.Status = IntegrationJobStatus.Failed;
            job.NextAttemptAt = now + Backoff(job.Attempts);
            job.LastError = Clip(error.Message);
        }
        else
        {
            job.Status = IntegrationJobStatus.Dead;
            job.CompletedAt = now;
            job.LastError = Clip(error.Message);
            // El dueño lo ve en la tarjeta del proveedor; un trabajo exitoso después no borra el error de otro.
            connection.Status = "error";
            connection.LastError = Clip(error.Message);
        }
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Procesa hasta <paramref name="take"/> eventos de la bandeja de entrada. Devuelve cuántos tomó.</summary>
    public async Task<int> RunEventsAsync(int take, CancellationToken ct)
    {
        List<Guid> ids;
        using (var scope = _scopes.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var now = DateTime.UtcNow;
            var until = now + Lease;
            ids = await db.Database.SqlQuery<Guid>($@"
                UPDATE ""IntegrationEvents"" SET ""LockedUntil"" = {until}, ""Attempts"" = ""Attempts"" + 1, ""UpdatedAt"" = {now}
                WHERE ""Id"" IN (
                    SELECT ""Id"" FROM ""IntegrationEvents""
                    WHERE ""Status"" = 'Received' AND ""Attempts"" < {MaxEventAttempts}
                      AND (""LockedUntil"" IS NULL OR ""LockedUntil"" < {now})
                    ORDER BY ""ReceivedAt""
                    LIMIT {take}
                    FOR UPDATE SKIP LOCKED)
                RETURNING ""Id"" AS ""Value""").ToListAsync(ct);
        }
        foreach (var id in ids) await RunOneEventAsync(id, ct);
        return ids.Count;
    }

    private async Task RunOneEventAsync(Guid eventId, CancellationToken ct)
    {
        using var scope = _scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var evt = await db.IntegrationEvents.Include(e => e.Connection!).ThenInclude(c => c.ProviderRef)
            .FirstOrDefaultAsync(e => e.Id == eventId, ct);
        if (evt?.Connection is null) return;
        var providerKey = evt.Connection.ProviderRef?.Key ?? evt.Connection.Provider;
        var handler = scope.ServiceProvider.GetServices<IIntegrationEventHandler>().FirstOrDefault(h => h.ProviderKey == providerKey);

        var now = DateTime.UtcNow;
        evt.LockedUntil = null;
        evt.UpdatedAt = now;
        if (handler is null)
        {
            evt.Status = IntegrationEventStatus.Ignored;
            evt.ProcessedAt = now;
            evt.LastError = $"No hay manejador de eventos para {providerKey}.";
            await db.SaveChangesAsync(ct);
            return;
        }
        try
        {
            await handler.HandleAsync(evt, evt.Connection, ct);
            evt.Status = IntegrationEventStatus.Processed;
            evt.ProcessedAt = DateTime.UtcNow;
            evt.LastError = null;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            var transient = ex is not IntegrationException ie || ie.Transient;
            evt.LastError = Clip(ex is IntegrationException ? ex.Message : "Error inesperado al aplicar el evento.");
            if (!transient || evt.Attempts >= MaxEventAttempts)
            {
                evt.Status = IntegrationEventStatus.Failed;
                evt.ProcessedAt = DateTime.UtcNow;
            }
            if (ex is not IntegrationException) _logger.LogError(ex, "Integración {Provider}: evento {EventId} falló", providerKey, evt.Id);
        }
        await db.SaveChangesAsync(ct);
    }

    private static string Clip(string message) => message.Length <= 1000 ? message : message[..1000];
}
