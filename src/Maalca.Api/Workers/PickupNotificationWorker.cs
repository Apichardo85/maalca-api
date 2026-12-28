using Maalca.Application.Services;

namespace Maalca.Api.Workers;

/// <summary>Vacía la cola de avisos de Embarques. Ciclo corto porque "voy en camino" pierde sentido si tarda.</summary>
public class PickupNotificationWorker : BackgroundService
{
    private static readonly TimeSpan Every = TimeSpan.FromSeconds(10);

    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<PickupNotificationWorker> _logger;

    public PickupNotificationWorker(IServiceScopeFactory scopes, ILogger<PickupNotificationWorker> logger)
    {
        _scopes = scopes;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Margen al arrancar: las migraciones corren en el arranque.
        try { await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken); } catch (OperationCanceledException) { return; }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<IPickupNotificationSender>().ProcessPendingAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception ex) { _logger.LogError(ex, "[PickupNotificationWorker] ciclo falló"); }

            try { await Task.Delay(Every, stoppingToken); } catch (OperationCanceledException) { return; }
        }
    }
}
