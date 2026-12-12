using clinica_dental_api_cloud.DTOs.Auth;

namespace clinica_dental_api_cloud.Services;

public interface IAuthService
{
    /// <summary>
    ///     Devuelve null cuando las credenciales son incorrectas o el usuario está inactivo.
    /// </summary>
    Task<LoginResponse?> LoginAsync(LoginRequest request, CancellationToken cancellationToken);

    /// <summary>
    ///     Devuelve null cuando el usuario ya no existe o está inactivo.
    /// </summary>
    Task<UserResponse?> GetUserAsync(long userId, CancellationToken cancellationToken);

    /// <summary>
    ///     Crea una cuenta y ficha nuevas; una ficha creada por recepción solo se vincula con invitación.
    /// </summary>
    Task<LoginResponse> RegisterPatientAsync(RegisterPatientRequest request,
        CancellationToken cancellationToken);

    /// <summary>Genera un enlace de un solo uso para una ficha sin cuenta. Invalida el anterior.</summary>
    Task<PatientInvitationResponse> IssuePatientInvitationAsync(long patientId, CancellationToken cancellationToken);

    /// <summary>Activa la cuenta y consume la invitación en una misma transacción.</summary>
    Task<LoginResponse> ActivatePatientAsync(ActivatePatientRequest request, CancellationToken cancellationToken);

    /// <summary>
    ///     Crea una cuenta de administrador, recepcionista u odontólogo (con su perfil profesional).
    ///     Lanza ApiException 409 si el correo o el colegiado ya existen, y 400 si la especialidad no existe.
    /// </summary>
    Task<UserResponse> CreateStaffAsync(CreateStaffRequest request, CancellationToken cancellationToken);
}
