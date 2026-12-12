using clinica_dental_api_cloud.Services;
using static clinica_dental_api_cloud.Services.AppointmentStatus;
using static clinica_dental_api_cloud.Services.NotificationType;

namespace clinica_dental_api_cloud.Tests;

/// <summary>
/// Qué hace el despachador con un aviso vencido según cómo está la cita, a quién lo envía y cuándo reintenta.
/// </summary>
public class NotificationDispatchRulesTests
{
    private static readonly DateTime Now = new(2026, 11, 20, 15, 0, 0, DateTimeKind.Utc);   // 09:00 Costa Rica
    private static readonly DateTime Tomorrow = Now.AddDays(1);
    private const string Email = "sofia@correo.cr";

    private static DispatchDecision Decide(string type, string status, DateTime startsAt, string? email = Email,
        bool allowReserved = false) =>
        NotificationDispatchRules.Decide(type, status, startsAt, email, allowReserved, Now);

    [Theory]
    [InlineData(Confirmation, Pending)]
    [InlineData(Confirmation, Confirmed)]
    [InlineData(Reminder, Pending)]
    [InlineData(Reminder, Confirmed)]
    [InlineData(Cancellation, Cancelled)]
    public void CitaVigente_SeEnviaAlCorreoDelPaciente(string type, string status)
    {
        var decision = Decide(type, status, Tomorrow, $"  {Email} ");

        Assert.Equal(DispatchAction.Send, decision.Action);
        Assert.Equal(Email, decision.Address);
    }

    [Theory]
    [InlineData(Confirmation, Cancelled)]
    [InlineData(Reminder, Cancelled)]
    [InlineData(Reminder, InProgress)]
    [InlineData(Reminder, Completed)]
    [InlineData(Reminder, NoShow)]
    [InlineData(Cancellation, Pending)]     // la cancelación ya no aplica: la cita volvió a estar vigente
    [InlineData(Cancellation, Confirmed)]
    public void LaCitaCambio_SeAnula(string type, string status)
    {
        Assert.Equal(DispatchDecision.Cancel, Decide(type, status, Tomorrow));
    }

    [Theory]
    [InlineData(Confirmation, Confirmed)]
    [InlineData(Reminder, Pending)]
    [InlineData(Cancellation, Cancelled)]
    public void LaCitaYaEmpezo_SeAnula(string type, string status)
    {
        Assert.Equal(DispatchDecision.Cancel, Decide(type, status, Now));
        Assert.Equal(DispatchDecision.Cancel, Decide(type, status, Now.AddMinutes(-30)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void SinCorreo_Falla(string? email)
    {
        Assert.Equal(DispatchDecision.Fail(NotificationError.NoRecipient), Decide(Reminder, Pending, Tomorrow, email));
    }

    [Theory]
    [InlineData("sofia")]
    [InlineData("sofia@")]
    [InlineData("@correo.cr")]
    [InlineData("Sofía <sofia@correo.cr>")]
    [InlineData("sofia castro@correo.cr")]
    public void CorreoMalFormado_Falla(string email)
    {
        Assert.Equal(DispatchDecision.Fail(NotificationError.InvalidRecipient, email),
            Decide(Reminder, Pending, Tomorrow, email));
    }

    [Theory]
    [InlineData("sofia.castro@clinica.example")]
    [InlineData("alguien@example.com")]
    [InlineData("alguien@correo.example.org")]
    [InlineData("alguien@pruebas.test")]
    [InlineData("alguien@algo.invalid")]
    [InlineData("alguien@LOCALHOST")]
    public void DominioReservado_NoSeEnviaAUnServidorReal(string email)
    {
        Assert.Equal(DispatchDecision.Fail(NotificationError.ReservedDomain, email),
            Decide(Reminder, Pending, Tomorrow, email));
    }

    [Fact]
    public void CorreoRechazado_GuardaLaDireccionSinEspacios()
    {
        Assert.Equal(DispatchDecision.Fail(NotificationError.ReservedDomain, "sofia@pruebas.test"),
            Decide(Reminder, Pending, Tomorrow, "  sofia@pruebas.test "));
    }

    [Fact]
    public void DominioReservado_SeEnviaSiSePermite()
    {
        var decision = Decide(Reminder, Pending, Tomorrow, "sofia.castro@clinica.example", allowReserved: true);

        Assert.Equal(DispatchAction.Send, decision.Action);
    }

    [Theory]
    [InlineData("alguien@examples.com")]    // parecido, pero no reservado
    [InlineData("alguien@mytest.cr")]
    public void DominioComun_NoEsReservado(string email)
    {
        Assert.False(NotificationDispatchRules.IsReservedDomain(email));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 5)]
    [InlineData(2, 15)]
    public void FalloTransitorio_SeReintentaA1_5Y15Minutos(int retryCount, int minutes)
    {
        var next = NotificationDispatchRules.NextAttempt(retryCount, 3, permanent: false, Tomorrow, Now);

        Assert.Equal(Now.AddMinutes(minutes), next);
    }

    [Fact]
    public void SinReintentosDisponibles_Falla()
    {
        Assert.Null(NotificationDispatchRules.NextAttempt(3, 3, permanent: false, Tomorrow, Now));
        Assert.Null(NotificationDispatchRules.NextAttempt(0, 0, permanent: false, Tomorrow, Now));
    }

    [Fact]
    public void FalloPermanente_NoSeReintenta()
    {
        Assert.Null(NotificationDispatchRules.NextAttempt(0, 3, permanent: true, Tomorrow, Now));
    }

    [Fact]
    public void NoSeReintentaCuandoLaCitaYaHabraEmpezado()
    {
        var startsAt = Now.AddMinutes(4);

        Assert.Equal(Now.AddMinutes(1), NotificationDispatchRules.NextAttempt(0, 3, false, startsAt, Now));
        Assert.Null(NotificationDispatchRules.NextAttempt(1, 3, false, startsAt, Now));
    }
}
