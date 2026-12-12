using clinica_dental_api_cloud.Options;
using clinica_dental_api_cloud.Services;

namespace clinica_dental_api_cloud.Tests;

/// <summary>
/// Como con JWT, una configuración de correo incompleta impide arrancar, con un mensaje que dice qué variable falta.
/// </summary>
public class NotificationSetupTests
{
    private static EmailOptions Gmail(Action<EmailOptions>? change = null)
    {
        var options = new EmailOptions
        {
            Host = "smtp.gmail.com",
            Port = 587,
            Username = "clinica.contact.client@gmail.com",
            Password = "app-password",
            FromAddress = "clinica.contact.client@gmail.com"
        };
        change?.Invoke(options);
        return options;
    }

    private static string MessageOf(EmailOptions email, NotificationOptions? notifications = null,
        bool requireSmtp = true) =>
        Assert.Throws<InvalidOperationException>(() =>
            NotificationSetup.Validate(email, notifications ?? new NotificationOptions(), requireSmtp)).Message;

    [Fact]
    public void GmailCompleto_EsValido()
    {
        NotificationSetup.Validate(Gmail(), new NotificationOptions(), requireSmtp: true);
    }

    [Fact]
    public void MailpitSinCredenciales_EsValido()
    {
        var mailpit = new EmailOptions
        {
            Host = "127.0.0.1",
            Port = 54325,
            Security = EmailSecurity.None,
            FromAddress = "citas@clinica.test"
        };

        NotificationSetup.Validate(mailpit, new NotificationOptions(), requireSmtp: true);
    }

    [Fact]
    public void SinEnvio_NoExigeElServidor()
    {
        NotificationSetup.Validate(new EmailOptions(), new NotificationOptions(), requireSmtp: false);
    }

    [Fact]
    public void FaltaElServidor()
    {
        Assert.Contains("Email__Host", MessageOf(Gmail(o => o.Host = "")));
    }

    [Fact]
    public void FaltaLaContraseña()
    {
        Assert.Contains("Email__Password", MessageOf(Gmail(o => o.Password = "")));
    }

    [Fact]
    public void FaltaElRemitente()
    {
        Assert.Contains("Email__FromAddress", MessageOf(Gmail(o => o.FromAddress = "")));
    }

    [Fact]
    public void ConGmail_ElRemitenteEsLaCuenta()
    {
        Assert.Contains("misma cuenta", MessageOf(Gmail(o => o.FromAddress = "otra@gmail.com")));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(70000)]
    public void PuertoInvalido(int port)
    {
        Assert.Contains("Email__Port", MessageOf(Gmail(o => o.Port = port)));
    }

    [Fact]
    public void RedireccionInvalida()
    {
        Assert.Contains("Email__RedirectAllTo", MessageOf(Gmail(o => o.RedirectAllTo = "no-es-correo")));
    }

    [Fact]
    public void LaAntelacionDelRecordatorioDebeSerPositiva()
    {
        Assert.Contains("Notifications__ReminderHoursBefore",
            MessageOf(Gmail(), new NotificationOptions { ReminderHoursBefore = 0 }, requireSmtp: false));
    }
}
