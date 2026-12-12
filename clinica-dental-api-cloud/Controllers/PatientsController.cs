using clinica_dental_api_cloud.DTOs.Auth;
using clinica_dental_api_cloud.DTOs.Patients;
using clinica_dental_api_cloud.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace clinica_dental_api_cloud.Controllers;

// El rol va en cada acción: dos [Authorize] con roles distintos (clase y acción) se tendrían que cumplir los dos
[ApiController]
[Authorize]
[Route("patients")]
public class PatientsController(IPatientService patientService, IAuthService authService) : ControllerBase
{
    /// <summary>Buscar pacientes</summary>
    /// <remarks>
    /// Búsqueda de pacientes activos por nombre o identificación (hasta 20). Solo personal de la clínica.
    /// </remarks>
    /// <param name="search">Parte del nombre o de la identificación; la cédula se encuentra con o sin guiones.</param>
    /// <param name="cancellationToken"></param>
    [HttpGet]
    [Authorize(Roles = Roles.Staff)]
    [ProducesResponseType<IReadOnlyList<PatientResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IReadOnlyList<PatientResponse>> Search([FromQuery] string? search,
        CancellationToken cancellationToken)
    {
        return await patientService.SearchAsync(search, cancellationToken);
    }

    /// <summary>Consultar la ficha completa de un paciente</summary>
    [HttpGet("{id:long}")]
    [Authorize(Roles = Roles.Staff)]
    [ProducesResponseType<PatientDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<PatientDetailResponse> Get(long id, CancellationToken cancellationToken) =>
        patientService.GetAsync(id, cancellationToken);

    /// <summary>Registrar la ficha clínica de un paciente sin cuenta del portal</summary>
    [HttpPost]
    [Authorize(Roles = Roles.Staff)]
    [ProducesResponseType<PatientDetailResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<PatientDetailResponse>> Create(SavePatientRequest request,
        CancellationToken cancellationToken)
    {
        var patient = await patientService.CreateAsync(request, cancellationToken);
        return CreatedAtAction(nameof(Get), new { id = patient.Id }, patient);
    }

    /// <summary>Editar los datos de una ficha clínica existente</summary>
    [HttpPut("{id:long}")]
    [Authorize(Roles = Roles.Staff)]
    [ProducesResponseType<PatientDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<PatientDetailResponse> Update(long id, SavePatientRequest request,
        CancellationToken cancellationToken) => patientService.UpdateAsync(id, request, cancellationToken);

    /// <summary>Crear un enlace temporal y de un solo uso para activar el portal de un paciente</summary>
    [HttpPost("{id:long}/invitation")]
    [Authorize(Roles = Roles.Staff)]
    [ProducesResponseType<PatientInvitationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<PatientInvitationResponse> IssueInvitation(long id,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        return await authService.IssuePatientInvitationAsync(id, cancellationToken);
    }

    /// <summary>Mi ficha de paciente</summary>
    /// <remarks>
    /// Ficha del paciente con sesión ("Mi perfil"). Solo para el rol PATIENT.
    /// </remarks>
    [HttpGet("me")]
    [Authorize(Roles = Roles.Patient)]
    [ProducesResponseType<PatientProfileResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<PatientProfileResponse> Me(CancellationToken cancellationToken)
    {
        return await patientService.GetOwnProfileAsync(cancellationToken);
    }
}
