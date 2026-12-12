using System.Text.RegularExpressions;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;

namespace clinica_dental_api_cloud.Services;

public enum SendFailureKind
{
    /// <summary>Puede salir en otro intento: se reintenta más tarde.</summary>
    Transient,

    /// <summary>No va a salir nunca así: FAILED.</summary>
    Permanent,

    /// <summary>Falla la cuenta o la conexión, no esta fila: se corta la pasada y la fila queda como estaba.</summary>
    Abort
}

public readonly record struct SendFailure(SendFailureKind Kind, string? Error);

/// <summary>
/// No se pudo conectar ni autenticar con el servidor SMTP. Nunca es culpa de una notificación en particular.
/// </summary>
public class EmailConnectionException(Exception inner)
    : Exception("No se pudo conectar con el servidor de correo.", inner);

/// <summary>
/// Traduce las excepciones de MailKit a qué hacer con la notificación. No toca la red, para probarlo con xUnit.
/// </summary>
public static partial class SmtpErrorClassifier
{
    public static SendFailure Classify(Exception exception, bool timedOut)
    {
        if (timedOut || exception is TimeoutException)
            return new SendFailure(SendFailureKind.Transient, NotificationError.Timeout);

        switch (exception)
        {
            // Credenciales, TLS o la conexión inicial: hasta que alguien corrija la configuración, ninguna fila sale
            case EmailConnectionException or AuthenticationException or SslHandshakeException
                or ServiceNotAuthenticatedException:
                return new SendFailure(SendFailureKind.Abort, null);

            case SmtpCommandException command:
                return ClassifyCommand(command);

            // La conexión se cayó a mitad del envío (SmtpProtocolException, IOException, SocketException...) o algo
            // inesperado: se reintenta, y la siguiente fila reconecta
            default:
                return new SendFailure(SendFailureKind.Transient, NotificationError.SmtpError);
        }
    }

    /// <summary>
    /// Una descripción para el log sin datos personales: el tipo de error y los códigos SMTP, nunca el texto del
    /// servidor (puede repetir la dirección del destinatario).
    /// </summary>
    public static string Describe(Exception exception)
    {
        var root = exception is EmailConnectionException { InnerException: { } inner } ? inner : exception;
        if (root is not SmtpCommandException command)
            return root.GetType().Name;

        var enhanced = EnhancedStatusCode(command.Message);
        return enhanced is null
            ? $"{nameof(SmtpCommandException)} {(int)command.StatusCode}"
            : $"{nameof(SmtpCommandException)} {(int)command.StatusCode} {enhanced}";
    }

    private static SendFailure ClassifyCommand(SmtpCommandException command)
    {
        var status = (int)command.StatusCode;
        var enhanced = EnhancedStatusCode(command.Message);

        // Problemas de la cuenta, no del mensaje: el remitente no se acepta, Gmail llegó a su límite diario (5.4.5)
        // o pide bajar el ritmo (421 / 454). Gastar los reintentos de cada fila no ayuda
        if (command.ErrorCode == SmtpErrorCode.SenderNotAccepted || enhanced is "5.4.5" or "4.4.5"
                                                                || status is 421 or 454)
            return new SendFailure(SendFailureKind.Abort, null);

        if (status is >= 400 and < 500)
            return new SendFailure(SendFailureKind.Transient, NotificationError.SmtpError);

        return command.ErrorCode switch
        {
            SmtpErrorCode.RecipientNotAccepted => new SendFailure(SendFailureKind.Permanent,
                NotificationError.RecipientRejected),
            SmtpErrorCode.MessageNotAccepted => new SendFailure(SendFailureKind.Permanent,
                NotificationError.MessageRejected),
            _ => new SendFailure(SendFailureKind.Transient, NotificationError.SmtpError)
        };
    }

    private static string? EnhancedStatusCode(string message)
    {
        var match = EnhancedStatusCodePattern().Match(message);
        return match.Success ? match.Value : null;
    }

    [GeneratedRegex(@"\b[245]\.\d{1,3}\.\d{1,3}\b")]
    private static partial Regex EnhancedStatusCodePattern();
}
