namespace clinica_dental_api_cloud.Data.Entities;

public class PatientInvitation
{
    public long IdInvitation { get; set; }
    public long IdPatient { get; set; }
    public string TokenHash { get; set; } = null!;
    public long CreatedByUser { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? UsedAt { get; set; }
    public DateTime? RevokedAt { get; set; }
}
