using System.Linq.Expressions;
using clinica_dental_api_cloud.Data;
using clinica_dental_api_cloud.Data.Entities;
using clinica_dental_api_cloud.DTOs;
using clinica_dental_api_cloud.DTOs.Users;
using clinica_dental_api_cloud.Errors;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace clinica_dental_api_cloud.Services;

/// <summary>
/// Cuentas de acceso para el administrador. No toca las fichas de dentists ni de patients: el API ya trata como
/// inactivo a un odontólogo cuya cuenta está inactiva.
/// </summary>
public class UserService(ClinicaDbContext db, ICurrentUser currentUser, ILogger<UserService> logger) : IUserService
{
    private static readonly Expression<Func<User, UserAccountResponse>> ToResponse = u =>
        new UserAccountResponse(
            u.IdUser,
            u.FullName,
            u.Email,
            u.Phone,
            u.IdRoleNavigation.Name,
            u.Status,
            u.CreatedAt);

    public async Task<PagedResponse<UserAccountResponse>> ListAsync(UserQuery query,
        CancellationToken cancellationToken)
    {
        var users = db.Users.AsNoTracking();

        if (LikePatterns.Contains(query.Search) is { } pattern)
            users = users.Where(u => EF.Functions.ILike(u.FullName, pattern, LikePatterns.EscapeCharacter)
                                     || EF.Functions.ILike(u.Email, pattern, LikePatterns.EscapeCharacter));

        if (query.GetNormalizedRole() is { } role)
            users = users.Where(u => u.IdRoleNavigation.Name == role);

        if (query.GetNormalizedStatus() is { } status)
            users = users.Where(u => u.Status == status);

        var totalCount = await users.CountAsync(cancellationToken);

        var items = await users
            .OrderBy(u => u.FullName)
            .ThenBy(u => u.IdUser)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(ToResponse)
            .ToListAsync(cancellationToken);

        return new PagedResponse<UserAccountResponse>(items, query.Page, query.PageSize, totalCount);
    }

    public async Task<UserAccountResponse> UpdateAsync(long id, UpdateUserRequest request,
        CancellationToken cancellationToken)
    {
        var email = UserAccountRules.NormalizeEmail(request.Email);
        // bcrypt tarda ~100 ms: se calcula antes de bloquear filas
        var newHash = string.IsNullOrEmpty(request.NewPassword) ? null : PasswordHashing.Hash(request.NewPassword);
        var actorId = currentUser.UserId;

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var (user, role) = await LockForChangeAsync(id, cancellationToken);

        UserAccountRules.EnsureEditable(role);

        if (request.Role != role)
        {
            var otherActiveAdmins = await CountOtherActiveAdminsAsync(id, cancellationToken);
            UserAccountRules.EnsureCanChangeRole(role, request.Role, id == actorId,
                user.Status == RecordStatus.Active, otherActiveAdmins);

            user.IdRole = await db.Roles
                .Where(r => r.Name == request.Role)
                .Select(r => r.IdRole)
                .SingleAsync(cancellationToken);
        }

        if (await db.Users.AnyAsync(u => u.IdUser != id && u.Email.ToLower() == email, cancellationToken))
            throw ApiException.Conflict("El correo ya está registrado.");

        user.FullName = request.FullName.Trim();
        user.Email = email;
        user.Phone = UserAccountRules.TrimOrNull(request.Phone);
        if (newHash is not null)
            user.PasswordHash = newHash;
        user.UpdatedAt = DateTime.UtcNow;

        await SaveAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        if (request.Role != role)
            logger.LogInformation("Rol de usuario cambiado: usuario {UserId}, {PreviousRole} -> {NewRole}, por {ActorId}",
                id, role, request.Role, actorId);
        if (newHash is not null)
            logger.LogInformation("Contraseña restablecida por un administrador: usuario {UserId}, por {ActorId}",
                id, actorId);

        return await GetResponseAsync(id, cancellationToken);
    }

    public async Task<UserAccountResponse> ChangeStatusAsync(long id, UpdateUserStatusRequest request,
        CancellationToken cancellationToken)
    {
        var actorId = currentUser.UserId;

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await LockDentistProfileAsync(id, cancellationToken);
        var (user, role) = await LockForChangeAsync(id, cancellationToken);

        if (user.Status == request.Status)
            return await GetResponseAsync(id, cancellationToken);

        var otherActiveAdmins = 0;
        var upcomingAppointments = 0;
        if (request.Status == RecordStatus.Inactive)
        {
            if (role == Roles.Admin)
                otherActiveAdmins = await CountOtherActiveAdminsAsync(id, cancellationToken);

            if (role == Roles.Dentist)
            {
                var now = DateTime.UtcNow;
                upcomingAppointments = await db.Appointments.CountAsync(
                    a => a.DentistService.IdDentistNavigation.IdUser == id
                         && UserAccountRules.BlockingAppointmentStatuses.Contains(a.Status)
                         && a.EndsAt > now,
                    cancellationToken);
            }
        }

        UserAccountRules.EnsureCanChangeStatus(role, request.Status, id == actorId, otherActiveAdmins,
            upcomingAppointments);

        var previousStatus = user.Status;
        user.Status = request.Status;
        user.UpdatedAt = DateTime.UtcNow;

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        logger.LogInformation(
            "Estado de usuario cambiado: usuario {UserId} ({Role}), {PreviousStatus} -> {NewStatus}, por {ActorId}",
            id, role, previousStatus, request.Status, actorId);

        return await GetResponseAsync(id, cancellationToken);
    }

    /// <summary>
    /// Dentro de una transacción: bloquea la ficha del odontólogo, si la cuenta tiene una. AppointmentService la toma
    /// con FOR SHARE al reservar, así que desactivar espera a una reserva en curso y después cuenta su cita.
    /// Va antes de <see cref="LockForChangeAsync"/>: la reserva toma primero dentists y después users (por la llave
    /// foránea de appointment_logs.changed_by), y al revés las dos podrían bloquearse entre sí.
    /// </summary>
    private Task LockDentistProfileAsync(long userId, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT 1 FROM dentists WHERE id_user = {userId} FOR UPDATE", cancellationToken);

    /// <summary>
    /// Dentro de una transacción: bloquea la cuenta que se va a cambiar y las de todos los administradores activos,
    /// revisa que quien hace el cambio siga siendo un administrador activo (403 si no) y carga la cuenta (404 si no
    /// existe). Así, dos administradores que se desactivan o se degradan entre sí al mismo tiempo no pueden dejar
    /// el sistema sin administradores: la segunda solicitud espera y ve el cambio de la primera.
    /// </summary>
    private async Task<(User User, string Role)> LockForChangeAsync(long id, CancellationToken cancellationToken)
    {
        // Una sola sentencia y siempre en el mismo orden (por id), para no provocar bloqueos mutuos
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            SELECT 1 FROM users
            WHERE id_user = {id}
               OR (status = {RecordStatus.Active}
                   AND id_role = (SELECT id_role FROM roles WHERE name = {Roles.Admin}))
            ORDER BY id_user
            FOR UPDATE
            """, cancellationToken);

        // La autenticación ya revisó la cuenta al entrar (Program.cs), pero otro administrador la pudo desactivar o
        // degradar mientras esta solicitud esperaba el bloqueo: se vuelve a revisar
        var actorId = currentUser.UserId;
        var actorIsActiveAdmin = await db.Users.AnyAsync(
            u => u.IdUser == actorId && u.Status == RecordStatus.Active && u.IdRoleNavigation.Name == Roles.Admin,
            cancellationToken);
        if (!actorIsActiveAdmin)
            throw ApiException.Forbidden("Su cuenta ya no puede administrar usuarios.");

        var user = await db.Users.FirstOrDefaultAsync(u => u.IdUser == id, cancellationToken)
                   ?? throw ApiException.NotFound("El usuario no existe.");

        // Consulta aparte (no Include) para que cambiar IdRole después no choque con la navegación cargada
        var role = await db.Roles
            .Where(r => r.IdRole == user.IdRole)
            .Select(r => r.Name)
            .SingleAsync(cancellationToken);

        return (user, role);
    }

    private Task<int> CountOtherActiveAdminsAsync(long excludedUserId, CancellationToken cancellationToken) =>
        db.Users.CountAsync(
            u => u.IdUser != excludedUserId
                 && u.Status == RecordStatus.Active
                 && u.IdRoleNavigation.Name == Roles.Admin,
            cancellationToken);

    private Task<UserAccountResponse> GetResponseAsync(long id, CancellationToken cancellationToken) =>
        db.Users
            .AsNoTracking()
            .Where(u => u.IdUser == id)
            .Select(ToResponse)
            .FirstAsync(cancellationToken);

    /// <summary>
    /// La revisión previa del correo no evita que otra solicitud lo registre justo antes; la restricción UNIQUE sí.
    /// </summary>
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
            throw ApiException.Conflict("El correo ya está registrado.");
        }
    }
}
