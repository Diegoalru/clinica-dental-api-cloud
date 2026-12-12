namespace clinica_dental_api_cloud.Errors;

/// <summary>
/// Expected error that ApiExceptionHandler turns into a ProblemDetails response with its status code.
/// </summary>
public class ApiException(int statusCode, string title) : Exception(title)
{
    public int StatusCode { get; } = statusCode;

    /// <summary>
    /// Datos extra para la respuesta, además del título (por ejemplo, las citas que chocan con un bloqueo).
    /// Salen con el nombre de la clave, al mismo nivel que title y status.
    /// </summary>
    public IReadOnlyDictionary<string, object?> Extensions { get; init; } = new Dictionary<string, object?>();

    public static ApiException BadRequest(string title) => new(StatusCodes.Status400BadRequest, title);
    public static ApiException Forbidden(string title) => new(StatusCodes.Status403Forbidden, title);
    public static ApiException NotFound(string title) => new(StatusCodes.Status404NotFound, title);
    public static ApiException Conflict(string title) => new(StatusCodes.Status409Conflict, title);

    public static ApiException Conflict(string title, string extensionName, object? extensionValue) =>
        new(StatusCodes.Status409Conflict, title)
        {
            Extensions = new Dictionary<string, object?> { [extensionName] = extensionValue }
        };
}
