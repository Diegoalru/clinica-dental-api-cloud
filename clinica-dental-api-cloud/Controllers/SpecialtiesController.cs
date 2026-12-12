using clinica_dental_api_cloud.DTOs.Catalog;
using clinica_dental_api_cloud.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace clinica_dental_api_cloud.Controllers;

// Todo el controller es del administrador: una acción nueva queda protegida aunque no lleve su propio [Authorize]
[ApiController]
[Authorize(Roles = Roles.Admin)]
[Route("specialties")]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
public class SpecialtiesController(ICatalogService catalogService) : ControllerBase
{
    /// <summary>Listar especialidades</summary>
    /// <remarks>
    /// Todas las especialidades, ordenadas por nombre, con cuántos odontólogos activos tiene cada una. Se usan al
    /// crear un odontólogo. Solo para el administrador.
    /// </remarks>
    [HttpGet]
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
