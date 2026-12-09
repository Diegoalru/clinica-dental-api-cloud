using System.ComponentModel.DataAnnotations;
using clinica_dental_api_cloud.Services;

namespace clinica_dental_api_cloud.DTOs.Dentists;

/// <summary>
/// Vacaciones, reunión o permiso. Una fecha sin zona se toma como hora de Costa Rica.
/// </summary>
public class CreateDentistBlockRequest : IValidatableObject
{
    /// <summary>
    /// Duración máxima, en días (un año, incluido uno bisiesto). Evita que un error al escribir el año deje al
    /// odontólogo sin espacios por tiempo indefinido.
    /// </summary>
    public const int MaxDurationDays = 366;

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

        var startsAt = ClinicTime.ToUtc(start);
        var endsAt = ClinicTime.ToUtc(end);
        if (endsAt <= startsAt)
            yield return new ValidationResult("El fin debe ser posterior al inicio.", [nameof(EndsAt)]);
        else if (endsAt <= DateTime.UtcNow)
            yield return new ValidationResult("El bloqueo ya terminó. Elija un fin futuro.", [nameof(EndsAt)]);
        else if (endsAt - startsAt > TimeSpan.FromDays(MaxDurationDays))
            yield return new ValidationResult($"El bloqueo no puede durar más de {MaxDurationDays} días.", [nameof(EndsAt)]);
    }
}
