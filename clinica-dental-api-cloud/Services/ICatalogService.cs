using clinica_dental_api_cloud.DTOs.Catalog;

namespace clinica_dental_api_cloud.Services;

public interface ICatalogService
{
    /// <summary>
    /// Active services, by name.
    /// </summary>
    Task<IReadOnlyList<ServiceResponse>> GetServicesAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Todos los servicios, también los inactivos, por nombre. Para el administrador.
    /// </summary>
    Task<IReadOnlyList<ServiceAdminResponse>> GetAllServicesAsync(CancellationToken cancellationToken);

    /// <summary>
    /// 409 si ya existe un servicio con ese nombre.
    /// </summary>
    Task<ServiceAdminResponse> CreateServiceAsync(SaveServiceRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// 404 si el servicio no existe; 409 si otro servicio ya tiene ese nombre.
    /// </summary>
    Task<ServiceAdminResponse> UpdateServiceAsync(long id, SaveServiceRequest request,
        CancellationToken cancellationToken);

    /// <summary>
    /// Active dentists; with serviceId, only those enabled for that service.
    /// </summary>
    Task<IReadOnlyList<DentistResponse>> GetDentistsAsync(long? serviceId, CancellationToken cancellationToken);

    /// <summary>
    /// Todas las especialidades, por nombre.
    /// </summary>
    Task<IReadOnlyList<SpecialtyResponse>> GetSpecialtiesAsync(CancellationToken cancellationToken);

    /// <summary>
    /// 409 si ya existe una especialidad con ese nombre.
    /// </summary>
    Task<SpecialtyResponse> CreateSpecialtyAsync(CreateSpecialtyRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// El odontólogo vinculado al usuario de la sesión, con su horario y bloqueos. 404 si la cuenta no tiene ficha.
    /// </summary>
    Task<DentistProfileResponse> GetOwnDentistAsync(CancellationToken cancellationToken);
}
