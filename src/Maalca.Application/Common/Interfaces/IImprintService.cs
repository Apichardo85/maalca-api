using Maalca.Application.Common.DTOs;

namespace Maalca.Application.Common.Interfaces;

/// <summary>
/// Sello editorial (ImprintAuthor.cs). El sello invita, el autor acepta; las obras se enlazan por llave.
/// null = no existe o no es de ese negocio (404). ArgumentException = datos inválidos (400).
/// InvalidOperationException = el negocio no es del tipo que pide la operación (403).
/// </summary>
public interface IImprintService
{
    // Lado del sello (el negocio activo es Publisher).
    Task<IReadOnlyList<ImprintContractDto>> GetAuthorsAsync(Guid imprintId);
    Task<ImprintContractDto> InviteAsync(Guid imprintId, InviteImprintAuthorRequest request);
    Task<ImprintContractDto?> UpdateTermsAsync(Guid imprintId, Guid contractId, UpdateImprintContractRequest request);
    Task<EndImprintContractResultDto?> EndAsync(Guid imprintId, Guid contractId);
    Task<IReadOnlyList<ImprintWorkDto>> GetWorksAsync(Guid imprintId);

    // Invitación por correo a quien todavía no tiene espacio de autor.
    Task<IReadOnlyList<ImprintInvitationDto>> GetInvitationsAsync(Guid imprintId);
    Task<ImprintInvitationDto> InviteByEmailAsync(Guid imprintId, InviteImprintByEmailRequest request);
    Task<ImprintInvitationDto?> ResendInvitationAsync(Guid imprintId, Guid invitationId);
    Task<bool> RevokeInvitationAsync(Guid imprintId, Guid invitationId);
    /// <summary>Lo que ve quien abre el enlace del correo. null = enlace inválido.</summary>
    Task<PublicImprintInvitationDto?> GetPublicInvitationAsync(string token);
    /// <summary>El espacio de autor (nuevo o existente) reclama la invitación: nace el contrato en "invited".</summary>
    Task<ImprintContractDto> ClaimInvitationAsync(Guid authorId, string token);

    // Lado del autor.
    Task<IReadOnlyList<ImprintContractDto>> GetMyContractsAsync(Guid authorId);
    Task<ImprintContractDto?> RespondAsync(Guid authorId, Guid contractId, bool accept);
    Task<IReadOnlyList<ImprintOptionDto>> GetOptionsAsync(Guid affiliateId);

    /// <summary>Regla de enlace: ¿puede esta obra (de affiliateId) salir con imprintId?</summary>
    Task<bool> CanUseImprintAsync(Guid affiliateId, Guid imprintId);
}
