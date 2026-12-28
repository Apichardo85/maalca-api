using Maalca.Application.Common;
using Maalca.Application.Common.DTOs;
using Maalca.Application.Common.Interfaces;
using Maalca.Domain.Entities;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Application.Services;

/// <summary>
/// Configuración del módulo Embarques. Toda consulta filtra por AffiliateId además del Id: el Id solo no basta para
/// tocar un registro de otro negocio.
/// </summary>
public class EmbarquesService : IEmbarquesService
{
    private const string ModuleToken = Pickups.ModuleToken;
    private const int MaxName = 120;
    private const int MaxPromo = 300;
    private const decimal MaxPrice = 10_000_000m;

    private readonly AppDbContext _db;

    public EmbarquesService(AppDbContext db) => _db = db;

    public async Task<bool> IsEnabledAsync(Guid affiliateId)
    {
        var affiliate = await _db.Affiliates.AsNoTracking().FirstOrDefaultAsync(a => a.Id == affiliateId);
        return affiliate is not null
            && (await ModuleAccess.GetActiveModulesAsync(_db, affiliate)).Contains(ModuleToken, StringComparer.OrdinalIgnoreCase);
    }

    // ── Zonas ────────────────────────────────────────────────────────────────────

    public async Task<List<ServiceZoneDto>> GetZonesAsync(Guid affiliateId) =>
        (await _db.ServiceZones.AsNoTracking()
            .Where(z => z.AffiliateId == affiliateId)
            .OrderByDescending(z => z.Purpose).ThenBy(z => z.SortOrder).ThenBy(z => z.Name)
            .ToListAsync())
        .Select(ToDto).ToList();

    public async Task<ServiceZoneDto> CreateZoneAsync(Guid affiliateId, UpsertServiceZoneRequest request)
    {
        var zone = new ServiceZone { AffiliateId = affiliateId };
        Apply(zone, request);
        _db.ServiceZones.Add(zone);
        await _db.SaveChangesAsync();
        return ToDto(zone);
    }

    public async Task<ServiceZoneDto?> UpdateZoneAsync(Guid affiliateId, Guid id, UpsertServiceZoneRequest request)
    {
        var zone = await _db.ServiceZones.FirstOrDefaultAsync(z => z.Id == id && z.AffiliateId == affiliateId);
        if (zone is null) return null;

        var previousPurpose = zone.Purpose;
        Apply(zone, request);
        // Una ruta que recoge en Elmira no puede amanecer apuntando a un destino.
        if (zone.Purpose != previousPurpose && await IsZoneInUseAsync(id))
            throw new InvalidOperationException("Esta zona ya se usa: crea otra en vez de cambiarla entre recogida y destino.");

        zone.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return ToDto(zone);
    }

    public async Task<EmbarquesDeleteResultDto?> DeleteZoneAsync(Guid affiliateId, Guid id)
    {
        var zone = await _db.ServiceZones.FirstOrDefaultAsync(z => z.Id == id && z.AffiliateId == affiliateId);
        if (zone is null) return null;

        var inUse = await IsZoneInUseAsync(id);
        if (inUse) { zone.IsActive = false; zone.UpdatedAt = DateTime.UtcNow; }
        else _db.ServiceZones.Remove(zone);
        await _db.SaveChangesAsync();
        return new EmbarquesDeleteResultDto(inUse ? "deactivated" : "deleted");
    }

    private async Task<bool> IsZoneInUseAsync(Guid zoneId) =>
        await _db.PickupRequests.AnyAsync(r => r.PickupZoneId == zoneId || r.DestinationZoneId == zoneId)
        || await _db.CargoRates.AnyAsync(r => r.DestinationZoneId == zoneId)
        || await _db.DeliveryRoutes.AnyAsync(r => r.PickupZoneId == zoneId);

    private static void Apply(ServiceZone zone, UpsertServiceZoneRequest r)
    {
        var purpose = (r.Purpose ?? "").Trim().ToLowerInvariant();
        if (purpose is not (ServiceZonePurposes.Pickup or ServiceZonePurposes.Destination))
            throw new ArgumentException("Zona: indica si es de recogida (pickup) o de destino (destination).");

        zone.Name = Required(r.Name, "Zona: el nombre", MaxName);
        zone.NameEn = Optional(r.NameEn, "Zona: el nombre en inglés", MaxName);
        zone.Purpose = purpose;
        zone.IsActive = r.IsActive;
        zone.SortOrder = r.SortOrder;
    }

    private static ServiceZoneDto ToDto(ServiceZone z) => new(z.Id, z.Name, z.NameEn, z.Purpose, z.IsActive, z.SortOrder);

    // ── Tarifario ────────────────────────────────────────────────────────────────

    public async Task<List<CargoRateDto>> GetRatesAsync(Guid affiliateId) =>
        (await _db.CargoRates.AsNoTracking()
            .Where(r => r.AffiliateId == affiliateId)
            .OrderBy(r => r.SortOrder).ThenBy(r => r.Name)
            .ToListAsync())
        .Select(ToDto).ToList();

    public async Task<CargoRateDto> CreateRateAsync(Guid affiliateId, UpsertCargoRateRequest request)
    {
        var rate = new CargoRate { AffiliateId = affiliateId };
        await ApplyAsync(rate, request);
        _db.CargoRates.Add(rate);
        await _db.SaveChangesAsync();
        return ToDto(rate);
    }

    public async Task<CargoRateDto?> UpdateRateAsync(Guid affiliateId, Guid id, UpsertCargoRateRequest request)
    {
        var rate = await _db.CargoRates.FirstOrDefaultAsync(r => r.Id == id && r.AffiliateId == affiliateId);
        if (rate is null) return null;
        await ApplyAsync(rate, request);
        rate.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return ToDto(rate);
    }

    public async Task<EmbarquesDeleteResultDto?> DeleteRateAsync(Guid affiliateId, Guid id)
    {
        var rate = await _db.CargoRates.FirstOrDefaultAsync(r => r.Id == id && r.AffiliateId == affiliateId);
        if (rate is null) return null;

        var inUse = await _db.PickupRequestLines.AnyAsync(l => l.CargoRateId == id)
            || await _db.DeliveryItems.AnyAsync(i => i.CargoRateId == id);
        if (inUse) { rate.IsActive = false; rate.UpdatedAt = DateTime.UtcNow; }
        else _db.CargoRates.Remove(rate);
        await _db.SaveChangesAsync();
        return new EmbarquesDeleteResultDto(inUse ? "deactivated" : "deleted");
    }

    private async Task ApplyAsync(CargoRate rate, UpsertCargoRateRequest r)
    {
        var unit = (r.Unit ?? "").Trim().ToLowerInvariant();
        if (unit is not (CargoRateUnits.Piece or CargoRateUnits.CubicFoot or CargoRateUnits.Photo))
            throw new ArgumentException("Tarifa: la unidad debe ser piece, cubic_foot o photo.");

        var name = Required(r.Name, "Tarifa: el nombre", MaxName);
        var price = r.Price;
        var registeredPrice = r.RegisteredPrice;
        if (unit == CargoRateUnits.Photo)
        {
            // Se cotiza viendo la foto: un precio guardado aquí se mostraría como si fuera el definitivo.
            price = 0m;
            registeredPrice = null;
        }
        else
        {
            ValidatePrice(price, "Tarifa: el precio");
            if (registeredPrice is { } reg)
            {
                ValidatePrice(reg, "Tarifa: el precio de cliente registrado");
                if (reg > price)
                    throw new ArgumentException("Tarifa: el precio de cliente registrado no puede ser mayor que el normal.");
            }
        }

        if (r.DestinationZoneId is { } zoneId && !await _db.ServiceZones.AnyAsync(z =>
                z.Id == zoneId && z.AffiliateId == rate.AffiliateId && z.Purpose == ServiceZonePurposes.Destination))
            throw new ArgumentException("Tarifa: esa zona de destino no existe.");

        rate.Name = name;
        rate.NameEn = Optional(r.NameEn, "Tarifa: el nombre en inglés", MaxName);
        rate.Unit = unit;
        rate.Price = price;
        rate.RegisteredPrice = registeredPrice;
        rate.DestinationZoneId = r.DestinationZoneId;
        rate.PromoNote = Optional(r.PromoNote, "Tarifa: la nota de promoción", MaxPromo);
        rate.PromoNoteEn = Optional(r.PromoNoteEn, "Tarifa: la nota de promoción en inglés", MaxPromo);
        rate.IsActive = r.IsActive;
        rate.SortOrder = r.SortOrder;
    }

    internal static CargoRateDto ToDto(CargoRate r) => new(
        r.Id, r.Name, r.NameEn, r.Unit, r.Price, r.RegisteredPrice,
        r.DestinationZoneId, r.PromoNote, r.PromoNoteEn, r.IsActive, r.SortOrder);

    // ── Ajustes ──────────────────────────────────────────────────────────────────

    public async Task<EmbarquesSettingsDto?> GetSettingsAsync(Guid affiliateId)
    {
        var row = await _db.Affiliates.AsNoTracking()
            .Where(a => a.Id == affiliateId)
            .Select(a => new { a.Settings })
            .FirstOrDefaultAsync();
        return row is null ? null : EmbarquesSettings.Parse(row.Settings);
    }

    public async Task<EmbarquesSettingsDto?> UpdateSettingsAsync(Guid affiliateId, UpdateEmbarquesSettingsRequest request)
    {
        var affiliate = await _db.Affiliates.FirstOrDefaultAsync(a => a.Id == affiliateId);
        if (affiliate is null) return null;

        var updated = EmbarquesSettings.Apply(EmbarquesSettings.Parse(affiliate.Settings), request);
        affiliate.Settings = EmbarquesSettings.Write(affiliate.Settings, updated);
        affiliate.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return updated;
    }

    // ── Validación ───────────────────────────────────────────────────────────────

    private static void ValidatePrice(decimal value, string field)
    {
        if (value is <= 0m or > MaxPrice || decimal.Round(value, 2) != value)
            throw new ArgumentException($"{field} debe ser mayor que 0 y con dos decimales máximo.");
    }

    private static string Required(string? value, string field, int max) =>
        Optional(value, field, max) ?? throw new ArgumentException($"{field} es obligatorio.");

    private static string? Optional(string? value, string field, int max)
    {
        var v = value?.Trim();
        if (string.IsNullOrEmpty(v)) return null;
        return v.Length <= max ? v : throw new ArgumentException($"{field} admite {max} caracteres máximo.");
    }
}
