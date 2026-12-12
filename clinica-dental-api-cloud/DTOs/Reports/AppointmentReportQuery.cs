using System.ComponentModel.DataAnnotations;
using clinica_dental_api_cloud.Services;

namespace clinica_dental_api_cloud.DTOs.Reports;

/// <summary>
/// Filtros de GET /reports/appointments. El período es obligatorio; los demás filtros son opcionales.
/// </summary>
public class AppointmentReportQuery : IValidatableObject
{
    /// <summary>
    /// Mayor período que acepta el reporte, en días (un año, incluido uno bisiesto).
    /// </summary>
    public const int MaxPeriodDays = 366;

    /// <summary>
    /// Años que acepta el reporte. Sin este límite, el período anterior o el día siguiente a la fecha final se saldrían
    /// del rango de DateOnly.
    /// </summary>
    public const int MinYear = 2000;

    /// <inheritdoc cref="MinYear"/>
    public const int MaxYear = 2100;

    /// <summary>
    /// Primer día del período, en hora de Costa Rica, con formato AAAA-MM-DD.
    /// </summary>
    [Required(ErrorMessage = "La fecha inicial es obligatoria.")]
    public DateOnly? From { get; set; }

    /// <summary>
    /// Último día del período (incluido), en hora de Costa Rica, con formato AAAA-MM-DD.
    /// </summary>
    [Required(ErrorMessage = "La fecha final es obligatoria.")]
    public DateOnly? To { get; set; }

    [Range(1, long.MaxValue, ErrorMessage = "El odontólogo no es válido.")]
    public long? DentistId { get; set; }

    [Range(1, long.MaxValue, ErrorMessage = "El servicio no es válido.")]
    public long? ServiceId { get; set; }

    /// <summary>
    /// PENDING, CONFIRMED, IN_PROGRESS, COMPLETED, CANCELLED o NO_SHOW.
    /// </summary>
    public string? Status { get; set; }

    /// <summary>
    /// El estado en mayúsculas y sin espacios, o null si no se filtra por estado.
    /// Es un método y no una propiedad para que no aparezca como parámetro en la documentación.
    /// </summary>
    public string? GetNormalizedStatus() =>
        string.IsNullOrWhiteSpace(Status) ? null : Status.Trim().ToUpperInvariant();

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!HasValidYear(From))
            yield return new ValidationResult(YearMessage, [nameof(From)]);
        if (!HasValidYear(To))
            yield return new ValidationResult(YearMessage, [nameof(To)]);

        if (From is { } from && To is { } to && HasValidYear(from) && HasValidYear(to))
        {
            if (to < from)
                yield return new ValidationResult("La fecha final no puede ser anterior a la inicial.", [nameof(To)]);
            else if (to.DayNumber - from.DayNumber + 1 > MaxPeriodDays)
                yield return new ValidationResult($"El período no puede ser mayor a {MaxPeriodDays} días.", [nameof(To)]);
        }

        if (GetNormalizedStatus() is { } status && !AppointmentStatus.All.Contains(status))
            yield return new ValidationResult("El estado no es válido.", [nameof(Status)]);
    }

    private static readonly string YearMessage = $"El año debe estar entre {MinYear} y {MaxYear}.";

    // La fecha vacía ya tiene el error de [Required]
    private static bool HasValidYear(DateOnly? date) => date is null or { Year: >= MinYear and <= MaxYear };
}
