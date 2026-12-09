using System.ComponentModel.DataAnnotations;

namespace clinica_dental_api_cloud.DTOs.Dentists;

public class SetDentistServicesRequest
{
    /// <summary>
    /// La lista completa de servicios habilitados; los que no vengan se quitan. Vacía los quita todos.
    /// </summary>
    [Required(ErrorMessage = "La lista de servicios es obligatoria.")]
    public List<long>? ServiceIds { get; set; }
}
