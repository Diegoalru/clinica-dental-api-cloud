using System.Globalization;
using clinica_dental_api_cloud.Options;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace clinica_dental_api_cloud.Services;

/// <summary>
/// Envío por SMTP con MailKit. Con Gmail: smtp.gmail.com, puerto 587, STARTTLS y una contraseña de aplicación de la
/// cuenta (la cuenta necesita verificación en dos pasos). En desarrollo, el Mailpit de Supabase sin credenciales.
/// Scoped: la conexión dura lo que dura una pasada del despachador.
/// </summary>
public sealed class MailKitEmailSender(IOptions<EmailOptions> options) : IEmailSender, IAsyncDisposable
{
    private readonly EmailOptions settings = options.Value;
    private SmtpClient? client;

    public async Task ConnectAsync(CancellationToken cancellationToken)
    {
        if (client is { IsConnected: true })
            return;

        client?.Dispose();
        client = new SmtpClient { Timeout = settings.TimeoutSeconds * 1000 };
        try
        {
            await client.ConnectAsync(settings.Host, settings.Port, ToSocketOptions(settings.Security),
                cancellationToken);
            if (!string.IsNullOrEmpty(settings.Username))
                await client.AuthenticateAsync(settings.Username, settings.Password, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            client.Dispose();
            client = null;
            throw new EmailConnectionException(ex);
        }
    }

    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        await ConnectAsync(cancellationToken);

        var mime = new MimeMessage();
        mime.From.Add(new MailboxAddress(settings.FromName, settings.FromAddress));
        mime.To.Add(MailboxAddress.Parse(string.IsNullOrWhiteSpace(settings.RedirectAllTo)
            ? message.To
            : settings.RedirectAllTo));
        mime.Subject = message.Content.Subject;
        mime.MessageId = message.MessageId;
        // Correo automático: evita respuestas automáticas (vacaciones, fuera de oficina) hacia la clínica
        mime.Headers.Add("Auto-Submitted", "auto-generated");
        mime.Body = new BodyBuilder
        {
            HtmlBody = message.Content.Html,
            TextBody = message.Content.Text
        }.ToMessageBody();

        try
        {
            await client!.SendAsync(mime, cancellationToken);
        }
        catch (Exception ex) when (ex is not SmtpCommandException)
        {
            // Timeout o conexión caída: la sesión quedó en un estado desconocido y el siguiente envío abre otra.
            // Un SmtpCommandException (el servidor rechazó algo) deja la sesión lista para el siguiente mensaje
            client?.Dispose();
            client = null;
            throw;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (client is null)
            return;

        try
        {
            if (client.IsConnected)
                await client.DisconnectAsync(true, CancellationToken.None);
        }
        catch (Exception)
        {
            // Cerrar la sesión SMTP es cortesía: si falla, el socket se cierra igual al liberar el cliente
        }

        client.Dispose();
    }

    /// <summary>
    /// El dominio del remitente para los Message-ID: notif-{id}-{creada}@dominio. Incluye la fecha de creación porque
    /// la base local y la de la nube repiten los ids, y Gmail descarta un mensaje cuyo Message-ID ya vio.
    /// </summary>
    public static string MessageIdFor(long notificationId, DateTime createdAt, string fromAddress)
    {
        var domain = fromAddress[(fromAddress.LastIndexOf('@') + 1)..];
        return string.Create(CultureInfo.InvariantCulture,
            $"notif-{notificationId}-{createdAt:yyyyMMddHHmmssfff}@{domain}");
    }

    private static SecureSocketOptions ToSocketOptions(EmailSecurity security) => security switch
    {
        EmailSecurity.SslOnConnect => SecureSocketOptions.SslOnConnect,
        EmailSecurity.None => SecureSocketOptions.None,
        _ => SecureSocketOptions.StartTls
    };
}
