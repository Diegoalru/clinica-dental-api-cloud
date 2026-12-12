using System.ComponentModel.DataAnnotations;
using clinica_dental_api_cloud.DTOs.Catalog;
using clinica_dental_api_cloud.Services;

namespace clinica_dental_api_cloud.Tests;

/// <summary>
/// Validación de POST y PUT /services y de POST /specialties: lo que [ApiController] convierte en 400 antes de
/// llegar al servicio.
/// </summary>
public class CatalogRequestValidationTests
{
    // Atributos y Validate, como lo hace [ApiController]
    private static List<ValidationResult> Validate(object request)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(request, new ValidationContext(request), results, validateAllProperties: true);
        return results;
    }

    private static SaveServiceRequest ValidService() => new()
    {
        Name = "Limpieza dental",
        Description = "Profilaxis y remoción de sarro",
        DurationMinutes = 30,
        Price = 25_000m,
        Status = RecordStatus.Active
    };

    [Fact]
    public void Servicio_Completo_EsValido()
    {
        Assert.Empty(Validate(ValidService()));
    }

    [Fact]
    public void Servicio_SinDescripcion_EsValido()
    {
        var request = ValidService();
        request.Description = null;

        Assert.Empty(Validate(request));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Servicio_SinNombre_DaError(string name)
    {
        var request = ValidService();
        request.Name = name;

        var error = Assert.Single(Validate(request));
        Assert.Equal("El nombre es obligatorio.", error.ErrorMessage);
        Assert.Equal([nameof(SaveServiceRequest.Name)], error.MemberNames);
    }

    [Theory]
    [InlineData(120, 500, true)]
    [InlineData(121, 500, false)]
    [InlineData(120, 501, false)]
    public void Servicio_LargoDeLosTextos(int nameLength, int descriptionLength, bool valid)
    {
        var request = ValidService();
        request.Name = new string('a', nameLength);
        request.Description = new string('b', descriptionLength);

        Assert.Equal(valid, Validate(request).Count == 0);
    }

    [Theory]
    [InlineData(5, true)]
    [InlineData(480, true)]
    [InlineData(4, false)]
    [InlineData(0, false)]
    [InlineData(-30, false)]
    [InlineData(481, false)]
    [InlineData(40_000, false)] // no cabe en smallint
    public void Servicio_Duracion_Entre5Y480(int minutes, bool valid)
    {
        var request = ValidService();
        request.DurationMinutes = minutes;

        Assert.Equal(valid, Validate(request).Count == 0);
    }

    // decimal no se puede usar en InlineData
    public static TheoryData<decimal, bool> Prices => new()
    {
        { 0m, true },
        { 25_000.50m, true },
        { 25_000.500m, true },
        { 99_999_999.99m, true },
        { 100_000_000m, false },
        { -1m, false },
        { 25_000.555m, false }
    };

    [Theory]
    [MemberData(nameof(Prices))]
    public void Servicio_Precio_CabeEnLaColumna(decimal price, bool valid)
    {
        var request = ValidService();
        request.Price = price;

        var errors = Validate(request);

        Assert.Equal(valid, errors.Count == 0);
        Assert.All(errors, error => Assert.Equal([nameof(SaveServiceRequest.Price)], error.MemberNames));
    }

    [Fact]
    public void Servicio_SinDuracionNiPrecio_DaUnErrorPorCampo()
    {
        var request = ValidService();
        request.DurationMinutes = null;
        request.Price = null;

        var fields = Validate(request).SelectMany(error => error.MemberNames).Order();

        Assert.Equal([nameof(SaveServiceRequest.DurationMinutes), nameof(SaveServiceRequest.Price)], fields);
    }

    [Theory]
    [InlineData(RecordStatus.Active, true)]
    [InlineData(RecordStatus.Inactive, true)]
    [InlineData("active", false)]
    [InlineData("BLOCKED", false)]
    [InlineData("", false)]
    public void Servicio_EstadoSoloActiveOInactive(string status, bool valid)
    {
        var request = ValidService();
        request.Status = status;

        Assert.Equal(valid, Validate(request).Count == 0);
    }

    [Theory]
    [InlineData("Ortodoncia", null, true)]
    [InlineData("", null, false)]
    [InlineData("  ", "Alineación dental", false)]
    public void Especialidad_NombreObligatorio(string name, string? description, bool valid)
    {
        var request = new CreateSpecialtyRequest { Name = name, Description = description };

        Assert.Equal(valid, Validate(request).Count == 0);
    }

    [Theory]
    [InlineData(100, 300, true)]
    [InlineData(101, 300, false)]
    [InlineData(100, 301, false)]
    public void Especialidad_LargoDeLosTextos(int nameLength, int descriptionLength, bool valid)
    {
        var request = new CreateSpecialtyRequest
        {
            Name = new string('a', nameLength),
            Description = new string('b', descriptionLength)
        };

        Assert.Equal(valid, Validate(request).Count == 0);
    }
}
