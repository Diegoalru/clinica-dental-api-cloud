using clinica_dental_api_cloud.DTOs.Reports;

namespace clinica_dental_api_cloud.Services;

/// <summary>
/// Una cita del período, con solo lo que el reporte necesita. StartsAt viene en UTC, como lo guarda la base.
/// </summary>
public record ReportAppointmentRow(DateTime StartsAt, string Status, long DentistId, long ServiceId);

/// <summary>
/// Arma el reporte de citas a partir de las citas ya filtradas, sin tocar la base, para poder probarlo con xUnit.
/// Los días son de Costa Rica y los períodos incluyen los dos extremos.
/// </summary>
public static class AppointmentReportBuilder
{
    public const string Week = "WEEK";
    public const string Month = "MONTH";

    /// <summary>
    /// Hasta esta duración (en días) la serie va por semana, con 14 barras como máximo; desde ahí, por mes.
    /// </summary>
    public const int MaxDaysByWeek = 92;

    /// <summary>
    /// Días del período, contando los dos extremos.
    /// </summary>
    public static int Days(DateOnly from, DateOnly to) => to.DayNumber - from.DayNumber + 1;

    /// <summary>
    /// El período de la misma duración que termina el día antes de <paramref name="from"/>.
    /// </summary>
    public static (DateOnly From, DateOnly To) PreviousPeriod(DateOnly from, DateOnly to)
    {
        var previousTo = from.AddDays(-1);
        return (previousTo.AddDays(-(Days(from, to) - 1)), previousTo);
    }

    public static string Granularity(DateOnly from, DateOnly to) =>
        Days(from, to) <= MaxDaysByWeek ? Week : Month;

    /// <summary>
    /// Semanas de lunes a domingo, o meses, que cubren el período. La primera y la última se recortan a sus extremos.
    /// </summary>
    public static IReadOnlyList<(DateOnly From, DateOnly To)> Buckets(DateOnly from, DateOnly to)
    {
        var byWeek = Granularity(from, to) == Week;
        var buckets = new List<(DateOnly From, DateOnly To)>();
        var start = byWeek ? StartOfWeek(from) : new DateOnly(from.Year, from.Month, 1);

        while (start <= to)
        {
            var next = byWeek ? start.AddDays(7) : start.AddMonths(1);
            var end = next.AddDays(-1);
            buckets.Add((start < from ? from : start, end > to ? to : end));
            start = next;
        }

        return buckets;
    }

    /// <param name="from">Primer día del período.</param>
    /// <param name="to">Último día del período.</param>
    /// <param name="rows">Las citas del período, ya filtradas por odontólogo, servicio y estado.</param>
    /// <param name="dentistNames">Nombre de cada odontólogo que aparece en las citas.</param>
    /// <param name="serviceNames">Nombre de cada servicio que aparece en las citas.</param>
    /// <param name="previousTotal">Citas del período anterior con los mismos filtros.</param>
    public static AppointmentReportResponse Build(
        DateOnly from,
        DateOnly to,
        IEnumerable<ReportAppointmentRow> rows,
        IReadOnlyDictionary<long, string> dentistNames,
        IReadOnlyDictionary<long, string> serviceNames,
        int previousTotal)
    {
        var buckets = Buckets(from, to);
        var totals = new StatusCounter();
        var series = buckets.Select(_ => new StatusCounter()).ToArray();
        var byDentist = new Dictionary<long, StatusCounter>();
        var byService = new Dictionary<long, StatusCounter>();

        foreach (var row in rows)
        {
            // El día de la cita en Costa Rica: una cita a las 23:30 cae el mismo día local, aunque en UTC sea el siguiente
            var day = DateOnly.FromDateTime(ClinicTime.ToClinic(row.StartsAt));
            var index = IndexOf(buckets, day);
            if (index < 0)
                continue;

            totals.Add(row.Status);
            series[index].Add(row.Status);
            CounterFor(byDentist, row.DentistId).Add(row.Status);
            CounterFor(byService, row.ServiceId).Add(row.Status);
        }

        var (previousFrom, previousTo) = PreviousPeriod(from, to);

        return new AppointmentReportResponse(
            from,
            to,
            previousFrom,
            previousTo,
            previousTotal,
            Granularity(from, to),
            totals.ToCounts(),
            buckets.Select((bucket, i) => new ReportBucketResponse(bucket.From, bucket.To, series[i].ToCounts()))
                .ToList(),
            Rank(byDentist, dentistNames, "Odontólogo")
                .Select(row => new ReportDentistRow(row.Id, row.Name, row.Counts))
                .ToList(),
            Rank(byService, serviceNames, "Servicio")
                .Select(row => new ReportServiceRow(row.Id, row.Name, row.Counts))
                .ToList());
    }

    private static DateOnly StartOfWeek(DateOnly day) =>
        day.AddDays(-(day.DayOfWeek == DayOfWeek.Sunday ? 6 : (int)day.DayOfWeek - 1));

    private static int IndexOf(IReadOnlyList<(DateOnly From, DateOnly To)> buckets, DateOnly day)
    {
        for (var i = 0; i < buckets.Count; i++)
        {
            if (day >= buckets[i].From && day <= buckets[i].To)
                return i;
        }

        return -1;
    }

    private static StatusCounter CounterFor(Dictionary<long, StatusCounter> counters, long id)
    {
        if (!counters.TryGetValue(id, out var counter))
        {
            counter = new StatusCounter();
            counters[id] = counter;
        }

        return counter;
    }

    // De más a menos citas; a igual cantidad, por nombre
    private static IEnumerable<(long Id, string Name, ReportStatusCounts Counts)> Rank(
        Dictionary<long, StatusCounter> counters, IReadOnlyDictionary<long, string> names, string fallbackName)
    {
        return counters
            .Select(pair => (
                Id: pair.Key,
                Name: names.TryGetValue(pair.Key, out var name) ? name : $"{fallbackName} {pair.Key}",
                Counts: pair.Value.ToCounts()))
            .OrderByDescending(row => row.Counts.Total)
            .ThenBy(row => row.Name, StringComparer.InvariantCultureIgnoreCase)
            .ThenBy(row => row.Id);
    }

    private sealed class StatusCounter
    {
        private int _pending, _confirmed, _inProgress, _completed, _cancelled, _noShow;

        public void Add(string status)
        {
            switch (status)
            {
                case AppointmentStatus.Pending: _pending++; break;
                case AppointmentStatus.Confirmed: _confirmed++; break;
                case AppointmentStatus.InProgress: _inProgress++; break;
                case AppointmentStatus.Completed: _completed++; break;
                case AppointmentStatus.Cancelled: _cancelled++; break;
                case AppointmentStatus.NoShow: _noShow++; break;
            }
        }

        public ReportStatusCounts ToCounts() => new(
            _pending + _confirmed + _inProgress + _completed + _cancelled + _noShow,
            _pending, _confirmed, _inProgress, _completed, _cancelled, _noShow);
    }
}
