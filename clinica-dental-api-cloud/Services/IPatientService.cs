using clinica_dental_api_cloud.DTOs.Patients;

namespace clinica_dental_api_cloud.Services;

public interface IPatientService
{
    /// <summary>
    /// Active patients whose name or identification contains the text (up to 20, by name).
    /// </summary>
    Task<IReadOnlyList<PatientResponse>> SearchAsync(string? search, CancellationToken cancellationToken);

    /// <summary>
    /// Pacientes que tienen o tuvieron alguna cita, en cualquier estado, con el odontólogo con sesión, por nombre.
    /// Busca por nombre o identificación. 404 si el usuario no tiene ficha de odontólogo.
    /// </summary>
    Task<IReadOnlyList<DentistPatientResponse>> ListOwnDentistPatientsAsync(string? search,
        CancellationToken cancellationToken);

    /// <summary>Ficha completa para recepción y administración.</summary>
    Task<PatientDetailResponse> GetAsync(long id, CancellationToken cancellationToken);

    /// <summary>Crea la ficha clínica sin crear una cuenta del portal.</summary>
    Task<PatientDetailResponse> CreateAsync(SavePatientRequest request, CancellationToken cancellationToken);

    /// <summary>Corrige la ficha sin modificar las credenciales ni borrar el consentimiento existente.</summary>
    Task<PatientDetailResponse> UpdateAsync(long id, SavePatientRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// Ficha del paciente vinculado al usuario de la sesión. 404 si la cuenta no tiene paciente.
    /// </summary>
    Task<PatientProfileResponse> GetOwnProfileAsync(CancellationToken cancellationToken);
}
