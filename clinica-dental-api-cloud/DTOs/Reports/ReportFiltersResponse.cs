namespace clinica_dental_api_cloud.DTOs.Reports;

/// <summary>
/// Opciones de los filtros del reporte. Incluye los inactivos, porque pueden tener citas en períodos pasados.
/// </summary>
public record ReportFiltersResponse(IReadOnlyList<ReportOption> Dentists, IReadOnlyList<ReportOption> Services);

/// <param name="Id">id_dentist o id_service.</param>
/// <param name="Name">Nombre para mostrar.</param>
/// <param name="Status">ACTIVE o INACTIVE.</param>
public record ReportOption(long Id, string Name, string Status);
