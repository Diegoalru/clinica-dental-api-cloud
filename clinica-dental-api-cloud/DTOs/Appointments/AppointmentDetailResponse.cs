namespace clinica_dental_api_cloud.DTOs.Appointments;

/// <summary>
/// GET /appointments/{id}: los datos de AppointmentResponse más el contacto del paciente, la bitácora y las
/// notificaciones. Las fechas salen en hora de Costa Rica con su desfase.
/// </summary>
public record AppointmentDetailResponse(
    long Id,
    long PatientId,
    string PatientName,
    string PatientIdentification,
    string? PatientPhone,
    string? PatientEmail,
    DateOnly? PatientBirthDate,
    string? PatientEmergencyContact,
    long DentistId,
    string DentistName,
    long ServiceId,
    string ServiceName,
    DateTime StartsAt,
    DateTime EndsAt,
    string Status,
    decimal PriceSnapshot,
    DateTime CreatedAt,
    IReadOnlyList<AppointmentLogResponse> Logs,
    IReadOnlyList<NotificationResponse> Notifications);

/// <summary>
/// Un cambio de estado. ChangedBy es el nombre de quien lo hizo.
/// </summary>
public record AppointmentLogResponse(
    long Id,
    string? PreviousStatus,
    string NewStatus,
    DateTime ChangedAt,
    string ChangedBy,
    string? Remarks);

/// <summary>
/// Un correo al paciente. Status: PENDING (programado, o esperando un reintento si LastError tiene valor), SENT
/// (el servidor de correo lo aceptó), FAILED (no se enviará) o CANCELLED (ya no correspondía). ScheduledFor es la
/// hora del envío o del próximo reintento. PreviousStartsAt: la confirmación de una reprogramación, con el horario
/// anterior. LastError: NO_RECIPIENT, INVALID_RECIPIENT, RESERVED_DOMAIN, RECIPIENT_REJECTED, MESSAGE_REJECTED,
/// SMTP_ERROR o TIMEOUT.
/// </summary>
public record NotificationResponse(
    long Id,
    string Type,
    string Channel,
    string Recipient,
    string Status,
    short RetryCount,
    DateTime ScheduledFor,
    DateTime? SentAt,
    DateTime? LastAttemptAt,
    string? LastError,
    DateTime? PreviousStartsAt);
