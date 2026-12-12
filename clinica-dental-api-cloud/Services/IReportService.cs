using clinica_dental_api_cloud.DTOs.Reports;

namespace clinica_dental_api_cloud.Services;

public interface IReportService
{
    /// <summary>
    /// Totales por estado, serie por semana o mes y desgloses por odontólogo y servicio de las citas que empiezan
    /// en el período (días de Costa Rica, extremos incluidos), con los filtros opcionales.
    /// </summary>
    Task<AppointmentReportResponse> GetAppointmentReportAsync(AppointmentReportQuery query,
        CancellationToken cancellationToken);

    /// <summary>
    /// Todos los odontólogos y servicios, también los inactivos, para los filtros del reporte.
    /// </summary>
    Task<ReportFiltersResponse> GetFiltersAsync(CancellationToken cancellationToken);
}
