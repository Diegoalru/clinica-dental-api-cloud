using System.Linq.Expressions;
using clinica_dental_api_cloud.Data;
using clinica_dental_api_cloud.Data.Entities;
using clinica_dental_api_cloud.DTOs.MedicalRecords;
using clinica_dental_api_cloud.Errors;
using Microsoft.EntityFrameworkCore;

namespace clinica_dental_api_cloud.Services;

public class MedicalRecordService(ClinicaDbContext db, ICurrentUser currentUser) : IMedicalRecordService
{
    private static readonly Expression<Func<MedicalRecord, MedicalRecordResponse>> ToResponse = r =>
        new MedicalRecordResponse(
            r.IdRecord,
            r.IdAppointment,
            r.IdAppointmentNavigation.IdPatient,
            r.IdAppointmentNavigation.StartsAt,
            r.IdAppointmentNavigation.DentistService.IdServiceNavigation.Name,
            r.IdAppointmentNavigation.DentistService.IdDentistNavigation.IdUserNavigation.FullName,
            r.Symptoms,
            r.PhysicalExam,
            r.Diagnosis,
            r.TreatmentPlan,
            r.Prescriptions,
            r.ClinicalNotes,
            r.CreatedAt);

    public async Task<MedicalRecordResponse> CreateAsync(long appointmentId, SaveMedicalRecordRequest request,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // FOR UPDATE: si el expediente se envía dos veces a la vez, la segunda solicitud espera y recibe el 409.
        // Recepción tampoco puede cambiar la cita mientras se guarda
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT 1 FROM appointments WHERE id_appointment = {appointmentId} FOR UPDATE", cancellationToken);

        var appointment = await OwnAppointments()
                              .Include(a => a.MedicalRecord)
                              .FirstOrDefaultAsync(a => a.IdAppointment == appointmentId, cancellationToken)
                          ?? throw ApiException.NotFound("La cita no existe.");

        AppointmentStatusRules.EnsureCanComplete(appointment.Status, appointment.MedicalRecord is not null);

        appointment.MedicalRecord = new MedicalRecord
        {
            Symptoms = TrimOrNull(request.Symptoms),
            PhysicalExam = request.PhysicalExam!.Trim(),
            Diagnosis = request.Diagnosis!.Trim(),
            TreatmentPlan = request.TreatmentPlan!.Trim(),
            Prescriptions = TrimOrNull(request.Prescriptions),
            ClinicalNotes = TrimOrNull(request.ClinicalNotes)
        };

        // La bitácora la lee también recepción: no lleva datos clínicos
        appointment.AppointmentLogs.Add(new AppointmentLog
        {
            ChangedBy = currentUser.UserId,
            PreviousStatus = appointment.Status,
            NewStatus = AppointmentStatus.Completed,
            Remarks = "Expediente clínico guardado"
        });
        appointment.Status = AppointmentStatus.Completed;
        appointment.UpdatedAt = DateTime.UtcNow;

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return await GetByAppointmentAsync(appointmentId, cancellationToken);
    }

    public async Task<MedicalRecordResponse> GetByAppointmentAsync(long appointmentId,
        CancellationToken cancellationToken)
    {
        if (!await OwnAppointments().AnyAsync(a => a.IdAppointment == appointmentId, cancellationToken))
            throw ApiException.NotFound("La cita no existe.");

        return await db.MedicalRecords
                   .AsNoTracking()
                   .Where(r => r.IdAppointment == appointmentId)
                   .Select(ToResponse)
                   .FirstOrDefaultAsync(cancellationToken)
               ?? throw ApiException.NotFound("La cita no tiene expediente clínico.");
    }

    public async Task<IReadOnlyList<MedicalRecordResponse>> ListByPatientAsync(long patientId,
        CancellationToken cancellationToken)
    {
        if (!await OwnAppointments().AnyAsync(a => a.IdPatient == patientId, cancellationToken))
            throw ApiException.NotFound("No se encontró el paciente entre sus citas.");

        return await db.MedicalRecords
            .AsNoTracking()
            .Where(r => r.IdAppointmentNavigation.IdPatient == patientId)
            .OrderByDescending(r => r.IdAppointmentNavigation.StartsAt)
            .ThenByDescending(r => r.IdRecord)
            .Select(ToResponse)
            .ToListAsync(cancellationToken);
    }

    private IQueryable<Appointment> OwnAppointments()
    {
        var userId = currentUser.UserId;
        return db.Appointments.Where(a => a.DentistService.IdDentistNavigation.IdUser == userId);
    }

    private static string? TrimOrNull(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
