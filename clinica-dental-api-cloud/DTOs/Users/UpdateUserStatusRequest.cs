using System.ComponentModel.DataAnnotations;
using clinica_dental_api_cloud.Services;

namespace clinica_dental_api_cloud.DTOs.Users;

public class UpdateUserStatusRequest
{
    /// <summary>
    /// ACTIVE o INACTIVE. Una cuenta inactiva no puede iniciar sesión.
    /// </summary>
    [Required(ErrorMessage = "El estado es obligatorio.")]
    [AllowedValues(RecordStatus.Active, RecordStatus.Inactive, ErrorMessage = "El estado debe ser ACTIVE o INACTIVE.")]
    public string Status { get; set; } = string.Empty;
}
