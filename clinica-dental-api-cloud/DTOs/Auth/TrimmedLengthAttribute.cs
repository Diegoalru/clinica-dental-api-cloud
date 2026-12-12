using System.ComponentModel.DataAnnotations;

namespace clinica_dental_api_cloud.DTOs.Auth;

/// <summary>
///     Como [StringLength], pero sin contar los espacios de los extremos: el servicio los quita antes de guardar, así
///     que "  z" no cumple un mínimo de 3 caracteres.
/// </summary>
public sealed class TrimmedLengthAttribute(int maximumLength) : StringLengthAttribute(maximumLength)
{
    public override bool IsValid(object? value) => base.IsValid(value is string text ? text.Trim() : value);
}
