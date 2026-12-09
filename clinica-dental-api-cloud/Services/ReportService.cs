using clinica_dental_api_cloud.Data;
using clinica_dental_api_cloud.Data.Entities;
using clinica_dental_api_cloud.DTOs.Reports;
using Microsoft.EntityFrameworkCore;

namespace clinica_dental_api_cloud.Services;

/// <summary>
/// Reportes del administrador. Solo lee: no cambia citas ni catálogos.
/// </summary>
public class ReportService(ClinicaDbContext db) : IReportService
{
    public async Task<AppointmentReportResponse> GetAppointmentReportAsync(AppointmentReportQuery query,
        CancellationToken cancellationToken)
    {
        // [ApiController] ya validó que el período exista y sea correcto
        var from = query.From!.Value;
        var to = query.To!.Value;
        var status = query.GetNormalizedStatus();
        var (previousFrom, previousTo) = AppointmentReportBuilder.PreviousPeriod(from, to);

        // Solo las columnas que se agregan; con un período de un año como máximo, se agrupa en memoria
        var rows = await Filtered(from, to, query.DentistId, query.ServiceId, status)
            .Select(a => new ReportAppointmentRow(a.StartsAt, a.Status, a.IdDentist, a.IdService))
            .ToListAsync(cancellationToken);

        var previousTotal = await Filtered(previousFrom, previousTo, query.DentistId, query.ServiceId, status)
            .CountAsync(cancellationToken);

        // Los nombres, solo de los que aparecen en el período. El DbContext no admite consultas en paralelo
        var dentistIds = rows.Select(r => r.DentistId).Distinct().ToList();
        var dentistNames = await db.Dentists
            .AsNoTracking()
            .Where(d => dentistIds.Contains(d.IdDentist))
            .Select(d => new { d.IdDentist, d.IdUserNavigation.FullName })
            .ToDictionaryAsync(d => d.IdDentist, d => d.FullName, cancellationToken);

        var serviceIds = rows.Select(r => r.ServiceId).Distinct().ToList();
        var serviceNames = await db.Services
            .AsNoTracking()
            .Where(s => serviceIds.Contains(s.IdService))
            .Select(s => new { s.IdService, s.Name })
            .ToDictionaryAsync(s => s.IdService, s => s.Name, cancellationToken);

        return AppointmentReportBuilder.Build(from, to, rows, dentistNames, serviceNames, previousTotal);
    }

    public async Task<ReportFiltersResponse> GetFiltersAsync(CancellationToken cancellationToken)
    {
        // Mismo criterio que la lista de odontólogos: activo si la ficha y la cuenta están activas
        var dentists = await db.Dentists
            .AsNoTracking()
            .OrderBy(d => d.IdUserNavigation.FullName)
            .Select(d => new ReportOption(
                d.IdDentist,
                d.IdUserNavigation.FullName,
                d.Status == RecordStatus.Active && d.IdUserNavigation.Status == RecordStatus.Active
                    ? RecordStatus.Active
                    : RecordStatus.Inactive))
            .ToListAsync(cancellationToken);

        var services = await db.Services
            .AsNoTracking()
            .OrderBy(s => s.Name)
            .Select(s => new ReportOption(s.IdService, s.Name, s.Status))
            .ToListAsync(cancellationToken);

        return new ReportFiltersResponse(dentists, services);
    }

    // Citas que empiezan entre el inicio de `from` y el final de `to`, en hora de Costa Rica
    private IQueryable<Appointment> Filtered(DateOnly from, DateOnly to, long? dentistId, long? serviceId,
        string? status)
    {
        var fromUtc = ClinicTime.ToUtc(from.ToDateTime(TimeOnly.MinValue));
        var toUtc = ClinicTime.ToUtc(to.AddDays(1).ToDateTime(TimeOnly.MinValue));

        var appointments = db.Appointments
            .AsNoTracking()
            .Where(a => a.StartsAt >= fromUtc && a.StartsAt < toUtc);

        if (dentistId is not null)
            appointments = appointments.Where(a => a.IdDentist == dentistId);

        if (serviceId is not null)
            appointments = appointments.Where(a => a.IdService == serviceId);

        if (status is not null)
            appointments = appointments.Where(a => a.Status == status);

        return appointments;
    }
}
