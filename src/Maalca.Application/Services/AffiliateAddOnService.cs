using Maalca.Application.Common.DTOs;
using Maalca.Application.Common.Interfaces;
using Maalca.Domain.Entities;
using Maalca.Domain.Enums;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Application.Services;

/// <summary>
/// Extras contratados por negocio (ver Domain/Entities/AffiliateAddOn.cs). Solo extras recurrentes y que MaalCa
/// cobra aparte: la pantalla adicional y el servicio completo de pantallas se cobran en la suscripción de Stripe
/// y ya cuentan en su MRR, así que aquí se rechazan para no contarlos dos veces.
/// Lo usan el helpdesk (Soporte 24/7 → puntos y tiempo del add-on) y el MRR de /ops.
/// </summary>
public class AffiliateAddOnService : IAffiliateAddOnService
{
    /// <summary>Extras que se cobran dentro de la suscripción de Stripe (no se contratan aquí).</summary>
    public static readonly IReadOnlySet<string> StripeBilledKeys = new HashSet<string> { "extra-screen", "screen-full-service" };

    private readonly AppDbContext _db;
    private readonly IAuditLogService _audit;

    public AffiliateAddOnService(AppDbContext db, IAuditLogService audit)
    {
        _db = db;
        _audit = audit;
    }

    private static bool IsRecurring(AddOnUnit unit) => unit is AddOnUnit.Monthly or AddOnUnit.PerLocationMonthly;

    private static bool IsAssignable(PlatformAddOn a) =>
        IsRecurring(a.Unit) && !StripeBilledKeys.Contains(a.Key)
        && !a.Key.StartsWith("unit-") && !a.Key.StartsWith("corp-") && !a.Key.StartsWith("data-import");

    public async Task<AffiliateAddOnsDto> GetAsync(Guid affiliateId)
    {
        var affiliate = await _db.Affiliates.AsNoTracking().Select(a => new { a.Id, a.Country })
            .FirstOrDefaultAsync(a => a.Id == affiliateId)
            ?? throw new KeyNotFoundException("Ese negocio no existe.");

        var items = await _db.AffiliateAddOns.AsNoTracking()
            .Where(x => x.AffiliateId == affiliateId)
            .OrderBy(x => x.EndedAt != null).ThenByDescending(x => x.StartedAt)
            .Take(50)
            .Select(x => new AffiliateAddOnDto(x.Id, x.PlatformAddOnId, x.PlatformAddOn.Key, x.PlatformAddOn.NameEs,
                x.Quantity, x.MonthlyUsd, x.MonthlyUsd * x.Quantity, x.StartedAt, x.EndedAt, x.Notes, x.CreatedBy, x.EndedBy))
            .ToListAsync();

        // Precio sugerido = lista con el nivel del país (igual que el catálogo público), salvo los que no lo aplican.
        var (factor, fine) = await TierAsync(affiliate.Country);
        var catalog = (await _db.PlatformAddOns.AsNoTracking().Where(a => a.Active).OrderBy(a => a.SortOrder).ToListAsync())
            .Where(IsAssignable)
            .Select(a => new AssignableAddOnDto(a.Id, a.Key, a.NameEs, a.Price,
                a.ApplyTierDiscount && factor != 1m ? PricingEngine.ApplyTier(a.Price, factor, fine) : a.Price))
            .ToList();

        return new AffiliateAddOnsDto(items, catalog);
    }

    private async Task<(decimal Factor, decimal Fine)> TierAsync(string? country)
    {
        var code = (country ?? "").Trim().ToUpperInvariant();
        var tierNumber = code.Length == 0 ? 1
            : await _db.CountryTiers.AsNoTracking().Where(c => c.Country.ToUpper() == code).Select(c => (int?)c.Tier).FirstOrDefaultAsync() ?? 1;
        var tier = await _db.PriceTiers.AsNoTracking().FirstOrDefaultAsync(t => t.Tier == tierNumber);
        if (tier is null) return (1m, 1m);
        return (tier.Factor, Math.Min(tier.RoundTo <= 0 ? 1m : tier.RoundTo, 1m));
    }

    public async Task<AffiliateAddOnsDto> AddAsync(Guid affiliateId, AddAffiliateAddOnRequest request, string? email)
    {
        if (!await _db.Affiliates.AnyAsync(a => a.Id == affiliateId))
            throw new KeyNotFoundException("Ese negocio no existe.");
        var addOn = await _db.PlatformAddOns.FirstOrDefaultAsync(a => a.Id == request.PlatformAddOnId && a.Active)
            ?? throw new KeyNotFoundException("Ese extra no existe o está apagado.");
        if (!IsAssignable(addOn))
            throw new ArgumentException(StripeBilledKeys.Contains(addOn.Key)
                ? "Ese extra se cobra dentro de la suscripción de Stripe (desde el panel del negocio)."
                : "Solo se contratan aquí los extras mensuales.");
        if (request.Quantity is < 1 or > 50) throw new ArgumentException("La cantidad va de 1 a 50.");
        if (request.MonthlyUsd is < 0m or > 100000m) throw new ArgumentException("El precio mensual no es válido.");

        var active = await _db.AffiliateAddOns.AnyAsync(x => x.AffiliateId == affiliateId && x.PlatformAddOnId == addOn.Id && x.EndedAt == null);
        if (active) throw new InvalidOperationException($"El negocio ya tiene \"{addOn.NameEs}\" activo. Termínalo primero para cambiar precio o cantidad.");

        var link = new AffiliateAddOn
        {
            AffiliateId = affiliateId,
            PlatformAddOnId = addOn.Id,
            Quantity = request.Quantity,
            MonthlyUsd = Math.Round(request.MonthlyUsd, 2),
            Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim()[..Math.Min(500, request.Notes.Trim().Length)],
            CreatedBy = email,
        };
        _db.AffiliateAddOns.Add(link);
        await _db.SaveChangesAsync();

        await _audit.LogAsync(affiliateId, "ops.addon.added", "AffiliateAddOn", link.Id,
            $"Extra contratado: {addOn.NameEs} × {link.Quantity} a ${link.MonthlyUsd}/mes", actorName: email,
            metadata: new { addOn.Key, link.Quantity, link.MonthlyUsd });
        return await GetAsync(affiliateId);
    }

    public async Task<AffiliateAddOnsDto> EndAsync(Guid affiliateId, Guid affiliateAddOnId, string? email)
    {
        var link = await _db.AffiliateAddOns.Include(x => x.PlatformAddOn)
            .FirstOrDefaultAsync(x => x.Id == affiliateAddOnId && x.AffiliateId == affiliateId)
            ?? throw new KeyNotFoundException("Ese extra no existe en este negocio.");
        if (link.EndedAt is null)
        {
            link.EndedAt = DateTime.UtcNow;
            link.EndedBy = email;
            link.UpdatedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync();
            await _audit.LogAsync(affiliateId, "ops.addon.ended", "AffiliateAddOn", link.Id,
                $"Extra terminado: {link.PlatformAddOn.NameEs}", actorName: email, metadata: new { link.PlatformAddOn.Key });
        }
        return await GetAsync(affiliateId);
    }

    public async Task<decimal> ActiveMonthlyTotalAsync() =>
        await _db.AffiliateAddOns.AsNoTracking().Where(x => x.EndedAt == null).SumAsync(x => (decimal?)(x.MonthlyUsd * x.Quantity)) ?? 0m;
}
