using System.ComponentModel.DataAnnotations;
using System.Globalization;
using clinica_dental_api_cloud.Services;

namespace clinica_dental_api_cloud.DTOs.Dentists;

public class SetDentistSchedulesRequest : IValidatableObject
{
    /// <summary>
    /// El horario semanal completo: reemplaza al anterior. Vacío deja al odontólogo sin atención.
    /// </summary>
    [Required(ErrorMessage = "El horario es obligatorio.")]
    public List<SchedulePeriodRequest>? Schedules { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Schedules is null)
            yield break;

        // [ApiController] valida cada tramo, pero un null dentro de la lista lo deja pasar
        if (Schedules.Any(s => s is null))
        {
            yield return new ValidationResult("Hay un tramo vacío en el horario.", [nameof(Schedules)]);
            yield break;
        }

        // Los tramos mal formados ya tienen su propio error
        var periods = Schedules.Select(s => s.ToPeriod()).OfType<SchedulePeriod>();
        if (DentistRules.HasOverlap(periods))
            yield return new ValidationResult("Hay tramos que se traslapan el mismo día.", [nameof(Schedules)]);
    }

    /// <summary>
    /// Los tramos ya validados.
    /// </summary>
    public IReadOnlyList<SchedulePeriod> ToPeriods() =>
        Schedules!.Select(s => s.ToPeriod()).OfType<SchedulePeriod>().ToList();
}

/// <summary>
/// Un tramo de la jornada, en hora de Costa Rica.
/// </summary>
public class SchedulePeriodRequest : IValidatableObject
{
    private const string TimePattern = "^([01][0-9]|2[0-3]):[0-5][0-9]$";
    private const string TimeFormat = "HH:mm";

    /// <summary>1 = lunes ... 7 = domingo.</summary>
    [Required(ErrorMessage = "El día es obligatorio.")]
    [Range(1, 7, ErrorMessage = "El día debe estar entre 1 (lunes) y 7 (domingo).")]
    public int? DayOfWeek { get; set; }

    /// <summary>"HH:mm", por ejemplo "08:00".</summary>
    [Required(ErrorMessage = "La hora de inicio es obligatoria.")]
    [RegularExpression(TimePattern, ErrorMessage = "La hora de inicio debe tener el formato HH:mm.")]
    public string StartTime { get; set; } = string.Empty;

    /// <summary>"HH:mm", por ejemplo "12:00".</summary>
    [Required(ErrorMessage = "La hora de fin es obligatoria.")]
    [RegularExpression(TimePattern, ErrorMessage = "La hora de fin debe tener el formato HH:mm.")]
    public string EndTime { get; set; } = string.Empty;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (TryParse(StartTime, out var start) && TryParse(EndTime, out var end) && end <= start)
            yield return new ValidationResult("La hora de fin debe ser mayor que la de inicio.", [nameof(EndTime)]);
    }

    /// <summary>
    /// null si el día o las horas no son válidos.
    /// </summary>
    internal SchedulePeriod? ToPeriod() =>
        DayOfWeek is >= 1 and <= 7 && TryParse(StartTime, out var start) && TryParse(EndTime, out var end)
            ? new SchedulePeriod((short)DayOfWeek.Value, start, end)
            : null;

    private static bool TryParse(string? value, out TimeOnly time) =>
        TimeOnly.TryParseExact(value, TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out time);
}
