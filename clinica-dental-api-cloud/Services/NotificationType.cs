namespace clinica_dental_api_cloud.Services;

/// <summary>
/// Notification types allowed by the notifications_type_check constraint. A rescheduled appointment gets a new
/// CONFIRMATION with previous_starts_at set; there is no separate type.
/// </summary>
public static class NotificationType
{
    public const string Confirmation = "CONFIRMATION";
    public const string Reminder = "REMINDER";
    public const string Cancellation = "CANCELLATION";

    /// <summary>notifications_channel_check: email is the only channel.</summary>
    public const string EmailChannel = "EMAIL";
}
