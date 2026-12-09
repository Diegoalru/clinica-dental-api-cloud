using clinica_dental_api_cloud.DTOs.Catalog;
using clinica_dental_api_cloud.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace clinica_dental_api_cloud.Controllers;

// El rol va en cada acción: dos [Authorize] con roles distintos (clase y acción) se tendrían que cumplir los dos
[ApiController]
[Authorize]
[Route("specialties")]
public class SpecialtiesController(ICatalogService catalogService) : ControllerBase
{
    /// <summary>Listar especialidades</summary>
    /// <remarks>
    /// Todas las especialidades, ordenadas por nombre, con cuántos odontólogos activos tiene cada una. Se usan al
    /// crear un odontólogo. Solo para el administrador.
    /// </remarks>
    [HttpGet]
    [Authorize(Roles = Roles.Admin)]
    [ProducesResponseType<IReadOnlyList<SpecialtyResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IReadOnlyList<SpecialtyResponse>> GetAll(CancellationToken cancellationToken)
    {
        return await catalogService.GetSpecialtiesAsync(cancellationToken);
    }

    /// <summary>Crear una especialidad</summary>
    /// <remarks>
    /// 409 si ya existe una especialidad con ese nombre, sin distinguir mayúsculas. Solo para el administrador.
    /// </remarks>
    [HttpPost]
    [Authorize(Roles = Roles.Admin)]
    [ProducesResponseType<SpecialtyResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<SpecialtyResponse>> Create(CreateSpecialtyRequest request,
        CancellationToken cancellationToken)
    {
        var specialty = await catalogService.CreateSpecialtyAsync(request, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, specialty);
    }
}
