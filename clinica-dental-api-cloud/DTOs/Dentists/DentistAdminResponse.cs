namespace clinica_dental_api_cloud.DTOs.Dentists;

/// <summary>
/// Odontólogo en la lista del administrador. Status es el de la ficha y AccountStatus el de su cuenta de acceso:
/// solo se ofrece para agendar si los dos son ACTIVE.
/// </summary>
public record DentistAdminResponse(
    long Id,
    string FullName,
    string Specialty,
    string LicenseNumber,
    string Status,
    string AccountStatus);
