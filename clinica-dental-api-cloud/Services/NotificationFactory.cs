using clinica_dental_api_cloud.Data.Entities;

namespace clinica_dental_api_cloud.Services;

/// <summary>
/// Las filas de notifications que crean y anulan los flujos de citas. Se guardan en la misma transacción que la cita:
/// si la cita no se guarda, tampoco sus avisos. No toca la base, para probarlo con xUnit.
/// </summary>
public static class NotificationFactory
{
    /// <summary>
    /// Al agendar o reprogramar: la confirmación ahora y el recordatorio antes de la cita (se omite si ese momento ya
    /// pasó, para no mandar dos correos seguidos). Sin correo no hay a quién avisar. previousStartsAt marca la
    /// confirmación de una reprogramación.
    /// </summary>
    public static IReadOnlyList<Notification> ForBooking(string? recipient, DateTime startsAt, DateTime now,
        TimeSpan reminderLead, DateTime? previousStartsAt = null)
    {
        if (string.IsNullOrWhiteSpace(recipient))
            return [];

        var notifications = new List<Notification> { Confirmation(recipient, now, previousStartsAt) };
        if (Reminder(recipient, startsAt, now, reminderLead) is { } reminder)
            notifications.Add(reminder);

        return notifications;
    }

    public static Notification Confirmation(string recipient, DateTime now, DateTime? previousStartsAt = null) =>
        Create(NotificationType.Confirmation, recipient, now, previousStartsAt);

    /// <summary>
    /// El recordatorio, o null si su hora (startsAt − reminderLead) ya pasó.
    /// </summary>
    public static Notification? Reminder(string recipient, DateTime startsAt, DateTime now, TimeSpan reminderLead)
    {
        var reminderAt = startsAt - reminderLead;
        return reminderAt > now ? Create(NotificationType.Reminder, recipient, reminderAt, null) : null;
    }

    public static Notification Cancellation(string recipient, DateTime now) =>
        Create(NotificationType.Cancellation, recipient, now, null);

    /// <summary>
    /// Anula lo que todavía no salió (y lo que espera un reintento, que también está PENDING), de todos los tipos o de
    /// uno. Lo enviado y lo fallido quedan como historial. Devuelve cuántas filas anuló.
    /// </summary>
    public static int CancelPending(IEnumerable<Notification> notifications, string? type = null)
    {
        var cancelled = 0;
        foreach (var notification in notifications)
        {
            if (notification.Status != NotificationStatus.Pending || (type is not null && notification.Type != type))
                continue;

            notification.Status = NotificationStatus.Cancelled;
            cancelled++;
        }

        return cancelled;
    }

    private static Notification Create(string type, string recipient, DateTime scheduledFor,
        DateTime? previousStartsAt) => new()
        {
            Type = type,
            Channel = NotificationType.EmailChannel,
            Recipient = recipient.Trim(),
            Status = NotificationStatus.Pending,
            ScheduledFor = scheduledFor,
            PreviousStartsAt = previousStartsAt
        };
}
