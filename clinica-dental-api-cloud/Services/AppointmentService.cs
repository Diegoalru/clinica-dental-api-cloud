using System.Globalization;
using System.Linq.Expressions;
using clinica_dental_api_cloud.Data;
using clinica_dental_api_cloud.Data.Entities;
using clinica_dental_api_cloud.DTOs;
using clinica_dental_api_cloud.DTOs.Appointments;
using clinica_dental_api_cloud.Errors;
using clinica_dental_api_cloud.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;

namespace clinica_dental_api_cloud.Services;

/// <summary>
/// Citas. Los avisos al paciente (notifications) se crean y se anulan en la misma transacción que el cambio de la
/// cita, con la fila de la cita bloqueada (ver NotificationDispatcher). Después del commit se despierta al worker
/// para que salgan en segundos.
/// </summary>
public class AppointmentService(
    ClinicaDbContext db,
    ICurrentUser currentUser,
    NotificationSignal notificationSignal,
    IOptions<NotificationOptions> notificationOptions) : IAppointmentService
{
    private TimeSpan ReminderLead => TimeSpan.FromHours(notificationOptions.Value.ReminderHoursBefore);

    private static readonly Expression<Func<Appointment, AppointmentResponse>> ToResponse = a =>
        new AppointmentResponse(
            a.IdAppointment,
            a.IdPatient,
            a.IdPatientNavigation.FullName,
            a.IdDentist,
            a.DentistService.IdDentistNavigation.IdUserNavigation.FullName,
            a.IdService,
            a.DentistService.IdServiceNavigation.Name,
            a.StartsAt,
            a.EndsAt,
            a.Status,
            a.PriceSnapshot,
            a.CreatedAt);

    public async Task<AppointmentResponse> CreateAsync(CreateAppointmentRequest request,
        CancellationToken cancellationToken)
    {
        var dentistId = request.DentistId!.Value;
        var serviceId = request.ServiceId!.Value;
        var startsAt = ClinicTime.ToUtc(request.StartsAt!.Value);
        var now = DateTime.UtcNow;

        if (startsAt <= now)
            throw ApiException.BadRequest("La cita debe ser en una fecha y hora futura.");

        // Mismas horas que ofrece GET /appointments/availability
        if (!AvailabilityCalculator.IsSlotStart(startsAt))
            throw ApiException.BadRequest(
                "La cita debe empezar en un intervalo de 15 minutos (por ejemplo 09:00, 09:15 o 09:30).");

        var patientId = await ResolvePatientIdAsync(request.PatientId, cancellationToken);

        var patient = await db.Patients
                          .AsNoTracking()
                          .Where(p => p.IdPatient == patientId)
                          .Select(p => new { p.Status, Email = p.Email ?? p.IdUserNavigation!.Email })
                          .FirstOrDefaultAsync(cancellationToken)
                      ?? throw ApiException.NotFound("El paciente no existe.");

        if (patient.Status != RecordStatus.Active)
            throw ApiException.BadRequest("El paciente está inactivo.");

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await LockDentistForBookingAsync(dentistId, cancellationToken);

        var offering = await GetActiveOfferingAsync(dentistId, serviceId, cancellationToken);

        // The backend calculates the end, never the client
        var endsAt = startsAt.AddMinutes(offering.DurationMinutes);

        await EnsureWithinScheduleAsync(dentistId, startsAt, endsAt, cancellationToken);

        var blocked = await db.DentistBlocks.AnyAsync(
            b => b.IdDentist == dentistId && b.StartsAt < endsAt && startsAt < b.EndsAt, cancellationToken);
        if (blocked)
            throw ApiException.Conflict("El odontólogo no está disponible en ese horario.");

        var appointment = new Appointment
        {
            IdPatient = patientId,
            IdDentist = dentistId,
            IdService = serviceId,
            StartsAt = startsAt,
            EndsAt = endsAt,
            Status = AppointmentStatus.Pending,
            PriceSnapshot = offering.Price
        };

        appointment.AppointmentLogs.Add(new AppointmentLog
        {
            ChangedBy = currentUser.UserId,
            PreviousStatus = null,
            NewStatus = AppointmentStatus.Pending,
            Remarks = "Cita creada"
        });

        foreach (var notification in NotificationFactory.ForBooking(patient.Email, startsAt, now, ReminderLead))
            appointment.Notifications.Add(notification);

        db.Appointments.Add(appointment);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.ExclusionViolation
        })
        {
            // appointments_no_overlap: another active appointment of this dentist overlaps
            throw ApiException.Conflict("El espacio ya fue tomado. Elija otro horario.");
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.ForeignKeyViolation
        })
        {
            throw ApiException.BadRequest("El paciente, el odontólogo o el servicio no existen.");
        }

        notificationSignal.Wake();

        return await db.Appointments
            .AsNoTracking()
            .Where(a => a.IdAppointment == appointment.IdAppointment)
            .Select(ToResponse)
            .FirstAsync(cancellationToken);
    }

    public async Task<PagedResponse<AppointmentResponse>> ListAsync(AppointmentQuery query,
        CancellationToken cancellationToken)
    {
        var appointments = VisibleAppointments();

        if (query.From is not null)
        {
            var from = ClinicTime.ToUtc(query.From.Value);
            appointments = appointments.Where(a => a.StartsAt >= from);
        }

        if (query.To is not null)
        {
            var to = ClinicTime.ToUtc(query.To.Value);
            appointments = appointments.Where(a => a.StartsAt < to);
        }

        if (query.DentistId is not null)
            appointments = appointments.Where(a => a.IdDentist == query.DentistId);

        if (query.PatientId is not null)
            appointments = appointments.Where(a => a.IdPatient == query.PatientId);

        if (!string.IsNullOrWhiteSpace(query.Status))
        {
            var status = query.Status.Trim().ToUpperInvariant();
            if (!AppointmentStatus.All.Contains(status))
                throw ApiException.BadRequest("El estado no es válido.");

            appointments = appointments.Where(a => a.Status == status);
        }

        var totalCount = await appointments.CountAsync(cancellationToken);

        var items = await appointments
            .OrderByDescending(a => a.StartsAt)
            .ThenByDescending(a => a.IdAppointment)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(ToResponse)
            .ToListAsync(cancellationToken);

        return new PagedResponse<AppointmentResponse>(items, query.Page, query.PageSize, totalCount);
    }

    public async Task<AppointmentDetailResponse> GetAsync(long id, CancellationToken cancellationToken)
    {
        return await VisibleAppointments()
                   .Where(a => a.IdAppointment == id)
                   .Select(a => new AppointmentDetailResponse(
                       a.IdAppointment,
                       a.IdPatient,
                       a.IdPatientNavigation.FullName,
                       a.IdPatientNavigation.Identification,
                       a.IdPatientNavigation.Phone,
                       a.IdPatientNavigation.Email ?? a.IdPatientNavigation.IdUserNavigation!.Email,
                       a.IdPatientNavigation.BirthDate,
                       a.IdPatientNavigation.EmergencyContact,
                       a.IdDentist,
                       a.DentistService.IdDentistNavigation.IdUserNavigation.FullName,
                       a.IdService,
                       a.DentistService.IdServiceNavigation.Name,
                       a.StartsAt,
                       a.EndsAt,
                       a.Status,
                       a.PriceSnapshot,
                       a.CreatedAt,
                       a.AppointmentLogs
                           .OrderBy(l => l.ChangedAt).ThenBy(l => l.IdLog)
                           .Select(l => new AppointmentLogResponse(
                               l.IdLog, l.PreviousStatus, l.NewStatus, l.ChangedAt,
                               l.ChangedByNavigation.FullName, l.Remarks))
                           .ToList(),
                       // En el orden en que se crearon: un reintento mueve scheduled_for
                       a.Notifications
                           .OrderBy(n => n.IdNotification)
                           .Select(n => new NotificationResponse(
                               n.IdNotification, n.Type, n.Channel, n.Recipient, n.Status, n.RetryCount,
                               n.ScheduledFor, n.SentAt, n.LastAttemptAt, n.LastError, n.PreviousStartsAt))
                           .ToList()))
                   .AsSplitQuery()
                   .FirstOrDefaultAsync(cancellationToken)
               ?? throw ApiException.NotFound("La cita no existe.");
    }

    public async Task<AppointmentDetailResponse> ChangeStatusAsync(long id, UpdateAppointmentStatusRequest request,
        CancellationToken cancellationToken)
    {
        var target = request.Status!.Trim().ToUpperInvariant();
        var remarks = string.IsNullOrWhiteSpace(request.Remarks) ? null : request.Remarks.Trim();

        if (target == AppointmentStatus.Cancelled && remarks is null)
            throw ApiException.BadRequest("Indique el motivo de la cancelación.");

        // 404 también si la cita existe pero el usuario no la puede ver (otro paciente u otro odontólogo)
        if (!await VisibleAppointments().AnyAsync(a => a.IdAppointment == id, cancellationToken))
            throw ApiException.NotFound("La cita no existe.");

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // FOR UPDATE: si dos personas cambian la misma cita a la vez, la segunda espera y ve el estado nuevo
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT 1 FROM appointments WHERE id_appointment = {id} FOR UPDATE", cancellationToken);

        var appointment = await db.Appointments
            .Include(a => a.Notifications)
            .FirstAsync(a => a.IdAppointment == id, cancellationToken);

        var now = DateTime.UtcNow;
        AppointmentStatusRules.EnsureCanChange(currentUser.Role, appointment.Status, target, appointment.StartsAt, now);

        appointment.AppointmentLogs.Add(new AppointmentLog
        {
            ChangedBy = currentUser.UserId,
            PreviousStatus = appointment.Status,
            NewStatus = target,
            Remarks = remarks
        });
        appointment.Status = target;
        appointment.UpdatedAt = now;

        var notifyPatient = false;
        if (target == AppointmentStatus.Cancelled)
        {
            // Lo que no salió ya no corresponde, y el aviso de cancelación va al correo actual del paciente
            NotificationFactory.CancelPending(appointment.Notifications);
            var recipient = await PatientEmailAsync(appointment.IdPatient, cancellationToken);
            if (!string.IsNullOrWhiteSpace(recipient))
            {
                appointment.Notifications.Add(NotificationFactory.Cancellation(recipient, now));
                notifyPatient = true;
            }
        }
        else if (target is AppointmentStatus.InProgress or AppointmentStatus.NoShow)
        {
            // La cita ya llegó: ningún recordatorio ni confirmación pendiente tiene sentido
            NotificationFactory.CancelPending(appointment.Notifications);
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        if (notifyPatient)
            notificationSignal.Wake();

        return await GetAsync(id, cancellationToken);
    }

    public async Task<AppointmentDetailResponse> RescheduleAsync(long id, RescheduleAppointmentRequest request,
        CancellationToken cancellationToken)
    {
        var startsAt = ClinicTime.ToUtc(request.StartsAt!.Value);
        var dentistId = request.DentistId!.Value;
        var now = DateTime.UtcNow;
        if (startsAt <= now || !AvailabilityCalculator.IsSlotStart(startsAt))
            throw ApiException.BadRequest("Elija un espacio futuro de 15 minutos.");

        if (!await VisibleAppointments().AnyAsync(a => a.IdAppointment == id, cancellationToken))
            throw ApiException.NotFound("La cita no existe.");

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT 1 FROM appointments WHERE id_appointment = {id} FOR UPDATE", cancellationToken);
        var appointment = await db.Appointments.Include(a => a.Notifications)
            .FirstAsync(a => a.IdAppointment == id, cancellationToken);
        if (appointment.Status is not (AppointmentStatus.Pending or AppointmentStatus.Confirmed)
            || appointment.StartsAt <= now)
            throw ApiException.Conflict("Esta cita ya no se puede reprogramar.");

        await LockDentistForBookingAsync(dentistId, cancellationToken);

        var offering = await GetActiveOfferingAsync(dentistId, appointment.IdService, cancellationToken);
        var endsAt = startsAt.AddMinutes(offering.DurationMinutes);
        await EnsureWithinScheduleAsync(dentistId, startsAt, endsAt, cancellationToken);

        if (await db.DentistBlocks.AnyAsync(
                b => b.IdDentist == dentistId && b.StartsAt < endsAt && startsAt < b.EndsAt,
                cancellationToken))
            throw ApiException.Conflict("El odontólogo no está disponible en ese horario.");
        if (await db.Appointments.AsNoTracking().AnyAsync(
                a => a.IdAppointment != id && a.IdDentist == dentistId &&
                     a.Status != AppointmentStatus.Cancelled &&
                     a.StartsAt < endsAt && startsAt < a.EndsAt, cancellationToken))
            throw ApiException.Conflict("El espacio ya fue tomado. Elija otro horario.");

        // El correo dice "reprogramada" solo si el paciente ya había recibido una confirmación de esta cita
        var previousStartsAt = appointment.StartsAt;
        var patientWasNotified = appointment.Notifications.Any(n =>
            n.Type == NotificationType.Confirmation && n.Status == NotificationStatus.Sent);

        var previousStatus = appointment.Status;
        appointment.IdDentist = dentistId;
        appointment.StartsAt = startsAt;
        appointment.EndsAt = endsAt;
        appointment.Status = AppointmentStatus.Pending;
        appointment.UpdatedAt = now;
        appointment.AppointmentLogs.Add(new AppointmentLog
        {
            ChangedBy = currentUser.UserId,
            PreviousStatus = previousStatus,
            NewStatus = AppointmentStatus.Pending,
            Remarks = string.IsNullOrWhiteSpace(request.Remarks)
                ? "Cita reprogramada"
                : $"Cita reprogramada: {request.Remarks.Trim()}"
        });
        // Los avisos del horario anterior que no salieron se anulan; la nueva confirmación y el nuevo recordatorio
        // van con el horario nuevo
        NotificationFactory.CancelPending(appointment.Notifications);
        var recipient = await PatientEmailAsync(appointment.IdPatient, cancellationToken);
        foreach (var notification in NotificationFactory.ForBooking(recipient, startsAt, now, ReminderLead,
                     patientWasNotified ? previousStartsAt : null))
            appointment.Notifications.Add(notification);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.ExclusionViolation
        })
        {
            throw ApiException.Conflict("El espacio ya fue tomado. Elija otro horario.");
        }

        notificationSignal.Wake();

        return await GetAsync(id, cancellationToken);
    }

    public async Task<AppointmentDetailResponse> ResendConfirmationAsync(long id, CancellationToken cancellationToken)
    {
        if (!await VisibleAppointments().AnyAsync(a => a.IdAppointment == id, cancellationToken))
            throw ApiException.NotFound("La cita no existe.");

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT 1 FROM appointments WHERE id_appointment = {id} FOR UPDATE", cancellationToken);
        var appointment = await db.Appointments.Include(a => a.Notifications)
            .FirstAsync(a => a.IdAppointment == id, cancellationToken);
        var now = DateTime.UtcNow;
        if (appointment.Status is not (AppointmentStatus.Pending or AppointmentStatus.Confirmed)
            || appointment.StartsAt <= now)
            throw ApiException.Conflict("Solo se puede reenviar para una cita vigente.");
        var recipient = await PatientEmailAsync(appointment.IdPatient, cancellationToken);
        if (string.IsNullOrWhiteSpace(recipient))
            throw ApiException.BadRequest("El paciente no tiene correo para recibir la confirmación.");

        // Una sola confirmación en espera: la nueva reemplaza a la que no había salido (o esperaba un reintento)
        NotificationFactory.CancelPending(appointment.Notifications, NotificationType.Confirmation);
        appointment.Notifications.Add(NotificationFactory.Confirmation(recipient, now));

        // Si el paciente no tenía correo al agendar, tampoco tiene recordatorio: se programa ahora si aún hay tiempo
        var hasPendingReminder = appointment.Notifications.Any(n =>
            n.Type == NotificationType.Reminder && n.Status == NotificationStatus.Pending);
        if (!hasPendingReminder &&
            NotificationFactory.Reminder(recipient, appointment.StartsAt, now, ReminderLead) is { } reminder)
            appointment.Notifications.Add(reminder);

        appointment.AppointmentLogs.Add(new AppointmentLog
        {
            ChangedBy = currentUser.UserId,
            PreviousStatus = appointment.Status,
            NewStatus = appointment.Status,
            Remarks = "Confirmación solicitada de nuevo"
        });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        notificationSignal.Wake();

        return await GetAsync(id, cancellationToken);
    }

    /// <summary>
    /// El correo de contacto del paciente o, si no tiene, el de su cuenta del portal (la cuenta está ligada a esa
    /// misma ficha). Null si no tiene ninguno.
    /// </summary>
    private Task<string?> PatientEmailAsync(long patientId, CancellationToken cancellationToken) =>
        db.Patients
            .AsNoTracking()
            .Where(p => p.IdPatient == patientId)
            .Select(p => p.Email ?? p.IdUserNavigation!.Email)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<AvailabilitySlotResponse>> GetAvailabilityAsync(AvailabilityQuery query,
        CancellationToken cancellationToken)
    {
        var dentistId = query.DentistId!.Value;
        var serviceId = query.ServiceId!.Value;
        var date = query.Date!.Value;

        var offering = await GetActiveOfferingAsync(dentistId, serviceId, cancellationToken);

        // El día de la semana es el de la fecha en Costa Rica, no el de UTC
        var day = ClinicTime.IsoDayOfWeek(date.ToDateTime(TimeOnly.MinValue));
        var periods = await db.DentistSchedules
            .AsNoTracking()
            .Where(s => s.IdDentist == dentistId && s.DayOfWeek == day)
            .Select(s => new { s.StartTime, s.EndTime })
            .ToListAsync(cancellationToken);

        if (periods.Count == 0)
            return [];

        // El día completo en Costa Rica, pasado a UTC para comparar con la base
        var dayStart = ClinicTime.ToUtc(date.ToDateTime(TimeOnly.MinValue));
        var dayEnd = ClinicTime.ToUtc(date.AddDays(1).ToDateTime(TimeOnly.MinValue));

        // Ocupan el espacio todas las citas menos las canceladas, como en appointments_no_overlap
        var appointments = await db.Appointments
            .AsNoTracking()
            .Where(a => a.IdDentist == dentistId && a.Status != AppointmentStatus.Cancelled
                        && a.StartsAt < dayEnd && dayStart < a.EndsAt)
            .Select(a => new { a.StartsAt, a.EndsAt })
            .ToListAsync(cancellationToken);

        var blocks = await db.DentistBlocks
            .AsNoTracking()
            .Where(b => b.IdDentist == dentistId && b.StartsAt < dayEnd && dayStart < b.EndsAt)
            .Select(b => new { b.StartsAt, b.EndsAt })
            .ToListAsync(cancellationToken);

        var busy = appointments.Select(a => (a.StartsAt, a.EndsAt))
            .Concat(blocks.Select(b => (b.StartsAt, b.EndsAt)))
            .ToList();

        var slots = AvailabilityCalculator.Compute(
            date,
            offering.DurationMinutes,
            periods.Select(p => (p.StartTime, p.EndTime)),
            busy,
            DateTime.UtcNow);

        return slots
            .Select(slot => new AvailabilitySlotResponse(slot.Time.ToString("HH:mm", CultureInfo.InvariantCulture),
                slot.Available))
            .ToList();
    }

    /// <summary>
    /// Staff sees every appointment; a dentist or a patient only their own.
    /// </summary>
    private IQueryable<Appointment> VisibleAppointments()
    {
        var appointments = db.Appointments.AsNoTracking();
        var userId = currentUser.UserId;

        return currentUser.Role switch
        {
            Roles.Admin or Roles.Receptionist => appointments,
            Roles.Dentist => appointments.Where(a => a.DentistService.IdDentistNavigation.IdUser == userId),
            Roles.Patient => appointments.Where(a => a.IdPatientNavigation.IdUser == userId),
            _ => throw ApiException.Forbidden("No tiene permiso para ver citas.")
        };
    }

    /// <summary>
    /// A patient books only for their own record; staff must say which patient.
    /// </summary>
    private async Task<long> ResolvePatientIdAsync(long? requestedPatientId, CancellationToken cancellationToken)
    {
        if (currentUser.Role != Roles.Patient)
            return requestedPatientId ?? throw ApiException.BadRequest("El paciente es obligatorio.");

        var userId = currentUser.UserId;
        var ownPatientId = await db.Patients
                               .Where(p => p.IdUser == userId)
                               .Select(p => (long?)p.IdPatient)
                               .FirstOrDefaultAsync(cancellationToken)
                           ?? throw ApiException.Forbidden("Su usuario no está vinculado a un paciente.");

        if (requestedPatientId is not null && requestedPatientId != ownPatientId)
            throw ApiException.Forbidden("Solo puede agendar citas para usted.");

        return ownPatientId;
    }

    /// <summary>
    /// Dentro de la transacción y antes de leer la oferta, el horario y los bloqueos: el administrador toma esta
    /// misma fila con FOR UPDATE para cambiarlos (DentistAdminService), así que una reserva no puede quedar dentro
    /// de un bloqueo que se está creando. FOR SHARE: dos reservas a la vez no se esperan entre sí.
    /// </summary>
    private Task LockDentistForBookingAsync(long dentistId, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT 1 FROM dentists WHERE id_dentist = {dentistId} FOR SHARE", cancellationToken);

    /// <summary>
    /// Duración y precio del servicio con ese odontólogo, para reservar, reprogramar y ver la disponibilidad. La pareja
    /// debe existir en dentist_services (la llave foránea compuesta de appointments) y, como en GET /dentists, la
    /// ficha, la cuenta y el servicio deben estar activos. 400 si no.
    /// </summary>
    private async Task<Offering> GetActiveOfferingAsync(long dentistId, long serviceId,
        CancellationToken cancellationToken)
    {
        var offering = await db.DentistServices
                           .AsNoTracking()
                           .Where(ds => ds.IdDentist == dentistId && ds.IdService == serviceId)
                           .Select(ds => new
                           {
                               DentistStatus = ds.IdDentistNavigation.Status,
                               UserStatus = ds.IdDentistNavigation.IdUserNavigation.Status,
                               ServiceStatus = ds.IdServiceNavigation.Status,
                               ds.IdServiceNavigation.DurationMinutes,
                               ds.IdServiceNavigation.Price
                           })
                           .FirstOrDefaultAsync(cancellationToken)
                       ?? throw ApiException.BadRequest("El odontólogo no ofrece ese servicio.");

        if (offering.DentistStatus != RecordStatus.Active || offering.UserStatus != RecordStatus.Active)
            throw ApiException.BadRequest("El odontólogo está inactivo.");
        if (offering.ServiceStatus != RecordStatus.Active)
            throw ApiException.BadRequest("El servicio está inactivo.");

        return new Offering(offering.DurationMinutes, offering.Price);
    }

    private sealed record Offering(short DurationMinutes, decimal Price);

    /// <summary>
    /// The appointment must fit completely inside one of the dentist's working periods for that day
    /// (dentist_schedules uses clinic local time).
    /// </summary>
    private async Task EnsureWithinScheduleAsync(long dentistId, DateTime startsAt, DateTime endsAt,
        CancellationToken cancellationToken)
    {
        var localStart = ClinicTime.ToClinic(startsAt);
        var localEnd = ClinicTime.ToClinic(endsAt);

        if (localEnd.Date != localStart.Date)
            throw ApiException.BadRequest("La cita debe empezar y terminar el mismo día.");

        var day = ClinicTime.IsoDayOfWeek(localStart);
        var start = TimeOnly.FromDateTime(localStart);
        var end = TimeOnly.FromDateTime(localEnd);

        var fits = await db.DentistSchedules.AnyAsync(
            s => s.IdDentist == dentistId && s.DayOfWeek == day && s.StartTime <= start && s.EndTime >= end,
            cancellationToken);

        if (!fits)
            throw ApiException.BadRequest("El horario está fuera de la jornada del odontólogo.");
    }
}
