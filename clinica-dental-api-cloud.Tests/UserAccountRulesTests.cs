using clinica_dental_api_cloud.Errors;
using clinica_dental_api_cloud.Services;
using static clinica_dental_api_cloud.Services.Roles;

namespace clinica_dental_api_cloud.Tests;

/// <summary>
/// Qué puede cambiar el administrador en una cuenta: edición, cambio de rol y activación. 409 si la regla lo impide.
/// </summary>
public class UserAccountRulesTests
{
    private static int StatusCodeOf(Action action) => Assert.Throws<ApiException>(action).StatusCode;

    private static string MessageOf(Action action) => Assert.Throws<ApiException>(action).Message;

    [Fact]
    public void Paciente_NoSeEdita_Da409()
    {
        Assert.Equal(409, StatusCodeOf(() => UserAccountRules.EnsureEditable(Patient)));
    }

    [Theory]
    [InlineData(Admin)]
    [InlineData(Receptionist)]
    [InlineData(Dentist)]
    public void PersonalYOdontologo_SeEditan(string role)
    {
        UserAccountRules.EnsureEditable(role);
    }

    [Theory]
    [InlineData(Admin, Receptionist)]
    [InlineData(Receptionist, Admin)]
    public void AdminYRecepcionista_SeIntercambian(string current, string target)
    {
        UserAccountRules.EnsureCanChangeRole(current, target, isSelf: false, targetIsActive: true, otherActiveAdmins: 1);
    }

    [Theory]
    [InlineData(Admin)]
    [InlineData(Dentist)]
    [InlineData(Patient)]
    public void MismoRol_NoValidaNada(string role)
    {
        // Aunque sea la propia cuenta o el último administrador: no hay cambio de rol
        UserAccountRules.EnsureCanChangeRole(role, role, isSelf: true, targetIsActive: true, otherActiveAdmins: 0);
    }

    [Fact]
    public void PropioRol_Da409()
    {
        var message = MessageOf(() =>
            UserAccountRules.EnsureCanChangeRole(Admin, Receptionist, isSelf: true, targetIsActive: true, otherActiveAdmins: 3));

        Assert.Equal("No puede cambiar su propio rol.", message);
    }

    [Theory]
    [InlineData(Dentist, Admin)]
    [InlineData(Dentist, Receptionist)]
    [InlineData(Admin, Dentist)]
    [InlineData(Receptionist, Dentist)]
    [InlineData(Patient, Admin)]
    [InlineData(Receptionist, Patient)]
    public void RolFijo_Da409(string current, string target)
    {
        Assert.Equal(409, StatusCodeOf(() =>
            UserAccountRules.EnsureCanChangeRole(current, target, isSelf: false, targetIsActive: true, otherActiveAdmins: 1)));
    }

    [Fact]
    public void UltimoAdminActivo_NoSeDegrada_Da409()
    {
        var message = MessageOf(() =>
            UserAccountRules.EnsureCanChangeRole(Admin, Receptionist, isSelf: false, targetIsActive: true, otherActiveAdmins: 0));

        Assert.Equal(UserAccountRules.LastAdminMessage, message);
    }

    [Fact]
    public void AdminInactivo_SeDegradaAunqueNoQuedenOtros()
    {
        UserAccountRules.EnsureCanChangeRole(Admin, Receptionist, isSelf: false, targetIsActive: false, otherActiveAdmins: 0);
    }

    [Fact]
    public void PropiaCuenta_NoSeDesactiva_Da409()
    {
        var message = MessageOf(() =>
            UserAccountRules.EnsureCanChangeStatus(Admin, RecordStatus.Inactive, isSelf: true, otherActiveAdmins: 2, upcomingAppointments: 0));

        Assert.Equal("No puede desactivar su propia cuenta.", message);
    }

    [Fact]
    public void UltimoAdminActivo_NoSeDesactiva_Da409()
    {
        var message = MessageOf(() =>
            UserAccountRules.EnsureCanChangeStatus(Admin, RecordStatus.Inactive, isSelf: false, otherActiveAdmins: 0, upcomingAppointments: 0));

        Assert.Equal(UserAccountRules.LastAdminMessage, message);
    }

    [Fact]
    public void AdminConOtroActivo_SeDesactiva()
    {
        UserAccountRules.EnsureCanChangeStatus(Admin, RecordStatus.Inactive, isSelf: false, otherActiveAdmins: 1, upcomingAppointments: 0);
    }

    [Theory]
    [InlineData(1, "El odontólogo tiene 1 cita por atender. Reprográmela o cancélela antes de desactivar la cuenta.")]
    [InlineData(3, "El odontólogo tiene 3 citas por atender. Reprográmelas o cancélelas antes de desactivar la cuenta.")]
    public void OdontologoConCitasPorAtender_Da409ConLaCantidad(int upcoming, string expected)
    {
        var error = Assert.Throws<ApiException>(() =>
            UserAccountRules.EnsureCanChangeStatus(Dentist, RecordStatus.Inactive, isSelf: false, otherActiveAdmins: 0, upcoming));

        Assert.Equal(409, error.StatusCode);
        Assert.Equal(expected, error.Message);
    }

    [Fact]
    public void OdontologoSinCitasPorAtender_SeDesactiva()
    {
        UserAccountRules.EnsureCanChangeStatus(Dentist, RecordStatus.Inactive, isSelf: false, otherActiveAdmins: 0, upcomingAppointments: 0);
    }

    [Theory]
    [InlineData(Receptionist)]
    [InlineData(Patient)]
    public void RecepcionistaYPaciente_SeDesactivan(string role)
    {
        UserAccountRules.EnsureCanChangeStatus(role, RecordStatus.Inactive, isSelf: false, otherActiveAdmins: 0, upcomingAppointments: 0);
    }

    [Theory]
    [InlineData(Admin)]
    [InlineData(Dentist)]
    public void Activar_NoTieneRestricciones(string role)
    {
        UserAccountRules.EnsureCanChangeStatus(role, RecordStatus.Active, isSelf: true, otherActiveAdmins: 0, upcomingAppointments: 5);
    }

    [Fact]
    public void EstadoInvalido_Da400()
    {
        Assert.Equal(400, StatusCodeOf(() =>
            UserAccountRules.EnsureCanChangeStatus(Receptionist, "BOGUS", isSelf: false, otherActiveAdmins: 0, upcomingAppointments: 0)));
    }

    [Theory]
    [InlineData("  Ana.Mora@Clinica.Example ", "ana.mora@clinica.example")]
    [InlineData("admin@clinica.example", "admin@clinica.example")]
    public void NormalizeEmail_QuitaEspaciosYMayusculas(string email, string expected)
    {
        Assert.Equal(expected, UserAccountRules.NormalizeEmail(email));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("   ", null)]
    [InlineData(" 8888-0000 ", "8888-0000")]
    public void TrimOrNull_VacioEsNull(string? value, string? expected)
    {
        Assert.Equal(expected, UserAccountRules.TrimOrNull(value));
    }
}
