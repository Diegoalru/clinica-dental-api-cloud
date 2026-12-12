using clinica_dental_api_cloud.DTOs.Patients;

namespace clinica_dental_api_cloud.Services;

public interface IPatientService
{
    /// <summary>
    /// Active patients whose name or identification contains the text (up to 20, by name).
    /// </summary>
    Task<IReadOnlyList<PatientResponse>> SearchAsync(string? search, CancellationToken cancellationToken);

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
