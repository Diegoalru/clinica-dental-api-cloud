using System.ComponentModel.DataAnnotations;

namespace clinica_dental_api_cloud.DTOs.Dentists;

/// <summary>
/// Perfil profesional. El nombre y el contacto son de la cuenta: se editan con PUT /users/{id}.
/// </summary>
public class UpdateDentistRequest
{
    // int y no short (como la columna): un número muy grande da este mensaje y no un error al leer el JSON
    [Required(ErrorMessage = "La especialidad es obligatoria.")]
    [Range(1, short.MaxValue, ErrorMessage = "La especialidad no existe.")]
    public int? SpecialtyId { get; set; }

    [Required(ErrorMessage = "El número de colegiado es obligatorio.")]
    [StringLength(30, ErrorMessage = "El número de colegiado no puede superar los 30 caracteres.")]
    public string LicenseNumber { get; set; } = string.Empty;
}
