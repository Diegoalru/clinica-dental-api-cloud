using clinica_dental_api_cloud.Errors;
using clinica_dental_api_cloud.Services;

namespace clinica_dental_api_cloud.Tests;

/// <summary>
/// Qué puede cambiar el administrador en la ficha de un odontólogo: tramos del horario, citas que quedan fuera de
/// la jornada, estado y servicios.
/// </summary>
public class DentistRulesTests
{
    private const short Monday = 1;
    private const short Tuesday = 2;

    private static SchedulePeriod Period(short day, string start, string end) =>
        new(day, TimeOnly.Parse(start), TimeOnly.Parse(end));

    // Lunes 14 de diciembre de 2026, en hora de Costa Rica
    private static DateTime MondayAt(string time) =>
        ClinicTime.ToUtc(new DateOnly(2026, 12, 14).ToDateTime(TimeOnly.Parse(time)));

    private static readonly SchedulePeriod[] MondayMorningAndAfternoon =
        [Period(Monday, "08:00", "12:00"), Period(Monday, "13:00", "17:00")];

    [Fact]
    public void Tramos_SinTraslape()
    {
        Assert.False(DentistRules.HasOverlap([]));
        Assert.False(DentistRules.HasOverlap(MondayMorningAndAfternoon));
    }

    [Fact]
    public void Tramos_ContiguosNoSeTraslapan()
    {
        Assert.False(DentistRules.HasOverlap([Period(Monday, "08:00", "12:00"), Period(Monday, "12:00", "17:00")]));
    }

    [Theory]
    [InlineData("08:00", "12:00", "11:59", "13:00")] // se cruzan un minuto
    [InlineData("08:00", "17:00", "10:00", "11:00")] // uno dentro del otro
    [InlineData("08:00", "12:00", "08:00", "12:00")] // iguales
    [InlineData("13:00", "17:00", "08:00", "13:30")] // vienen desordenados
    public void Tramos_QueSeCruzan_SeTraslapan(string start1, string end1, string start2, string end2)
    {
        Assert.True(DentistRules.HasOverlap([Period(Monday, start1, end1), Period(Monday, start2, end2)]));
    }

    [Fact]
    public void Tramos_IgualesEnDiasDistintos_NoSeTraslapan()
    {
        Assert.False(DentistRules.HasOverlap([Period(Monday, "08:00", "12:00"), Period(Tuesday, "08:00", "12:00")]));
    }

    [Theory]
    [InlineData("08:00", "08:30", true)]  // al inicio del tramo
    [InlineData("11:15", "12:00", true)]  // termina justo al final
    [InlineData("13:30", "14:30", true)]  // en el segundo tramo
    [InlineData("07:45", "08:15", false)] // empieza antes
    [InlineData("11:45", "12:15", false)] // termina después
    [InlineData("11:30", "13:30", false)] // cruza el almuerzo
    [InlineData("18:00", "18:30", false)] // fuera de los dos
    public void Cita_CabeSiEntraCompletaEnUnTramo(string start, string end, bool fits)
    {
        Assert.Equal(fits, DentistRules.FitsSchedule(MondayAt(start), MondayAt(end), MondayMorningAndAfternoon));
    }

    [Fact]
    public void Cita_OtroDiaDeLaSemana_NoCabe()
    {
        Assert.False(DentistRules.FitsSchedule(MondayAt("09:00"), MondayAt("10:00"),
            [Period(Tuesday, "08:00", "12:00")]));
    }

    [Fact]
    public void Cita_SinHorario_NoCabe()
    {
        Assert.False(DentistRules.FitsSchedule(MondayAt("09:00"), MondayAt("10:00"), []));
    }

    [Fact]
    public void Cita_DeNoche_UsaElDiaDeCostaRicaYNoElDeUtc()
    {
        // 19:00 del lunes en Costa Rica ya es martes en UTC
        var start = MondayAt("19:00");
        Assert.Equal(DayOfWeek.Tuesday, start.DayOfWeek);

        Assert.True(DentistRules.FitsSchedule(start, MondayAt("20:00"), [Period(Monday, "18:00", "21:00")]));
        Assert.False(DentistRules.FitsSchedule(start, MondayAt("20:00"), [Period(Tuesday, "00:00", "03:00")]));
    }

    [Theory]
    [InlineData(RecordStatus.Active, 0)]
    [InlineData(RecordStatus.Active, 3)] // activar nunca se impide
    [InlineData(RecordStatus.Inactive, 0)]
    public void Estado_SePuedeCambiar(string newStatus, int upcoming)
    {
        DentistRules.EnsureCanChangeStatus(newStatus, upcoming);
    }

    [Theory]
    [InlineData(1, "1 cita por atender. Reprográmela")]
    [InlineData(4, "4 citas por atender. Reprográmelas")]
    public void Desactivar_ConCitasPorAtender_Da409YDiceCuantas(int upcoming, string expected)
    {
        var error = Assert.Throws<ApiException>(() =>
            DentistRules.EnsureCanChangeStatus(RecordStatus.Inactive, upcoming));

        Assert.Equal(409, error.StatusCode);
        Assert.Contains(expected, error.Message);
    }

    [Fact]
    public void QuitarServicios_SinCitas_SePuede()
    {
        DentistRules.EnsureCanRemoveServices([]);
    }

    [Fact]
    public void QuitarServicios_ConCitas_Da409YDiceCuales()
    {
        var one = Assert.Throws<ApiException>(() => DentistRules.EnsureCanRemoveServices(["Limpieza dental"]));
        Assert.Equal(409, one.StatusCode);
        Assert.Equal("No se puede quitar «Limpieza dental»: el odontólogo ya tiene citas registradas con ese servicio.",
            one.Message);

        var many = Assert.Throws<ApiException>(() =>
            DentistRules.EnsureCanRemoveServices(["Limpieza dental", "Endodoncia"]));
        Assert.Equal(
            "No se puede quitar «Endodoncia», «Limpieza dental»: el odontólogo ya tiene citas registradas con esos servicios.",
            many.Message);
    }

    [Theory]
    [InlineData(1, "choca con 1 cita por atender")]
    [InlineData(2, "choca con 2 citas por atender")]
    public void Bloqueo_MensajeDeChoque(int count, string expected)
    {
        Assert.Contains(expected, DentistRules.DescribeBlockConflict(count));
    }
}
