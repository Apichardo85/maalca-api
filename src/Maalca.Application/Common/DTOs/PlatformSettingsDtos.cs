namespace Maalca.Application.Common.DTOs;

public record PlatformSettingsDto(Guid? EditorialImprintId, string? EditorialImprintName, string? EditorialImprintSlug, DateTime? UpdatedAt, string? UpdatedBy);

public record SetEditorialImprintRequest(Guid? AffiliateId);

public record PublicEditorialDto(string ImprintSlug, string ImprintName, string? SubmissionsEmail);
