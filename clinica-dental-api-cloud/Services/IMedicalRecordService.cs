using clinica_dental_api_cloud.DTOs.MedicalRecords;

namespace clinica_dental_api_cloud.Services;

/// <summary>
/// Expediente clínico. El controlador solo deja entrar al rol DENTIST; aquí se limita a sus citas y pacientes.
/// </summary>
public interface IMedicalRecordService
{
    /// <summary>
    /// Guarda el expediente de una cita en atención del odontólogo con sesión, pasa la cita a COMPLETED y lo anota
    /// en appointment_logs, todo en una transacción. 404 si la cita no es suya; 409 por estado o expediente repetido.
    /// </summary>
    Task<MedicalRecordResponse> CreateAsync(long appointmentId, SaveMedicalRecordRequest request,
        CancellationToken cancellationToken);

    /// <summary>
    /// Expediente de una cita del odontólogo con sesión. 404 si la cita no es suya o no tiene expediente.
    /// </summary>
    Task<MedicalRecordResponse> GetByAppointmentAsync(long appointmentId, CancellationToken cancellationToken);

    /// <summary>
    /// Antecedentes: todos los expedientes del paciente, también los de otros odontólogos, del más reciente al más
    /// antiguo. 404 si el odontólogo con sesión no tiene ninguna cita con ese paciente.
    /// </summary>
    Task<IReadOnlyList<MedicalRecordResponse>> ListByPatientAsync(long patientId, CancellationToken cancellationToken);
}
