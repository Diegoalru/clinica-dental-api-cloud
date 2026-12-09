using clinica_dental_api_cloud.Errors;

namespace clinica_dental_api_cloud.Services;

/// <summary>
/// Un tramo de la jornada semanal, en hora de Costa Rica. DayOfWeek: 1 = lunes ... 7 = domingo.
/// </summary>
public readonly record struct SchedulePeriod(short DayOfWeek, TimeOnly Start, TimeOnly End);

/// <summary>
/// Qué puede cambiar el administrador en la ficha de un odontólogo. Lógica pura: los datos los trae
/// DentistAdminService de la base. 409 cuando la regla impide el cambio.
/// </summary>
public static class DentistRules
{
    /// <summary>
    /// Indica si dos tramos del mismo día se traslapan. Uno que termina a las 12:00 no choca con otro que
    /// empieza a las 12:00. La base solo impide que dos tramos empiecen a la misma hora.
    /// </summary>
    public static bool HasOverlap(IEnumerable<SchedulePeriod> periods)
    {
        foreach (var day in periods.GroupBy(p => p.DayOfWeek))
        {
            var ordered = day.OrderBy(p => p.Start).ToList();
            for (var i = 1; i < ordered.Count; i++)
                if (ordered[i].Start < ordered[i - 1].End)
                    return true;
        }

        return false;
    }

    /// <summary>
    /// Indica si la cita cabe completa en un solo tramo de la jornada: el mismo criterio con el que
    /// AppointmentService acepta una reserva.
    /// </summary>
    public static bool FitsSchedule(DateTime startsAtUtc, DateTime endsAtUtc,
        IReadOnlyCollection<SchedulePeriod> periods)
    {
        var localStart = ClinicTime.ToClinic(startsAtUtc);
        var localEnd = ClinicTime.ToClinic(endsAtUtc);
        if (localStart.Date != localEnd.Date)
            return false;

        var day = ClinicTime.IsoDayOfWeek(localStart);
        var start = TimeOnly.FromDateTime(localStart);
        var end = TimeOnly.FromDateTime(localEnd);

        return periods.Any(p => p.DayOfWeek == day && p.Start <= start && p.End >= end);
    }

    /// <summary>
    /// Activar no tiene restricciones. No se desactiva a un odontólogo con citas por atender, igual que en
    /// UserAccountRules.EnsureCanChangeStatus con su cuenta.
    /// </summary>
    public static void EnsureCanChangeStatus(string newStatus, int upcomingAppointments)
    {
        if (newStatus == RecordStatus.Active || upcomingAppointments == 0)
            return;

        throw ApiException.Conflict(upcomingAppointments == 1
            ? "El odontólogo tiene 1 cita por atender. Reprográmela o cancélela antes de desactivarlo."
            : $"El odontólogo tiene {upcomingAppointments} citas por atender. Reprográmelas o cancélelas antes de desactivarlo.");
    }

    /// <summary>
    /// Un servicio con el que el odontólogo ya tuvo citas no se le puede quitar, aunque estén canceladas o ya
    /// hayan pasado: appointments guarda la pareja odontólogo-servicio con una llave foránea.
    /// </summary>
    public static void EnsureCanRemoveServices(IReadOnlyCollection<string> removedWithAppointments)
    {
        if (removedWithAppointments.Count == 0)
            return;

        var names = string.Join(", ", removedWithAppointments.Order(StringComparer.CurrentCulture)
            .Select(name => $"«{name}»"));
        throw ApiException.Conflict(
            $"No se puede quitar {names}: el odontólogo ya tiene citas registradas con {(removedWithAppointments.Count == 1 ? "ese servicio" : "esos servicios")}.");
    }

    public static string DescribeBlockConflict(int appointments) => appointments == 1
        ? "El bloqueo choca con 1 cita por atender. Reprográmela o cancélela antes de bloquear."
        : $"El bloqueo choca con {appointments} citas por atender. Reprográmelas o cancélelas antes de bloquear.";
}
