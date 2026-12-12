using System.Threading.Channels;

namespace clinica_dental_api_cloud.Services;

/// <summary>
/// Despierta al worker de notificaciones justo después de guardar un cambio de cita, para que la confirmación o el
/// aviso de cancelación salgan en segundos y no en el siguiente sondeo. Varias señales seguidas cuentan como una.
/// </summary>
public sealed class NotificationSignal
{
    private readonly Channel<bool> channel = Channel.CreateBounded<bool>(
        new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });

    /// <summary>Nunca bloquea ni lanza. Si el worker no está activo, no pasa nada.</summary>
    public void Wake() => channel.Writer.TryWrite(true);

    /// <summary>Espera una señal o hasta que pase timeout.</summary>
    public async Task WaitAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        wait.CancelAfter(timeout);
        try
        {
            await channel.Reader.ReadAsync(wait.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // Pasó el tiempo sin señales: toca el sondeo
        }
    }
}
