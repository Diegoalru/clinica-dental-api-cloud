using System.ComponentModel.DataAnnotations;
using clinica_dental_api_cloud.Services;

namespace clinica_dental_api_cloud.DTOs.Users;

/// <summary>
/// Filtros de GET /users. Todos son opcionales.
/// </summary>
public class UserQuery : IValidatableObject
{
    /// <summary>
    /// Texto que se busca en el nombre o el correo, sin distinguir mayúsculas.
    /// </summary>
    [StringLength(100, ErrorMessage = "La búsqueda no puede superar los 100 caracteres.")]
    public string? Search { get; set; }

    /// <summary>
    /// ADMIN, RECEPTIONIST, DENTIST o PATIENT.
    /// </summary>
    public string? Role { get; set; }

    /// <summary>
    /// ACTIVE o INACTIVE.
    /// </summary>
    public string? Status { get; set; }

    // Con un límite, (Page - 1) * PageSize no se desborda
    [Range(1, 10_000, ErrorMessage = "La página debe estar entre 1 y 10000.")]
    public int Page { get; set; } = 1;

    [Range(1, 100, ErrorMessage = "El tamaño de página debe estar entre 1 y 100.")]
    public int PageSize { get; set; } = 20;

    /// <summary>
    /// El rol en mayúsculas y sin espacios, o null si no se filtra por rol.
    /// Es un método y no una propiedad para que no aparezca como parámetro en la documentación.
    /// </summary>
    public string? GetNormalizedRole() => Normalize(Role);

    /// <summary>
    /// El estado en mayúsculas y sin espacios, o null si no se filtra por estado.
    /// </summary>
    public string? GetNormalizedStatus() => Normalize(Status);

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (GetNormalizedRole() is { } role && !Roles.All.Contains(role))
            yield return new ValidationResult("El rol no es válido.", [nameof(Role)]);

        if (GetNormalizedStatus() is { } status && status is not (RecordStatus.Active or RecordStatus.Inactive))
            yield return new ValidationResult("El estado no es válido.", [nameof(Status)]);
    }

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim().ToUpperInvariant();
}
