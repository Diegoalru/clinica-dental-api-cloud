using clinica_dental_api_cloud.DTOs;
using clinica_dental_api_cloud.DTOs.Users;
using clinica_dental_api_cloud.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace clinica_dental_api_cloud.Controllers;

// El rol va en cada acción: dos [Authorize] con roles distintos (clase y acción) se tendrían que cumplir los dos
[ApiController]
[Authorize]
[Route("users")]
public class UsersController(IUserService userService) : ControllerBase
{
    /// <summary>Listar usuarios</summary>
    /// <remarks>
    /// Todas las cuentas de acceso (personal y pacientes), paginadas y ordenadas por nombre. Busca por nombre o
    /// correo y filtra por rol y estado. Para crear una cuenta del personal se usa POST /auth/staff.
    /// Solo para el administrador.
    /// </remarks>
    [HttpGet]
    [Authorize(Roles = Roles.Admin)]
    [ProducesResponseType<PagedResponse<UserAccountResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<PagedResponse<UserAccountResponse>> List([FromQuery] UserQuery query,
        CancellationToken cancellationToken)
    {
        return await userService.ListAsync(query, cancellationToken);
    }

    /// <summary>Editar un usuario</summary>
    /// <remarks>
    /// Cambia nombre, correo, teléfono y, si viene newPassword, la contraseña. El rol solo cambia entre ADMIN y
    /// RECEPTIONIST, y nadie cambia el suyo; al cambiarlo, la persona tiene que volver a iniciar sesión. 409 si la
    /// cuenta es de un paciente (sus datos se editan en Pacientes), si el rol no se puede cambiar, si quedaría sin
    /// administradores activos o si el correo ya está registrado. Solo para el administrador.
    /// </remarks>
    [HttpPut("{id:long}")]
    [Authorize(Roles = Roles.Admin)]
    [ProducesResponseType<UserAccountResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<UserAccountResponse> Update(long id, UpdateUserRequest request,
        CancellationToken cancellationToken)
    {
        return await userService.UpdateAsync(id, request, cancellationToken);
    }

    /// <summary>Activar o desactivar un usuario</summary>
    /// <remarks>
    /// Una cuenta inactiva no puede iniciar sesión, y las sesiones que tenga abiertas dejan de servir; su ficha de
    /// odontólogo o de paciente no cambia. 409 si es la propia cuenta, el último administrador activo o un
    /// odontólogo con citas pendientes, confirmadas o en atención que todavía no terminan. Si el estado ya es el
    /// pedido, responde 200 sin cambios. Solo para el administrador.
    /// </remarks>
    [HttpPatch("{id:long}/status")]
    [Authorize(Roles = Roles.Admin)]
    [ProducesResponseType<UserAccountResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<UserAccountResponse> ChangeStatus(long id, UpdateUserStatusRequest request,
        CancellationToken cancellationToken)
    {
        return await userService.ChangeStatusAsync(id, request, cancellationToken);
    }
}
