using Maalca.Application.Equipment;

namespace Maalca.Api.Workers;

/// <summary>
/// Cada hora corre el aviso de preventivos de equipos (ver EquipmentMaintenanceNotifier). El notificador decide por negocio si ya son
/// las 7:00 locales y qué equipo ya tiene su preventiva abierta, así que repetir el ciclo no duplica.
/// </summary>
public class EquipmentMaintenanceWorker : BackgroundService
{
    private static readonly TimeSpan Every = TimeSpan.FromHours(1);

    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<EquipmentMaintenanceWorker> _logger;

    public EquipmentMaintenanceWorker(IServiceScopeFactory scopes, ILogger<EquipmentMaintenanceWorker> logger)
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
                var sent = await scope.ServiceProvider.GetRequiredService<EquipmentMaintenanceNotifier>().ProcessAsync(null, stoppingToken);
                if (sent.Count > 0) _logger.LogInformation("[EquipmentMaintenanceWorker] {Count} negocios con preventivas nuevas", sent.Count);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception ex) { _logger.LogError(ex, "[EquipmentMaintenanceWorker] ciclo falló"); }

            try { await Task.Delay(Every, stoppingToken); } catch (OperationCanceledException) { return; }
        }
    }
}
