using System.Linq.Expressions;
using clinica_dental_api_cloud.Data;
using clinica_dental_api_cloud.Data.Entities;
using clinica_dental_api_cloud.DTOs.Catalog;
using clinica_dental_api_cloud.DTOs.Dentists;
using clinica_dental_api_cloud.Errors;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace clinica_dental_api_cloud.Services;

/// <summary>
/// Fichas de odontólogos para el administrador: perfil, servicios habilitados, horario, bloqueos y estado. No toca
/// la cuenta de acceso (nombre, correo, contraseña), que es de UserService.
/// </summary>
/// <remarks>
/// Cada cambio bloquea primero la fila del odontólogo (<see cref="LockDentistAsync"/>). AppointmentService la toma
/// con FOR SHARE al reservar, así que una reserva y un cambio simultáneos se ven uno al otro.
/// </remarks>
public class DentistAdminService(ClinicaDbContext db, ICurrentUser currentUser, ILogger<DentistAdminService> logger)
    : IDentistAdminService
{
    /// <summary>
    /// Nombre de la lista de citas en el 409 de un bloqueo.
    /// </summary>
    public const string AppointmentsExtension = "appointments";

    private const string DentistNotFoundMessage = "El odontólogo no existe.";
    private const string DuplicateLicenseMessage = "El número de colegiado ya está registrado.";
    private const string OverlappingBlockMessage = "Ya hay un bloqueo en ese período.";

    private static readonly Expression<Func<Appointment, AppointmentRow>> ToRow = a => new AppointmentRow(
        a.IdAppointment,
        a.IdPatientNavigation.FullName,
        a.DentistService.IdServiceNavigation.Name,
        a.StartsAt,
        a.EndsAt,
        a.Status);

    public async Task<IReadOnlyList<DentistAdminResponse>> ListAsync(CancellationToken cancellationToken)
    {
        return await db.Dentists
            .AsNoTracking()
            .OrderBy(d => d.IdUserNavigation.FullName)
            .ThenBy(d => d.IdDentist)
            .Select(d => new DentistAdminResponse(
                d.IdDentist,
                d.IdUserNavigation.FullName,
                d.IdSpecialtyNavigation.Name,
                d.LicenseNumber,
                d.Status,
                d.IdUserNavigation.Status))
            .ToListAsync(cancellationToken);
    }

    public async Task<DentistDetailResponse> GetAsync(long id, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;

        var dentist = await db.Dentists
                          .AsNoTracking()
                          .Where(d => d.IdDentist == id)
                          .Select(d => new
                          {
                              d.IdDentist,
                              d.IdUser,
                              d.IdUserNavigation.FullName,
                              d.IdUserNavigation.Email,
                              d.IdUserNavigation.Phone,
                              d.IdSpecialty,
                              Specialty = d.IdSpecialtyNavigation.Name,
                              d.LicenseNumber,
                              d.Status,
                              AccountStatus = d.IdUserNavigation.Status,
                              Services = d.DentistServices
                                  .OrderBy(ds => ds.IdServiceNavigation.Name)
                                  .Select(ds => new DentistServiceResponse(
                                      ds.IdService,
                                      ds.IdServiceNavigation.Name,
                                      ds.IdServiceNavigation.Status,
                                      ds.Appointments.Count))
                                  .ToList(),
                              Schedules = d.DentistSchedules
                                  .OrderBy(s => s.DayOfWeek).ThenBy(s => s.StartTime)
                                  .Select(s => new SchedulePeriod(s.DayOfWeek, s.StartTime, s.EndTime))
                                  .ToList(),
                              Blocks = d.DentistBlocks
                                  .Where(b => b.EndsAt > now)
                                  .OrderBy(b => b.StartsAt)
                                  .Select(b => new DentistBlockResponse(b.IdBlock, b.StartsAt, b.EndsAt, b.Reason))
                                  .ToList()
                          })
                          .AsSplitQuery()
                          .FirstOrDefaultAsync(cancellationToken)
                      ?? throw ApiException.NotFound(DentistNotFoundMessage);

        var upcoming = await UpcomingAppointments(id, now)
            .OrderBy(a => a.StartsAt)
            .Select(ToRow)
            .ToListAsync(cancellationToken);

        // Solo las que se pueden reprogramar (PATCH /appointments/{id}/reschedule): una cita en atención ya empezó
        var outsideSchedule = upcoming
            .Where(a => a.Status != AppointmentStatus.InProgress
                        && a.StartsAt > now
                        && !DentistRules.FitsSchedule(a.StartsAt, a.EndsAt, dentist.Schedules))
            .Select(a => a.ToResponse())
            .ToList();

        return new DentistDetailResponse(
            dentist.IdDentist,
            dentist.IdUser,
            dentist.FullName,
            dentist.Email,
            dentist.Phone,
            dentist.IdSpecialty,
            dentist.Specialty,
            dentist.LicenseNumber,
            dentist.Status,
            dentist.AccountStatus,
            upcoming.Count,
            dentist.Services,
            dentist.Schedules.Select(s => DentistScheduleResponse.From(s.DayOfWeek, s.Start, s.End)).ToList(),
            dentist.Blocks,
            outsideSchedule);
    }

    public async Task<DentistDetailResponse> UpdateAsync(long id, UpdateDentistRequest request,
        CancellationToken cancellationToken)
    {
        var licenseNumber = request.LicenseNumber.Trim();
        var specialtyId = (short)request.SpecialtyId!.Value;

        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            var dentist = await LockDentistAsync(id, cancellationToken);

            if (!await db.Specialties.AnyAsync(s => s.IdSpecialty == specialtyId, cancellationToken))
                throw ApiException.BadRequest("La especialidad no existe.");

            if (await db.Dentists.AnyAsync(d => d.IdDentist != id && d.LicenseNumber == licenseNumber,
                    cancellationToken))
                throw ApiException.Conflict(DuplicateLicenseMessage);

            dentist.IdSpecialty = specialtyId;
            dentist.LicenseNumber = licenseNumber;

            // La revisión previa no evita que otra solicitud registre el mismo colegiado justo antes; el UNIQUE sí
            await SaveAsync(PostgresErrorCodes.UniqueViolation, DuplicateLicenseMessage, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        logger.LogInformation("Perfil de odontólogo editado: {DentistId}, por {ActorId}", id, currentUser.UserId);

        return await GetAsync(id, cancellationToken);
    }

    public async Task<DentistDetailResponse> ChangeStatusAsync(long id, UpdateDentistStatusRequest request,
        CancellationToken cancellationToken)
    {
        string previousStatus;

        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            var dentist = await LockDentistAsync(id, cancellationToken);
            previousStatus = dentist.Status;

            if (previousStatus != request.Status)
            {
                var upcomingAppointments = await UpcomingAppointments(id, DateTime.UtcNow)
                    .CountAsync(cancellationToken);
                DentistRules.EnsureCanChangeStatus(request.Status, upcomingAppointments);

                dentist.Status = request.Status;
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }
        }

        if (previousStatus != request.Status)
            logger.LogInformation(
                "Estado de odontólogo cambiado: {DentistId}, {PreviousStatus} -> {NewStatus}, por {ActorId}",
                id, previousStatus, request.Status, currentUser.UserId);

        return await GetAsync(id, cancellationToken);
    }

    public async Task<DentistDetailResponse> SetServicesAsync(long id, SetDentistServicesRequest request,
        CancellationToken cancellationToken)
    {
        var requested = request.ServiceIds!.ToHashSet();
        List<long> added;
        List<DentistService> removed;

        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            await LockDentistAsync(id, cancellationToken);

            var current = await db.DentistServices
                .Where(ds => ds.IdDentist == id)
                .ToListAsync(cancellationToken);

            added = requested.Except(current.Select(ds => ds.IdService)).ToList();
            if (added.Count > 0)
            {
                // Se puede habilitar un servicio inactivo: no se ofrece al agendar hasta que se active
                var existing = await db.Services.CountAsync(s => added.Contains(s.IdService), cancellationToken);
                if (existing != added.Count)
                    throw ApiException.BadRequest("Uno de los servicios no existe.");
            }

            removed = current.Where(ds => !requested.Contains(ds.IdService)).ToList();
            if (removed.Count > 0)
            {
                var removedIds = removed.Select(ds => ds.IdService).ToList();
                var withAppointments = await db.DentistServices
                    .AsNoTracking()
                    .Where(ds => ds.IdDentist == id && removedIds.Contains(ds.IdService) && ds.Appointments.Any())
                    .Select(ds => ds.IdServiceNavigation.Name)
                    .ToListAsync(cancellationToken);
                DentistRules.EnsureCanRemoveServices(withAppointments);
            }

            db.DentistServices.RemoveRange(removed);
            db.DentistServices.AddRange(added.Select(serviceId => new DentistService
            {
                IdDentist = id,
                IdService = serviceId
            }));

            // Red de seguridad: con la ficha bloqueada no se reserva ni se cambian sus servicios desde el API
            await SaveAsync(PostgresErrorCodes.ForeignKeyViolation,
                "Uno de los servicios cambió mientras se guardaba. Recargue la página e intente de nuevo.",
                cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        logger.LogInformation(
            "Servicios de odontólogo cambiados: {DentistId}, {Added} agregados y {Removed} quitados, por {ActorId}",
            id, added.Count, removed.Count, currentUser.UserId);

        return await GetAsync(id, cancellationToken);
    }

    public async Task<DentistDetailResponse> SetSchedulesAsync(long id, SetDentistSchedulesRequest request,
        CancellationToken cancellationToken)
    {
        var periods = request.ToPeriods();

        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            await LockDentistAsync(id, cancellationToken);

            // Nada apunta a dentist_schedules: se reemplaza completo. Se borra en su propia sentencia para que un
            // tramo nuevo con la misma hora de inicio no choque con el anterior (dentist_schedules_slot_unique)
            await db.DentistSchedules.Where(s => s.IdDentist == id).ExecuteDeleteAsync(cancellationToken);
            db.DentistSchedules.AddRange(periods.Select(p => new DentistSchedule
            {
                IdDentist = id,
                DayOfWeek = p.DayOfWeek,
                StartTime = p.Start,
                EndTime = p.End
            }));

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        logger.LogInformation("Horario de odontólogo cambiado: {DentistId}, {Periods} tramos, por {ActorId}",
            id, periods.Count, currentUser.UserId);

        return await GetAsync(id, cancellationToken);
    }

    public async Task<DentistBlockResponse> AddBlockAsync(long id, CreateDentistBlockRequest request,
        CancellationToken cancellationToken)
    {
        var startsAt = ClinicTime.ToUtc(request.StartsAt!.Value);
        var endsAt = ClinicTime.ToUtc(request.EndsAt!.Value);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await LockDentistAsync(id, cancellationToken);

        // Mismo criterio que dentist_blocks_no_overlap: rangos [inicio, fin) que se cruzan
        if (await db.DentistBlocks.AnyAsync(
                b => b.IdDentist == id && b.StartsAt < endsAt && startsAt < b.EndsAt, cancellationToken))
            throw ApiException.Conflict(OverlappingBlockMessage);

        var appointments = await UpcomingAppointments(id, DateTime.UtcNow)
            .Where(a => a.StartsAt < endsAt && startsAt < a.EndsAt)
            .OrderBy(a => a.StartsAt)
            .Select(ToRow)
            .ToListAsync(cancellationToken);
        if (appointments.Count > 0)
            throw ApiException.Conflict(DentistRules.DescribeBlockConflict(appointments.Count),
                AppointmentsExtension, appointments.Select(a => a.ToResponse()).ToList());

        var block = new DentistBlock
        {
            IdDentist = id,
            StartsAt = startsAt,
            EndsAt = endsAt,
            Reason = UserAccountRules.TrimOrNull(request.Reason)
        };
        db.DentistBlocks.Add(block);

        await SaveAsync(PostgresErrorCodes.ExclusionViolation, OverlappingBlockMessage, cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        logger.LogInformation("Bloqueo creado: {BlockId}, odontólogo {DentistId}, por {ActorId}", block.IdBlock, id,
            currentUser.UserId);

        return new DentistBlockResponse(block.IdBlock, block.StartsAt, block.EndsAt, block.Reason);
    }

    public async Task RemoveBlockAsync(long id, long blockId, CancellationToken cancellationToken)
    {
        var deleted = await db.DentistBlocks
            .Where(b => b.IdBlock == blockId && b.IdDentist == id)
            .ExecuteDeleteAsync(cancellationToken);
        if (deleted == 0)
            throw ApiException.NotFound("El bloqueo no existe.");

        logger.LogInformation("Bloqueo eliminado: {BlockId}, odontólogo {DentistId}, por {ActorId}", blockId, id,
            currentUser.UserId);
    }

    /// <summary>
    /// Dentro de una transacción: bloquea la ficha hasta que termine y la carga. 404 si no existe.
    /// </summary>
    private async Task<Dentist> LockDentistAsync(long id, CancellationToken cancellationToken)
    {
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT 1 FROM dentists WHERE id_dentist = {id} FOR UPDATE", cancellationToken);

        return await db.Dentists.FirstOrDefaultAsync(d => d.IdDentist == id, cancellationToken)
               ?? throw ApiException.NotFound(DentistNotFoundMessage);
    }

    /// <summary>
    /// Citas por atender: pendientes, confirmadas o en atención que todavía no terminan.
    /// </summary>
    private IQueryable<Appointment> UpcomingAppointments(long id, DateTime now) =>
        db.Appointments
            .AsNoTracking()
            .Where(a => a.IdDentist == id
                        && UserAccountRules.BlockingAppointmentStatuses.Contains(a.Status)
                        && a.EndsAt > now);

    private async Task SaveAsync(string expectedSqlState, string conflictMessage, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException postgres
                                           && postgres.SqlState == expectedSqlState)
        {
            throw ApiException.Conflict(conflictMessage);
        }
    }

    private sealed record AppointmentRow(
        long Id,
        string PatientName,
        string ServiceName,
        DateTime StartsAt,
        DateTime EndsAt,
        string Status)
    {
        public DentistAppointmentResponse ToResponse() => new(Id, PatientName, ServiceName,
            ClinicTime.ToClinicOffset(StartsAt), ClinicTime.ToClinicOffset(EndsAt), Status);
    }
}
