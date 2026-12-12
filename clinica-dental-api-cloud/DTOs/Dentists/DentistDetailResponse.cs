using clinica_dental_api_cloud.DTOs.Catalog;

namespace clinica_dental_api_cloud.DTOs.Dentists;

/// <summary>
/// Ficha completa de un odontólogo para el administrador.
/// UpcomingAppointments: citas pendientes, confirmadas o en atención que todavía no terminan.
/// Blocks: los bloqueos que no han terminado.
/// AppointmentsOutsideSchedule: citas pendientes o confirmadas que no empiezan todavía y que no caben en la
/// jornada actual. Siguen vigentes hasta que se reprogramen o se cancelen.
/// </summary>
public record DentistDetailResponse(
    long Id,
    long UserId,
    string FullName,
    string Email,
    string? Phone,
    short SpecialtyId,
    string Specialty,
    string LicenseNumber,
    string Status,
    string AccountStatus,
    int UpcomingAppointments,
    IReadOnlyList<DentistServiceResponse> Services,
    IReadOnlyList<DentistScheduleResponse> Schedules,
    IReadOnlyList<DentistBlockResponse> Blocks,
    IReadOnlyList<DentistAppointmentResponse> AppointmentsOutsideSchedule);

/// <summary>
/// Servicio habilitado para el odontólogo. AppointmentCount: citas que ha tenido con él, en cualquier estado;
/// si hay alguna, el servicio no se le puede quitar.
/// </summary>
public record DentistServiceResponse(long Id, string Name, string Status, int AppointmentCount);

/// <summary>
/// Cita que hay que reprogramar. Las horas llevan el desfase de Costa Rica en el tipo (DateTimeOffset) porque
/// también viajan en un ProblemDetails, que no pasa por ClinicDateTimeJsonConverter.
/// </summary>
public record DentistAppointmentResponse(
    long Id,
    string PatientName,
    string ServiceName,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    string Status);
