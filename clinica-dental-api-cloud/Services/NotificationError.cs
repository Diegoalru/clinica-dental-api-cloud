namespace clinica_dental_api_cloud.Services;

/// <summary>
/// Codes saved in notifications.last_error (notifications_last_error_check). They never contain addresses or server
/// responses, so the UI can show them and the logs can print them.
/// </summary>
public static class NotificationError
{
    /// <summary>The patient has no email.</summary>
    public const string NoRecipient = "NO_RECIPIENT";

    /// <summary>The patient's email is not a valid address.</summary>
    public const string InvalidRecipient = "INVALID_RECIPIENT";

    /// <summary>A reserved test domain (.example, .test...): demo data, never sent to a real server.</summary>
    public const string ReservedDomain = "RESERVED_DOMAIN";

    /// <summary>The server rejected the recipient for good (5xx).</summary>
    public const string RecipientRejected = "RECIPIENT_REJECTED";

    /// <summary>The server rejected the message for good (5xx).</summary>
    public const string MessageRejected = "MESSAGE_REJECTED";

    /// <summary>A transient server or connection error.</summary>
    public const string SmtpError = "SMTP_ERROR";

    /// <summary>The server did not answer in time.</summary>
    public const string Timeout = "TIMEOUT";
}
