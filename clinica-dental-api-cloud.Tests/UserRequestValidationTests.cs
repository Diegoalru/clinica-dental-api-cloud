using System.ComponentModel.DataAnnotations;
using clinica_dental_api_cloud.DTOs.Auth;
using clinica_dental_api_cloud.DTOs.Users;
using clinica_dental_api_cloud.Services;

namespace clinica_dental_api_cloud.Tests;

/// <summary>
/// Validación de las solicitudes de /users: lo que [ApiController] convierte en 400 antes de llegar al servicio.
/// </summary>
public class UserRequestValidationTests
{
    // Atributos y Validate, como lo hace [ApiController]
    private static List<ValidationResult> Validate(object request)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(request, new ValidationContext(request), results, validateAllProperties: true);
        return results;
    }

    private static UpdateUserRequest ValidUpdate() => new()
    {
        FullName = "Lucía Prado",
        Email = "recepcion@clinica.example",
        Role = Roles.Receptionist
    };

    [Fact]
    public void Query_RolYEstado_SeNormalizan()
    {
        var query = new UserQuery { Role = " dentist ", Status = "inactive" };

        Assert.Equal(Roles.Dentist, query.GetNormalizedRole());
        Assert.Equal(RecordStatus.Inactive, query.GetNormalizedStatus());
        Assert.Empty(Validate(query));
    }

    [Fact]
    public void Query_SinFiltros_EsValida()
    {
        var query = new UserQuery { Role = "  ", Status = null };

        Assert.Null(query.GetNormalizedRole());
        Assert.Null(query.GetNormalizedStatus());
        Assert.Empty(Validate(query));
    }

    [Fact]
    public void Query_RolInvalido_DaError()
    {
        var error = Assert.Single(Validate(new UserQuery { Role = "FOO" }));

        Assert.Equal("El rol no es válido.", error.ErrorMessage);
        Assert.Equal([nameof(UserQuery.Role)], error.MemberNames);
    }

    [Fact]
    public void Query_EstadoInvalido_DaError()
    {
        var error = Assert.Single(Validate(new UserQuery { Status = "PENDING" }));

        Assert.Equal("El estado no es válido.", error.ErrorMessage);
        Assert.Equal([nameof(UserQuery.Status)], error.MemberNames);
    }

    [Theory]
    [InlineData(0, 20)]
    [InlineData(1, 101)]
    public void Query_PaginaFueraDeRango_DaError(int page, int pageSize)
    {
        Assert.Single(Validate(new UserQuery { Page = page, PageSize = pageSize }));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Update_SinNuevaContrasena_EsValido(string? newPassword)
    {
        var request = ValidUpdate();
        request.NewPassword = newPassword;

        Assert.Empty(Validate(request));
    }

    [Fact]
    public void Update_NuevaContrasenaDebil_DaError()
    {
        var request = ValidUpdate();
        request.NewPassword = "corta";

        var error = Assert.Single(Validate(request));
        Assert.Equal(ValidationPatterns.PasswordMessage, error.ErrorMessage);
        Assert.Equal([nameof(UpdateUserRequest.NewPassword)], error.MemberNames);
    }

    [Fact]
    public void Update_RolDesconocido_DaError()
    {
        var request = ValidUpdate();
        request.Role = "SUPERADMIN";

        var error = Assert.Single(Validate(request));
        Assert.Equal([nameof(UpdateUserRequest.Role)], error.MemberNames);
    }

    [Theory]
    [InlineData("Ana", true)]
    [InlineData("  Ana  ", true)]
    [InlineData("  z", false)]
    [InlineData("z  ", false)]
    public void Nombre_ElMinimoNoCuentaLosEspaciosDeLosExtremos(string fullName, bool valid)
    {
        var update = ValidUpdate();
        update.FullName = fullName;
        var create = new CreateStaffRequest
        {
            FullName = fullName,
            Email = "nueva@clinica.example",
            Password = "Nueva2026x",
            Role = Roles.Receptionist
        };

        Assert.Equal(valid, Validate(update).Count == 0);
        Assert.Equal(valid, Validate(create).Count == 0);
    }

    [Theory]
    [InlineData(150, true)]
    [InlineData(151, false)]
    public void Nombre_ElMaximoTampocoLosCuenta(int length, bool valid)
    {
        var update = ValidUpdate();
        update.FullName = $"  {new string('a', length)}  ";

        Assert.Equal(valid, Validate(update).Count == 0);
    }

    [Theory]
    [InlineData(RecordStatus.Active, true)]
    [InlineData(RecordStatus.Inactive, true)]
    [InlineData("active", false)]
    [InlineData("BLOCKED", false)]
    [InlineData("", false)]
    public void Status_SoloActiveOInactive(string status, bool valid)
    {
        Assert.Equal(valid, Validate(new UpdateUserStatusRequest { Status = status }).Count == 0);
    }
}
