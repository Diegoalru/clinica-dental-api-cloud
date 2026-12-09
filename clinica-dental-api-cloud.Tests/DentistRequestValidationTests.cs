using System.ComponentModel.DataAnnotations;
using clinica_dental_api_cloud.DTOs.Dentists;
using clinica_dental_api_cloud.Services;

namespace clinica_dental_api_cloud.Tests;

/// <summary>
/// Validación de las solicitudes de /dentists: lo que [ApiController] convierte en 400 antes de llegar al servicio.
/// </summary>
public class DentistRequestValidationTests
{
    // Atributos y Validate, como lo hace [ApiController]. Validator no entra en las listas: los tramos se validan aparte
    private static List<ValidationResult> Validate(object request)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(request, new ValidationContext(request), results, validateAllProperties: true);
        return results;
    }

    private static SchedulePeriodRequest Period(int? day, string start, string end) =>
        new() { DayOfWeek = day, StartTime = start, EndTime = end };

    private static SetDentistSchedulesRequest Schedule(params SchedulePeriodRequest[] periods) =>
        new() { Schedules = [.. periods] };

    [Theory]
    [InlineData("COL-9001", true)]
    [InlineData("123456789012345678901234567890", true)]   // 30
    [InlineData("1234567890123456789012345678901", false)] // 31
    [InlineData("", false)]
    [InlineData("   ", false)]
    public void Perfil_NumeroDeColegiado(string licenseNumber, bool valid)
    {
        var request = new UpdateDentistRequest { SpecialtyId = 1, LicenseNumber = licenseNumber };

        Assert.Equal(valid, Validate(request).Count == 0);
    }

    [Fact]
    public void Perfil_SinEspecialidad_DaError()
    {
        var error = Assert.Single(Validate(new UpdateDentistRequest { LicenseNumber = "COL-1" }));

        Assert.Equal([nameof(UpdateDentistRequest.SpecialtyId)], error.MemberNames);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(32_767, true)]
    [InlineData(0, false)]
    [InlineData(99_999, false)] // no cabe en smallint
    public void Perfil_EspecialidadDentroDelRangoDeLaColumna(int specialtyId, bool valid)
    {
        var request = new UpdateDentistRequest { SpecialtyId = specialtyId, LicenseNumber = "COL-1" };

        Assert.Equal(valid, Validate(request).Count == 0);
    }

    [Theory]
    [InlineData(RecordStatus.Active, true)]
    [InlineData(RecordStatus.Inactive, true)]
    [InlineData("active", false)]
    [InlineData("", false)]
    public void Estado_SoloActiveOInactive(string status, bool valid)
    {
        Assert.Equal(valid, Validate(new UpdateDentistStatusRequest { Status = status }).Count == 0);
    }

    [Fact]
    public void Servicios_VaciaEsValida_PeroNoPuedeFaltar()
    {
        Assert.Empty(Validate(new SetDentistServicesRequest { ServiceIds = [] }));
        Assert.Single(Validate(new SetDentistServicesRequest()));
    }

    [Theory]
    [InlineData(1, "08:00", "12:00", true)]
    [InlineData(7, "00:00", "23:59", true)]
    [InlineData(0, "08:00", "12:00", false)]
    [InlineData(8, "08:00", "12:00", false)]
    [InlineData(null, "08:00", "12:00", false)]
    [InlineData(1, "8:00", "12:00", false)]
    [InlineData(1, "08:00:00", "12:00", false)]
    [InlineData(1, "08:00", "24:00", false)]
    [InlineData(1, "08:60", "12:00", false)]
    [InlineData(1, "", "12:00", false)]
    [InlineData(1, "08:00", "", false)]
    [InlineData(1, "12:00", "12:00", false)]
    [InlineData(1, "12:00", "08:00", false)]
    public void Tramo_DiaYHoras(int? day, string start, string end, bool valid)
    {
        Assert.Equal(valid, Validate(Period(day, start, end)).Count == 0);
    }

    [Fact]
    public void Horario_VacioEsValido_PeroNoPuedeFaltar()
    {
        Assert.Empty(Validate(Schedule()));
        Assert.Single(Validate(new SetDentistSchedulesRequest()));
    }

    [Fact]
    public void Horario_ConTramosTraslapados_DaError()
    {
        var error = Assert.Single(Validate(Schedule(Period(1, "08:00", "12:00"), Period(1, "11:00", "15:00"))));

        Assert.Equal("Hay tramos que se traslapan el mismo día.", error.ErrorMessage);
    }

    [Fact]
    public void Horario_ConUnTramoNull_DaErrorYNoUnaExcepcion()
    {
        Assert.Single(Validate(Schedule(Period(1, "08:00", "12:00"), null!)));
    }

    [Fact]
    public void Horario_ToPeriods_PasaLosTramos()
    {
        var periods = Schedule(Period(1, "08:00", "12:00"), Period(3, "13:15", "17:30")).ToPeriods();

        Assert.Equal(
        [
            new SchedulePeriod(1, new TimeOnly(8, 0), new TimeOnly(12, 0)),
            new SchedulePeriod(3, new TimeOnly(13, 15), new TimeOnly(17, 30))
        ], periods);
    }

    [Fact]
    public void Bloqueo_Futuro_EsValido()
    {
        var start = DateTime.UtcNow.AddDays(1);

        Assert.Empty(Validate(new CreateDentistBlockRequest { StartsAt = start, EndsAt = start.AddHours(2) }));
    }

    [Fact]
    public void Bloqueo_QueYaEmpezoPeroNoTermina_EsValido()
    {
        var now = DateTime.UtcNow;

        Assert.Empty(Validate(new CreateDentistBlockRequest { StartsAt = now.AddHours(-1), EndsAt = now.AddHours(1) }));
    }

    [Fact]
    public void Bloqueo_ConFechasInvalidas_DaError()
    {
        var now = DateTime.UtcNow;

        Assert.Equal(2, Validate(new CreateDentistBlockRequest()).Count);

        var empty = Assert.Single(Validate(new CreateDentistBlockRequest
            { StartsAt = now.AddDays(1), EndsAt = now.AddDays(1) }));
        Assert.Equal("El fin debe ser posterior al inicio.", empty.ErrorMessage);

        var past = Assert.Single(Validate(new CreateDentistBlockRequest
            { StartsAt = now.AddDays(-2), EndsAt = now.AddDays(-1) }));
        Assert.Equal([nameof(CreateDentistBlockRequest.EndsAt)], past.MemberNames);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public void Bloqueo_DuraUnAnioComoMaximo(int extraMinutes, bool valid)
    {
        var start = DateTime.UtcNow.AddDays(1);
        var errors = Validate(new CreateDentistBlockRequest
        {
            StartsAt = start,
            EndsAt = start.AddDays(CreateDentistBlockRequest.MaxDurationDays).AddMinutes(extraMinutes)
        });

        Assert.Equal(valid, errors.Count == 0);
    }

    [Theory]
    [InlineData(2206)] // 2026 mal escrito
    [InlineData(9999)]
    public void Bloqueo_ConElAnioDeFinEquivocado_DaErrorEnElFin(int year)
    {
        var error = Assert.Single(Validate(new CreateDentistBlockRequest
            { StartsAt = DateTime.UtcNow.AddDays(1), EndsAt = new DateTime(year, 12, 31, 23, 59, 59) }));

        Assert.Equal("El bloqueo no puede durar más de 366 días.", error.ErrorMessage);
        Assert.Equal([nameof(CreateDentistBlockRequest.EndsAt)], error.MemberNames);
    }

    [Theory]
    [InlineData(255, true)]
    [InlineData(256, false)]
    public void Bloqueo_LargoDelMotivo(int length, bool valid)
    {
        var start = DateTime.UtcNow.AddDays(1);
        var request = new CreateDentistBlockRequest
        {
            StartsAt = start,
            EndsAt = start.AddHours(1),
            Reason = new string('a', length)
        };

        Assert.Equal(valid, Validate(request).Count == 0);
    }
}
