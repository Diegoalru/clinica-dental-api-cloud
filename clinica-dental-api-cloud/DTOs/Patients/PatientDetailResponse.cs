namespace clinica_dental_api_cloud.DTOs.Patients;

/// <summary>Ficha completa para el personal; UserId indica si tiene cuenta del portal.</summary>
public record PatientDetailResponse(
    long Id,
    long? UserId,
    string FullName,
    string Identification,
    DateOnly? BirthDate,
    string? Phone,
    string? Email,
    string? EmergencyContact,
    DateTime? DataConsentAt,
    string Status);
