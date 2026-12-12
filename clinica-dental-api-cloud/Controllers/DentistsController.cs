using clinica_dental_api_cloud.DTOs.Catalog;
using clinica_dental_api_cloud.DTOs.Dentists;
using clinica_dental_api_cloud.DTOs.Patients;
using clinica_dental_api_cloud.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace clinica_dental_api_cloud.Controllers;

// El rol va en cada acción: dos [Authorize] con roles distintos (clase y acción) se tendrían que cumplir los dos
[ApiController]
[Authorize]
[Route("dentists")]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
public class DentistsController(ICatalogService catalogService, IDentistAdminService dentistAdminService,
    IPatientService patientService) : ControllerBase
{
    /// <summary>Listar odontólogos</summary>
    /// <remarks>
    /// Odontólogos activos (ficha y cuenta activas).
    /// </remarks>
    /// <param name="serviceId">Opcional: solo los habilitados para este servicio.</param>
    /// <param name="cancellationToken"></param>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<DentistResponse>>(StatusCodes.Status200OK)]
    public async Task<IReadOnlyList<DentistResponse>> GetAll([FromQuery] long? serviceId,
        CancellationToken cancellationToken)
    {
        return await catalogService.GetDentistsAsync(serviceId, cancellationToken);
    }

    /// <summary>Mi ficha de odontólogo</summary>
    /// <remarks>
    /// El odontólogo con sesión, con sus servicios habilitados, su horario semanal y sus bloqueos ("Mi agenda" y
    /// "Mi horario").
    /// </remarks>
    [HttpGet("me")]
    [Authorize(Roles = Roles.Dentist)]
    [ProducesResponseType<DentistProfileResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<DentistProfileResponse> Me(CancellationToken cancellationToken)
    {
        return await catalogService.GetOwnDentistAsync(cancellationToken);
    }

    /// <summary>Mis pacientes</summary>
    /// <remarks>
    /// Pacientes con al menos una cita, en cualquier estado, con el odontólogo con sesión. Cada uno trae sus
    /// atenciones completadas, la última visita (su cita tiene el expediente) y la próxima cita, todo con ese
    /// odontólogo. lastVisit y nextAppointment son null si no hay. Solo para el odontólogo.
    /// </remarks>
    /// <param name="search">Parte del nombre o de la identificación; la cédula se encuentra con o sin guiones.</param>
    /// <param name="cancellationToken"></param>
    [HttpGet("me/patients")]
    [Authorize(Roles = Roles.Dentist)]
    [ProducesResponseType<IReadOnlyList<DentistPatientResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IReadOnlyList<DentistPatientResponse>> MyPatients([FromQuery] string? search,
        CancellationToken cancellationToken)
    {
        return await patientService.ListOwnDentistPatientsAsync(search, cancellationToken);
    }

    /// <summary>Listar odontólogos para administrarlos</summary>
    /// <remarks>
    /// Todos, también los inactivos, ordenados por nombre. status es el de la ficha y accountStatus el de la cuenta
    /// de acceso: solo se ofrecen para agendar los que tienen los dos activos. Para crear uno se usa
    /// POST /auth/staff con el rol DENTIST. Solo para el administrador.
    /// </remarks>
    [HttpGet("all")]
    [Authorize(Roles = Roles.Admin)]
    [ProducesResponseType<IReadOnlyList<DentistAdminResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IReadOnlyList<DentistAdminResponse>> GetAllForAdmin(CancellationToken cancellationToken)
    {
        return await dentistAdminService.ListAsync(cancellationToken);
    }

    /// <summary>Ver la ficha de un odontólogo</summary>
    /// <remarks>
    /// Perfil, servicios habilitados, horario semanal y bloqueos que no han terminado, aunque esté inactivo.
    /// appointmentsOutsideSchedule trae las citas futuras que no caben en la jornada actual y conviene reprogramar.
    /// Solo para el administrador.
    /// </remarks>
    [HttpGet("{id:long}")]
    [Authorize(Roles = Roles.Admin)]
    [ProducesResponseType<DentistDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<DentistDetailResponse> Get(long id, CancellationToken cancellationToken)
    {
        return await dentistAdminService.GetAsync(id, cancellationToken);
    }

    /// <summary>Editar el perfil profesional</summary>
    /// <remarks>
    /// Especialidad y número de colegiado. El nombre y el contacto son de la cuenta: se editan con PUT /users/{id}.
    /// 409 si otro odontólogo ya tiene ese número de colegiado. Solo para el administrador.
    /// </remarks>
    [HttpPut("{id:long}")]
    [Authorize(Roles = Roles.Admin)]
    [ProducesResponseType<DentistDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<DentistDetailResponse> Update(long id, UpdateDentistRequest request,
        CancellationToken cancellationToken)
    {
        return await dentistAdminService.UpdateAsync(id, request, cancellationToken);
    }

    /// <summary>Activar o desactivar un odontólogo</summary>
    /// <remarks>
    /// Un odontólogo inactivo no se ofrece al agendar, pero conserva su cuenta y puede ver su agenda; para quitarle
    /// el acceso se usa PATCH /users/{id}/status. 409 si tiene citas pendientes, confirmadas o en atención que
    /// todavía no terminan. Si el estado ya es el pedido, responde 200 sin cambios. Solo para el administrador.
    /// </remarks>
    [HttpPatch("{id:long}/status")]
    [Authorize(Roles = Roles.Admin)]
    [ProducesResponseType<DentistDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<DentistDetailResponse> ChangeStatus(long id, UpdateDentistStatusRequest request,
        CancellationToken cancellationToken)
    {
        return await dentistAdminService.ChangeStatusAsync(id, request, cancellationToken);
    }

    /// <summary>Cambiar los servicios habilitados</summary>
    /// <remarks>
    /// Recibe la lista completa: los que no vengan se quitan. 409 si se quita un servicio con el que el odontólogo
    /// ya tuvo alguna cita, en cualquier estado. Solo para el administrador.
    /// </remarks>
    [HttpPut("{id:long}/services")]
    [Authorize(Roles = Roles.Admin)]
    [ProducesResponseType<DentistDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<DentistDetailResponse> SetServices(long id, SetDentistServicesRequest request,
        CancellationToken cancellationToken)
    {
        return await dentistAdminService.SetServicesAsync(id, request, cancellationToken);
    }

    /// <summary>Cambiar el horario semanal</summary>
    /// <remarks>
    /// Recibe el horario completo y reemplaza al anterior, con varios tramos por día si hace falta. Las citas ya
    /// agendadas que quedan fuera no cambian: la respuesta las trae en appointmentsOutsideSchedule.
    /// Solo para el administrador.
    /// </remarks>
    [HttpPut("{id:long}/schedules")]
    [Authorize(Roles = Roles.Admin)]
    [ProducesResponseType<DentistDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<DentistDetailResponse> SetSchedules(long id, SetDentistSchedulesRequest request,
        CancellationToken cancellationToken)
    {
        return await dentistAdminService.SetSchedulesAsync(id, request, cancellationToken);
    }

    /// <summary>Agregar un bloqueo</summary>
    /// <remarks>
    /// Vacaciones, reunión o permiso: quita esos espacios de la agenda. Dura 366 días como máximo. 409 si se cruza
    /// con otro bloqueo o con citas por atender; con citas, la respuesta agrega appointments, la lista que hay que
    /// reprogramar o cancelar primero. Solo para el administrador.
    /// </remarks>
    [HttpPost("{id:long}/blocks")]
    [Authorize(Roles = Roles.Admin)]
    [ProducesResponseType<DentistBlockResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<DentistBlockResponse>> AddBlock(long id, CreateDentistBlockRequest request,
        CancellationToken cancellationToken)
    {
        var block = await dentistAdminService.AddBlockAsync(id, request, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, block);
    }

    /// <summary>Eliminar un bloqueo</summary>
    /// <remarks>
    /// Esos espacios vuelven a ofrecerse según el horario. Solo para el administrador.
    /// </remarks>
    [HttpDelete("{id:long}/blocks/{blockId:long}")]
    [Authorize(Roles = Roles.Admin)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> RemoveBlock(long id, long blockId, CancellationToken cancellationToken)
    {
        await dentistAdminService.RemoveBlockAsync(id, blockId, cancellationToken);
        return NoContent();
    }
}
