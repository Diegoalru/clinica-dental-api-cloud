using clinica_dental_api_cloud.Data;
using clinica_dental_api_cloud.Data.Entities;
using clinica_dental_api_cloud.DTOs.Patients;
using clinica_dental_api_cloud.Errors;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace clinica_dental_api_cloud.Services;

public class PatientService(ClinicaDbContext db, ICurrentUser currentUser) : IPatientService
{
    private const int MaxResults = 20;

    public async Task<PatientDetailResponse> GetAsync(long id, CancellationToken cancellationToken)
    {
        return await db.Patients.AsNoTracking()
                   .Where(p => p.IdPatient == id)
                   .Select(p => new PatientDetailResponse(p.IdPatient, p.IdUser, p.FullName,
                       p.Identification, p.BirthDate, p.Phone, p.Email, p.EmergencyContact,
                       p.DataConsentAt, p.Status))
                   .FirstOrDefaultAsync(cancellationToken)
               ?? throw ApiException.NotFound("No se encontró el paciente.");
    }

    public async Task<PatientDetailResponse> CreateAsync(SavePatientRequest request,
        CancellationToken cancellationToken)
    {
        var identification = IdentificationFormat.Normalize(request.Identification);
        var fullName = NormalizeName(request.FullName);
        if (!request.AcceptsDataConsent)
            throw ApiException.BadRequest("Debe confirmar el consentimiento para registrar la ficha.");
        if (await db.Patients.AnyAsync(p => p.Identification == identification, cancellationToken))
            throw ApiException.Conflict("Ya existe un paciente con esta identificación.");

        var patient = new Patient
        {
            FullName = fullName,
            Identification = identification,
            BirthDate = request.BirthDate,
            Phone = TrimOrNull(request.Phone),
            Email = NormalizeEmailOrNull(request.Email),
            EmergencyContact = TrimOrNull(request.EmergencyContact),
            DataConsentAt = DateTime.UtcNow,
            Status = RecordStatus.Active
        };
        db.Patients.Add(patient);
        await SaveAsync(cancellationToken);
        return await GetAsync(patient.IdPatient, cancellationToken);
    }

    public async Task<PatientDetailResponse> UpdateAsync(long id, SavePatientRequest request,
        CancellationToken cancellationToken)
    {
        var patient = await db.Patients
                          .Include(p => p.IdUserNavigation)
                          .FirstOrDefaultAsync(p => p.IdPatient == id, cancellationToken)
                      ?? throw ApiException.NotFound("No se encontró el paciente.");
        var identification = IdentificationFormat.Normalize(request.Identification);
        if (await db.Patients.AnyAsync(p => p.Identification == identification && p.IdPatient != id,
                cancellationToken))
            throw ApiException.Conflict("Ya existe un paciente con esta identificación.");

        var now = DateTime.UtcNow;
        patient.FullName = NormalizeName(request.FullName);
        patient.Identification = identification;
        patient.BirthDate = request.BirthDate;
        patient.Phone = TrimOrNull(request.Phone);
        patient.Email = NormalizeEmailOrNull(request.Email);
        patient.EmergencyContact = TrimOrNull(request.EmergencyContact);
        if (request.AcceptsDataConsent)
            patient.DataConsentAt ??= now;
        patient.UpdatedAt = now;

        // Mantener sincronizados nombre y teléfono de la cuenta vinculada (sin tocar el correo de acceso)
        if (patient.IdUserNavigation is { } user)
        {
            user.FullName = patient.FullName;
            user.Phone = patient.Phone;
            user.UpdatedAt = now;
        }

        await SaveAsync(cancellationToken);
        return await GetAsync(id, cancellationToken);
    }

    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation
        })
        {
            db.ChangeTracker.Clear();
            throw ApiException.Conflict("Ya existe un paciente con esta identificación.");
        }
    }

    private static string NormalizeName(string value)
    {
        var name = value.Trim();
        if (name.Length is < 3 or > 150)
            throw ApiException.BadRequest("El nombre debe tener entre 3 y 150 caracteres.");
        return name;
    }

    private static string? TrimOrNull(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static string? NormalizeEmailOrNull(string? value) => TrimOrNull(value)?.ToLowerInvariant();

    public async Task<PatientProfileResponse> GetOwnProfileAsync(CancellationToken cancellationToken)
    {
        // Se busca por el usuario del token, nunca por un id que mande el cliente
        var userId = currentUser.UserId;

        return await db.Patients
                   .AsNoTracking()
                   .Where(p => p.IdUser == userId)
                   .Select(p => new PatientProfileResponse(
                       p.IdPatient,
                       p.FullName,
                       p.Identification,
                       p.BirthDate,
                       p.Phone,
                       p.Email,
                       p.EmergencyContact,
                       p.DataConsentAt,
                       p.Status))
                   .FirstOrDefaultAsync(cancellationToken)
               ?? throw ApiException.NotFound("Su usuario no está vinculado a un paciente.");
    }

    public async Task<IReadOnlyList<PatientResponse>> SearchAsync(string? search, CancellationToken cancellationToken)
    {
        var active = db.Patients
            .AsNoTracking()
            .Where(p => p.Status == RecordStatus.Active);

        return await MatchingSearch(active, search)
            .OrderBy(p => p.FullName)
            .Take(MaxResults)
            .Select(p => new PatientResponse(p.IdPatient, p.FullName, p.Identification, p.Phone,
                p.Email ?? p.IdUserNavigation!.Email, p.IdUser))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<DentistPatientResponse>> ListOwnDentistPatientsAsync(string? search,
        CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId;
        var dentistId = await db.Dentists
                            .Where(d => d.IdUser == userId)
                            .Select(d => (long?)d.IdDentist)
                            .FirstOrDefaultAsync(cancellationToken)
                        ?? throw ApiException.NotFound("Su usuario no está vinculado a un odontólogo.");
        var now = DateTime.UtcNow;

        // También los pacientes inactivos: el odontólogo conserva el acceso a su historial
        var own = db.Patients
            .AsNoTracking()
            .Where(p => p.Appointments.Any(a => a.IdDentist == dentistId));

        return await MatchingSearch(own, search)
            .OrderBy(p => p.FullName).ThenBy(p => p.IdPatient)
            .Select(p => new DentistPatientResponse(
                p.IdPatient,
                p.FullName,
                p.Identification,
                p.Phone,
                p.Appointments.Count(a => a.IdDentist == dentistId && a.Status == AppointmentStatus.Completed),
                p.Appointments
                    .Where(a => a.IdDentist == dentistId && a.Status == AppointmentStatus.Completed)
                    .OrderByDescending(a => a.StartsAt)
                    .Select(a => new PatientVisitResponse(a.IdAppointment, a.StartsAt,
                        a.DentistService.IdServiceNavigation.Name, a.Status))
                    .FirstOrDefault(),
                // La que está en atención va primero, aunque su hora ya haya pasado
                p.Appointments
                    .Where(a => a.IdDentist == dentistId
                                && (a.Status == AppointmentStatus.InProgress
                                    || ((a.Status == AppointmentStatus.Pending
                                         || a.Status == AppointmentStatus.Confirmed) && a.EndsAt > now)))
                    .OrderBy(a => a.Status == AppointmentStatus.InProgress ? 0 : 1)
                    .ThenBy(a => a.StartsAt)
                    .Select(a => new PatientVisitResponse(a.IdAppointment, a.StartsAt,
                        a.DentistService.IdServiceNavigation.Name, a.Status))
                    .FirstOrDefault()))
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Pacientes cuyo nombre o identificación (con o sin guiones) contiene el texto. Sin texto, todos.
    /// </summary>
    private static IQueryable<Patient> MatchingSearch(IQueryable<Patient> patients, string? search)
    {
        if (LikePatterns.Contains(search) is not { } name)
            return patients;

        // Un texto de solo guiones no tiene nada que buscar en la identificación: queda el patrón del nombre
        var identification = LikePatterns.IdentificationContains(search) ?? name;
        return patients.Where(p => EF.Functions.ILike(p.FullName, name, LikePatterns.EscapeCharacter)
                                   || EF.Functions.ILike(p.Identification.Replace("-", ""), identification,
                                       LikePatterns.EscapeCharacter));
    }
}
