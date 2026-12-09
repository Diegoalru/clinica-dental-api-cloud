using clinica_dental_api_cloud.DTOs.Reports;
using clinica_dental_api_cloud.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace clinica_dental_api_cloud.Controllers;

// El rol va en cada acción: dos [Authorize] con roles distintos (clase y acción) se tendrían que cumplir los dos
[ApiController]
[Authorize]
[Route("reports")]
public class ReportsController(IReportService reportService) : ControllerBase
{
    /// <summary>Reporte de citas</summary>
    /// <remarks>
    /// Citas que empiezan en el período (días de Costa Rica, con los dos extremos incluidos; un año como máximo),
    /// con filtros opcionales por odontólogo, servicio y estado. Devuelve los totales por estado, el total del
    /// período anterior de la misma duración, una serie por semana (hasta 92 días) o por mes y los desgloses por
    /// odontólogo y por servicio. Solo para el administrador.
    /// </remarks>
    [HttpGet("appointments")]
    [Authorize(Roles = Roles.Admin)]
    [ProducesResponseType<AppointmentReportResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<AppointmentReportResponse> Appointments([FromQuery] AppointmentReportQuery query,
        CancellationToken cancellationToken)
    {
        return await reportService.GetAppointmentReportAsync(query, cancellationToken);
    }

    /// <summary>Opciones de los filtros del reporte</summary>
    /// <remarks>
    /// Todos los odontólogos y servicios, también los inactivos (pueden tener citas en períodos pasados),
    /// ordenados por nombre. Solo para el administrador.
    /// </remarks>
    [HttpGet("filters")]
    [Authorize(Roles = Roles.Admin)]
    [ProducesResponseType<ReportFiltersResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ReportFiltersResponse> Filters(CancellationToken cancellationToken)
    {
        return await reportService.GetFiltersAsync(cancellationToken);
    }
}
