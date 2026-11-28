using Maalca.Application.Common.DTOs;

namespace Maalca.Application.Common.Interfaces;

/// <summary>
/// Historial de configuración de un negocio (lo escribe ChangeHistoryInterceptor) y su reversión.
/// Errores: ArgumentException (no se puede), KeyNotFoundException (no existe).
/// </summary>
public interface IChangeHistoryService
{
    Task<IReadOnlyList<ChangeSetDto>> ListAsync(Guid affiliateId, int take, DateTime? before);
    Task<IReadOnlyList<ChangeSetDto>> ListForTicketAsync(Guid ticketId);

    /// <summary>
    /// Deshace un ChangeSet. Campo por campo: si alguien lo cambió después, no se pisa (va a Conflicts) salvo
    /// con force. affiliateScope: si viene, el ChangeSet tiene que ser de ese negocio (lado /space).
    /// </summary>
    Task<RevertResultDto> RevertAsync(Guid changeSetId, Guid? affiliateScope, string? actorEmail, bool force);
}
