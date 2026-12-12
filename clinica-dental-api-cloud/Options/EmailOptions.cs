namespace clinica_dental_api_cloud.Options;

/// <summary>
/// "Email" section of the configuration: the SMTP server that sends the appointment emails (Gmail in production,
/// the local Mailpit of Supabase in development). Password is a secret: Email__Password, never in the repository.
/// </summary>
public class EmailOptions
{
    public const string SectionName = "Email";

    public string Host { get; set; } = string.Empty;
    public int Port { get; set; } = 587;
    public EmailSecurity Security { get; set; } = EmailSecurity.StartTls;

    /// <summary>Empty when the server does not ask for credentials (Mailpit).</summary>
    public string Username { get; set; } = string.Empty;

    public string Password { get; set; } = string.Empty;
    public string FromAddress { get; set; } = string.Empty;
    public string FromName { get; set; } = "Clínica Dental";
    public int TimeoutSeconds { get; set; } = 15;

    /// <summary>
    /// Sends to reserved test domains (.example, .test...). Only for a local mail catcher such as Mailpit: a real
    /// server would bounce them back to the clinic's mailbox.
    /// </summary>
    public bool AllowReservedDomains { get; set; }

    /// <summary>For demos and tests: every email goes to this address instead of the patient's.</summary>
    public string? RedirectAllTo { get; set; }
}

public enum EmailSecurity
{
    /// <summary>Plain connection upgraded with STARTTLS (Gmail on port 587).</summary>
    StartTls,

    /// <summary>TLS from the start (port 465).</summary>
    SslOnConnect,

    /// <summary>No encryption: only for a local mail catcher.</summary>
    None
}
