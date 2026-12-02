namespace Maalca.Application.Common.DTOs;

// ── Contrato de edición: plantilla del sello, documento y firma del autor ──────────────────────────

public record ImprintContractTemplateDto(
    string Title, string Body, string TitleEn, string BodyEn, string? SignerName,
    bool IsCustom, IReadOnlyList<TemplateTagDto> Tags);

public record SaveImprintContractTemplateRequest(string Title, string Body, string? TitleEn, string? BodyEn, string? SignerName);

public record ImprintContractSignatureDto(
    Guid Id, string Language, string Title, string Body, string DocumentHash,
    string SignedByName, string? SignedByEmail, string? ImprintSignerName, string? Ip, DateTime SignedAt);

/// <summary>
/// El contrato listo para leer. Si está firmado y vigente, Title/Body son la copia firmada (no la plantilla de hoy).
/// DocumentHash se devuelve al firmar: si el texto cambió mientras el autor leía, la firma se rechaza.
/// </summary>
public record ImprintContractDocumentDto(
    Guid ContractId, string Status, string Language, string Title, string Body, string DocumentHash,
    string ImprintName, string? ImprintLogoUrl, string AuthorName, string? ImprintSignerName,
    ImprintContractSignatureDto? Signature, IReadOnlyList<ImprintContractSignatureDto> History);

public record SignImprintContractRequest(string Name, bool Agree, string DocumentHash, string? Language);
