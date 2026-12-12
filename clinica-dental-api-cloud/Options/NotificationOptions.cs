namespace clinica_dental_api_cloud.Options;

/// <summary>
/// "Notifications" section of the configuration: when the appointment emails are scheduled and how they are sent.
/// </summary>
public class NotificationOptions
{
    public const string SectionName = "Notifications";

    /// <summary>
    /// Runs the sender inside the API, right after each appointment change and every PollIntervalSeconds.
    /// Off by default: without SMTP settings the rows wait in PENDING.
    /// </summary>
    public bool Enabled { get; set; }

    public int PollIntervalSeconds { get; set; } = 60;
    public int BatchSize { get; set; } = 20;

    /// <summary>Retries after a transient failure (1, 5 and 15 minutes later); then the row is FAILED.</summary>
    public int MaxRetries { get; set; } = 3;

    public int ReminderHoursBefore { get; set; } = 24;

    /// <summary>The longest a single run may take (the scheduled job and each pass of the worker).</summary>
    public int JobMaxSeconds { get; set; } = 180;

    public string ClinicName { get; set; } = "Clínica Dental";
    public string? ClinicPhone { get; set; } = "2222-0000";
}
