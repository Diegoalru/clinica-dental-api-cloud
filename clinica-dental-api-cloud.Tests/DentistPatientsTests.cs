using System.Text.Json;
using clinica_dental_api_cloud.DTOs.Patients;
using clinica_dental_api_cloud.Services;

namespace clinica_dental_api_cloud.Tests;

/// <summary>
/// GET /dentists/me/patients: el patrón de la búsqueda por identificación y la forma del JSON que usa "Mis pacientes".
/// </summary>
public class DentistPatientsTests
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new ClinicDateTimeJsonConverter() }
    };

    [Theory]
    [InlineData("9-0001-0001", "%900010001%")]
    [InlineData("900010001", "%900010001%")]
    [InlineData(" 0001-0001 ", "%00010001%")]
    [InlineData("AB_1%", @"%AB\_1\%%")]
    public void BusquedaPorIdentificacion_IgnoraGuionesYEscapaComodines(string text, string expected)
    {
        Assert.Equal(expected, LikePatterns.IdentificationContains(text));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    [InlineData("-")]   // sin los guiones no queda nada: "%%" encontraría a todos
    [InlineData(" -- ")]
    public void BusquedaPorIdentificacion_SinNadaQueBuscar_EsNull(string? text)
    {
        Assert.Null(LikePatterns.IdentificationContains(text));
    }

    [Fact]
    public void LasCitasDelPaciente_SalenEnHoraDeCostaRica()
    {
        var startsAt = new DateTime(2026, 11, 21, 2, 30, 0, DateTimeKind.Utc);
        var patient = new DentistPatientResponse(1, "Sofía Castro", "9-0001-0001", null, 1,
            new PatientVisitResponse(11, startsAt, "Limpieza dental", AppointmentStatus.Completed), null);

        using var json = JsonDocument.Parse(JsonSerializer.Serialize(patient, Options));
        var root = json.RootElement;

        Assert.Equal("2026-11-20T20:30:00-06:00", root.GetProperty("lastVisit").GetProperty("startsAt").GetString());
        Assert.Equal(11, root.GetProperty("lastVisit").GetProperty("appointmentId").GetInt64());
        // Sin próxima cita la propiedad va en null, no se omite
        Assert.Equal(JsonValueKind.Null, root.GetProperty("nextAppointment").ValueKind);
    }
}
