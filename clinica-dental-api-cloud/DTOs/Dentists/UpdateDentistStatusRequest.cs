using System.ComponentModel.DataAnnotations;
using clinica_dental_api_cloud.Services;

namespace clinica_dental_api_cloud.DTOs.Dentists;

public class UpdateDentistStatusRequest
{
    /// <summary>
    /// ACTIVE o INACTIVE. Un odontólogo inactivo no se ofrece al agendar, pero conserva su cuenta de acceso.
    /// </summary>
    [Required(ErrorMessage = "El estado es obligatorio.")]
    [AllowedValues(RecordStatus.Active, RecordStatus.Inactive, ErrorMessage = "El estado debe ser ACTIVE o INACTIVE.")]
    public string Status { get; set; } = string.Empty;
}
