using clinica_dental_api_cloud.DTOs.MedicalRecords;
using clinica_dental_api_cloud.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace clinica_dental_api_cloud.Controllers;

// Sin [Route] en la clase: el expediente cuelga de la cita y los antecedentes, del paciente.
// Son datos clínicos: solo los ve y los escribe el odontólogo (recepción y administración no los necesitan)
[ApiController]
[Authorize(Roles = Roles.Dentist)]
public class MedicalRecordsController(IMedicalRecordService medicalRecordService) : ControllerBase
{
    /// <summary>Guardar el expediente de una cita</summary>
    /// <remarks>
    /// Guarda el expediente de una cita propia que está en atención (IN_PROGRESS). En la misma transacción la cita
    /// pasa a COMPLETED y el cambio queda en la bitácora. Cada cita admite un solo expediente.
    /// </remarks>
    [HttpPost("appointments/{id:long}/medical-record")]
    [ProducesResponseType<MedicalRecordResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<MedicalRecordResponse>> Create(long id, SaveMedicalRecordRequest request,
        CancellationToken cancellationToken)
    {
        var record = await medicalRecordService.CreateAsync(id, request, cancellationToken);
        return CreatedAtAction(nameof(GetByAppointment), new { id }, record);
    }

    /// <summary>Expediente de una cita</summary>
    /// <remarks>
    /// Expediente de una cita propia. Responde 404 si la cita no es del odontólogo o todavía no tiene expediente.
    /// </remarks>
    [HttpGet("appointments/{id:long}/medical-record")]
    [ProducesResponseType<MedicalRecordResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<MedicalRecordResponse> GetByAppointment(long id, CancellationToken cancellationToken) =>
        medicalRecordService.GetByAppointmentAsync(id, cancellationToken);

    /// <summary>Antecedentes de un paciente</summary>
    /// <remarks>
    /// Expedientes del paciente con cualquier odontólogo de la clínica, del más reciente al más antiguo.
    /// Solo para un odontólogo que tiene al menos una cita con ese paciente.
    /// </remarks>
    [HttpGet("patients/{id:long}/medical-records")]
    [ProducesResponseType<IReadOnlyList<MedicalRecordResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<IReadOnlyList<MedicalRecordResponse>> ListByPatient(long id, CancellationToken cancellationToken) =>
        medicalRecordService.ListByPatientAsync(id, cancellationToken);
}
