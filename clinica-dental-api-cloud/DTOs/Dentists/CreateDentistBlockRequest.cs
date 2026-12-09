using System.ComponentModel.DataAnnotations;
using clinica_dental_api_cloud.Services;

namespace clinica_dental_api_cloud.DTOs.Dentists;

/// <summary>
/// Vacaciones, reunión o permiso. Una fecha sin zona se toma como hora de Costa Rica.
/// </summary>
public class CreateDentistBlockRequest : IValidatableObject
{
    [Required(ErrorMessage = "La fecha y hora de inicio son obligatorias.")]
    public DateTime? StartsAt { get; set; }

    [Required(ErrorMessage = "La fecha y hora de fin son obligatorias.")]
    public DateTime? EndsAt { get; set; }

    [StringLength(255, ErrorMessage = "El motivo no puede superar los 255 caracteres.")]
    public string? Reason { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (StartsAt is not { } start || EndsAt is not { } end)
            yield break;

        var endsAt = ClinicTime.ToUtc(end);
        if (endsAt <= ClinicTime.ToUtc(start))
            yield return new ValidationResult("El fin debe ser posterior al inicio.", [nameof(EndsAt)]);
        else if (endsAt <= DateTime.UtcNow)
            yield return new ValidationResult("El bloqueo ya terminó. Elija un fin futuro.", [nameof(EndsAt)]);
    }
}
