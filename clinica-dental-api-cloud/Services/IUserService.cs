using clinica_dental_api_cloud.DTOs;
using clinica_dental_api_cloud.DTOs.Users;

namespace clinica_dental_api_cloud.Services;

/// <summary>
/// Administración de cuentas de acceso (solo ADMIN). Para crear personal se usa IAuthService.CreateStaffAsync.
/// </summary>
public interface IUserService
{
    /// <summary>
    /// Todas las cuentas (personal y pacientes), ordenadas por nombre, con búsqueda por nombre o correo y filtros
    /// opcionales por rol y estado.
    /// </summary>
    Task<PagedResponse<UserAccountResponse>> ListAsync(UserQuery query, CancellationToken cancellationToken);

    /// <summary>
    /// Cambia nombre, correo, teléfono, rol (solo entre ADMIN y RECEPTIONIST) y, si viene, la contraseña.
    /// 404 si no existe; 409 si es un paciente, si el rol no se puede cambiar o si el correo ya está registrado.
    /// </summary>
    Task<UserAccountResponse> UpdateAsync(long id, UpdateUserRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// Activa o desactiva la cuenta. 409 si es la propia, el último administrador activo o un odontólogo con
    /// citas por atender. Si el estado ya es el pedido, no cambia nada.
    /// </summary>
    Task<UserAccountResponse> ChangeStatusAsync(long id, UpdateUserStatusRequest request,
        CancellationToken cancellationToken);
}
