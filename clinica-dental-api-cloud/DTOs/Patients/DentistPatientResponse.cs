namespace clinica_dental_api_cloud.DTOs.Patients;

/// <summary>
/// GET /dentists/me/patients: un paciente con al menos una cita con el odontólogo con sesión.
/// CompletedCount, LastVisit y NextAppointment cuentan solo las citas con ese odontólogo.
/// LastVisit: la última cita completada (la que tiene expediente), o null si todavía no lo ha atendido.
/// NextAppointment: la cita en atención o, si no hay, la próxima pendiente o confirmada que no ha terminado.
/// </summary>
public record DentistPatientResponse(
    long Id,
    string FullName,
    string Identification,
    string? Phone,
    int CompletedCount,
    PatientVisitResponse? LastVisit,
    PatientVisitResponse? NextAppointment);

/// <summary>
/// Lo mínimo de una cita para mostrarla y abrirla por su AppointmentId.
/// </summary>
public record PatientVisitResponse(long AppointmentId, DateTime StartsAt, string ServiceName, string Status);
