using clinica_dental_api_cloud.Options;
using Microsoft.Extensions.Options;

namespace clinica_dental_api_cloud.Services;

/// <summary>
/// Envía las notificaciones desde el propio API mientras está encendido: al arrancar, cada vez que un cambio de cita
/// lo despierta y cada PollIntervalSeconds. Solo corre con Notifications__Enabled=true. Con réplicas mínimas en 0 el
/// API se apaga cuando nadie lo usa; los recordatorios de esas horas los envía el job programado
/// (--dispatch-notifications).
/// </summary>
public sealed class NotificationWorker(
    IServiceScopeFactory scopeFactory,
    NotificationSignal signal,
    IOptions<NotificationOptions> options,
    ILogger<NotificationWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Que el arranque del API no espere a la primera pasada
        await Task.Yield();

        var settings = options.Value;
        var pollInterval = TimeSpan.FromSeconds(settings.PollIntervalSeconds);
        var maxDuration = TimeSpan.FromSeconds(settings.JobMaxSeconds);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var dispatcher = scope.ServiceProvider.GetRequiredService<NotificationDispatcher>();
                await dispatcher.RunUntilIdleAsync(maxDuration, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                // Una excepción sin capturar en un BackgroundService apaga todo el API
                logger.LogError(ex, "Falló una pasada del envío de notificaciones");
            }

            try
            {
                await signal.WaitAsync(pollInterval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }
}
