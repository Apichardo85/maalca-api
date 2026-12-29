using Maalca.Application.Inventory;

namespace Maalca.Api.Workers;

/// <summary>
/// Cada hora corre el aviso de vencimientos (ver InventoryExpiryNotifier). El notificador decide por negocio si ya son
/// las 7:00 locales y qué cruzó de etapa, así que repetir el ciclo no duplica avisos.
/// </summary>
public class InventoryExpiryWorker : BackgroundService
{
    private static readonly TimeSpan Every = TimeSpan.FromHours(1);

    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<InventoryExpiryWorker> _logger;

    public InventoryExpiryWorker(IServiceScopeFactory scopes, ILogger<InventoryExpiryWorker> logger)
    {
        _scopes = scopes;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Margen al arrancar: las migraciones corren en el arranque.
        try { await Task.Delay(TimeSpan.FromMinutes(2), stoppingToken); } catch (OperationCanceledException) { return; }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _scopes.CreateScope();
                var sent = await scope.ServiceProvider.GetRequiredService<InventoryExpiryNotifier>().ProcessAsync(null, stoppingToken);
                if (sent.Count > 0) _logger.LogInformation("[InventoryExpiryWorker] {Count} resúmenes enviados", sent.Count);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception ex) { _logger.LogError(ex, "[InventoryExpiryWorker] ciclo falló"); }

            try { await Task.Delay(Every, stoppingToken); } catch (OperationCanceledException) { return; }
        }
    }
}
