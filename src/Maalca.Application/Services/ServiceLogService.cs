using Maalca.Application.Common;
using Maalca.Application.Common.DTOs;
using Maalca.Application.Common.Interfaces;
using Maalca.Domain.Entities;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Application.Services;

/// <summary>
/// Registro de servicios: configuración (grupos de categorías y servicios), sesiones del día con sus
/// conteos y la cifra pública del mes. Genérico para cualquier tipo de negocio (ver ServiceLog.cs).
/// </summary>
public class ServiceLogService : IServiceLogService
{
    private static readonly string[] Units = { "meal", "visit", "attendance", "other" };

    /// <summary>La cifra pública solo aparece desde este total del mes: un "3 comidas servidas" resta más de lo que suma.</summary>
    public const int PublicThreshold = 10;

    private const int MaxGroups = 10;
    private const int MaxCategoriesPerGroup = 12;
    private const int MaxTypes = 30;
    private const int MaxCount = 100_000;

    private readonly AppDbContext _db;

    public ServiceLogService(AppDbContext db) => _db = db;

    // ── Grupos de categorías ─────────────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<ServiceCategoryGroupDto>> GetGroupsAsync(Guid affiliateId)
    {
        var groups = await _db.ServiceCategoryGroups.AsNoTracking()
            .Where(g => g.AffiliateId == affiliateId)
            .Include(g => g.Categories)
            .OrderBy(g => g.SortOrder).ThenBy(g => g.CreatedAt)
            .ToListAsync();
        return groups.Select(ToDto).ToList();
    }

    public async Task<ServiceCategoryGroupDto> CreateGroupAsync(Guid affiliateId, UpsertServiceCategoryGroupRequest request)
    {
        ValidateGroup(request);
        var count = await _db.ServiceCategoryGroups.CountAsync(g => g.AffiliateId == affiliateId);
        if (count >= MaxGroups) throw new ArgumentException($"Máximo {MaxGroups} grupos de categorías.");

        var group = new ServiceCategoryGroup
        {
            AffiliateId = affiliateId,
            Name = request.Name.Trim(),
            NameEn = Clean(request.NameEn),
            SortOrder = count,
        };
        var i = 0;
        foreach (var c in request.Categories)
            group.Categories.Add(new ServiceCategory
            {
                AffiliateId = affiliateId, Name = c.Name.Trim(), NameEn = Clean(c.NameEn), SortOrder = i++,
            });
        _db.ServiceCategoryGroups.Add(group);
        await _db.SaveChangesAsync();
        return ToDto(group);
    }

    public async Task<ServiceCategoryGroupDto?> UpdateGroupAsync(Guid affiliateId, Guid groupId, UpsertServiceCategoryGroupRequest request)
    {
        ValidateGroup(request);
        var group = await _db.ServiceCategoryGroups.Include(g => g.Categories)
            .FirstOrDefaultAsync(g => g.Id == groupId && g.AffiliateId == affiliateId);
        if (group is null) return null;

        group.Name = request.Name.Trim();
        group.NameEn = Clean(request.NameEn);
        group.UpdatedAt = DateTime.UtcNow;

        var incomingIds = request.Categories.Where(c => c.Id.HasValue).Select(c => c.Id!.Value).ToHashSet();
        if (incomingIds.Any(id => group.Categories.All(c => c.Id != id)))
            throw new ArgumentException("Una de las categorías no pertenece a este grupo.");

        // Las que ya no vienen: se borran si nunca se contaron; si tienen conteos se desactivan, para no romper
        // el historial ni los reportes ya enviados.
        var removed = group.Categories.Where(c => !incomingIds.Contains(c.Id)).ToList();
        if (removed.Count > 0)
        {
            var removedIds = removed.Select(c => c.Id).ToList();
            var used = await _db.ServiceCounts.Where(sc => sc.CategoryId != null && removedIds.Contains(sc.CategoryId.Value))
                .Select(sc => sc.CategoryId!.Value).Distinct().ToListAsync();
            foreach (var c in removed)
            {
                if (used.Contains(c.Id)) { c.IsActive = false; c.UpdatedAt = DateTime.UtcNow; }
                else _db.ServiceCategories.Remove(c);
            }
        }

        var order = 0;
        foreach (var c in request.Categories)
        {
            if (c.Id is { } id)
            {
                var existing = group.Categories.First(x => x.Id == id);
                existing.Name = c.Name.Trim();
                existing.NameEn = Clean(c.NameEn);
                existing.SortOrder = order++;
                existing.IsActive = true;
                existing.UpdatedAt = DateTime.UtcNow;
            }
            else
            {
                var added = new ServiceCategory
                {
                    AffiliateId = affiliateId, GroupId = group.Id, Name = c.Name.Trim(), NameEn = Clean(c.NameEn), SortOrder = order++,
                };
                // DbSet.Add explícito: BaseEntity trae el Id ya asignado, y una entidad con llave que se cuelga de la
                // colección de un padre ya rastreado EF la toma por existente (UPDATE de 0 filas → concurrencia).
                _db.ServiceCategories.Add(added);
            }
        }

        await _db.SaveChangesAsync();
        return ToDto(group);
    }

    public async Task<bool> DeleteGroupAsync(Guid affiliateId, Guid groupId)
    {
        var group = await _db.ServiceCategoryGroups.Include(g => g.Categories)
            .FirstOrDefaultAsync(g => g.Id == groupId && g.AffiliateId == affiliateId);
        if (group is null) return false;

        var categoryIds = group.Categories.Select(c => c.Id).ToList();
        if (await _db.ServiceCounts.AnyAsync(sc => sc.CategoryId != null && categoryIds.Contains(sc.CategoryId.Value)))
            throw new ArgumentException("Este grupo ya tiene conteos registrados. Desactiva sus categorías en vez de borrarlo.");
        if (await _db.ServiceTypes.AnyAsync(t => t.CategoryGroupId == groupId))
            throw new ArgumentException("Hay servicios que usan este grupo. Cámbiales el grupo antes de borrarlo.");

        _db.ServiceCategoryGroups.Remove(group);
        await _db.SaveChangesAsync();
        return true;
    }

    private static void ValidateGroup(UpsertServiceCategoryGroupRequest r)
    {
        if (string.IsNullOrWhiteSpace(r.Name) || r.Name.Trim().Length > 80)
            throw new ArgumentException("El grupo necesita un nombre (máx. 80 caracteres).");
        if (r.NameEn?.Length > 80) throw new ArgumentException("Nombre en inglés: máx. 80 caracteres.");
        if (r.Categories is null || r.Categories.Count == 0)
            throw new ArgumentException("El grupo necesita al menos una categoría.");
        if (r.Categories.Count > MaxCategoriesPerGroup)
            throw new ArgumentException($"Máximo {MaxCategoriesPerGroup} categorías por grupo.");
        if (r.Categories.Any(c => string.IsNullOrWhiteSpace(c.Name) || c.Name.Trim().Length > 80 || c.NameEn?.Length > 80))
            throw new ArgumentException("Cada categoría necesita un nombre (máx. 80 caracteres).");
        if (r.Categories.Select(c => c.Name.Trim().ToLowerInvariant()).Distinct().Count() != r.Categories.Count)
            throw new ArgumentException("Hay dos categorías con el mismo nombre.");
    }

    // ── Servicios ────────────────────────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<ServiceTypeDto>> GetTypesAsync(Guid affiliateId, bool activeOnly = false)
    {
        var q = _db.ServiceTypes.AsNoTracking().Where(t => t.AffiliateId == affiliateId);
        if (activeOnly) q = q.Where(t => t.IsActive);
        var list = await q.OrderBy(t => t.SortOrder).ThenBy(t => t.CreatedAt).ToListAsync();
        return list.Select(ToDto).ToList();
    }

    public async Task<ServiceTypeDto> CreateTypeAsync(Guid affiliateId, UpsertServiceTypeRequest request)
    {
        await ValidateTypeAsync(affiliateId, request);
        var count = await _db.ServiceTypes.CountAsync(t => t.AffiliateId == affiliateId);
        if (count >= MaxTypes) throw new ArgumentException($"Máximo {MaxTypes} servicios.");

        var type = new ServiceType { AffiliateId = affiliateId, SortOrder = count };
        Apply(type, request);
        _db.ServiceTypes.Add(type);
        await _db.SaveChangesAsync();
        return ToDto(type);
    }

    public async Task<ServiceTypeDto?> UpdateTypeAsync(Guid affiliateId, Guid typeId, UpsertServiceTypeRequest request)
    {
        await ValidateTypeAsync(affiliateId, request);
        var type = await _db.ServiceTypes.FirstOrDefaultAsync(t => t.Id == typeId && t.AffiliateId == affiliateId);
        if (type is null) return null;

        // Cambiar el grupo de un servicio ya contado mezclaría categorías distintas en un mismo historial.
        if (type.CategoryGroupId != request.CategoryGroupId
            && await _db.ServiceSessions.AnyAsync(s => s.ServiceTypeId == typeId && s.Counts.Any()))
            throw new ArgumentException("Este servicio ya tiene conteos: no se le puede cambiar el grupo de categorías. Crea un servicio nuevo.");

        Apply(type, request);
        type.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return ToDto(type);
    }

    public async Task<bool> DeleteTypeAsync(Guid affiliateId, Guid typeId)
    {
        var type = await _db.ServiceTypes.FirstOrDefaultAsync(t => t.Id == typeId && t.AffiliateId == affiliateId);
        if (type is null) return false;

        // Con sesiones = se apaga (el historial y los reportes lo siguen leyendo por FK).
        if (await _db.ServiceSessions.AnyAsync(s => s.ServiceTypeId == typeId))
        {
            type.IsActive = false;
            type.IsPublicCounter = false;
            type.UpdatedAt = DateTime.UtcNow;
        }
        else _db.ServiceTypes.Remove(type);

        await _db.SaveChangesAsync();
        return true;
    }

    public async Task ReorderTypesAsync(Guid affiliateId, IReadOnlyList<Guid> ids)
    {
        var types = await _db.ServiceTypes.Where(t => t.AffiliateId == affiliateId).ToListAsync();
        for (var i = 0; i < ids.Count; i++)
        {
            var t = types.FirstOrDefault(x => x.Id == ids[i]);
            if (t is null) continue;
            t.SortOrder = i;
            t.UpdatedAt = DateTime.UtcNow;
        }
        await _db.SaveChangesAsync();
    }

    private async Task ValidateTypeAsync(Guid affiliateId, UpsertServiceTypeRequest r)
    {
        if (string.IsNullOrWhiteSpace(r.Name) || r.Name.Trim().Length > 120)
            throw new ArgumentException("El servicio necesita un nombre (máx. 120 caracteres).");
        if (r.NameEn?.Length > 120) throw new ArgumentException("Nombre en inglés: máx. 120 caracteres.");
        if (!Units.Contains(r.Unit)) throw new ArgumentException("Unit debe ser meal, visit, attendance u other.");
        if (r.CategoryGroupId is { } g && !await _db.ServiceCategoryGroups.AnyAsync(x => x.Id == g && x.AffiliateId == affiliateId))
            throw new ArgumentException("El grupo de categorías no existe.");
        if (r.CommunityProgramId is { } p && !await _db.CommunityPrograms.AnyAsync(x => x.Id == p && x.AffiliateId == affiliateId))
            throw new ArgumentException("El programa no existe.");
    }

    private static void Apply(ServiceType t, UpsertServiceTypeRequest r)
    {
        t.Name = r.Name.Trim();
        t.NameEn = Clean(r.NameEn);
        t.Unit = r.Unit;
        t.CategoryGroupId = r.CategoryGroupId;
        t.CommunityProgramId = r.CommunityProgramId;
        t.TracksRepeats = r.TracksRepeats;
        t.IsActive = r.IsActive;
        t.IsPublicCounter = r.IsActive && r.IsPublicCounter;
    }

    // ── Sesiones y conteos ───────────────────────────────────────────────────────────────────

    public async Task<ServiceSessionDto> OpenSessionAsync(Guid affiliateId, OpenServiceSessionRequest request, string? actorSub)
    {
        var type = await _db.ServiceTypes.FirstOrDefaultAsync(t => t.Id == request.ServiceTypeId && t.AffiliateId == affiliateId)
            ?? throw new ArgumentException("El servicio no existe.");
        if (!type.IsActive) throw new ArgumentException("Ese servicio está apagado.");

        var timezone = await _db.Affiliates.Where(a => a.Id == affiliateId).Select(a => a.Timezone).FirstOrDefaultAsync();
        var today = LocalToday(timezone);
        var date = request.ServiceDate ?? today;
        if (date > today.AddDays(1)) throw new ArgumentException("No se puede abrir un servicio de una fecha futura.");

        var session = await _db.ServiceSessions.FirstOrDefaultAsync(s => s.ServiceTypeId == type.Id && s.ServiceDate == date);
        if (session is not null)
        {
            // Reabrir el mismo día (otro turno, o se cerró por error) sigue sumando en la misma sesión.
            if (session.ClosedAt is not null) { session.ClosedAt = null; session.UpdatedAt = DateTime.UtcNow; await _db.SaveChangesAsync(); }
            return (await GetSessionAsync(affiliateId, session.Id))!;
        }

        Guid? mapId = null;
        if (!string.IsNullOrEmpty(actorSub))
            mapId = await _db.UserAffiliateMaps
                .Where(m => m.SupabaseUserId == actorSub && m.AffiliateId == affiliateId)
                .Select(m => (Guid?)m.Id).FirstOrDefaultAsync();

        session = new ServiceSession
        {
            AffiliateId = affiliateId, ServiceTypeId = type.Id, ServiceDate = date,
            OpenedAt = DateTime.UtcNow, OpenedByMapId = mapId, CreatedBy = actorSub,
        };
        _db.ServiceSessions.Add(session);
        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // Dos tablets abrieron el mismo servicio a la vez: el índice único deja una sola; devolvemos esa.
            _db.Entry(session).State = EntityState.Detached;
            var existing = await _db.ServiceSessions.AsNoTracking()
                .FirstAsync(s => s.ServiceTypeId == type.Id && s.ServiceDate == date);
            return (await GetSessionAsync(affiliateId, existing.Id))!;
        }
        return (await GetSessionAsync(affiliateId, session.Id))!;
    }

    public async Task<ServiceSessionDto?> SaveCountsAsync(Guid affiliateId, Guid sessionId, SaveServiceCountsRequest request)
    {
        var session = await _db.ServiceSessions
            .Include(s => s.ServiceType)
            .Include(s => s.Counts)
            .FirstOrDefaultAsync(s => s.Id == sessionId && s.AffiliateId == affiliateId);
        if (session is null) return null;
        var type = session.ServiceType!;

        var validCategoryIds = type.CategoryGroupId is { } groupId
            ? await _db.ServiceCategories.Where(c => c.GroupId == groupId).Select(c => c.Id).ToListAsync()
            : new List<Guid>();
        var maxClientTime = DateTime.UtcNow.AddMinutes(5);

        foreach (var c in request.Counts ?? new List<ServiceCountDto>())
        {
            if (type.CategoryGroupId is null && c.CategoryId is not null)
                throw new ArgumentException("Este servicio se cuenta sin categorías.");
            if (type.CategoryGroupId is not null && (c.CategoryId is null || !validCategoryIds.Contains(c.CategoryId.Value)))
                throw new ArgumentException("Una de las categorías no pertenece a este servicio.");
            if (c.Count is < 0 or > MaxCount || c.Repeats is < 0 or > MaxCount)
                throw new ArgumentException("Conteo fuera de rango.");

            // La hora la pone el dispositivo; se acota para que un reloj adelantado no gane para siempre.
            var clientTime = DateTime.SpecifyKind(c.ClientUpdatedAt, DateTimeKind.Utc);
            if (clientTime > maxClientTime) clientTime = maxClientTime;
            var repeats = type.TracksRepeats ? c.Repeats : 0;

            var existing = session.Counts.FirstOrDefault(x => x.CategoryId == c.CategoryId);
            if (existing is null)
            {
                // DbSet.Add explícito, no session.Counts.Add: el Id viene asignado por BaseEntity y EF tomaría el conteo
                // nuevo por uno existente (UPDATE de 0 filas → DbUpdateConcurrencyException). Ver UpdateGroupAsync.
                var created = new ServiceCount
                {
                    SessionId = session.Id, CategoryId = c.CategoryId, Count = c.Count, Repeats = repeats, ClientUpdatedAt = clientTime,
                };
                _db.ServiceCounts.Add(created);
                session.Counts.Add(created);
            }
            else if (clientTime > existing.ClientUpdatedAt)
            {
                existing.Count = c.Count;
                existing.Repeats = repeats;
                existing.ClientUpdatedAt = clientTime;
                existing.UpdatedAt = DateTime.UtcNow;
            }
            // Si llega una versión más vieja (reenvío tras caerse el wifi) se ignora: no hay doble conteo.
        }

        session.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return await GetSessionAsync(affiliateId, sessionId);
    }

    public async Task<ServiceSessionDto?> CloseSessionAsync(Guid affiliateId, Guid sessionId, CloseServiceSessionRequest request)
    {
        if (request.Notes?.Length > 500) throw new ArgumentException("La nota admite máx. 500 caracteres.");
        var session = await _db.ServiceSessions.FirstOrDefaultAsync(s => s.Id == sessionId && s.AffiliateId == affiliateId);
        if (session is null) return null;
        session.ClosedAt ??= DateTime.UtcNow;
        if (request.Notes is not null) session.Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim();
        session.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return await GetSessionAsync(affiliateId, sessionId);
    }

    public async Task<ServiceSessionDto?> GetSessionAsync(Guid affiliateId, Guid sessionId)
    {
        var list = await QuerySessions(affiliateId).Where(s => s.Id == sessionId).ToListAsync();
        return list.Select(ToDto).FirstOrDefault();
    }

    public async Task<IReadOnlyList<ServiceSessionDto>> GetSessionsAsync(Guid affiliateId, DateOnly? from, DateOnly? to, Guid? serviceTypeId)
    {
        var q = QuerySessions(affiliateId);
        if (from is { } f) q = q.Where(s => s.ServiceDate >= f);
        if (to is { } t) q = q.Where(s => s.ServiceDate <= t);
        if (serviceTypeId is { } st) q = q.Where(s => s.ServiceTypeId == st);
        var list = await q.OrderByDescending(s => s.ServiceDate).ThenBy(s => s.ServiceType!.SortOrder).Take(500).ToListAsync();
        return list.Select(ToDto).ToList();
    }

    public async Task<bool> DeleteSessionAsync(Guid affiliateId, Guid sessionId)
    {
        var session = await _db.ServiceSessions.FirstOrDefaultAsync(s => s.Id == sessionId && s.AffiliateId == affiliateId);
        if (session is null) return false;
        _db.ServiceSessions.Remove(session);
        await _db.SaveChangesAsync();
        return true;
    }

    private IQueryable<ServiceSession> QuerySessions(Guid affiliateId) =>
        _db.ServiceSessions.AsNoTracking()
            .Where(s => s.AffiliateId == affiliateId)
            .Include(s => s.ServiceType)
            .Include(s => s.OpenedBy)
            .Include(s => s.Counts);

    // ── Público ──────────────────────────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<PublicServiceCounterDto>?> GetPublicCountersAsync(string slug)
    {
        var affiliate = await _db.Affiliates.AsNoTracking()
            .Where(a => a.Slug == slug && a.Published && a.IsActive)
            .Select(a => new { a.Id, a.Timezone })
            .FirstOrDefaultAsync();
        if (affiliate is null) return null;

        var totals = await PublicTotalsThisMonthAsync(affiliate.Id, affiliate.Timezone);
        return totals.Where(t => t.Total >= PublicThreshold)
            .Select(t => new PublicServiceCounterDto(t.Type.Id, t.Type.Name, t.Type.NameEn, t.Type.Unit, t.Total))
            .ToList();
    }

    public async Task<int?> GetPublicMealsThisMonthAsync(Guid affiliateId, string? timezone)
    {
        var totals = (await PublicTotalsThisMonthAsync(affiliateId, timezone)).Where(t => t.Type.Unit == "meal").ToList();
        if (totals.Count == 0) return null;
        var sum = totals.Sum(t => t.Total);
        return sum >= PublicThreshold ? sum : 0;
    }

    /// <summary>
    /// Total del mes en curso (zona del negocio) de cada servicio público. Las sesiones demo no cuentan:
    /// la página nunca muestra como real una cifra inventada. Las repeticiones no suman (criterio del Food Bank).
    /// </summary>
    private async Task<List<(ServiceType Type, int Total)>> PublicTotalsThisMonthAsync(Guid affiliateId, string? timezone)
    {
        // Módulo apagado (por el dueño, en ops o por plan) = no hay cifra pública, aunque queden servicios marcados.
        var affiliate = await _db.Affiliates.AsNoTracking().FirstOrDefaultAsync(a => a.Id == affiliateId);
        if (affiliate is null
            || !(await ModuleAccess.GetActiveModulesAsync(_db, affiliate)).Contains("servicelog", StringComparer.OrdinalIgnoreCase))
            return new();

        var types = await _db.ServiceTypes.AsNoTracking()
            .Where(t => t.AffiliateId == affiliateId && t.IsActive && t.IsPublicCounter)
            .OrderBy(t => t.SortOrder)
            .ToListAsync();
        if (types.Count == 0) return new();

        var today = LocalToday(timezone);
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var monthEnd = monthStart.AddMonths(1);
        var ids = types.Select(t => t.Id).ToList();

        var sums = await _db.ServiceCounts.AsNoTracking()
            .Where(c => ids.Contains(c.Session!.ServiceTypeId)
                && !c.Session.IsDemo
                && c.Session.ServiceDate >= monthStart && c.Session.ServiceDate < monthEnd)
            .GroupBy(c => c.Session!.ServiceTypeId)
            .Select(g => new { TypeId = g.Key, Total = g.Sum(c => c.Count) })
            .ToListAsync();

        return types.Select(t => (t, sums.FirstOrDefault(s => s.TypeId == t.Id)?.Total ?? 0)).ToList();
    }

    // ── Demo ─────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Demo de un espacio nuevo: grupo "Edad", "Comida sentada" (por edad, con repeticiones) y "Visita al ropero"
    /// (total simple), con una semana de conteos marcados IsDemo. No guarda: lo hace quien llama.
    /// </summary>
    public void SeedDemo(Guid affiliateId, string? timezone)
    {
        var group = new ServiceCategoryGroup { AffiliateId = affiliateId, Name = "Edad", NameEn = "Age", IsDemo = true };
        var child = new ServiceCategory { AffiliateId = affiliateId, GroupId = group.Id, Name = "Niño 0–17", NameEn = "Child 0–17", SortOrder = 0 };
        var adult = new ServiceCategory { AffiliateId = affiliateId, GroupId = group.Id, Name = "Adulto 18–59", NameEn = "Adult 18–59", SortOrder = 1 };
        var senior = new ServiceCategory { AffiliateId = affiliateId, GroupId = group.Id, Name = "Mayor 60+", NameEn = "Senior 60+", SortOrder = 2 };
        group.Categories.Add(child);
        group.Categories.Add(adult);
        group.Categories.Add(senior);
        _db.ServiceCategoryGroups.Add(group);

        var meal = new ServiceType
        {
            AffiliateId = affiliateId, Name = "Comida sentada", NameEn = "Sit-down meal", Unit = "meal",
            CategoryGroupId = group.Id, TracksRepeats = true, IsPublicCounter = true, SortOrder = 0, IsDemo = true,
        };
        var closet = new ServiceType
        {
            AffiliateId = affiliateId, Name = "Visita al ropero", NameEn = "Clothing closet visit", Unit = "visit",
            SortOrder = 1, IsDemo = true,
        };
        _db.ServiceTypes.AddRange(meal, closet);

        var today = LocalToday(timezone);
        // (días atrás, niños, adultos, mayores, repeticiones)
        (int Ago, int Kids, int Adults, int Seniors, int Repeats)[] meals =
            { (6, 21, 58, 11, 7), (5, 18, 63, 9, 6), (4, 24, 55, 14, 9), (2, 19, 61, 12, 8), (1, 23, 66, 10, 9) };
        foreach (var m in meals)
        {
            var date = today.AddDays(-m.Ago);
            var at = date.ToDateTime(new TimeOnly(19, 30), DateTimeKind.Utc);
            var s = new ServiceSession { AffiliateId = affiliateId, ServiceTypeId = meal.Id, ServiceDate = date, OpenedAt = at, ClosedAt = at.AddHours(2), IsDemo = true };
            s.Counts.Add(new ServiceCount { SessionId = s.Id, CategoryId = child.Id, Count = m.Kids, ClientUpdatedAt = at.AddHours(2) });
            s.Counts.Add(new ServiceCount { SessionId = s.Id, CategoryId = adult.Id, Count = m.Adults, Repeats = m.Repeats, ClientUpdatedAt = at.AddHours(2) });
            s.Counts.Add(new ServiceCount { SessionId = s.Id, CategoryId = senior.Id, Count = m.Seniors, ClientUpdatedAt = at.AddHours(2) });
            _db.ServiceSessions.Add(s);
        }
        foreach (var (ago, visits) in new[] { (5, 14), (2, 17) })
        {
            var date = today.AddDays(-ago);
            var at = date.ToDateTime(new TimeOnly(14, 0), DateTimeKind.Utc);
            var s = new ServiceSession { AffiliateId = affiliateId, ServiceTypeId = closet.Id, ServiceDate = date, OpenedAt = at, ClosedAt = at.AddHours(3), IsDemo = true };
            s.Counts.Add(new ServiceCount { SessionId = s.Id, CategoryId = null, Count = visits, ClientUpdatedAt = at.AddHours(3) });
            _db.ServiceSessions.Add(s);
        }
    }

    // ── Helpers ──────────────────────────────────────────────────────────────────────────────

    public static DateOnly LocalToday(string? ianaTimezone)
    {
        var tz = TimeZoneInfo.Utc;
        if (!string.IsNullOrWhiteSpace(ianaTimezone))
        {
            try { tz = TimeZoneInfo.FindSystemTimeZoneById(ianaTimezone); }
            catch (TimeZoneNotFoundException) { }
            catch (InvalidTimeZoneException) { }
        }
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, tz));
    }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static ServiceCategoryGroupDto ToDto(ServiceCategoryGroup g) => new(
        g.Id, g.Name, g.NameEn, g.SortOrder, g.IsDemo,
        g.Categories.OrderBy(c => c.SortOrder)
            .Select(c => new ServiceCategoryDto(c.Id, c.Name, c.NameEn, c.SortOrder, c.IsActive)).ToList());

    private static ServiceTypeDto ToDto(ServiceType t) => new(
        t.Id, t.Name, t.NameEn, t.Unit, t.CategoryGroupId, t.CommunityProgramId,
        t.TracksRepeats, t.IsPublicCounter, t.SortOrder, t.IsActive, t.IsDemo);

    private static ServiceSessionDto ToDto(ServiceSession s) => new(
        s.Id, s.ServiceTypeId, s.ServiceType?.Name ?? "", s.ServiceType?.NameEn, s.ServiceDate,
        s.OpenedAt, s.ClosedAt, s.Notes, s.OpenedBy?.Email, s.IsDemo,
        s.Counts.Sum(c => c.Count), s.Counts.Sum(c => c.Repeats),
        s.Counts.Select(c => new ServiceCountDto(c.CategoryId, c.Count, c.Repeats, c.ClientUpdatedAt)).ToList());
}
