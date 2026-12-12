namespace clinica_dental_api_cloud.Services;

/// <summary>
/// Un correo listo para enviar. MessageId es único por notificación.
/// </summary>
public record EmailMessage(string To, string MessageId, EmailContent Content);

/// <summary>
/// Envío por SMTP. Una conexión sirve para varios correos de la misma pasada.
/// </summary>
public interface IEmailSender
{
    /// <summary>Conecta y se autentica si todavía no lo hizo. Lanza EmailConnectionException si no puede.</summary>
    Task ConnectAsync(CancellationToken cancellationToken);

    /// <summary>Devuelve cuando el servidor aceptó el mensaje; reconecta si la conexión se había cerrado.</summary>
    Task SendAsync(EmailMessage message, CancellationToken cancellationToken);
}
