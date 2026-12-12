using BCryptNet = BCrypt.Net.BCrypt;

namespace clinica_dental_api_cloud.Services;

/// <summary>
/// Hash bcrypt de las contraseñas que define un administrador. Usa el mismo factor que AuthService
/// (BcryptWorkFactor = 11); una prueba revisa que no se separen. Cuando se integre feature/pacientes-recepcion,
/// AuthService puede usar esta clase y borrar su constante.
/// </summary>
public static class PasswordHashing
{
    public const int WorkFactor = 11;

    public static string Hash(string password) => BCryptNet.HashPassword(password, WorkFactor);
}
