using Maalca.Application.Common.DTOs;

namespace Maalca.Application.Common.Interfaces;

/// <summary>Contrato de edición del sello (ImprintContracts.cs): plantilla, documento y firma del autor.</summary>
public interface IImprintContractService
{
    Task<ImprintContractTemplateDto> GetTemplateAsync(Guid imprintId);
    Task<ImprintContractTemplateDto> SaveTemplateAsync(Guid imprintId, SaveImprintContractTemplateRequest request);
    Task<ImprintContractTemplateDto> ResetTemplateAsync(Guid imprintId);

    /// <summary>Documento visto por el sello (contrato suyo).</summary>
    Task<ImprintContractDocumentDto?> GetForImprintAsync(Guid imprintId, Guid contractId, string? language);
    /// <summary>Documento visto por el autor (contrato suyo).</summary>
    Task<ImprintContractDocumentDto?> GetForAuthorAsync(Guid authorId, Guid contractId, string? language);

    /// <summary>El autor firma: el contrato pasa a activo y queda la copia del texto firmado.</summary>
    Task<ImprintContractDocumentDto?> SignAsync(Guid authorId, Guid contractId, SignImprintContractRequest request,
        string? email, string? userId, string? ip, string? userAgent);
}
