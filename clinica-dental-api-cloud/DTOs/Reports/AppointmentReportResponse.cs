namespace clinica_dental_api_cloud.DTOs.Reports;

/// <summary>
/// Reporte de citas de un período: totales por estado, serie por semana o por mes y desgloses por odontólogo y
/// servicio. Las fechas son días en hora de Costa Rica, con los dos extremos incluidos.
/// </summary>
/// <param name="From">Primer día del período.</param>
/// <param name="To">Último día del período.</param>
/// <param name="PreviousFrom">Primer día del período anterior, de la misma duración.</param>
/// <param name="PreviousTo">Último día del período anterior (el día antes de From).</param>
/// <param name="PreviousTotal">Citas del período anterior con los mismos filtros.</param>
/// <param name="Granularity">WEEK (semanas de lunes a domingo) o MONTH, según la duración del período.</param>
/// <param name="Totals">Conteos del período por estado.</param>
/// <param name="Series">Una entrada por semana o mes, recortada al período; incluye las que no tienen citas.</param>
/// <param name="ByDentist">Odontólogos con citas en el período, de más a menos citas.</param>
/// <param name="ByService">Servicios con citas en el período, de más a menos citas.</param>
public record AppointmentReportResponse(
    DateOnly From,
    DateOnly To,
    DateOnly PreviousFrom,
    DateOnly PreviousTo,
    int PreviousTotal,
    string Granularity,
    ReportStatusCounts Totals,
    IReadOnlyList<ReportBucketResponse> Series,
    IReadOnlyList<ReportDentistRow> ByDentist,
    IReadOnlyList<ReportServiceRow> ByService);

/// <summary>
/// Cantidad de citas por estado. Total es la suma de los seis.
/// </summary>
public record ReportStatusCounts(
    int Total,
    int Pending,
    int Confirmed,
    int InProgress,
    int Completed,
    int Cancelled,
    int NoShow);

public record ReportBucketResponse(DateOnly From, DateOnly To, ReportStatusCounts Counts);

public record ReportDentistRow(long DentistId, string Name, ReportStatusCounts Counts);

public record ReportServiceRow(long ServiceId, string Name, ReportStatusCounts Counts);
