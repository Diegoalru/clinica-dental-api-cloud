using System.ComponentModel.DataAnnotations;
using clinica_dental_api_cloud.DTOs.Reports;
using clinica_dental_api_cloud.Services;
using static clinica_dental_api_cloud.Services.AppointmentStatus;

namespace clinica_dental_api_cloud.Tests;

/// <summary>
/// Reporte de citas: cubetas por semana o mes en días de Costa Rica, período anterior, totales por estado y
/// desgloses. También las validaciones del período y del estado.
/// </summary>
public class AppointmentReportBuilderTests
{
    private static readonly DateOnly October1 = new(2026, 10, 1);     // jueves
    private static readonly DateOnly October31 = new(2026, 10, 31);

    private static readonly Dictionary<long, string> NoNames = [];

    // Una cita a la hora de Costa Rica indicada (UTC-6), en UTC como la devuelve la base
    private static ReportAppointmentRow At(int month, int day, int hour, string status, long dentistId = 1,
        long serviceId = 1, int minute = 0)
    {
        var utc = new DateTime(2026, month, day, hour, minute, 0, DateTimeKind.Utc).AddHours(6);
        return new ReportAppointmentRow(utc, status, dentistId, serviceId);
    }

    private static AppointmentReportResponse October(IEnumerable<ReportAppointmentRow> rows,
        Dictionary<long, string>? dentistNames = null, int previousTotal = 0)
    {
        return AppointmentReportBuilder.Build(October1, October31, rows, dentistNames ?? NoNames, NoNames,
            previousTotal);
    }

    [Fact]
    public void Octubre2026_SeAgrupaPorSemana_RecortandoLosExtremos()
    {
        var buckets = AppointmentReportBuilder.Buckets(October1, October31);

        Assert.Equal(AppointmentReportBuilder.Week, AppointmentReportBuilder.Granularity(October1, October31));
        Assert.Equal(
        [
            (new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 4)),     // de jueves a domingo
            (new DateOnly(2026, 10, 5), new DateOnly(2026, 10, 11)),
            (new DateOnly(2026, 10, 12), new DateOnly(2026, 10, 18)),
            (new DateOnly(2026, 10, 19), new DateOnly(2026, 10, 25)),
            (new DateOnly(2026, 10, 26), new DateOnly(2026, 10, 31)),   // de lunes a sábado
        ], buckets);
    }

    [Theory]
    [InlineData(92, AppointmentReportBuilder.Week)]
    [InlineData(93, AppointmentReportBuilder.Month)]
    [InlineData(1, AppointmentReportBuilder.Week)]
    [InlineData(366, AppointmentReportBuilder.Month)]
    public void Granularidad_DependeDeLaDuracion(int days, string expected)
    {
        var from = new DateOnly(2026, 1, 1);

        Assert.Equal(expected, AppointmentReportBuilder.Granularity(from, from.AddDays(days - 1)));
    }

    [Fact]
    public void PeriodoDeMasDe92Dias_SeAgrupaPorMes()
    {
        var buckets = AppointmentReportBuilder.Buckets(new DateOnly(2026, 1, 15), new DateOnly(2026, 6, 10));

        Assert.Equal(6, buckets.Count);
        Assert.Equal((new DateOnly(2026, 1, 15), new DateOnly(2026, 1, 31)), buckets[0]);
        Assert.Equal((new DateOnly(2026, 2, 1), new DateOnly(2026, 2, 28)), buckets[1]);
        Assert.Equal((new DateOnly(2026, 6, 1), new DateOnly(2026, 6, 10)), buckets[5]);
    }

    [Fact]
    public void PeriodoAnterior_TieneLaMismaDuracion()
    {
        var (from, to) = AppointmentReportBuilder.PreviousPeriod(October1, October31);

        Assert.Equal(new DateOnly(2026, 8, 31), from);
        Assert.Equal(new DateOnly(2026, 9, 30), to);
    }

    [Fact]
    public void PeriodoAnteriorDeUnDia_EsElDiaAnterior()
    {
        var day = new DateOnly(2026, 11, 20);

        Assert.Equal((new DateOnly(2026, 11, 19), new DateOnly(2026, 11, 19)),
            AppointmentReportBuilder.PreviousPeriod(day, day));
    }

    [Fact]
    public void CitaALas2330DeCostaRica_CuentaEnElDiaLocal()
    {
        // Domingo 4 de octubre 23:30 en Costa Rica = lunes 5 de octubre 05:30 UTC
        var report = October([At(10, 4, 23, Completed, minute: 30)]);

        Assert.Equal(1, report.Series[0].Counts.Completed);
        Assert.Equal(0, report.Series[1].Counts.Total);
    }

    [Fact]
    public void Totales_SumanLosSeisEstados()
    {
        var report = October(
        [
            At(10, 1, 8, Pending),
            At(10, 2, 8, Confirmed),
            At(10, 6, 8, InProgress),
            At(10, 13, 8, Completed),
            At(10, 13, 9, Completed),
            At(10, 20, 8, Cancelled),
            At(10, 31, 16, NoShow),
        ], previousTotal: 4);

        Assert.Equal(new ReportStatusCounts(7, 1, 1, 1, 2, 1, 1), report.Totals);
        Assert.Equal(report.Totals.Total, report.Series.Sum(bucket => bucket.Counts.Total));
        Assert.Equal(2, report.Series[0].Counts.Total);
        Assert.Equal(2, report.Series[2].Counts.Completed);
        Assert.Equal(1, report.Series[4].Counts.NoShow);
        Assert.Equal(4, report.PreviousTotal);
        Assert.Equal(AppointmentReportBuilder.Week, report.Granularity);
    }

    [Fact]
    public void PorOdontologo_OrdenaPorTotalYNombre()
    {
        var names = new Dictionary<long, string>
        {
            [1] = "Dr. Luis Rojas",
            [2] = "Dra. Marta Vega",
            [3] = "Dra. Ana Mora",
        };

        var report = October(
        [
            At(10, 5, 8, Completed, dentistId: 1),
            At(10, 5, 8, Completed, dentistId: 2),
            At(10, 6, 8, Cancelled, dentistId: 2),
            At(10, 5, 9, Pending, dentistId: 3),
            At(10, 6, 9, NoShow, dentistId: 3),
        ], names);

        Assert.Equal([3L, 2L, 1L], report.ByDentist.Select(row => row.DentistId));
        Assert.Equal("Dra. Ana Mora", report.ByDentist[0].Name);
        Assert.Equal(new ReportStatusCounts(2, 1, 0, 0, 0, 0, 1), report.ByDentist[0].Counts);
    }

    [Fact]
    public void PorServicio_AgrupaYSinNombreUsaElId()
    {
        var report = October(
        [
            At(10, 5, 8, Completed, serviceId: 7),
            At(10, 6, 8, Completed, serviceId: 7),
            At(10, 7, 8, Completed, serviceId: 9),
        ]);

        Assert.Equal(2, report.ByService.Count);
        Assert.Equal(7, report.ByService[0].ServiceId);
        Assert.Equal(2, report.ByService[0].Counts.Total);
        Assert.Equal("Servicio 7", report.ByService[0].Name);
    }

    [Fact]
    public void SinCitas_DevuelveCubetasEnCero()
    {
        var report = October([]);

        Assert.Equal(5, report.Series.Count);
        Assert.All(report.Series, bucket => Assert.Equal(0, bucket.Counts.Total));
        Assert.Equal(0, report.Totals.Total);
        Assert.Empty(report.ByDentist);
        Assert.Empty(report.ByService);
    }

    [Fact]
    public void CitaFueraDelPeriodo_NoSeCuenta()
    {
        var report = October([At(11, 1, 8, Completed)]);

        Assert.Equal(0, report.Totals.Total);
        Assert.Empty(report.ByDentist);
    }

    private static List<ValidationResult> Validate(AppointmentReportQuery query) =>
        query.Validate(new ValidationContext(query)).ToList();

    [Fact]
    public void Query_FinAntesDeInicio_DaError()
    {
        var errors = Validate(new AppointmentReportQuery { From = October31, To = October1 });

        var error = Assert.Single(errors);
        Assert.Equal("La fecha final no puede ser anterior a la inicial.", error.ErrorMessage);
        Assert.Equal([nameof(AppointmentReportQuery.To)], error.MemberNames);
    }

    [Theory]
    [InlineData(366, true)]
    [InlineData(367, false)]
    public void Query_PeriodoDeHasta366Dias(int days, bool valid)
    {
        var from = new DateOnly(2026, 1, 1);

        var errors = Validate(new AppointmentReportQuery { From = from, To = from.AddDays(days - 1) });

        Assert.Equal(valid, errors.Count == 0);
    }

    [Theory]
    [InlineData("2000-01-01", "2000-12-31")]
    [InlineData("2100-01-01", "2100-12-31")]
    public void Query_AniosDelLimite_SonValidos_YElPeriodoAnteriorSeCalcula(string from, string to)
    {
        var query = new AppointmentReportQuery { From = DateOnly.Parse(from), To = DateOnly.Parse(to) };

        Assert.Empty(Validate(query));
        Assert.Equal(query.From.Value.AddDays(-1),
            AppointmentReportBuilder.PreviousPeriod(query.From.Value, query.To.Value).To);
    }

    [Theory]
    [InlineData("0001-01-01", "0001-01-31", nameof(AppointmentReportQuery.From), nameof(AppointmentReportQuery.To))]
    [InlineData("9999-12-01", "9999-12-31", nameof(AppointmentReportQuery.From), nameof(AppointmentReportQuery.To))]
    [InlineData("1999-12-31", "2000-01-31", nameof(AppointmentReportQuery.From))]
    [InlineData("2100-12-31", "2101-01-01", nameof(AppointmentReportQuery.To))]
    public void Query_AnioFueraDeRango_DaErrorEnCadaFecha(string from, string to, params string[] fields)
    {
        var errors = Validate(new AppointmentReportQuery { From = DateOnly.Parse(from), To = DateOnly.Parse(to) });

        Assert.Equal(fields, errors.SelectMany(error => error.MemberNames));
        Assert.All(errors, error => Assert.Equal("El año debe estar entre 2000 y 2100.", error.ErrorMessage));
    }

    [Theory]
    [InlineData("FOO", false)]
    [InlineData(" completed ", true)]   // se normaliza
    [InlineData("", true)]              // sin filtro
    [InlineData(null, true)]
    public void Query_Estado(string? status, bool valid)
    {
        var query = new AppointmentReportQuery { From = October1, To = October31, Status = status };

        var errors = Validate(query);

        Assert.Equal(valid, errors.Count == 0);
        if (!valid)
            Assert.Equal("El estado no es válido.", Assert.Single(errors).ErrorMessage);
    }
}
