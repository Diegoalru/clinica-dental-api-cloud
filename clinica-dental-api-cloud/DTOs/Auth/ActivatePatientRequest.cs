using System.ComponentModel.DataAnnotations;

namespace clinica_dental_api_cloud.DTOs.Auth;

/// <summary>El paciente define su cuenta usando un enlace de invitación vigente.</summary>
public class ActivatePatientRequest
{
    [Required(ErrorMessage = "El enlace de invitación es obligatorio.")]
    [RegularExpression(@"^[A-Za-z0-9_-]{43}$", ErrorMessage = "El enlace de invitación no es válido.")]
    public string Token { get; set; } = string.Empty;

    [Required(ErrorMessage = "El correo es obligatorio.")]
    [EmailAddress(ErrorMessage = "El correo no es válido.")]
    [StringLength(255, ErrorMessage = "El correo no puede superar los 255 caracteres.")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "La contraseña es obligatoria.")]
    [RegularExpression(ValidationPatterns.Password, ErrorMessage = ValidationPatterns.PasswordMessage)]
    public string Password { get; set; } = string.Empty;

    [Range(typeof(bool), "true", "true", ErrorMessage = "Debe aceptar el tratamiento de sus datos personales.")]
    public bool AcceptsDataConsent { get; set; }
}
