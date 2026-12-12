using System.Linq.Expressions;
using clinica_dental_api_cloud.Data;
using clinica_dental_api_cloud.Data.Entities;
using clinica_dental_api_cloud.DTOs.Catalog;
using clinica_dental_api_cloud.Errors;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace clinica_dental_api_cloud.Services;

public class CatalogService(ClinicaDbContext db, ICurrentUser currentUser, ILogger<CatalogService> logger)
    : ICatalogService
{
    private const string DuplicateServiceMessage = "Ya existe un servicio con ese nombre.";
    private const string DuplicateSpecialtyMessage = "Ya existe una especialidad con ese nombre.";

    // Bloqueos que se devuelven: los que terminaron hace menos de una semana y los futuros (la agenda es semanal)
    private static readonly TimeSpan PastBlocksWindow = TimeSpan.FromDays(7);

    public async Task<DentistProfileResponse> GetOwnDentistAsync(CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId;
        var since = DateTime.UtcNow - PastBlocksWindow;

        var dentist = await db.Dentists
                          .AsNoTracking()
                          .Where(d => d.IdUser == userId)
                          .Select(d => new
                          {
                              d.IdDentist,
                              d.IdUserNavigation.FullName,
                              Specialty = d.IdSpecialtyNavigation.Name,
                              d.LicenseNumber,
                              Services = d.DentistServices
                                  .Where(ds => ds.IdServiceNavigation.Status == RecordStatus.Active)
                                  .OrderBy(ds => ds.IdServiceNavigation.Name)
                                  .Select(ds => new ServiceResponse(ds.IdService, ds.IdServiceNavigation.Name,
                                      ds.IdServiceNavigation.Description, ds.IdServiceNavigation.DurationMinutes,
                                      ds.IdServiceNavigation.Price))
                                  .ToList(),
                              Schedules = d.DentistSchedules
                                  .OrderBy(s => s.DayOfWeek).ThenBy(s => s.StartTime)
                                  .Select(s => new { s.DayOfWeek, s.StartTime, s.EndTime })
                                  .ToList(),
                              Blocks = d.DentistBlocks
                                  .Where(b => b.EndsAt >= since)
                                  .OrderBy(b => b.StartsAt)
                                  .Select(b => new DentistBlockResponse(b.IdBlock, b.StartsAt, b.EndsAt, b.Reason))
                                  .ToList()
                          })
                          .AsSplitQuery()
                          .FirstOrDefaultAsync(cancellationToken)
                      ?? throw ApiException.NotFound("Su usuario no está vinculado a un odontólogo.");

        var schedules = dentist.Schedules
            .Select(s => DentistScheduleResponse.From(s.DayOfWeek, s.StartTime, s.EndTime))
            .ToList();

        return new DentistProfileResponse(dentist.IdDentist, dentist.FullName, dentist.Specialty,
            dentist.LicenseNumber, dentist.Services, schedules, dentist.Blocks);
    }

    public async Task<IReadOnlyList<ServiceResponse>> GetServicesAsync(CancellationToken cancellationToken)
    {
        return await db.Services
            .AsNoTracking()
            .Where(s => s.Status == RecordStatus.Active)
            .OrderBy(s => s.Name)
            .Select(s => new ServiceResponse(s.IdService, s.Name, s.Description, s.DurationMinutes, s.Price))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ServiceAdminResponse>> GetAllServicesAsync(CancellationToken cancellationToken)
    {
        return await db.Services
            .AsNoTracking()
            .OrderBy(s => s.Name)
            .Select(ToAdminResponse(DateTime.UtcNow))
            .ToListAsync(cancellationToken);
    }

    public async Task<ServiceAdminResponse> CreateServiceAsync(SaveServiceRequest request,
        CancellationToken cancellationToken)
    {
        var service = new Service();
        await ApplyAsync(service, request, cancellationToken);
        db.Services.Add(service);

        await SaveAsync(DuplicateServiceMessage, cancellationToken);

        logger.LogInformation("Servicio creado: {ServiceId}, por {ActorId}", service.IdService, currentUser.UserId);

        return await GetAdminResponseAsync(service.IdService, cancellationToken);
    }

    public async Task<ServiceAdminResponse> UpdateServiceAsync(long id, SaveServiceRequest request,
        CancellationToken cancellationToken)
    {
        var service = await db.Services.FirstOrDefaultAsync(s => s.IdService == id, cancellationToken)
                      ?? throw ApiException.NotFound("El servicio no existe.");
        var previousStatus = service.Status;

        // Las citas agendadas no cambian: guardan su propio precio (price_snapshot) y su hora de fin (ends_at)
        await ApplyAsync(service, request, cancellationToken);

        await SaveAsync(DuplicateServiceMessage, cancellationToken);

        logger.LogInformation("Servicio editado: {ServiceId}, estado {PreviousStatus} -> {NewStatus}, por {ActorId}",
            id, previousStatus, service.Status, currentUser.UserId);

        return await GetAdminResponseAsync(id, cancellationToken);
    }

    public async Task<IReadOnlyList<SpecialtyResponse>> GetSpecialtiesAsync(CancellationToken cancellationToken)
    {
        // La tabla no tiene estado: todas están disponibles
        return await db.Specialties
            .AsNoTracking()
            .OrderBy(s => s.Name)
            .Select(s => new SpecialtyResponse(
                s.IdSpecialty,
                s.Name,
                s.Description,
                s.Dentists.Count(d => d.Status == RecordStatus.Active
                                      && d.IdUserNavigation.Status == RecordStatus.Active)))
            .ToListAsync(cancellationToken);
    }

    public async Task<SpecialtyResponse> CreateSpecialtyAsync(CreateSpecialtyRequest request,
        CancellationToken cancellationToken)
    {
        var name = request.Name.Trim();
        var lowerName = name.ToLowerInvariant();
        if (await db.Specialties.AnyAsync(s => s.Name.ToLower() == lowerName, cancellationToken))
            throw ApiException.Conflict(DuplicateSpecialtyMessage);

        var specialty = new Specialty
        {
            Name = name,
            Description = UserAccountRules.TrimOrNull(request.Description)
        };
        db.Specialties.Add(specialty);

        await SaveAsync(DuplicateSpecialtyMessage, cancellationToken);

        logger.LogInformation("Especialidad creada: {SpecialtyId}, por {ActorId}", specialty.IdSpecialty,
            currentUser.UserId);

        // Recién creada: todavía no puede tener odontólogos
        return new SpecialtyResponse(specialty.IdSpecialty, specialty.Name, specialty.Description, 0);
    }

    public async Task<IReadOnlyList<DentistResponse>> GetDentistsAsync(long? serviceId,
        CancellationToken cancellationToken)
    {
        var query = db.Dentists
            .AsNoTracking()
            .Where(d => d.Status == RecordStatus.Active && d.IdUserNavigation.Status == RecordStatus.Active);

        if (serviceId is not null)
            query = query.Where(d => d.DentistServices.Any(ds => ds.IdService == serviceId));

        return await query
            .OrderBy(d => d.IdUserNavigation.FullName)
            .Select(d => new DentistResponse(
                d.IdDentist,
                d.IdUserNavigation.FullName,
                d.IdSpecialtyNavigation.Name,
                d.LicenseNumber))
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Pasa los datos de la solicitud al servicio. 409 si otro servicio ya usa el nombre: la restricción UNIQUE
    /// distingue mayúsculas, así que "endodoncia" y "Endodoncia" se comparan aquí.
    /// </summary>
    private async Task ApplyAsync(Service service, SaveServiceRequest request, CancellationToken cancellationToken)
    {
        var name = request.Name.Trim();
        var lowerName = name.ToLowerInvariant();
        var id = service.IdService;
        if (await db.Services.AnyAsync(s => s.IdService != id && s.Name.ToLower() == lowerName, cancellationToken))
            throw ApiException.Conflict(DuplicateServiceMessage);

        service.Name = name;
        service.Description = UserAccountRules.TrimOrNull(request.Description);
        service.DurationMinutes = (short)request.DurationMinutes!.Value;
        service.Price = request.Price!.Value;
        service.Status = request.Status;
    }

    private Task<ServiceAdminResponse> GetAdminResponseAsync(long id, CancellationToken cancellationToken) =>
        db.Services
            .AsNoTracking()
            .Where(s => s.IdService == id)
            .Select(ToAdminResponse(DateTime.UtcNow))
            .FirstAsync(cancellationToken);

    private static Expression<Func<Service, ServiceAdminResponse>> ToAdminResponse(DateTime now) =>
        s => new ServiceAdminResponse(
            s.IdService,
            s.Name,
            s.Description,
            s.DurationMinutes,
            s.Price,
            s.Status,
            s.DentistServices.Count(ds => ds.IdDentistNavigation.Status == RecordStatus.Active
                                          && ds.IdDentistNavigation.IdUserNavigation.Status == RecordStatus.Active),
            s.DentistServices
                .SelectMany(ds => ds.Appointments)
                .Count(a => UserAccountRules.BlockingAppointmentStatuses.Contains(a.Status) && a.EndsAt > now));

    /// <summary>
    /// La revisión previa del nombre no evita que otra solicitud lo registre justo antes; la restricción UNIQUE sí.
    /// </summary>
    private async Task SaveAsync(string duplicateMessage, CancellationToken cancellationToken)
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
            throw ApiException.Conflict(duplicateMessage);
        }
    }
}
