using System.ComponentModel.DataAnnotations;
using clinica_dental_api_cloud.Services;

namespace clinica_dental_api_cloud.DTOs.Catalog;

/// <summary>
/// Datos de un servicio, al crearlo (POST) y al editarlo (PUT).
/// </summary>
public class SaveServiceRequest : IValidatableObject
{
    public const int MinDurationMinutes = 5;
    public const int MaxDurationMinutes = 480;

    /// <summary>
    /// Lo máximo que cabe en services.price, que es numeric(10,2).
    /// </summary>
    public const double MaxPrice = 99_999_999.99;

    [Required(ErrorMessage = "El nombre es obligatorio.")]
    [StringLength(120, ErrorMessage = "El nombre no puede superar los 120 caracteres.")]
    public string Name { get; set; } = string.Empty;

    [StringLength(500, ErrorMessage = "La descripción no puede superar los 500 caracteres.")]
    public string? Description { get; set; }

    // int y no short (como la columna): un número muy grande da este mensaje y no un error al leer el JSON
    [Required(ErrorMessage = "La duración es obligatoria.")]
    [Range(MinDurationMinutes, MaxDurationMinutes, ErrorMessage = "La duración debe estar entre 5 y 480 minutos.")]
    public int? DurationMinutes { get; set; }

    /// <summary>
    /// Precio de referencia en colones. Las citas ya agendadas conservan el suyo.
    /// </summary>
    [Required(ErrorMessage = "El precio es obligatorio.")]
    [Range(0, MaxPrice, ErrorMessage = "El precio debe estar entre 0 y 99 999 999,99.")]
    public decimal? Price { get; set; }

    /// <summary>
    /// ACTIVE o INACTIVE. Un servicio inactivo no se ofrece al agendar.
    /// </summary>
    [Required(ErrorMessage = "El estado es obligatorio.")]
    [AllowedValues(RecordStatus.Active, RecordStatus.Inactive, ErrorMessage = "El estado debe ser ACTIVE o INACTIVE.")]
    public string Status { get; set; } = string.Empty;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        // Postgres redondearía los decimales de más sin avisar
        if (Price is { } price && decimal.Round(price, 2) != price)
            yield return new ValidationResult("El precio puede tener máximo 2 decimales.", [nameof(Price)]);
    }
}
