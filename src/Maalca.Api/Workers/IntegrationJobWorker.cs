using Maalca.Application.Services.Integrations;

namespace Maalca.Api.Workers;

/// <summary>
/// Vacía las bandejas de entrada y salida de la capa de integraciones cada pocos segundos. Si una vuelta encontró
/// trabajo, la siguiente va enseguida; si no, espera el intervalo. Mismo ciclo y margen de arranque que FiscalSyncWorker.
/// </summary>
public class IntegrationJobWorker : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(10);
    private const int Batch = 20;

    private readonly IntegrationJobRunner _runner;
    private readonly ILogger<IntegrationJobWorker> _logger;

    public IntegrationJobWorker(IntegrationJobRunner runner, ILogger<IntegrationJobWorker> logger)
    {
        _runner = runner;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Margen al arrancar: las migraciones corren en el arranque y las tablas pueden no existir todavía.
        try { await Task.Delay(TimeSpan.FromSeconds(60), stoppingToken); } catch (OperationCanceledException) { return; }

        while (!stoppingToken.IsCancellationRequested)
        {
            var busy = false;
            try
            {
                busy |= await _runner.RunEventsAsync(Batch, stoppingToken) > 0;
                busy |= await _runner.RunJobsAsync(Batch, stoppingToken) > 0;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "IntegrationJobWorker: la vuelta falló");
            }
            if (busy) continue;
            try { await Task.Delay(Interval, stoppingToken); } catch (OperationCanceledException) { return; }
        }
    }
}
