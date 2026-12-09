using clinica_dental_api_cloud.DTOs.Catalog;
using clinica_dental_api_cloud.DTOs.Dentists;

namespace clinica_dental_api_cloud.Services;

/// <summary>
/// Fichas de odontólogos para el administrador. Todos los métodos con id dan 404 si el odontólogo no existe.
/// </summary>
public interface IDentistAdminService
{
    /// <summary>
    /// Todos los odontólogos, también los inactivos, por nombre.
    /// </summary>
    Task<IReadOnlyList<DentistAdminResponse>> ListAsync(CancellationToken cancellationToken);

    Task<DentistDetailResponse> GetAsync(long id, CancellationToken cancellationToken);

    /// <summary>
    /// 400 si la especialidad no existe; 409 si otro odontólogo ya tiene ese número de colegiado.
    /// </summary>
    Task<DentistDetailResponse> UpdateAsync(long id, UpdateDentistRequest request,
        CancellationToken cancellationToken);

    /// <summary>
    /// 409 si se quiere desactivar y tiene citas por atender.
    /// </summary>
    Task<DentistDetailResponse> ChangeStatusAsync(long id, UpdateDentistStatusRequest request,
        CancellationToken cancellationToken);

    /// <summary>
    /// 400 si un servicio no existe; 409 si se quita uno con el que ya tuvo citas.
    /// </summary>
    Task<DentistDetailResponse> SetServicesAsync(long id, SetDentistServicesRequest request,
        CancellationToken cancellationToken);

    /// <summary>
    /// Reemplaza el horario semanal. Las citas que quedan fuera no cambian: van en AppointmentsOutsideSchedule.
    /// </summary>
    Task<DentistDetailResponse> SetSchedulesAsync(long id, SetDentistSchedulesRequest request,
        CancellationToken cancellationToken);

    /// <summary>
    /// 409 si choca con otro bloqueo o con citas por atender; con citas, la respuesta trae la lista "appointments".
    /// </summary>
    Task<DentistBlockResponse> AddBlockAsync(long id, CreateDentistBlockRequest request,
        CancellationToken cancellationToken);

    /// <summary>
    /// 404 si el bloqueo no existe o es de otro odontólogo.
    /// </summary>
    Task RemoveBlockAsync(long id, long blockId, CancellationToken cancellationToken);
}
