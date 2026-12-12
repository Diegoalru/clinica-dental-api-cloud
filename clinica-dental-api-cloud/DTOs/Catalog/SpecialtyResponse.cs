namespace clinica_dental_api_cloud.DTOs.Catalog;

/// <summary>
/// DentistCount: odontólogos activos (ficha y cuenta) con esa especialidad.
/// </summary>
public record SpecialtyResponse(short Id, string Name, string? Description, int DentistCount);
