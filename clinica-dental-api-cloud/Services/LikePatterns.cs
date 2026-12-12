namespace clinica_dental_api_cloud.Services;

/// <summary>
/// Patrones para buscar texto con LIKE / ILIKE. % y _ son comodines de LIKE: se escapan para buscarlos como texto.
/// </summary>
public static class LikePatterns
{
    /// <summary>
    /// Carácter de escape que hay que pasar a EF.Functions.ILike junto con el patrón.
    /// </summary>
    public const string EscapeCharacter = @"\";

    /// <summary>
    /// "%texto%" con los comodines escapados, o null si no hay texto que buscar.
    /// </summary>
    public static string? Contains(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;

        var escaped = text.Trim().Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_");
        return $"%{escaped}%";
    }

    /// <summary>
    /// Como Contains, pero sin guiones, para comparar con la identificación también sin guiones: 900010001, 90001 y
    /// 9-0001-0001 encuentran a la misma persona (ver IdentificationFormat).
    /// </summary>
    public static string? IdentificationContains(string? text) => Contains(text?.Replace("-", ""));
}
