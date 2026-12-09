using System.ComponentModel.DataAnnotations;
using clinica_dental_api_cloud.DTOs.Auth;
using clinica_dental_api_cloud.Services;

namespace clinica_dental_api_cloud.DTOs.Users;

/// <summary>
/// Datos de la cuenta que edita el administrador. Las cuentas de pacientes no se editan aquí, y el rol solo
/// cambia entre ADMIN y RECEPTIONIST.
/// </summary>
public class UpdateUserRequest
{
    [Required(ErrorMessage = "El nombre es obligatorio.")]
    [TrimmedLength(150, MinimumLength = 3, ErrorMessage = "El nombre debe tener entre 3 y 150 caracteres.")]
    public string FullName { get; set; } = string.Empty;

    [Required(ErrorMessage = "El correo es obligatorio.")]
    [EmailAddress(ErrorMessage = "El correo no es válido.")]
    [StringLength(255, ErrorMessage = "El correo no puede superar los 255 caracteres.")]
    public string Email { get; set; } = string.Empty;

    [RegularExpression(ValidationPatterns.Phone, ErrorMessage = ValidationPatterns.PhoneMessage)]
    public string? Phone { get; set; }

    /// <summary>
    /// El rol actual, o el otro entre ADMIN y RECEPTIONIST para cambiarlo.
    /// </summary>
    [Required(ErrorMessage = "El rol es obligatorio.")]
    [AllowedValues(Roles.Admin, Roles.Receptionist, Roles.Dentist, Roles.Patient,
        ErrorMessage = "El rol debe ser ADMIN, RECEPTIONIST, DENTIST o PATIENT.")]
    public string Role { get; set; } = string.Empty;

    /// <summary>
    /// Opcional. Si viene, reemplaza la contraseña; vacío o null la deja como está.
    /// </summary>
    [RegularExpression(ValidationPatterns.Password, ErrorMessage = ValidationPatterns.PasswordMessage)]
    public string? NewPassword { get; set; }
}
