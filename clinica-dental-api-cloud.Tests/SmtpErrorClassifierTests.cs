using System.Net.Sockets;
using clinica_dental_api_cloud.Services;
using MailKit.Net.Smtp;
using MailKit.Security;

namespace clinica_dental_api_cloud.Tests;

/// <summary>
/// Qué se hace con cada error de MailKit: reintentar, dar la fila por fallida o cortar la pasada (problema de la
/// cuenta, no de la fila).
/// </summary>
public class SmtpErrorClassifierTests
{
    private static SendFailure Classify(Exception exception, bool timedOut = false) =>
        SmtpErrorClassifier.Classify(exception, timedOut);

    private static SmtpCommandException Command(SmtpErrorCode code, SmtpStatusCode status, string message = "") =>
        new(code, status, message);

    [Fact]
    public void DestinatarioRechazado_EsPermanente()
    {
        var failure = Classify(Command(SmtpErrorCode.RecipientNotAccepted, SmtpStatusCode.MailboxUnavailable,
            "5.1.1 The email account that you tried to reach does not exist."));

        Assert.Equal(new SendFailure(SendFailureKind.Permanent, NotificationError.RecipientRejected), failure);
    }

    [Fact]
    public void MensajeRechazado_EsPermanente()
    {
        var failure = Classify(Command(SmtpErrorCode.MessageNotAccepted, SmtpStatusCode.TransactionFailed,
            "5.7.0 Message rejected"));

        Assert.Equal(new SendFailure(SendFailureKind.Permanent, NotificationError.MessageRejected), failure);
    }

    [Fact]
    public void Error4xx_SeReintenta()
    {
        var failure = Classify(Command(SmtpErrorCode.RecipientNotAccepted, SmtpStatusCode.MailboxBusy,
            "4.2.1 Mailbox busy"));

        Assert.Equal(new SendFailure(SendFailureKind.Transient, NotificationError.SmtpError), failure);
    }

    [Theory]
    [InlineData(SmtpErrorCode.SenderNotAccepted, SmtpStatusCode.MailboxUnavailable, "5.7.1 Sender rejected")]
    [InlineData(SmtpErrorCode.MessageNotAccepted, SmtpStatusCode.MailboxUnavailable,
        "5.4.5 Daily user sending limit exceeded.")]
    [InlineData(SmtpErrorCode.UnexpectedStatusCode, SmtpStatusCode.ServiceNotAvailable, "4.7.0 Try again later")]
    [InlineData(SmtpErrorCode.RecipientNotAccepted, SmtpStatusCode.TemporaryAuthenticationFailure,
        "4.7.0 Temporary System Problem")]
    public void ProblemaDeLaCuenta_CortaLaPasada(SmtpErrorCode code, SmtpStatusCode status, string message)
    {
        Assert.Equal(SendFailureKind.Abort, Classify(Command(code, status, message)).Kind);
    }

    [Fact]
    public void Credenciales_TlsOConexionInicial_CortanLaPasada()
    {
        Assert.Equal(SendFailureKind.Abort,
            Classify(new AuthenticationException("5.7.8 Username and Password not accepted")).Kind);
        Assert.Equal(SendFailureKind.Abort, Classify(new SslHandshakeException("handshake")).Kind);
        Assert.Equal(SendFailureKind.Abort,
            Classify(new EmailConnectionException(new SocketException((int)SocketError.HostNotFound))).Kind);
    }

    [Fact]
    public void ConexionCaidaAMitad_SeReintenta()
    {
        Assert.Equal(new SendFailure(SendFailureKind.Transient, NotificationError.SmtpError),
            Classify(new IOException("connection reset")));
        Assert.Equal(new SendFailure(SendFailureKind.Transient, NotificationError.SmtpError),
            Classify(new SmtpProtocolException("unexpected response")));
    }

    [Fact]
    public void SinRespuestaATiempo_SeReintentaComoTimeout()
    {
        Assert.Equal(new SendFailure(SendFailureKind.Transient, NotificationError.Timeout),
            Classify(new OperationCanceledException(), timedOut: true));
        Assert.Equal(new SendFailure(SendFailureKind.Transient, NotificationError.Timeout),
            Classify(new TimeoutException()));
    }

    [Fact]
    public void LaDescripcionParaElLog_NoRepiteElTextoDelServidor()
    {
        var exception = Command(SmtpErrorCode.RecipientNotAccepted, SmtpStatusCode.MailboxUnavailable,
            "5.1.1 <sofia@correo.cr>: Recipient address rejected");

        var description = SmtpErrorClassifier.Describe(exception);

        Assert.Equal("SmtpCommandException 550 5.1.1", description);
        Assert.DoesNotContain("@", description);
    }

    [Fact]
    public void LaDescripcionDeUnFalloDeConexion_EsElErrorOriginal()
    {
        var exception = new EmailConnectionException(new AuthenticationException("bad credentials"));

        Assert.Equal(nameof(AuthenticationException), SmtpErrorClassifier.Describe(exception));
    }
}
