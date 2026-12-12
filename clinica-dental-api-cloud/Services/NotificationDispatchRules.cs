using MimeKit;

namespace clinica_dental_api_cloud.Services;

public enum DispatchAction
{
    /// <summary>Enviar a Address.</summary>
    Send,

    /// <summary>Ya no corresponde (la cita cambió o ya empezó): CANCELLED, sin intentar.</summary>
    Cancel,

    /// <summary>
    /// No se puede enviar (Error dice por qué): FAILED, sin intentar. Address es la dirección rechazada, si la hay,
    /// para que recipient muestre el correo que se evaluó y no uno anterior.
    /// </summary>
    Fail
}

public readonly record struct DispatchDecision(DispatchAction Action, string? Address = null, string? Error = null)
{
    public static DispatchDecision SendTo(string address) => new(DispatchAction.Send, address);
    public static readonly DispatchDecision Cancel = new(DispatchAction.Cancel);

    public static DispatchDecision Fail(string error, string? address = null) =>
        new(DispatchAction.Fail, address, error);
}

/// <summary>
/// Qué hace el despachador con una notificación vencida, según cómo está la cita en ese momento, y cuándo se reintenta
/// un envío que falló. No toca la base, para probarlo con xUnit.
/// </summary>
public static class NotificationDispatchRules
{
    /// <summary>Espera antes de cada reintento: 1, 5 y 15 minutos (los siguientes, 15).</summary>
    private static readonly TimeSpan[] RetryDelays =
        [TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15)];

    // RFC 2606 y RFC 6761: dominios reservados que nunca reciben correo (con sus subdominios). Los datos de prueba
    // usan clinica.example
    private static readonly string[] ReservedDomains =
        ["example", "test", "invalid", "localhost", "example.com", "example.net", "example.org"];

    /// <summary>
    /// La confirmación y el recordatorio solo valen para una cita PENDING o CONFIRMED que no ha empezado; el aviso de
    /// cancelación, para una cita CANCELLED que no ha empezado. Se envía al correo actual del paciente
    /// (patients.email o, si no tiene, el de su cuenta), no al que había al programar el aviso.
    /// </summary>
    public static DispatchDecision Decide(string type, string appointmentStatus, DateTime startsAt,
        string? patientEmail, bool allowReservedDomains, DateTime now)
    {
        if (startsAt <= now)
            return DispatchDecision.Cancel;

        var stillValid = type == NotificationType.Cancellation
            ? appointmentStatus == AppointmentStatus.Cancelled
            : appointmentStatus is AppointmentStatus.Pending or AppointmentStatus.Confirmed;
        if (!stillValid)
            return DispatchDecision.Cancel;

        if (string.IsNullOrWhiteSpace(patientEmail))
            return DispatchDecision.Fail(NotificationError.NoRecipient);

        var address = patientEmail.Trim();
        if (!IsValidAddress(address))
            return DispatchDecision.Fail(NotificationError.InvalidRecipient, address);

        if (!allowReservedDomains && IsReservedDomain(address))
            return DispatchDecision.Fail(NotificationError.ReservedDomain, address);

        return DispatchDecision.SendTo(address);
    }

    /// <summary>
    /// Después de un fallo: la hora del próximo intento, o null si ya no se reintenta (error permanente, se acabaron
    /// los reintentos o el próximo intento llegaría cuando la cita ya empezó). retryCount son los reintentos ya
    /// programados antes de este fallo.
    /// </summary>
    public static DateTime? NextAttempt(int retryCount, int maxRetries, bool permanent, DateTime startsAt,
        DateTime now)
    {
        if (permanent || retryCount >= maxRetries)
            return null;

        var next = now + RetryDelays[Math.Min(retryCount, RetryDelays.Length - 1)];
        return next < startsAt ? next : null;
    }

    public static bool IsValidAddress(string address) =>
        MailboxAddress.TryParse(address, out var mailbox)
        && mailbox.Address == address
        && address.IndexOf('@') is > 0 and var at
        && at < address.Length - 1
        && !address.Contains(' ');

    public static bool IsReservedDomain(string address)
    {
        var domain = address[(address.LastIndexOf('@') + 1)..].TrimEnd('.').ToLowerInvariant();
        return ReservedDomains.Any(reserved => domain == reserved || domain.EndsWith('.' + reserved));
    }
}
