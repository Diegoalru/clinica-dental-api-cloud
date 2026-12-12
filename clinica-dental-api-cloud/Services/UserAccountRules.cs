using clinica_dental_api_cloud.Errors;
using static clinica_dental_api_cloud.Services.AppointmentStatus;

namespace clinica_dental_api_cloud.Services;

/// <summary>
/// Qué puede cambiar el administrador en una cuenta. Lógica pura: los conteos los trae UserService de la base.
/// 409 cuando la regla impide el cambio.
/// </summary>
public static class UserAccountRules
{
    /// <summary>
    /// Los únicos roles que se intercambian. DENTIST y PATIENT tienen un perfil propio (dentists, patients).
    /// </summary>
    public static readonly string[] InterchangeableRoles = [Roles.Admin, Roles.Receptionist];

    /// <summary>
    /// Citas que impiden desactivar a un odontólogo mientras no hayan terminado.
    /// </summary>
    public static readonly string[] BlockingAppointmentStatuses = [Pending, Confirmed, InProgress];

    public const string LastAdminMessage = "Debe quedar al menos un administrador activo.";

    /// <summary>
    /// Las cuentas de pacientes no se editan aquí: sus datos viven en patients y los administra recepción.
    /// </summary>
    public static void EnsureEditable(string role)
    {
        if (role == Roles.Patient)
            throw ApiException.Conflict(
                "Los datos de un paciente se editan en Pacientes. Aquí solo se puede activar o desactivar su cuenta.");
    }

    /// <summary>
    /// Solo entre ADMIN y RECEPTIONIST, nunca el propio rol, y sin dejar el sistema sin administradores activos.
    /// </summary>
    public static void EnsureCanChangeRole(string currentRole, string newRole, bool isSelf, bool targetIsActive,
        int otherActiveAdmins)
    {
        if (currentRole == newRole)
            return;

        if (isSelf)
            throw ApiException.Conflict("No puede cambiar su propio rol.");

        if (!InterchangeableRoles.Contains(currentRole) || !InterchangeableRoles.Contains(newRole))
            throw ApiException.Conflict("Solo se puede cambiar entre administrador y recepcionista.");

        // Degradar a un administrador inactivo no cambia cuántos quedan activos
        if (currentRole == Roles.Admin && targetIsActive && otherActiveAdmins == 0)
            throw ApiException.Conflict(LastAdminMessage);
    }

    /// <summary>
    /// Activar no tiene restricciones. Para desactivar: nunca la propia cuenta, nunca el último administrador
    /// activo, ni un odontólogo con citas por atender.
    /// </summary>
    public static void EnsureCanChangeStatus(string role, string newStatus, bool isSelf, int otherActiveAdmins,
        int upcomingAppointments)
    {
        if (newStatus is not (RecordStatus.Active or RecordStatus.Inactive))
            throw ApiException.BadRequest("El estado no es válido.");

        if (newStatus == RecordStatus.Active)
            return;

        if (isSelf)
            throw ApiException.Conflict("No puede desactivar su propia cuenta.");

        if (role == Roles.Admin && otherActiveAdmins == 0)
            throw ApiException.Conflict(LastAdminMessage);

        if (role == Roles.Dentist && upcomingAppointments > 0)
            throw ApiException.Conflict(upcomingAppointments == 1
                ? "El odontólogo tiene 1 cita por atender. Reprográmela o cancélela antes de desactivar la cuenta."
                : $"El odontólogo tiene {upcomingAppointments} citas por atender. Reprográmelas o cancélelas antes de desactivar la cuenta.");
    }

    /// <summary>
    /// Igual que AuthService: los correos se guardan sin espacios y en minúsculas.
    /// </summary>
    public static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

    public static string? TrimOrNull(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
