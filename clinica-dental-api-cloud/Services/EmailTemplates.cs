using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Unicode;

namespace clinica_dental_api_cloud.Services;

/// <summary>
/// Lo que necesita un correo de cita. Las fechas vienen en UTC, como en la base.
/// </summary>
public record AppointmentEmailData(
    string Type,
    string PatientName,
    string DentistName,
    DateTime StartsAt,
    DateTime? PreviousStartsAt,
    string ClinicName,
    string? ClinicPhone);

public record EmailContent(string Subject, string Html, string Text);

/// <summary>
/// Asunto y cuerpo (HTML y texto) de cada correo al paciente, en español y en hora de Costa Rica.
/// El correo no es un canal confidencial: lleva el nombre del paciente, la fecha, la hora y el odontólogo. No lleva
/// el servicio, la cédula, datos clínicos, el motivo de una cancelación ni enlaces.
/// No toca la base, para probarlo con xUnit.
/// </summary>
public static class EmailTemplates
{
    // La imagen chiseled del contenedor no trae ICU: CultureInfo("es-CR") no existe ahí, así que los nombres van aquí
    private static readonly string[] Days = ["domingo", "lunes", "martes", "miércoles", "jueves", "viernes", "sábado"];

    private static readonly string[] Months =
    [
        "enero", "febrero", "marzo", "abril", "mayo", "junio", "julio", "agosto", "septiembre", "octubre",
        "noviembre", "diciembre"
    ];

    private const string ContactLine = "Si necesita hacer algún cambio, comuníquese con la clínica.";

    public static EmailContent Build(AppointmentEmailData data)
    {
        var when = Describe(data.StartsAt);

        var (subject, paragraphs) = data.Type switch
        {
            NotificationType.Confirmation when data.PreviousStartsAt is { } previous => (
                "Su cita ha sido reprogramada",
                new[]
                {
                    $"Su cita ha sido reprogramada para el {when.Date} a las {when.Time} con {data.DentistName}.",
                    $"Este horario sustituye al anterior ({Describe(previous).Date} a las {Describe(previous).Time}).",
                    ContactLine
                }),
            NotificationType.Confirmation => (
                "Confirmación de su cita",
                new[]
                {
                    $"Hemos registrado su cita para el {when.Date} a las {when.Time} con {data.DentistName}.",
                    ContactLine
                }),
            NotificationType.Reminder => (
                "Recordatorio de su próxima cita",
                new[]
                {
                    $"Le recordamos que tiene una cita el {when.Date} a las {when.Time} con {data.DentistName}.",
                    "Si no puede asistir, comuníquese con la clínica."
                }),
            NotificationType.Cancellation => (
                "Su cita ha sido cancelada",
                new[]
                {
                    $"Su cita del {when.Date} a las {when.Time} con {data.DentistName} ha sido cancelada.",
                    "Si desea agendar otra, comuníquese con la clínica."
                }),
            _ => throw new ArgumentOutOfRangeException(nameof(data), data.Type, "Tipo de notificación desconocido.")
        };

        var greeting = $"Hola, {data.PatientName}.";
        var signature = string.IsNullOrWhiteSpace(data.ClinicPhone)
            ? data.ClinicName
            : $"{data.ClinicName} · Tel. {data.ClinicPhone}";
        const string automatic = "Este es un mensaje automático; por favor no lo responda.";

        var text = new StringBuilder()
            .AppendLine(greeting).AppendLine();
        foreach (var paragraph in paragraphs)
            text.AppendLine(paragraph).AppendLine();
        text.AppendLine(signature).AppendLine(automatic);

        var html = new StringBuilder()
            .Append("<!DOCTYPE html><html lang=\"es\"><head><meta charset=\"utf-8\"><title>")
            .Append(Encode(subject))
            .Append("</title></head>")
            .Append("<body style=\"margin:0;padding:24px;background:#f1f5f9;font-family:Arial,Helvetica,sans-serif;")
            .Append("color:#0f172a;\">")
            .Append("<div style=\"max-width:560px;margin:0 auto;background:#ffffff;border-radius:8px;padding:24px;\">")
            .Append("<p style=\"margin:0 0 16px;font-size:18px;font-weight:bold;color:#0369a1;\">")
            .Append(Encode(data.ClinicName)).Append("</p>")
            .Append("<p style=\"margin:0 0 12px;\">").Append(Encode(greeting)).Append("</p>");
        foreach (var paragraph in paragraphs)
            html.Append("<p style=\"margin:0 0 12px;line-height:1.5;\">").Append(Encode(paragraph)).Append("</p>");
        html.Append("<p style=\"margin:24px 0 0;font-size:13px;color:#475569;\">").Append(Encode(signature))
            .Append("<br>").Append(Encode(automatic)).Append("</p>")
            .Append("</div></body></html>");

        return new EmailContent(subject, html.ToString(), text.ToString());
    }

    /// <summary>
    /// "martes 15 de diciembre de 2026" y "09:30" (24 h) en hora de Costa Rica.
    /// </summary>
    public static (string Date, string Time) Describe(DateTime utc)
    {
        var local = ClinicTime.ToClinic(DateTime.SpecifyKind(utc, DateTimeKind.Utc));
        var date = $"{Days[(int)local.DayOfWeek]} {local.Day} de {Months[local.Month - 1]} de {local.Year}";
        return (date, local.ToString("HH:mm", CultureInfo.InvariantCulture));
    }

    // Escapa lo peligroso (<, >, &, comillas) y deja las tildes como texto, no como &#237;
    private static readonly HtmlEncoder Html = HtmlEncoder.Create(UnicodeRanges.All);

    private static string Encode(string value) => Html.Encode(value);
}
