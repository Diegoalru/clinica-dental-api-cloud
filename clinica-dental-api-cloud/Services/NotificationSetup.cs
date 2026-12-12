using clinica_dental_api_cloud.Options;

namespace clinica_dental_api_cloud.Services;

/// <summary>
/// Registro y validación de la configuración de correo. Como con JWT, una configuración incompleta impide arrancar:
/// es mejor que el despliegue falle a que los correos se pierdan sin que nadie lo note.
/// </summary>
public static class NotificationSetup
{
    private const string Gmail = "smtp.gmail.com";

    /// <summary>
    /// requireSmtp: el job siempre envía; el API, solo con Notifications__Enabled=true.
    /// </summary>
    public static NotificationOptions AddNotificationDelivery(this IServiceCollection services,
        IConfiguration configuration, bool requireSmtp)
    {
        var emailSection = configuration.GetSection(EmailOptions.SectionName);
        var notificationSection = configuration.GetSection(NotificationOptions.SectionName);
        var email = emailSection.Get<EmailOptions>() ?? new EmailOptions();
        var notifications = notificationSection.Get<NotificationOptions>() ?? new NotificationOptions();

        Validate(email, notifications, requireSmtp || notifications.Enabled);

        services.Configure<EmailOptions>(emailSection);
        services.Configure<NotificationOptions>(notificationSection);
        // AppointmentService lo usa siempre; sin worker, despertarlo no hace nada
        services.AddSingleton<NotificationSignal>();
        services.AddScoped<IEmailSender, MailKitEmailSender>();
        services.AddScoped<NotificationDispatcher>();

        return notifications;
    }

    public static void Validate(EmailOptions email, NotificationOptions notifications, bool requireSmtp)
    {
        if (notifications.ReminderHoursBefore <= 0)
            throw Invalid("Notifications__ReminderHoursBefore debe ser mayor que cero.");
        if (notifications.PollIntervalSeconds <= 0)
            throw Invalid("Notifications__PollIntervalSeconds debe ser mayor que cero.");
        if (notifications.BatchSize is < 1 or > 500)
            throw Invalid("Notifications__BatchSize debe estar entre 1 y 500.");
        if (notifications.MaxRetries is < 0 or > 10)
            throw Invalid("Notifications__MaxRetries debe estar entre 0 y 10.");
        if (notifications.JobMaxSeconds <= 0)
            throw Invalid("Notifications__JobMaxSeconds debe ser mayor que cero.");
        if (string.IsNullOrWhiteSpace(notifications.ClinicName))
            throw Invalid("Falta el nombre de la clínica. Defina Notifications__ClinicName.");

        if (!requireSmtp)
            return;

        if (string.IsNullOrWhiteSpace(email.Host))
            throw Invalid("Falta el servidor de correo. Defina Email__Host.");
        if (email.Port is < 1 or > 65535)
            throw Invalid("Email__Port no es un puerto válido.");
        if (email.TimeoutSeconds <= 0)
            throw Invalid("Email__TimeoutSeconds debe ser mayor que cero.");
        if (string.IsNullOrWhiteSpace(email.FromAddress))
            throw Invalid("Falta el remitente. Defina Email__FromAddress.");
        if (!NotificationDispatchRules.IsValidAddress(email.FromAddress))
            throw Invalid("Email__FromAddress no es un correo válido.");
        if (!string.IsNullOrWhiteSpace(email.RedirectAllTo) &&
            !NotificationDispatchRules.IsValidAddress(email.RedirectAllTo))
            throw Invalid("Email__RedirectAllTo no es un correo válido.");

        if (string.IsNullOrEmpty(email.Username))
            return;

        if (string.IsNullOrEmpty(email.Password))
            throw Invalid("Falta la contraseña del correo. Defina Email__Password.");
        // Gmail reemplaza el remitente por la cuenta autenticada
        if (email.Host.Trim().Equals(Gmail, StringComparison.OrdinalIgnoreCase) &&
            !email.FromAddress.Equals(email.Username, StringComparison.OrdinalIgnoreCase))
            throw Invalid("Con Gmail, Email__FromAddress debe ser la misma cuenta que Email__Username.");
    }

    private static InvalidOperationException Invalid(string message) => new(message);
}
