using Maalca.Application.Inventory;
using Maalca.Domain.Entities;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Application.Equipment;

public record CustomerSiteDto(Guid Id, Guid CustomerId, string Name, string? Address, decimal? GpsLat, decimal? GpsLng,
    string? ContactName, string? ContactPhone, string? Notes, bool IsActive, bool IsDemo);
public record UpsertCustomerSiteRequest(string Name, string? Address = null, decimal? GpsLat = null, decimal? GpsLng = null,
    string? ContactName = null, string? ContactPhone = null, string? Notes = null, bool IsActive = true);

public record AssetRowDto(Guid Id, Guid InventoryItemId, string ItemName, string SerialNumber, string Status, string Ownership,
    Guid? CustomerId, string? CustomerName, Guid? CustomerSiteId, string? SiteName, string? LocationNote,
    DateOnly? InstalledAt, DateOnly? WarrantyUntil, bool UnderWarranty, string? HealthOverride, bool IsDemo);
public record AssetEventDto(Guid Id, string Type, DateTime OccurredAt, string? Notes, string? CreatedBy,
    Guid? CustomerId, string? CustomerName, Guid? CustomerSiteId, string? SiteName, Guid? OrderId, Guid? InvoiceId);
public record AssetDetailDto(AssetRowDto Asset, Guid? ResponsibleTeamMemberId, string? ResponsibleName, string? Notes,
    Guid? OrderId, Guid? InvoiceId, IReadOnlyList<AssetEventDto> Events);
public record AssetPageDto(IReadOnlyList<AssetRowDto> Items, int Total, int Page, int PageSize);

/// <summary>
/// PATCH de un equipo: solo se tocan los campos que vienen. "Clear*" vacía el campo (null en JSON no se distingue de
/// "no vino"). Cambiar de cliente o de sede queda en la bitácora.
/// </summary>
public record UpdateAssetRequest(
    Guid? CustomerId = null, bool ClearCustomer = false,
    Guid? CustomerSiteId = null, bool ClearSite = false,
    Guid? ResponsibleTeamMemberId = null, bool ClearResponsible = false,
    string? LocationNote = null,
    DateOnly? InstalledAt = null, bool ClearInstalledAt = false,
    DateOnly? WarrantyUntil = null, bool ClearWarranty = false,
    string? HealthOverride = null, bool ClearHealthOverride = false,
    string? Notes = null);
public record AddAssetNoteRequest(string Notes);

/// <summary>
/// Equipos, fase E1: sedes del cliente, ficha del equipo (cliente, sede, ubicación, responsable, instalación, garantía),
/// bitácora y lista con filtros. La venta que deja el equipo a nombre del cliente vive en StockLedger. Pieza genérica:
/// sirve a cualquier negocio con unidades por serie.
/// </summary>
public class EquipmentService(AppDbContext db)
{
    public const int MaxPageSize = 100;

    // ── Sedes del cliente ────────────────────────────────────────────────────

    public async Task<IReadOnlyList<CustomerSiteDto>?> ListSitesAsync(Guid affiliateId, Guid customerId)
    {
        if (!await db.Customers.AnyAsync(c => c.Id == customerId && c.AffiliateId == affiliateId)) return null;
        return await db.CustomerSites.AsNoTracking()
            .Where(s => s.CustomerId == customerId)
            .OrderByDescending(s => s.IsActive).ThenBy(s => s.Name)
            .Select(s => ToDto(s))
            .ToListAsync();
    }

    public async Task<CustomerSiteDto?> CreateSiteAsync(Guid affiliateId, Guid customerId, UpsertCustomerSiteRequest r, string? actor)
    {
        if (!await db.Customers.AnyAsync(c => c.Id == customerId && c.AffiliateId == affiliateId)) return null;
        var site = new CustomerSite { AffiliateId = affiliateId, CustomerId = customerId, CreatedBy = actor };
        Apply(site, r);
        await EnsureUniqueNameAsync(site);
        db.CustomerSites.Add(site);
        await db.SaveChangesAsync();
        return ToDto(site);
    }

    public async Task<CustomerSiteDto?> UpdateSiteAsync(Guid affiliateId, Guid siteId, UpsertCustomerSiteRequest r, string? actor)
    {
        var site = await db.CustomerSites.FirstOrDefaultAsync(s => s.Id == siteId && s.AffiliateId == affiliateId);
        if (site is null) return null;
        Apply(site, r);
        await EnsureUniqueNameAsync(site);
        site.UpdatedAt = DateTime.UtcNow;
        site.UpdatedBy = actor;
        await db.SaveChangesAsync();
        return ToDto(site);
    }

    private static void Apply(CustomerSite site, UpsertCustomerSiteRequest r)
    {
        var name = r.Name?.Trim();
        if (string.IsNullOrEmpty(name)) throw new InventoryRuleException("La sede necesita un nombre.");
        if (r.GpsLat is < -90 or > 90 || r.GpsLng is < -180 or > 180) throw new InventoryRuleException("Coordenadas inválidas.");
        site.Name = Cut(name, 120)!;
        site.Address = Cut(r.Address, 300);
        site.GpsLat = r.GpsLat;
        site.GpsLng = r.GpsLng;
        site.ContactName = Cut(r.ContactName, 120);
        site.ContactPhone = Cut(r.ContactPhone, 40);
        site.Notes = Cut(r.Notes, 1000);
        site.IsActive = r.IsActive;
    }

    private async Task EnsureUniqueNameAsync(CustomerSite site)
    {
        if (await db.CustomerSites.AnyAsync(s => s.CustomerId == site.CustomerId && s.Id != site.Id && s.Name == site.Name))
            throw new InventoryRuleException($"Este cliente ya tiene una sede llamada \"{site.Name}\".");
    }

    private static CustomerSiteDto ToDto(CustomerSite s) =>
        new(s.Id, s.CustomerId, s.Name, s.Address, s.GpsLat, s.GpsLng, s.ContactName, s.ContactPhone, s.Notes, s.IsActive, s.IsDemo);

    // ── Equipos ──────────────────────────────────────────────────────────────

    /// <summary>Lista de equipos (todas las unidades con serie del negocio) con filtros; la pantalla filtra por propiedad.</summary>
    public async Task<AssetPageDto> ListAsync(Guid affiliateId, Guid? customerId = null, Guid? siteId = null, string? ownership = null,
        string? status = null, string? q = null, int page = 1, int pageSize = 50)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);
        var query = db.Assets.AsNoTracking().Where(a => a.AffiliateId == affiliateId);
        if (customerId is { } cid) query = query.Where(a => a.CustomerId == cid);
        if (siteId is { } sid) query = query.Where(a => a.CustomerSiteId == sid);
        if (!string.IsNullOrWhiteSpace(ownership)) query = query.Where(a => a.Ownership == ownership);
        if (!string.IsNullOrWhiteSpace(status)) query = query.Where(a => a.Status == status);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = $"%{q.Trim()}%";
            query = query.Where(a => EF.Functions.ILike(a.SerialNumber, term) || EF.Functions.ILike(a.InventoryItem!.Name, term)
                || (a.Customer != null && EF.Functions.ILike(a.Customer.Name, term)));
        }
        var total = await query.CountAsync();
        var today = await TodayAsync(affiliateId);
        var rows = await query
            .OrderBy(a => a.InventoryItem!.Name).ThenBy(a => a.SerialNumber)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(a => new
            {
                a.Id, a.InventoryItemId, ItemName = a.InventoryItem!.Name, a.SerialNumber, a.Status, a.Ownership, a.CustomerId,
                CustomerName = a.Customer != null ? a.Customer.Name : null, a.CustomerSiteId,
                SiteName = a.CustomerSite != null ? a.CustomerSite.Name : null, a.LocationNote, a.InstalledAt, a.WarrantyUntil,
                a.HealthOverride, a.IsDemo,
            })
            .ToListAsync();
        return new AssetPageDto(rows.Select(a => new AssetRowDto(a.Id, a.InventoryItemId, a.ItemName, a.SerialNumber, a.Status,
            a.Ownership, a.CustomerId, a.CustomerName, a.CustomerSiteId, a.SiteName, a.LocationNote, a.InstalledAt, a.WarrantyUntil,
            a.WarrantyUntil is { } w && w >= today, a.HealthOverride, a.IsDemo)).ToList(), total, page, pageSize);
    }

    public async Task<AssetDetailDto?> GetAsync(Guid affiliateId, Guid assetId)
    {
        var a = await db.Assets.AsNoTracking()
            .Include(x => x.InventoryItem).Include(x => x.Customer).Include(x => x.CustomerSite)
            .FirstOrDefaultAsync(x => x.Id == assetId && x.AffiliateId == affiliateId);
        if (a is null) return null;
        var today = await TodayAsync(affiliateId);
        var responsible = a.ResponsibleTeamMemberId is { } rid
            ? await db.TeamMembers.AsNoTracking().Where(t => t.Id == rid).Select(t => t.Name).FirstOrDefaultAsync()
            : null;
        var events = await db.AssetEvents.AsNoTracking()
            .Where(e => e.AssetId == assetId)
            .OrderByDescending(e => e.OccurredAt)
            .Take(200)
            .Select(e => new AssetEventDto(e.Id, e.Type, e.OccurredAt, e.Notes, e.CreatedBy, e.CustomerId,
                db.Customers.Where(c => c.Id == e.CustomerId).Select(c => c.Name).FirstOrDefault(),
                e.CustomerSiteId, db.CustomerSites.Where(s => s.Id == e.CustomerSiteId).Select(s => s.Name).FirstOrDefault(),
                e.OrderId, e.InvoiceId))
            .ToListAsync();
        return new AssetDetailDto(Row(a, today), a.ResponsibleTeamMemberId, responsible, a.Notes, a.OrderId, a.InvoiceId, events);
    }

    public async Task<AssetDetailDto?> UpdateAsync(Guid affiliateId, Guid assetId, UpdateAssetRequest r, string? actor)
    {
        var a = await db.Assets.FirstOrDefaultAsync(x => x.Id == assetId && x.AffiliateId == affiliateId);
        if (a is null) return null;
        var (oldCustomer, oldSite) = (a.CustomerId, a.CustomerSiteId);

        if (r.ClearCustomer) { a.CustomerId = null; a.CustomerSiteId = null; }
        else if (r.CustomerId is { } cid && cid != a.CustomerId)
        {
            if (!await db.Customers.AnyAsync(c => c.Id == cid && c.AffiliateId == affiliateId))
                throw new InventoryRuleException("Cliente no encontrado.");
            if (a.Status == AssetStatuses.InStock)
                throw new InventoryRuleException("El equipo está en bodega: sale a un cliente con una venta (o con una renta, cuando exista).");
            a.CustomerId = cid;
            a.CustomerSiteId = null;
        }
        if (r.ClearSite) a.CustomerSiteId = null;
        else if (r.CustomerSiteId is { } sid)
        {
            var site = await db.CustomerSites.AsNoTracking().FirstOrDefaultAsync(s => s.Id == sid && s.AffiliateId == affiliateId);
            if (site is null) throw new InventoryRuleException("Sede no encontrada.");
            if (site.CustomerId != a.CustomerId) throw new InventoryRuleException("La sede es de otro cliente.");
            a.CustomerSiteId = sid;
        }
        if (r.ClearResponsible) a.ResponsibleTeamMemberId = null;
        else if (r.ResponsibleTeamMemberId is { } tid)
        {
            if (!await db.TeamMembers.AnyAsync(t => t.Id == tid && t.AffiliateId == affiliateId))
                throw new InventoryRuleException("Miembro del equipo no encontrado.");
            a.ResponsibleTeamMemberId = tid;
        }
        if (r.LocationNote is not null) a.LocationNote = Cut(r.LocationNote, 200);
        var installedNow = false;
        if (r.ClearInstalledAt) a.InstalledAt = null;
        else if (r.InstalledAt is { } inst && inst != a.InstalledAt) { a.InstalledAt = inst; installedNow = true; }
        if (r.ClearWarranty) a.WarrantyUntil = null;
        else if (r.WarrantyUntil is { } w) a.WarrantyUntil = w;
        if (r.ClearHealthOverride) a.HealthOverride = null;
        else if (r.HealthOverride is { } h)
        {
            if (h != "out_of_service") throw new InventoryRuleException("Estado manual inválido.");
            a.HealthOverride = h;
        }
        if (r.Notes is not null) a.Notes = Cut(r.Notes, 1000);
        a.UpdatedAt = DateTime.UtcNow;
        a.UpdatedBy = actor;

        if (a.CustomerId != oldCustomer)
            AddEvent(a, AssetEventTypes.Assigned, actor, a.CustomerId is null ? "Cliente quitado" : null);
        else if (a.CustomerSiteId != oldSite)
            AddEvent(a, AssetEventTypes.Moved, actor, a.CustomerSiteId is null ? "Sede quitada" : null);
        if (installedNow) AddEvent(a, AssetEventTypes.Installed, actor, $"Instalado el {a.InstalledAt:dd/MM/yyyy}");

        await db.SaveChangesAsync();
        return await GetAsync(affiliateId, assetId);
    }

    public async Task<AssetDetailDto?> AddNoteAsync(Guid affiliateId, Guid assetId, AddAssetNoteRequest r, string? actor)
    {
        var text = Cut(r.Notes, 1000);
        if (string.IsNullOrWhiteSpace(text)) throw new InventoryRuleException("Escribe la nota.");
        var a = await db.Assets.FirstOrDefaultAsync(x => x.Id == assetId && x.AffiliateId == affiliateId);
        if (a is null) return null;
        AddEvent(a, AssetEventTypes.Note, actor, text);
        await db.SaveChangesAsync();
        return await GetAsync(affiliateId, assetId);
    }

    private void AddEvent(Asset a, string type, string? actor, string? notes) =>
        db.AssetEvents.Add(new AssetEvent
        {
            AffiliateId = a.AffiliateId, AssetId = a.Id, Type = type, Notes = notes, CreatedBy = Cut(actor, 100),
            CustomerId = a.CustomerId, CustomerSiteId = a.CustomerSiteId,
        });

    private static AssetRowDto Row(Asset a, DateOnly today) =>
        new(a.Id, a.InventoryItemId, a.InventoryItem?.Name ?? "", a.SerialNumber, a.Status, a.Ownership, a.CustomerId, a.Customer?.Name,
            a.CustomerSiteId, a.CustomerSite?.Name, a.LocationNote, a.InstalledAt, a.WarrantyUntil,
            a.WarrantyUntil is { } w && w >= today, a.HealthOverride, a.IsDemo);

    private async Task<DateOnly> TodayAsync(Guid affiliateId) =>
        StockLedger.Today(await db.Affiliates.AsNoTracking().Where(x => x.Id == affiliateId).Select(x => x.Timezone).FirstOrDefaultAsync());

    private static string? Cut(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var v = value.Trim();
        return v.Length <= max ? v : v[..max];
    }
}
