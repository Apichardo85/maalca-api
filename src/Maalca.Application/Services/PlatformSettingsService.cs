using Maalca.Application.Common.DTOs;
using Maalca.Application.Common.Interfaces;
using Maalca.Domain.Entities;
using Maalca.Domain.Enums;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Application.Services;

/// <summary>Ajustes de la plataforma (fila Id = 1; si no existe, se crea al guardar).</summary>
public class PlatformSettingsService : IPlatformSettingsService
{
    private readonly AppDbContext _db;

    public PlatformSettingsService(AppDbContext db) => _db = db;

    public async Task<PlatformSettingsDto> GetAsync()
    {
        var row = await _db.PlatformSettings.AsNoTracking().FirstOrDefaultAsync(x => x.Id == 1);
        return await ToDtoAsync(row);
    }

    public async Task<PlatformSettingsDto> SetEditorialImprintAsync(Guid? imprintId, string? email)
    {
        if (imprintId is Guid id && !await _db.Affiliates.AnyAsync(a => a.Id == id && a.BusinessType == BusinessType.Publisher))
            throw new ArgumentException("Ese negocio no es un sello editorial.");

        var row = await _db.PlatformSettings.FirstOrDefaultAsync(x => x.Id == 1);
        if (row is null)
        {
            row = new PlatformSettings { Id = 1 };
            _db.PlatformSettings.Add(row);
        }
        row.EditorialImprintId = imprintId;
        row.UpdatedAt = DateTime.UtcNow;
        row.UpdatedBy = email;
        await _db.SaveChangesAsync();
        return await ToDtoAsync(row);
    }

    public async Task<PublicEditorialDto?> GetPublicEditorialAsync()
    {
        var id = await _db.PlatformSettings.AsNoTracking().Where(x => x.Id == 1).Select(x => x.EditorialImprintId).FirstOrDefaultAsync();
        if (id is null) return null;
        var imprint = await _db.Affiliates.AsNoTracking()
            .Where(a => a.Id == id && a.Published && a.BusinessType == BusinessType.Publisher)
            .Select(a => new { a.Slug, a.Name, a.ContactEmail })
            .FirstOrDefaultAsync();
        if (imprint is null) return null;
        var submissions = await _db.LiteraryProfiles.AsNoTracking().Where(p => p.AffiliateId == id).Select(p => p.SubmissionsEmail).FirstOrDefaultAsync();
        return new PublicEditorialDto(imprint.Slug, imprint.Name, string.IsNullOrWhiteSpace(submissions) ? imprint.ContactEmail : submissions);
    }

    private async Task<PlatformSettingsDto> ToDtoAsync(PlatformSettings? row)
    {
        if (row?.EditorialImprintId is not Guid id) return new PlatformSettingsDto(null, null, null, row?.UpdatedAt, row?.UpdatedBy);
        var a = await _db.Affiliates.AsNoTracking().Where(x => x.Id == id).Select(x => new { x.Name, x.Slug }).FirstOrDefaultAsync();
        return new PlatformSettingsDto(id, a?.Name, a?.Slug, row.UpdatedAt, row.UpdatedBy);
    }
}
