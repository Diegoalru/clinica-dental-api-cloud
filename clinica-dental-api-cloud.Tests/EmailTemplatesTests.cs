using System.Globalization;
using clinica_dental_api_cloud.Services;
using static clinica_dental_api_cloud.Services.NotificationType;

namespace clinica_dental_api_cloud.Tests;

/// <summary>
/// El texto de los correos: español y hora de Costa Rica aunque la máquina (o el contenedor, sin ICU) tenga otra
/// cultura, HTML escapado y sin datos de más.
/// </summary>
public class EmailTemplatesTests
{
    // Martes 15 de diciembre de 2026, 09:30 en Costa Rica
    private static readonly DateTime StartsAt = new(2026, 12, 15, 15, 30, 0, DateTimeKind.Utc);

    private static AppointmentEmailData Data(string type, DateTime? previous = null, string patient = "Sofía Castro",
        string? phone = "2222-0000") =>
        new(type, patient, "Dra. Ana Mora", StartsAt, previous, "Clínica Dental", phone);

    [Fact]
    public void Fecha_EnEspañolYHoraDeCostaRica_AunqueLaCulturaSeaOtra()
    {
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");

            Assert.Equal(("martes 15 de diciembre de 2026", "09:30"), EmailTemplates.Describe(StartsAt));
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    [Fact]
    public void MedianocheUtc_EsElDiaAnteriorEnCostaRica()
    {
        var utc = new DateTime(2027, 1, 1, 2, 0, 0, DateTimeKind.Utc);

        Assert.Equal(("jueves 31 de diciembre de 2026", "20:00"), EmailTemplates.Describe(utc));
    }

    [Fact]
    public void Confirmacion()
    {
        var email = EmailTemplates.Build(Data(Confirmation));

        Assert.Equal("Confirmación de su cita", email.Subject);
        Assert.Contains("Hola, Sofía Castro.", email.Text);
        Assert.Contains("martes 15 de diciembre de 2026 a las 09:30 con Dra. Ana Mora", email.Text);
        Assert.Contains("Clínica Dental · Tel. 2222-0000", email.Text);
    }

    [Fact]
    public void Reprogramacion_MuestraElHorarioAnterior()
    {
        var previous = new DateTime(2026, 12, 10, 20, 0, 0, DateTimeKind.Utc);   // jueves 10, 14:00 Costa Rica

        var email = EmailTemplates.Build(Data(Confirmation, previous));

        Assert.Equal("Su cita ha sido reprogramada", email.Subject);
        Assert.Contains("reprogramada para el martes 15 de diciembre de 2026 a las 09:30", email.Text);
        Assert.Contains("jueves 10 de diciembre de 2026 a las 14:00", email.Text);
    }

    [Fact]
    public void Recordatorio()
    {
        var email = EmailTemplates.Build(Data(Reminder));

        Assert.Equal("Recordatorio de su próxima cita", email.Subject);
        Assert.Contains("Le recordamos que tiene una cita el martes 15 de diciembre de 2026", email.Text);
    }

    [Fact]
    public void Cancelacion()
    {
        var email = EmailTemplates.Build(Data(Cancellation));

        Assert.Equal("Su cita ha sido cancelada", email.Subject);
        Assert.Contains("Su cita del martes 15 de diciembre de 2026 a las 09:30", email.Text);
        Assert.Contains("ha sido cancelada", email.Html);
    }

    [Theory]
    [InlineData(Confirmation)]
    [InlineData(Reminder)]
    [InlineData(Cancellation)]
    public void CadaCorreo_TieneHtmlYTexto(string type)
    {
        var email = EmailTemplates.Build(Data(type));

        Assert.StartsWith("<!DOCTYPE html>", email.Html);
        Assert.Contains("Sofía Castro", email.Html);
        Assert.DoesNotContain("<", email.Text);
    }

    [Fact]
    public void LosDatosSeEscapanEnElHtml()
    {
        var email = EmailTemplates.Build(Data(Confirmation, patient: "<script>alert(1)</script>"));

        Assert.DoesNotContain("<script>", email.Html);
        Assert.Contains("&lt;script&gt;", email.Html);
    }

    [Fact]
    public void SinTelefono_SoloElNombreDeLaClinica()
    {
        var email = EmailTemplates.Build(Data(Reminder, phone: null));

        Assert.Contains("Clínica Dental", email.Text);
        Assert.DoesNotContain("Tel.", email.Text);
    }

    [Fact]
    public void TipoDesconocido_Lanza()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => EmailTemplates.Build(Data("BOGUS")));
    }
}
