using Maalca.Application.Common.DTOs;

namespace Maalca.Application.Common.Interfaces;

/// <summary>Ajustes de la plataforma (una fila). Ver Domain/Entities/PlatformSettings.cs.</summary>
public interface IPlatformSettingsService
{
    Task<PlatformSettingsDto> GetAsync();
    /// <summary>imprintId null = maalca.com/editorial sin sello. ArgumentException si no es un sello.</summary>
    Task<PlatformSettingsDto> SetEditorialImprintAsync(Guid? imprintId, string? email);
    /// <summary>Sello publicado de maalca.com/editorial, o null.</summary>
    Task<PublicEditorialDto?> GetPublicEditorialAsync();
}
