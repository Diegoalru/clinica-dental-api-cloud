using System.ComponentModel.DataAnnotations;

namespace clinica_dental_api_cloud.DTOs.MedicalRecords;

/// <summary>
/// Expediente de una atención. La cita va en la ruta; el paciente y el odontólogo salen de ella.
/// </summary>
public class SaveMedicalRecordRequest
{
    /// <summary>Síntomas o motivo de consulta.</summary>
    [MaxLength(2000, ErrorMessage = "Los síntomas no pueden superar los 2000 caracteres.")]
    public string? Symptoms { get; set; }

    [Required(ErrorMessage = "El examen físico es obligatorio.")]
    [MaxLength(4000, ErrorMessage = "El examen físico no puede superar los 4000 caracteres.")]
    public string? PhysicalExam { get; set; }

    [Required(ErrorMessage = "El diagnóstico es obligatorio.")]
    [MaxLength(2000, ErrorMessage = "El diagnóstico no puede superar los 2000 caracteres.")]
    public string? Diagnosis { get; set; }

    [Required(ErrorMessage = "El plan de tratamiento es obligatorio.")]
    [MaxLength(4000, ErrorMessage = "El plan de tratamiento no puede superar los 4000 caracteres.")]
    public string? TreatmentPlan { get; set; }

    [MaxLength(2000, ErrorMessage = "Las prescripciones no pueden superar los 2000 caracteres.")]
    public string? Prescriptions { get; set; }

    [MaxLength(4000, ErrorMessage = "Las notas clínicas no pueden superar los 4000 caracteres.")]
    public string? ClinicalNotes { get; set; }
}
