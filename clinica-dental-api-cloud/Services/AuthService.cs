using System.Security.Cryptography;
using System.Text;
using BCrypt.Net;
using clinica_dental_api_cloud.Data;
using clinica_dental_api_cloud.Data.Entities;
using clinica_dental_api_cloud.DTOs.Auth;
using clinica_dental_api_cloud.Errors;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.WebUtilities;
using Npgsql;
using BCryptNet = BCrypt.Net.BCrypt;

namespace clinica_dental_api_cloud.Services;

public class AuthService(ClinicaDbContext db, ITokenService tokenService, ICurrentUser currentUser,
    ILogger<AuthService> logger) : IAuthService
{
    private const int BcryptWorkFactor = 11;
    private static readonly TimeSpan InvitationLifetime = TimeSpan.FromHours(24);

    // Se verifica cuando el correo no existe, para que ese caso tarde lo mismo que una contraseña incorrecta
    private static readonly string DummyHash = BCryptNet.HashPassword(Guid.NewGuid().ToString(), BcryptWorkFactor);

    public async Task<LoginResponse?> LoginAsync(LoginRequest request, CancellationToken cancellationToken)
    {
        var email = NormalizeEmail(request.Email);

        var account = await db.Users
            .AsNoTracking()
            // EF Core lo traduce a lower(email) = @email; string.Equals con StringComparison no se puede traducir
            .Where(u => u.Email.ToLower() == email)
            .Select(u => new
            {
                u.PasswordHash,
                u.Status,
                User = new UserResponse(u.IdUser, u.FullName, u.Email, u.IdRoleNavigation.Name,
                    u.Patient != null ? u.Patient.IdPatient : null,
                    u.Dentist != null ? u.Dentist.IdDentist : null)
            })
            .FirstOrDefaultAsync(cancellationToken);

        var validPassword = VerifyPassword(request.Password, account?.PasswordHash ?? DummyHash);

        if (account is null || !validPassword || account.Status != RecordStatus.Active)
            return null;

        return CreateLoginResponse(account.User);
    }

    public async Task<UserResponse?> GetUserAsync(long userId, CancellationToken cancellationToken)
    {
        return await db.Users
            .AsNoTracking()
            .Where(u => u.IdUser == userId && u.Status == RecordStatus.Active)
            .Select(u => new UserResponse(u.IdUser, u.FullName, u.Email, u.IdRoleNavigation.Name,
                u.Patient != null ? u.Patient.IdPatient : null,
                u.Dentist != null ? u.Dentist.IdDentist : null))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<LoginResponse> RegisterPatientAsync(RegisterPatientRequest request,
        CancellationToken cancellationToken)
    {
        var email = NormalizeEmail(request.Email);
        var identification = IdentificationFormat.Normalize(request.Identification);

        if (await EmailInUseAsync(email, cancellationToken))
            throw ApiException.Conflict("El correo ya está registrado. Inicie sesión.");

        // Identificación + correo no demuestran titularidad de una ficha clínica preexistente.
        // Esas fichas solo se vinculan mediante una invitación temporal entregada por recepción.
        if (await db.Patients.AnyAsync(p => p.Identification == identification, cancellationToken))
            throw ApiException.Conflict(
                "La identificación ya está registrada en la clínica. Solicite una invitación a recepción.");

        var user = new User
        {
            IdRole = await GetRoleIdAsync(Roles.Patient, cancellationToken),
            FullName = request.FullName.Trim(),
            Email = email,
            Phone = TrimOrNull(request.Phone),
            PasswordHash = BCryptNet.HashPassword(request.Password, BcryptWorkFactor),
            Status = RecordStatus.Active
        };
        db.Users.Add(user);

        var patient = new Patient
        {
            IdUserNavigation = user,
            FullName = user.FullName,
            Identification = identification,
            BirthDate = request.BirthDate,
            Phone = user.Phone,
            Email = email,
            EmergencyContact = TrimOrNull(request.EmergencyContact),
            DataConsentAt = DateTime.UtcNow,
            Status = RecordStatus.Active
        };
        db.Patients.Add(patient);

        // Un solo SaveChanges: el usuario y el paciente se guardan en la misma transacción
        if (!await TrySaveAsync(cancellationToken))
            throw ApiException.Conflict("El correo o la identificación ya están registrados.");

        logger.LogInformation("Cuenta de paciente creada: usuario {UserId}, paciente {PatientId}",
            user.IdUser, patient.IdPatient);

        var response = new UserResponse(user.IdUser, user.FullName, user.Email, Roles.Patient,
            patient.IdPatient, null);
        return CreateLoginResponse(response);
    }

    public async Task<PatientInvitationResponse> IssuePatientInvitationAsync(long patientId,
        CancellationToken cancellationToken)
    {
        var staffIsActive = await db.Users.AsNoTracking().AnyAsync(u => u.IdUser == currentUser.UserId
            && u.Status == RecordStatus.Active
            && (u.IdRoleNavigation.Name == Roles.Admin || u.IdRoleNavigation.Name == Roles.Receptionist),
            cancellationToken);
        if (!staffIsActive)
            throw ApiException.Forbidden("Su cuenta ya no puede generar invitaciones.");

        var now = DateTime.UtcNow;
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // Bloquear la ficha serializa emisión y activación para esta persona.
        var patient = await db.Patients
            .FromSqlInterpolated($"SELECT * FROM public.patients WHERE id_patient = {patientId} FOR UPDATE")
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw ApiException.NotFound("No se encontró el paciente.");
        if (patient.Status != RecordStatus.Active || patient.IdUser is not null)
            throw ApiException.Conflict("Solo se puede invitar a un paciente activo sin cuenta del portal.");

        await db.PatientInvitations
            .Where(i => i.IdPatient == patientId && i.UsedAt == null && i.RevokedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(i => i.RevokedAt, now), cancellationToken);

        var token = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var invitation = new PatientInvitation
        {
            IdPatient = patientId,
            TokenHash = HashInvitationToken(token),
            CreatedByUser = currentUser.UserId,
            CreatedAt = now,
            ExpiresAt = now.Add(InvitationLifetime)
        };
        db.PatientInvitations.Add(invitation);
        if (!await TrySaveAsync(cancellationToken))
            throw ApiException.Conflict("Ya existe una invitación activa. Intente de nuevo.");

        await transaction.CommitAsync(cancellationToken);
        logger.LogInformation("Invitación creada: paciente {PatientId}, operador {UserId}, vence {ExpiresAt}",
            patientId, currentUser.UserId, invitation.ExpiresAt);
        return new PatientInvitationResponse(token, invitation.ExpiresAt);
    }

    public async Task<LoginResponse> ActivatePatientAsync(ActivatePatientRequest request,
        CancellationToken cancellationToken)
    {
        var email = NormalizeEmail(request.Email);
        var tokenHash = HashInvitationToken(request.Token);
        var invitation = await db.PatientInvitations.AsNoTracking()
            .Where(i => i.TokenHash == tokenHash)
            .Select(i => new { i.IdInvitation, i.IdPatient })
            .SingleOrDefaultAsync(cancellationToken);
        if (invitation is null)
            throw InvalidInvitation();

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var patient = await db.Patients
            .FromSqlInterpolated($"SELECT * FROM public.patients WHERE id_patient = {invitation.IdPatient} FOR UPDATE")
            .SingleOrDefaultAsync(cancellationToken);
        if (patient is null || patient.Status != RecordStatus.Active || patient.IdUser is not null)
            throw InvalidInvitation();

        var now = DateTime.UtcNow;
        var consumed = await db.PatientInvitations
            .Where(i => i.IdInvitation == invitation.IdInvitation && i.UsedAt == null
                && i.RevokedAt == null && i.ExpiresAt > now)
            .ExecuteUpdateAsync(setters => setters.SetProperty(i => i.UsedAt, now), cancellationToken);
        if (consumed != 1)
            throw InvalidInvitation();

        if (await EmailInUseAsync(email, cancellationToken))
            throw ApiException.Conflict("El correo ya está registrado. Inicie sesión o use otro correo.");

        var user = new User
        {
            IdRole = await GetRoleIdAsync(Roles.Patient, cancellationToken),
            FullName = patient.FullName,
            Email = email,
            Phone = patient.Phone,
            PasswordHash = BCryptNet.HashPassword(request.Password, BcryptWorkFactor),
            Status = RecordStatus.Active
        };
        db.Users.Add(user);
        patient.IdUserNavigation = user;
        patient.DataConsentAt ??= now;
        if (!await TrySaveAsync(cancellationToken))
            throw ApiException.Conflict("El correo ya está registrado. Inicie sesión o use otro correo.");

        await transaction.CommitAsync(cancellationToken);
        logger.LogInformation("Cuenta activada por invitación: usuario {UserId}, paciente {PatientId}",
            user.IdUser, patient.IdPatient);
        return CreateLoginResponse(new UserResponse(user.IdUser, user.FullName, user.Email,
            Roles.Patient, patient.IdPatient, null));
    }

    private static ApiException InvalidInvitation() =>
        ApiException.BadRequest("La invitación no es válida, ya se usó o venció. Solicite otra a recepción.");

    private static string HashInvitationToken(string token) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(token)));

    public async Task<UserResponse> CreateStaffAsync(CreateStaffRequest request,
        CancellationToken cancellationToken)
    {
        var email = NormalizeEmail(request.Email);

        if (await EmailInUseAsync(email, cancellationToken))
            throw ApiException.Conflict("El correo ya está registrado.");

        var isDentist = request.Role == Roles.Dentist;
        var licenseNumber = request.LicenseNumber?.Trim();

        if (isDentist)
        {
            if (!await db.Specialties.AnyAsync(s => s.IdSpecialty == request.IdSpecialty, cancellationToken))
                throw ApiException.BadRequest("La especialidad no existe.");

            if (await db.Dentists.AnyAsync(d => d.LicenseNumber == licenseNumber, cancellationToken))
                throw ApiException.Conflict("El número de colegiado ya está registrado.");
        }

        var user = new User
        {
            IdRole = await GetRoleIdAsync(request.Role, cancellationToken),
            FullName = request.FullName.Trim(),
            Email = email,
            Phone = TrimOrNull(request.Phone),
            PasswordHash = BCryptNet.HashPassword(request.Password, BcryptWorkFactor),
            Status = RecordStatus.Active
        };
        db.Users.Add(user);

        Dentist? dentist = null;
        if (isDentist)
        {
            dentist = new Dentist
            {
                IdUserNavigation = user,
                IdSpecialty = request.IdSpecialty!.Value,
                LicenseNumber = licenseNumber!,
                Status = RecordStatus.Active
            };
            db.Dentists.Add(dentist);
        }

        if (!await TrySaveAsync(cancellationToken))
            throw ApiException.Conflict("El correo o el número de colegiado ya están registrados.");

        logger.LogInformation("Cuenta de personal creada: usuario {UserId}, rol {Role}, por {ActorId}", user.IdUser,
            request.Role, currentUser.UserId);

        return new UserResponse(user.IdUser, user.FullName, user.Email, request.Role, null, dentist?.IdDentist);
    }

    private LoginResponse CreateLoginResponse(UserResponse user)
    {
        var (token, expiresAt) = tokenService.CreateToken(user.Id, user.Role);
        return new LoginResponse(token, expiresAt, user);
    }

    private Task<bool> EmailInUseAsync(string email, CancellationToken cancellationToken) =>
        db.Users.AnyAsync(u => u.Email.ToLower() == email, cancellationToken);

    private Task<short> GetRoleIdAsync(string roleName, CancellationToken cancellationToken) =>
        db.Roles.Where(r => r.Name == roleName).Select(r => r.IdRole).SingleAsync(cancellationToken);

    /// <summary>
    ///     Guarda los cambios. Devuelve false si otra solicitud registró el mismo correo, cédula o colegiado justo
    ///     antes: las validaciones previas no lo pueden evitar, pero las restricciones UNIQUE de la base sí.
    /// </summary>
    private async Task<bool> TrySaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation
        })
        {
            db.ChangeTracker.Clear();
            return false;
        }
    }

    private static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

    private static string? TrimOrNull(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static bool VerifyPassword(string password, string hash)
    {
        try
        {
            return BCryptNet.Verify(password, hash);
        }
        catch (SaltParseException)
        {
            // Un valor guardado que no es un hash de bcrypt (por ejemplo, HASH_DE_EJEMPLO del seed viejo) no coincide
            return false;
        }
    }
}
