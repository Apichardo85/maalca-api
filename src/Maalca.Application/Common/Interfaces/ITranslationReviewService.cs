using Maalca.Application.Common.DTOs;

namespace Maalca.Application.Common.Interfaces;

/// <summary>Revisión humana de traducciones (TranslationReview.cs): el autor asigna, la revisora valida por enlace.</summary>
public interface ITranslationReviewService
{
    Task<TranslationReviewPanelDto?> GetPanelAsync(Guid affiliateId, Guid workId, string language);
    Task<TranslationReviewPanelDto?> AssignAsync(Guid affiliateId, Guid workId, string language, AssignTranslationReviewerRequest request);
    Task<TranslationReviewPanelDto?> ResendAsync(Guid affiliateId, Guid workId, string language, Guid reviewerId);
    Task<TranslationReviewPanelDto?> RevokeAsync(Guid affiliateId, Guid workId, string language, Guid reviewerId);

    Task<PublicTranslationReviewDto?> GetPublicAsync(string token);
    Task<PublicReviewChapterDto?> GetPublicChapterAsync(string token, Guid chapterId);
    Task<PublicReviewChapterDto?> SavePublicChapterAsync(string token, Guid chapterId, SaveReviewChapterRequest request);
    Task<PublicReviewChapterDto?> ValidatePublicChapterAsync(string token, Guid chapterId, bool validated);
}
