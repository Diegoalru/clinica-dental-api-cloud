using System.Globalization;

namespace clinica_dental_api_cloud.DTOs.Catalog;

/// <summary>
/// GET /dentists/me: el odontólogo con sesión, los servicios activos que tiene habilitados, su horario semanal y sus
/// bloqueos recientes y futuros.
/// </summary>
public record DentistProfileResponse(
    long Id,
    string FullName,
    string Specialty,
    string LicenseNumber,
    IReadOnlyList<ServiceResponse> Services,
    IReadOnlyList<DentistScheduleResponse> Schedules,
    IReadOnlyList<DentistBlockResponse> Blocks);

/// <summary>
/// Una jornada en hora de Costa Rica. DayOfWeek: 1 = lunes ... 7 = domingo; horas "HH:mm".
/// </summary>
public record DentistScheduleResponse(short DayOfWeek, string StartTime, string EndTime)
{
    /// <summary>
    /// TimeOnly saldría "08:00:00"; el frontend trabaja con "08:00".
    /// </summary>
    public static DentistScheduleResponse From(short dayOfWeek, TimeOnly start, TimeOnly end) =>
        new(dayOfWeek,
            start.ToString("HH:mm", CultureInfo.InvariantCulture),
            end.ToString("HH:mm", CultureInfo.InvariantCulture));
}

public record DentistBlockResponse(long Id, DateTime StartsAt, DateTime EndsAt, string? Reason);
