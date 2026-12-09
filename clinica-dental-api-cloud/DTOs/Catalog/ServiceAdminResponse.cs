namespace clinica_dental_api_cloud.DTOs.Catalog;

/// <summary>
/// Servicio tal como lo ve el administrador. Status es ACTIVE o INACTIVE.
/// DentistCount: odontólogos activos habilitados para el servicio, los mismos que devuelve GET /dentists?serviceId=.
/// UpcomingAppointments: citas pendientes, confirmadas o en atención que todavía no terminan.
/// </summary>
public record ServiceAdminResponse(
    long Id,
    string Name,
    string? Description,
    short DurationMinutes,
    decimal Price,
    string Status,
    int DentistCount,
    int UpcomingAppointments);
