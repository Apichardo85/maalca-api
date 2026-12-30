using Maalca.Application.Inventory;
using Maalca.Application.Quality;
using Maalca.Domain.Entities;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Application.Services;

public record SkillDto(Guid Id, string Name, string? NameEn, bool IsActive);
public record UpsertSkillRequest(string Name, string? NameEn = null, bool IsActive = true);
public record SetMemberSkillsRequest(IReadOnlyList<Guid> SkillIds);
public record CustomerRequirementDto(Guid SkillId, string SkillName, Guid? CustomerSiteId, string? SiteName);
public record CustomerRequirementInput(Guid SkillId, Guid? CustomerSiteId = null);
public record SetCustomerRequirementsRequest(IReadOnlyList<CustomerRequirementInput> Requirements);

/// <summary>Por parada: lo que pide el cliente (o su sede) y lo que la tripulación de la ruta no cubre.</summary>
public record StopRequirementDto(Guid StopId, Guid CustomerId, string CustomerName, string? SiteName,
    IReadOnlyList<SkillDto> Required, IReadOnlyList<SkillDto> Missing);
/// <summary>Miembro activo que cubre algo de lo que falta, el que más cubre primero.</summary>
public record CrewSuggestionDto(Guid TeamMemberId, string Name, IReadOnlyList<SkillDto> Covers, bool OnRoute);
public record RouteCrewCheckDto(Guid RouteId, bool Covered, IReadOnlyList<StopRequirementDto> Stops, IReadOnlyList<CrewSuggestionDto> Suggestions);

/// <summary>Inspección antes de salir: lecturas del plan del vehículo. HasObservations = cumple con observaciones.</summary>
public record PreDepartureInspectionRequest(IReadOnlyList<QualityReadingInput>? Readings = null, bool HasObservations = false, string? Notes = null);

/// <summary>
/// Chofer según cliente e inspección del vehículo (R3 de Rutas y flota). Las habilidades son del negocio; el miembro las
/// tiene y el cliente las pide, todo por llave. La ruta no se bloquea: avisa lo que falta y sugiere a quién poner.
/// </summary>
public class CrewSkillService(AppDbContext db)
{
    // ── Habilidades ──────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<SkillDto>> ListSkillsAsync(Guid affiliateId, bool includeInactive) =>
        await db.Skills.AsNoTracking().Where(s => s.AffiliateId == affiliateId && (includeInactive || s.IsActive))
            .OrderBy(s => s.Name).Select(s => new SkillDto(s.Id, s.Name, s.NameEn, s.IsActive)).ToListAsync();

    public async Task<SkillDto> CreateSkillAsync(Guid affiliateId, UpsertSkillRequest r, string? actor)
    {
        var (name, nameEn) = Validate(r);
        if (await db.Skills.AnyAsync(s => s.AffiliateId == affiliateId && s.Name.ToLower() == name.ToLower()))
            throw new ArgumentException("Ya existe una habilidad con ese nombre.");
        var skill = new Skill { AffiliateId = affiliateId, Name = name, NameEn = nameEn, IsActive = r.IsActive, CreatedBy = actor };
        db.Skills.Add(skill);
        await db.SaveChangesAsync();
        return new SkillDto(skill.Id, skill.Name, skill.NameEn, skill.IsActive);
    }

    public async Task<SkillDto?> UpdateSkillAsync(Guid affiliateId, Guid skillId, UpsertSkillRequest r, string? actor)
    {
        var (name, nameEn) = Validate(r);
        var skill = await db.Skills.FirstOrDefaultAsync(s => s.Id == skillId && s.AffiliateId == affiliateId);
        if (skill is null) return null;
        if (await db.Skills.AnyAsync(s => s.AffiliateId == affiliateId && s.Id != skillId && s.Name.ToLower() == name.ToLower()))
            throw new ArgumentException("Ya existe una habilidad con ese nombre.");
        skill.Name = name;
        skill.NameEn = nameEn;
        skill.IsActive = r.IsActive;
        skill.UpdatedAt = DateTime.UtcNow;
        skill.UpdatedBy = actor;
        await db.SaveChangesAsync();
        return new SkillDto(skill.Id, skill.Name, skill.NameEn, skill.IsActive);
    }

    public async Task<IReadOnlyList<SkillDto>?> GetMemberSkillsAsync(Guid affiliateId, Guid memberId)
    {
        if (!await db.TeamMembers.AnyAsync(t => t.Id == memberId && t.AffiliateId == affiliateId)) return null;
        return await db.TeamMemberSkills.AsNoTracking().Where(x => x.TeamMemberId == memberId)
            .OrderBy(x => x.Skill!.Name).Select(x => new SkillDto(x.SkillId, x.Skill!.Name, x.Skill.NameEn, x.Skill.IsActive)).ToListAsync();
    }

    public async Task<IReadOnlyList<SkillDto>?> SetMemberSkillsAsync(Guid affiliateId, Guid memberId, SetMemberSkillsRequest r)
    {
        if (!await db.TeamMembers.AnyAsync(t => t.Id == memberId && t.AffiliateId == affiliateId)) return null;
        var wanted = (r.SkillIds ?? Array.Empty<Guid>()).Distinct().ToList();
        if (wanted.Count > 50) throw new ArgumentException("Hasta 50 habilidades por persona.");
        await EnsureSkillsAsync(affiliateId, wanted);
        var current = await db.TeamMemberSkills.Where(x => x.TeamMemberId == memberId).ToListAsync();
        db.TeamMemberSkills.RemoveRange(current.Where(x => !wanted.Contains(x.SkillId)));
        foreach (var id in wanted.Where(id => current.All(x => x.SkillId != id)))
            db.TeamMemberSkills.Add(new TeamMemberSkill { AffiliateId = affiliateId, TeamMemberId = memberId, SkillId = id });
        await db.SaveChangesAsync();
        return await GetMemberSkillsAsync(affiliateId, memberId);
    }

    public async Task<IReadOnlyList<CustomerRequirementDto>?> GetCustomerRequirementsAsync(Guid affiliateId, Guid customerId)
    {
        if (!await db.Customers.AnyAsync(c => c.Id == customerId && c.AffiliateId == affiliateId)) return null;
        return await db.CustomerRequirements.AsNoTracking().Where(x => x.CustomerId == customerId)
            .OrderBy(x => x.CustomerSiteId).ThenBy(x => x.Skill!.Name)
            .Select(x => new CustomerRequirementDto(x.SkillId, x.Skill!.Name, x.CustomerSiteId, x.CustomerSite != null ? x.CustomerSite.Name : null))
            .ToListAsync();
    }

    public async Task<IReadOnlyList<CustomerRequirementDto>?> SetCustomerRequirementsAsync(Guid affiliateId, Guid customerId, SetCustomerRequirementsRequest r)
    {
        if (!await db.Customers.AnyAsync(c => c.Id == customerId && c.AffiliateId == affiliateId)) return null;
        var wanted = (r.Requirements ?? Array.Empty<CustomerRequirementInput>()).Distinct().ToList();
        if (wanted.Count > 50) throw new ArgumentException("Hasta 50 requisitos por cliente.");
        await EnsureSkillsAsync(affiliateId, wanted.Select(w => w.SkillId).Distinct().ToList());
        var siteIds = wanted.Where(w => w.CustomerSiteId.HasValue).Select(w => w.CustomerSiteId!.Value).Distinct().ToList();
        if (siteIds.Count > 0 && await db.CustomerSites.CountAsync(s => siteIds.Contains(s.Id) && s.CustomerId == customerId && s.AffiliateId == affiliateId) != siteIds.Count)
            throw new ArgumentException("Alguna sede no es de este cliente.");
        var current = await db.CustomerRequirements.Where(x => x.CustomerId == customerId).ToListAsync();
        db.CustomerRequirements.RemoveRange(current.Where(x => !wanted.Contains(new CustomerRequirementInput(x.SkillId, x.CustomerSiteId))));
        foreach (var w in wanted.Where(w => current.All(x => x.SkillId != w.SkillId || x.CustomerSiteId != w.CustomerSiteId)))
            db.CustomerRequirements.Add(new CustomerRequirement { AffiliateId = affiliateId, CustomerId = customerId, CustomerSiteId = w.CustomerSiteId, SkillId = w.SkillId });
        await db.SaveChangesAsync();
        return await GetCustomerRequirementsAsync(affiliateId, customerId);
    }

    // ── La ruta contra lo que piden sus clientes ─────────────────────────────

    public async Task<RouteCrewCheckDto?> CheckRouteAsync(Guid affiliateId, Guid routeId)
    {
        var route = await db.DeliveryRoutes.AsNoTracking().Include(r => r.Crew)
            .Include(r => r.Stops).ThenInclude(s => s.WorkOrder).ThenInclude(w => w!.CustomerSite)
            .Include(r => r.Stops).ThenInclude(s => s.Customer)
            .AsSplitQuery()
            .FirstOrDefaultAsync(r => r.Id == routeId && r.AffiliateId == affiliateId);
        if (route is null) return null;

        var crewIds = route.Crew.Select(c => c.TeamMemberId).Append(route.DriverId ?? Guid.Empty).Where(g => g != Guid.Empty).Distinct().ToList();
        var customerIds = route.Stops.Where(s => s.CustomerId.HasValue).Select(s => s.CustomerId!.Value).Distinct().ToList();
        var reqs = await db.CustomerRequirements.AsNoTracking().Include(x => x.Skill)
            .Where(x => customerIds.Contains(x.CustomerId) && x.Skill!.IsActive).ToListAsync();
        var crewSkills = (await db.TeamMemberSkills.AsNoTracking().Where(x => crewIds.Contains(x.TeamMemberId)).Select(x => x.SkillId).ToListAsync()).ToHashSet();

        var stops = new List<StopRequirementDto>();
        foreach (var s in route.Stops.Where(s => s.CustomerId.HasValue && s.Status == "pending").OrderBy(s => s.SortOrder))
        {
            var site = s.WorkOrder?.CustomerSite;
            // Lo del cliente vale en todas sus sedes; lo de una sede, solo cuando la parada es en esa sede.
            var required = reqs.Where(x => x.CustomerId == s.CustomerId && (x.CustomerSiteId is null || x.CustomerSiteId == site?.Id))
                .Select(x => x.Skill!).DistinctBy(x => x.Id).OrderBy(x => x.Name).ToList();
            if (required.Count == 0) continue;
            stops.Add(new StopRequirementDto(s.Id, s.CustomerId!.Value, s.Customer?.Name ?? "—", site?.Name,
                required.Select(Dto).ToList(), required.Where(x => !crewSkills.Contains(x.Id)).Select(Dto).ToList()));
        }

        var missing = stops.SelectMany(s => s.Missing).DistinctBy(x => x.Id).ToList();
        var suggestions = new List<CrewSuggestionDto>();
        if (missing.Count > 0)
        {
            var missingIds = missing.Select(m => m.Id).ToList();
            var holders = await db.TeamMemberSkills.AsNoTracking().Include(x => x.TeamMember)
                .Where(x => x.AffiliateId == affiliateId && missingIds.Contains(x.SkillId) && x.TeamMember!.IsActive).ToListAsync();
            suggestions = holders.GroupBy(x => x.TeamMemberId)
                .Select(g => new CrewSuggestionDto(g.Key, g.First().TeamMember!.Name,
                    missing.Where(m => g.Any(x => x.SkillId == m.Id)).ToList(), crewIds.Contains(g.Key)))
                .OrderByDescending(x => x.Covers.Count).ThenBy(x => x.Name).Take(10).ToList();
        }
        return new RouteCrewCheckDto(route.Id, missing.Count == 0, stops, suggestions);
    }

    // ── Inspección del vehículo antes de salir ───────────────────────────────

    /// <summary>
    /// Inspección con el plan del vehículo de la ruta, por el motor de Calidad (VehicleId). Queda como la inspección de
    /// salida de la ruta. No cumplir no bloquea la salida: el endpoint avisa al dueño.
    /// </summary>
    public async Task<QualityInspectionDto?> InspectBeforeDepartureAsync(Guid affiliateId, Guid routeId, PreDepartureInspectionRequest r, Guid? memberId, string? actor)
    {
        var route = await db.DeliveryRoutes.Include(x => x.Vehicle).FirstOrDefaultAsync(x => x.Id == routeId && x.AffiliateId == affiliateId);
        if (route is null) return null;
        if (route.Status is not ("planned" or "loading" or "in_progress"))
            throw new ArgumentException("La ruta ya cerró o se canceló.");
        if (route.Vehicle is null) throw new ArgumentException("La ruta no tiene vehículo.");
        if (route.Vehicle.InspectionPlanId is not { } planId) throw new ArgumentException("Este vehículo no tiene plan de inspección.");
        var timezone = await db.Affiliates.AsNoTracking().Where(a => a.Id == affiliateId).Select(a => a.Timezone).FirstOrDefaultAsync();
        try
        {
            var inspection = await new QualityService(db).CreateInspectionAsync(affiliateId, new CreateQualityInspectionRequest(
                StockLedger.Today(timezone), planId, VehicleId: route.Vehicle.Id, Readings: r.Readings, HasObservations: r.HasObservations,
                Notes: r.Notes, DoneByTeamMemberId: memberId ?? route.DriverId), actor);
            route.PreDepartureInspectionId = inspection.Id;
            route.UpdatedAt = DateTime.UtcNow;
            route.UpdatedBy = actor;
            await db.SaveChangesAsync();
            return inspection;
        }
        catch (InventoryRuleException ex) { throw new ArgumentException(ex.Message); }
    }

    private async Task EnsureSkillsAsync(Guid affiliateId, IReadOnlyCollection<Guid> ids)
    {
        if (ids.Count == 0) return;
        if (await db.Skills.CountAsync(s => s.AffiliateId == affiliateId && s.IsActive && ids.Contains(s.Id)) != ids.Count)
            throw new ArgumentException("Alguna habilidad no existe en este negocio o está inactiva.");
    }

    private static (string Name, string? NameEn) Validate(UpsertSkillRequest r)
    {
        var name = r.Name?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 80) throw new ArgumentException("El nombre de la habilidad es obligatorio (máx. 80).");
        var en = string.IsNullOrWhiteSpace(r.NameEn) ? null : r.NameEn.Trim();
        if (en is { Length: > 80 }) throw new ArgumentException("El nombre en inglés no puede pasar de 80.");
        return (name, en);
    }

    private static SkillDto Dto(Skill s) => new(s.Id, s.Name, s.NameEn, s.IsActive);
}
