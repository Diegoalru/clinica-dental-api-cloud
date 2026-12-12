namespace clinica_dental_api_cloud.DTOs.MedicalRecords;

/// <summary>
/// Expediente con los datos de su cita (fecha, servicio y odontólogo). Las fechas salen en hora de Costa Rica.
/// </summary>
public record MedicalRecordResponse(
    long Id,
    long AppointmentId,
    long PatientId,
    DateTime StartsAt,
    string ServiceName,
    string DentistName,
    string? Symptoms,
    string PhysicalExam,
    string Diagnosis,
    string TreatmentPlan,
    string? Prescriptions,
    string? ClinicalNotes,
    DateTime CreatedAt);
