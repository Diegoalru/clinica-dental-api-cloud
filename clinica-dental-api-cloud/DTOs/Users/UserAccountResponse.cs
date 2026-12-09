namespace clinica_dental_api_cloud.DTOs.Users;

/// <summary>
/// Cuenta de acceso tal como la ve el administrador. Role es ADMIN, RECEPTIONIST, DENTIST o PATIENT;
/// Status es ACTIVE o INACTIVE.
/// </summary>
public record UserAccountResponse(
    long Id,
    string FullName,
    string Email,
    string? Phone,
    string Role,
    string Status,
    DateTime CreatedAt);
