namespace clinica_dental_api_cloud.Services;

/// <summary>
/// Notification status values allowed by the notifications_status_check constraint. A transient failure keeps the
/// row PENDING with the next attempt in scheduled_for; FAILED is final.
/// </summary>
public static class NotificationStatus
{
    public const string Pending = "PENDING";
    public const string Sent = "SENT";
    public const string Failed = "FAILED";
    public const string Cancelled = "CANCELLED";
}
