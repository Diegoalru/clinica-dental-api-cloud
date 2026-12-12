using clinica_dental_api_cloud.Options;
using Microsoft.Extensions.Options;

namespace clinica_dental_api_cloud.Services;

/// <summary>
/// La imagen del API con el argumento --dispatch-notifications no levanta el servidor web: envía las notificaciones
/// vencidas y termina. Así corre el job programado de Azure Container Apps (cada 5 minutos), que envía los
/// recordatorios aunque el API esté apagado por falta de tráfico. Necesita la cadena de conexión y la configuración
/// de correo, no la clave JWT.
/// </summary>
public static class NotificationJob
{
    public const string Argument = "--dispatch-notifications";

    /// <summary>
    /// Devuelve el código de salida: 1 si el envío se cortó (credenciales, servidor, límite de Gmail), para que la
    /// ejecución quede como fallida en Azure.
    /// </summary>
    public static async Task<int> RunAsync(IServiceProvider services)
    {
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(NotificationJob));
        var settings = services.GetRequiredService<IOptions<NotificationOptions>>().Value;

        await using var scope = services.CreateAsyncScope();
        var dispatcher = scope.ServiceProvider.GetRequiredService<NotificationDispatcher>();
        var result = await dispatcher.RunUntilIdleAsync(TimeSpan.FromSeconds(settings.JobMaxSeconds),
            CancellationToken.None);

        logger.LogInformation(
            "Notificaciones: {Sent} enviadas, {Retrying} por reintentar, {Failed} fallidas, {Cancelled} anuladas, " +
            "{Skipped} en uso",
            result.Sent, result.Retrying, result.Failed, result.Cancelled, result.Skipped);

        return result.Aborted ? 1 : 0;
    }
}
