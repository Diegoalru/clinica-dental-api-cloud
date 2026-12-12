namespace clinica_dental_api_cloud.DTOs.Auth;

/// <summary>El token se devuelve una sola vez para que recepción copie el enlace.</summary>
public record PatientInvitationResponse(string Token, DateTime ExpiresAt);
