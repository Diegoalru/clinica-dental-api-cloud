using clinica_dental_api_cloud.Data.Entities;
using clinica_dental_api_cloud.Services;

namespace clinica_dental_api_cloud.Tests;

/// <summary>
/// Los avisos que se programan al agendar, reprogramar y cancelar, y cuáles se anulan.
/// </summary>
public class NotificationFactoryTests
{
    private static readonly DateTime Now = new(2026, 11, 20, 15, 0, 0, DateTimeKind.Utc);   // 09:00 Costa Rica
    private static readonly TimeSpan Lead = TimeSpan.FromHours(24);

    [Fact]
    public void AlAgendar_ConfirmacionAhoraYRecordatorio24HorasAntes()
    {
        var startsAt = Now.AddDays(3);

        var notifications = NotificationFactory.ForBooking(" sofia@correo.cr ", startsAt, Now, Lead);

        Assert.Collection(notifications,
            confirmation =>
            {
                Assert.Equal(NotificationType.Confirmation, confirmation.Type);
                Assert.Equal(Now, confirmation.ScheduledFor);
                Assert.Equal("sofia@correo.cr", confirmation.Recipient);
                Assert.Null(confirmation.PreviousStartsAt);
            },
            reminder =>
            {
                Assert.Equal(NotificationType.Reminder, reminder.Type);
                Assert.Equal(startsAt.AddHours(-24), reminder.ScheduledFor);
            });
        Assert.All(notifications, n =>
        {
            Assert.Equal(NotificationStatus.Pending, n.Status);
            Assert.Equal(NotificationType.EmailChannel, n.Channel);
        });
    }

    [Fact]
    public void ConMenosDe24Horas_SoloLaConfirmacion()
    {
        var notifications = NotificationFactory.ForBooking("sofia@correo.cr", Now.AddHours(5), Now, Lead);

        var confirmation = Assert.Single(notifications);
        Assert.Equal(NotificationType.Confirmation, confirmation.Type);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void SinCorreo_NoHayAvisos(string? recipient)
    {
        Assert.Empty(NotificationFactory.ForBooking(recipient, Now.AddDays(3), Now, Lead));
    }

    [Fact]
    public void AlReprogramar_SoloLaConfirmacionLlevaElHorarioAnterior()
    {
        var previous = Now.AddDays(2);

        var notifications = NotificationFactory.ForBooking("sofia@correo.cr", Now.AddDays(5), Now, Lead, previous);

        Assert.Equal(previous, notifications.Single(n => n.Type == NotificationType.Confirmation).PreviousStartsAt);
        Assert.Null(notifications.Single(n => n.Type == NotificationType.Reminder).PreviousStartsAt);
    }

    [Fact]
    public void ElAvisoDeCancelacion_SaleAhora()
    {
        var cancellation = NotificationFactory.Cancellation("sofia@correo.cr", Now);

        Assert.Equal(NotificationType.Cancellation, cancellation.Type);
        Assert.Equal(NotificationStatus.Pending, cancellation.Status);
        Assert.Equal(Now, cancellation.ScheduledFor);
    }

    [Fact]
    public void AnularPendientes_NoTocaLoEnviadoNiLoFallido()
    {
        var notifications = new List<Notification>
        {
            Row(NotificationType.Confirmation, NotificationStatus.Sent),
            Row(NotificationType.Confirmation, NotificationStatus.Failed),
            Row(NotificationType.Confirmation, NotificationStatus.Pending),
            Row(NotificationType.Reminder, NotificationStatus.Pending)
        };

        var cancelled = NotificationFactory.CancelPending(notifications);

        Assert.Equal(2, cancelled);
        Assert.Equal(
            new[]
            {
                NotificationStatus.Sent, NotificationStatus.Failed, NotificationStatus.Cancelled,
                NotificationStatus.Cancelled
            },
            notifications.Select(n => n.Status));
    }

    [Fact]
    public void AnularPendientes_DeUnTipo()
    {
        var notifications = new List<Notification>
        {
            Row(NotificationType.Confirmation, NotificationStatus.Pending),
            Row(NotificationType.Reminder, NotificationStatus.Pending)
        };

        NotificationFactory.CancelPending(notifications, NotificationType.Confirmation);

        Assert.Equal(new[] { NotificationStatus.Cancelled, NotificationStatus.Pending },
            notifications.Select(n => n.Status));
    }

    private static Notification Row(string type, string status) => new()
    {
        Type = type,
        Status = status,
        Channel = NotificationType.EmailChannel,
        Recipient = "sofia@correo.cr",
        ScheduledFor = Now
    };
}
