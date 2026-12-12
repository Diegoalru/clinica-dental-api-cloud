using clinica_dental_api_cloud.Data;
using clinica_dental_api_cloud.Data.Entities;
using clinica_dental_api_cloud.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace clinica_dental_api_cloud.Services;

/// <summary>
/// Resultado de una o varias pasadas. Aborted: se cortó por un problema de la cuenta o del servidor SMTP.
/// </summary>
public record DispatchResult(int Fetched, int Sent, int Retrying, int Failed, int Cancelled, int Skipped,
    bool Aborted)
{
    public static readonly DispatchResult Empty = new(0, 0, 0, 0, 0, 0, false);

    /// <summary>Filas que cambiaron de estado o de próximo intento.</summary>
    public int Changed => Sent + Retrying + Failed + Cancelled;

    public static DispatchResult operator +(DispatchResult a, DispatchResult b) => new(
        a.Fetched + b.Fetched, a.Sent + b.Sent, a.Retrying + b.Retrying, a.Failed + b.Failed,
        a.Cancelled + b.Cancelled, a.Skipped + b.Skipped, a.Aborted || b.Aborted);
}

/// <summary>
/// Envía las notificaciones PENDING cuya hora ya llegó. Lo usan el worker del API (justo después de cada cambio de
/// cita) y el job programado (los recordatorios, aunque el API esté apagado). Pueden correr a la vez sin duplicar
/// envíos.
///
/// Cada fila se procesa en su propia transacción, que bloquea primero la cita (FOR SHARE SKIP LOCKED) y después la
/// notificación (FOR UPDATE SKIP LOCKED):
/// - Toda escritura en notifications ocurre con la fila de la cita bloqueada: los flujos de AppointmentService la
///   toman FOR UPDATE antes de anular o crear avisos. Mientras se envía un correo, cancelar o reprogramar esa cita
///   espera (como máximo el timeout SMTP) y después ve el estado nuevo, así que nunca pisa un SENT.
/// - SKIP LOCKED: el despachador nunca espera. Si la cita o la notificación están tomadas (una solicitud las está
///   cambiando u otro despachador las está enviando), la fila se salta y queda para la siguiente pasada.
/// - El mismo orden (cita, luego notificación) que los flujos de citas: no hay bloqueos cruzados.
/// Nunca usa ICurrentUser: corre fuera de una solicitud HTTP.
/// </summary>
public sealed class NotificationDispatcher(
    ClinicaDbContext db,
    IEmailSender sender,
    IOptions<NotificationOptions> notificationOptions,
    IOptions<EmailOptions> emailOptions,
    ILogger<NotificationDispatcher> logger)
{
    private readonly NotificationOptions settings = notificationOptions.Value;
    private readonly EmailOptions email = emailOptions.Value;

    private enum RowOutcome
    {
        Sent,
        Retrying,
        Failed,
        Cancelled,
        Skipped,
        Aborted
    }

    private sealed record DueNotification(long IdNotification, long IdAppointment);

    private sealed record DispatchContext(
        string Status,
        DateTime StartsAt,
        string PatientName,
        string? PatientEmail,
        string DentistName);

    /// <summary>
    /// Repite pasadas mientras el lote venga lleno y algo haya cambiado, hasta maxDuration.
    /// </summary>
    public async Task<DispatchResult> RunUntilIdleAsync(TimeSpan maxDuration, CancellationToken cancellationToken)
    {
        var deadline = DateTime.UtcNow + maxDuration;
        var total = DispatchResult.Empty;
        while (true)
        {
            var pass = await RunOnceAsync(cancellationToken);
            total += pass;
            if (pass.Aborted || pass.Fetched < settings.BatchSize || pass.Changed == 0 || DateTime.UtcNow >= deadline)
                return total;
        }
    }

    public async Task<DispatchResult> RunOnceAsync(CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        // NotificationStatus.Pending es const: EF lo pone como literal y usa el índice parcial idx_notifications_pending
        var due = await db.Notifications
            .AsNoTracking()
            .Where(n => n.Status == NotificationStatus.Pending && n.ScheduledFor <= now)
            .OrderBy(n => n.ScheduledFor)
            .ThenBy(n => n.IdNotification)
            .Select(n => new DueNotification(n.IdNotification, n.IdAppointment))
            .Take(settings.BatchSize)
            .ToListAsync(cancellationToken);

        if (due.Count == 0)
            return DispatchResult.Empty;

        // Antes de abrir transacciones: si el servidor o las credenciales fallan, no se toca ninguna fila
        try
        {
            await sender.ConnectAsync(cancellationToken);
        }
        catch (EmailConnectionException ex)
        {
            logger.LogError("No se pudo conectar con el servidor de correo ({Error}); {Count} notificaciones esperan",
                SmtpErrorClassifier.Describe(ex), due.Count);
            return DispatchResult.Empty with { Fetched = due.Count, Aborted = true };
        }

        int sent = 0, retrying = 0, failed = 0, cancelled = 0, skipped = 0;
        foreach (var item in due)
        {
            cancellationToken.ThrowIfCancellationRequested();
            switch (await ProcessAsync(item, cancellationToken))
            {
                case RowOutcome.Sent: sent++; break;
                case RowOutcome.Retrying: retrying++; break;
                case RowOutcome.Failed: failed++; break;
                case RowOutcome.Cancelled: cancelled++; break;
                case RowOutcome.Skipped: skipped++; break;
                case RowOutcome.Aborted:
                    return new DispatchResult(due.Count, sent, retrying, failed, cancelled, skipped, true);
            }
        }

        return new DispatchResult(due.Count, sent, retrying, failed, cancelled, skipped, false);
    }

    private async Task<RowOutcome> ProcessAsync(DueNotification item, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // Si el proceso se cuelga a mitad del envío, Postgres libera los bloqueos de todos modos. SET LOCAL vale solo
        // para esta transacción, así que es seguro con el pooler de Supabase en modo transacción
        await db.Database.ExecuteSqlRawAsync("SET LOCAL idle_in_transaction_session_timeout = '60s'",
            cancellationToken);

        // 1) La cita primero, sin esperar
        var appointmentLocked = await db.Database.SqlQuery<long>($"""
            SELECT id_appointment AS "Value" FROM appointments
            WHERE id_appointment = {item.IdAppointment}
            FOR SHARE SKIP LOCKED
            """).ToListAsync(cancellationToken);
        if (appointmentLocked.Count == 0)
            return RowOutcome.Skipped;

        // 2) La notificación después, comprobando que sigue pendiente y vencida (otro despachador o un cambio de la
        // cita pudo procesarla o anularla desde la primera lectura)
        var now = DateTime.UtcNow;
        var notificationLocked = await db.Database.SqlQuery<long>($"""
            SELECT id_notification AS "Value" FROM notifications
            WHERE id_notification = {item.IdNotification} AND status = 'PENDING' AND scheduled_for <= {now}
            FOR UPDATE SKIP LOCKED
            """).ToListAsync(cancellationToken);
        if (notificationLocked.Count == 0)
            return RowOutcome.Skipped;

        var notification = await db.Notifications.SingleAsync(n => n.IdNotification == item.IdNotification,
            cancellationToken);
        var appointment = await db.Appointments
            .AsNoTracking()
            .Where(a => a.IdAppointment == item.IdAppointment)
            .Select(a => new DispatchContext(
                a.Status,
                a.StartsAt,
                a.IdPatientNavigation.FullName,
                a.IdPatientNavigation.Email ?? a.IdPatientNavigation.IdUserNavigation!.Email,
                a.DentistService.IdDentistNavigation.IdUserNavigation.FullName))
            .SingleAsync(cancellationToken);

        var decision = NotificationDispatchRules.Decide(notification.Type, appointment.Status, appointment.StartsAt,
            appointment.PatientEmail, email.AllowReservedDomains || !string.IsNullOrWhiteSpace(email.RedirectAllTo),
            now);

        RowOutcome outcome;
        switch (decision.Action)
        {
            case DispatchAction.Cancel:
                notification.Status = NotificationStatus.Cancelled;
                outcome = RowOutcome.Cancelled;
                break;

            case DispatchAction.Fail:
                // La dirección rechazada (mal formada o de ejemplo) es la actual del paciente; sin correo queda la anterior
                if (decision.Address is not null)
                    notification.Recipient = decision.Address;
                notification.Status = NotificationStatus.Failed;
                notification.LastError = decision.Error;
                notification.LastAttemptAt = now;
                outcome = RowOutcome.Failed;
                logger.LogWarning("Notificación {NotificationId} ({Type}) no enviada: {Error}",
                    notification.IdNotification, notification.Type, decision.Error);
                break;

            default:
                outcome = await SendAsync(notification, appointment, decision.Address!, now, cancellationToken);
                if (outcome == RowOutcome.Aborted)
                    return outcome; // rollback: la fila queda como estaba
                break;
        }

        // Con el correo ya aceptado por el servidor, el resultado se guarda aunque el proceso se esté apagando:
        // si no, la fila seguiría PENDING y el correo saldría dos veces
        await db.SaveChangesAsync(CancellationToken.None);
        await transaction.CommitAsync(CancellationToken.None);
        return outcome;
    }

    private async Task<RowOutcome> SendAsync(Notification notification, DispatchContext appointment,
        string address, DateTime now, CancellationToken cancellationToken)
    {
        // Se guarda la dirección a la que se envió de verdad (el paciente pudo cambiar su correo desde que se programó)
        notification.Recipient = address;
        notification.LastAttemptAt = now;

        var content = EmailTemplates.Build(new AppointmentEmailData(
            notification.Type,
            appointment.PatientName,
            appointment.DentistName,
            appointment.StartsAt,
            notification.PreviousStartsAt,
            settings.ClinicName,
            settings.ClinicPhone));
        var message = new EmailMessage(address,
            MailKitEmailSender.MessageIdFor(notification.IdNotification, notification.CreatedAt, email.FromAddress),
            content);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(email.TimeoutSeconds));
        try
        {
            await sender.SendAsync(message, timeout.Token);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            var failure = SmtpErrorClassifier.Classify(ex,
                timedOut: ex is OperationCanceledException && timeout.IsCancellationRequested);
            if (failure.Kind == SendFailureKind.Abort)
            {
                logger.LogError("Envío detenido en la notificación {NotificationId}: {Error}",
                    notification.IdNotification, SmtpErrorClassifier.Describe(ex));
                return RowOutcome.Aborted;
            }

            notification.LastError = failure.Error;
            var next = NotificationDispatchRules.NextAttempt(notification.RetryCount, settings.MaxRetries,
                failure.Kind == SendFailureKind.Permanent, appointment.StartsAt, now);
            if (next is { } nextAttempt)
            {
                notification.RetryCount++;
                notification.ScheduledFor = nextAttempt;
                logger.LogWarning(
                    "Notificación {NotificationId} ({Type}) falló ({Error}); reintento {Retry} a las {NextAttempt}",
                    notification.IdNotification, notification.Type, SmtpErrorClassifier.Describe(ex),
                    notification.RetryCount, nextAttempt);
                return RowOutcome.Retrying;
            }

            notification.Status = NotificationStatus.Failed;
            logger.LogWarning("Notificación {NotificationId} ({Type}) fallida: {Error}",
                notification.IdNotification, notification.Type, SmtpErrorClassifier.Describe(ex));
            return RowOutcome.Failed;
        }

        notification.Status = NotificationStatus.Sent;
        notification.SentAt = DateTime.UtcNow;
        notification.LastError = null;
        logger.LogInformation("Notificación {NotificationId} ({Type}) enviada", notification.IdNotification,
            notification.Type);
        return RowOutcome.Sent;
    }
}
