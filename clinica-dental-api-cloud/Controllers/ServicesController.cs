using clinica_dental_api_cloud.DTOs.Catalog;
using clinica_dental_api_cloud.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace clinica_dental_api_cloud.Controllers;

// El rol va en cada acción: dos [Authorize] con roles distintos (clase y acción) se tendrían que cumplir los dos
[ApiController]
[Authorize]
[Route("services")]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
public class ServicesController(ICatalogService catalogService) : ControllerBase
{
    /// <summary>Listar servicios</summary>
    /// <remarks>
    /// Catálogo de servicios activos, con duración en minutos y precio de referencia.
    /// </remarks>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<ServiceResponse>>(StatusCodes.Status200OK)]
    public async Task<IReadOnlyList<ServiceResponse>> GetAll(CancellationToken cancellationToken)
    {
        return await catalogService.GetServicesAsync(cancellationToken);
    }

    /// <summary>Listar servicios para administrarlos</summary>
    /// <remarks>
    /// Todos los servicios, también los inactivos, ordenados por nombre. Agrega el estado, cuántos odontólogos
    /// activos lo ofrecen y cuántas citas tiene por atender. Solo para el administrador.
    /// </remarks>
    [HttpGet("all")]
    [Authorize(Roles = Roles.Admin)]
    [ProducesResponseType<IReadOnlyList<ServiceAdminResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IReadOnlyList<ServiceAdminResponse>> GetAllForAdmin(CancellationToken cancellationToken)
    {
        return await catalogService.GetAllServicesAsync(cancellationToken);
    }

    /// <summary>Crear un servicio</summary>
    /// <remarks>
    /// El servicio se puede reservar cuando al menos un odontólogo activo queda habilitado para ofrecerlo.
    /// 409 si ya existe un servicio con ese nombre, sin distinguir mayúsculas. Solo para el administrador.
    /// </remarks>
    [HttpPost]
    [Authorize(Roles = Roles.Admin)]
    [ProducesResponseType<ServiceAdminResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ServiceAdminResponse>> Create(SaveServiceRequest request,
        CancellationToken cancellationToken)
    {
        var service = await catalogService.CreateServiceAsync(request, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, service);
    }

    /// <summary>Editar un servicio</summary>
    /// <remarks>
    /// Cambia todos los datos, incluido el estado. Las citas ya agendadas conservan su precio y su hora de fin.
    /// Con status INACTIVE deja de ofrecerse para citas nuevas, aunque tenga citas por atender; esas citas no se
    /// pueden reprogramar mientras siga inactivo. 409 si otro servicio ya tiene ese nombre.
    /// Solo para el administrador.
    /// </remarks>
    [HttpPut("{id:long}")]
    [Authorize(Roles = Roles.Admin)]
    [ProducesResponseType<ServiceAdminResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ServiceAdminResponse> Update(long id, SaveServiceRequest request,
        CancellationToken cancellationToken)
    {
        return await catalogService.UpdateServiceAsync(id, request, cancellationToken);
    }
}
