using System.ComponentModel.DataAnnotations;
using clinica_dental_api_cloud.DTOs.Auth;

namespace clinica_dental_api_cloud.DTOs.Patients;

/// <summary>Datos de la ficha clínica que registra o corrige el personal.</summary>
public class SavePatientRequest : IValidatableObject
{
    [Required(ErrorMessage = "El nombre es obligatorio.")]
    [StringLength(150, MinimumLength = 3, ErrorMessage = "El nombre debe tener entre 3 y 150 caracteres.")]
    public string FullName { get; set; } = string.Empty;

    [Required(ErrorMessage = "La identificación es obligatoria.")]
    [RegularExpression(ValidationPatterns.Identification, ErrorMessage = ValidationPatterns.IdentificationMessage)]
    public string Identification { get; set; } = string.Empty;

    public DateOnly? BirthDate { get; set; }

    [RegularExpression(ValidationPatterns.Phone, ErrorMessage = ValidationPatterns.PhoneMessage)]
    public string? Phone { get; set; }

    [EmailAddress(ErrorMessage = "El correo no es válido.")]
    [StringLength(255, ErrorMessage = "El correo no puede superar los 255 caracteres.")]
    public string? Email { get; set; }

    [StringLength(200, ErrorMessage = "El contacto de emergencia no puede superar los 200 caracteres.")]
    public string? EmergencyContact { get; set; }

    /// <summary>Solo registra el consentimiento si aún no existe; nunca borra la fecha anterior.</summary>
    public bool AcceptsDataConsent { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (BirthDate is { } birthDate && birthDate > DateOnly.FromDateTime(DateTime.UtcNow))
            yield return new ValidationResult("La fecha de nacimiento no puede estar en el futuro.", [nameof(BirthDate)]);
    }
}
