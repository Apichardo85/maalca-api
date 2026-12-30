using Maalca.Application.Inventory;
using Maalca.Domain.Entities;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Application.Quality;

public record QualityParameterDto(Guid Id, string Name, string? NameEn, string? Unit, string Kind, decimal? Min, decimal? Max,
    bool IsRequired, int SortOrder, bool IsActive);
public record QualityPlanDto(Guid Id, string Name, string? NameEn, string? Description, int? IntervalDays, Guid? InventoryItemId,
    string? InventoryItemName, bool IsPublic, bool IsActive, bool IsDemo, IReadOnlyList<QualityParameterDto> Parameters);
public record UpsertQualityPlanRequest(string Name, string? NameEn = null, string? Description = null, int? IntervalDays = null,
    Guid? InventoryItemId = null, bool IsPublic = false, bool IsActive = true);
/// <summary>Id null = parámetro nuevo. El orden de la lista es el orden en pantalla. Los que no vienen se desactivan.</summary>
public record QualityParameterInput(Guid? Id, string Name, string? NameEn = null, string? Unit = null,
    string Kind = QualityParameterKinds.Number, decimal? Min = null, decimal? Max = null, bool IsRequired = true);

public record QualityReadingDto(Guid ParameterId, string ParameterName, string? Unit, string Kind, decimal? Min, decimal? Max,
    decimal? NumericValue, bool? CheckValue, bool Conforms);
public record QualityInspectionDto(Guid Id, Guid? QualityPlanId, string? PlanName, DateOnly InspectedAt, string Result,
    string? CertificateUrl, bool IsPublic, string? Notes, string Subject, Guid? AssetId, string? AssetLabel, Guid? VehicleId,
    Guid? InventoryLotId, Guid? DoneByTeamMemberId, string? DoneByName, string? CreatedBy, DateTime CreatedAt,
    IReadOnlyList<QualityReadingDto> Readings);
public record QualityReadingInput(Guid ParameterId, decimal? NumericValue = null, bool? CheckValue = null);
/// <summary>
/// Con plan: el resultado sale de las lecturas (alguna fuera de rango = no cumple); HasObservations lo baja a "con
/// observaciones" cuando todo cumple. Sin plan: Result es obligatorio y no lleva lecturas.
/// </summary>
public record CreateQualityInspectionRequest(DateOnly InspectedAt, Guid? QualityPlanId = null, Guid? AssetId = null,
    Guid? VehicleId = null, Guid? InventoryLotId = null, IReadOnlyList<QualityReadingInput>? Readings = null,
    bool HasObservations = false, string? Result = null, string? CertificateUrl = null, bool IsPublic = false, string? Notes = null,
    Guid? DoneByTeamMemberId = null);

public static class QualitySubjects
{
    public const string Asset = "asset";
    public const string Vehicle = "vehicle";
    public const string Lot = "lot";
    public const string Business = "business";
}

/// <summary>
/// Calidad genérica (plan "Equipos en venta y renta", fase E2). Un solo motor de planes, parámetros, inspecciones y
/// lecturas para cualquier sujeto (equipo, vehículo, lote o el negocio). La calidad del agua de hoy sigue en su módulo;
/// pasar sus datos aquí es la fase E3 del plan de módulos, con su SQL a confirmar.
/// </summary>
public class QualityService(AppDbContext db)
{
    // ── Planes ───────────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<QualityPlanDto>> ListPlansAsync(Guid affiliateId, bool includeInactive = false)
    {
        var plans = await db.QualityPlans.AsNoTracking()
            .Include(p => p.Parameters).Include(p => p.InventoryItem)
            .Where(p => p.AffiliateId == affiliateId && (includeInactive || p.IsActive))
            .OrderByDescending(p => p.IsActive).ThenBy(p => p.Name)
            .ToListAsync();
        return plans.Select(ToDto).ToList();
    }

    public async Task<QualityPlanDto?> GetPlanAsync(Guid affiliateId, Guid planId)
    {
        var plan = await db.QualityPlans.AsNoTracking().Include(p => p.Parameters).Include(p => p.InventoryItem)
            .FirstOrDefaultAsync(p => p.Id == planId && p.AffiliateId == affiliateId);
        return plan is null ? null : ToDto(plan);
    }

    public async Task<QualityPlanDto> CreatePlanAsync(Guid affiliateId, UpsertQualityPlanRequest r, string? actor)
    {
        var plan = new QualityPlan { AffiliateId = affiliateId, CreatedBy = Cut(actor, 100) };
        await ApplyAsync(plan, r);
        db.QualityPlans.Add(plan);
        await db.SaveChangesAsync();
        return (await GetPlanAsync(affiliateId, plan.Id))!;
    }

    public async Task<QualityPlanDto?> UpdatePlanAsync(Guid affiliateId, Guid planId, UpsertQualityPlanRequest r, string? actor)
    {
        var plan = await db.QualityPlans.FirstOrDefaultAsync(p => p.Id == planId && p.AffiliateId == affiliateId);
        if (plan is null) return null;
        await ApplyAsync(plan, r);
        plan.UpdatedAt = DateTime.UtcNow;
        plan.UpdatedBy = Cut(actor, 100);
        await db.SaveChangesAsync();
        return await GetPlanAsync(affiliateId, planId);
    }

    private async Task ApplyAsync(QualityPlan plan, UpsertQualityPlanRequest r)
    {
        var name = Cut(r.Name, 120) ?? throw new InventoryRuleException("El plan necesita un nombre.");
        if (r.IntervalDays is < 1 or > 3650) throw new InventoryRuleException("Cada cuántos días: de 1 a 3650, o vacío si no se repite.");
        if (r.InventoryItemId is { } itemId && !await db.InventoryItems.AnyAsync(i => i.Id == itemId && i.AffiliateId == plan.AffiliateId))
            throw new InventoryRuleException("Producto no encontrado.");
        plan.Name = name;
        plan.NameEn = Cut(r.NameEn, 120);
        plan.Description = Cut(r.Description, 1000);
        plan.IntervalDays = r.IntervalDays;
        plan.InventoryItemId = r.InventoryItemId;
        plan.IsPublic = r.IsPublic;
        plan.IsActive = r.IsActive;
    }

    /// <summary>Reemplaza la lista de parámetros del plan. Los que no vienen se desactivan (tienen lecturas).</summary>
    public async Task<QualityPlanDto?> SetParametersAsync(Guid affiliateId, Guid planId, IReadOnlyList<QualityParameterInput> input, string? actor)
    {
        var plan = await db.QualityPlans.Include(p => p.Parameters).FirstOrDefaultAsync(p => p.Id == planId && p.AffiliateId == affiliateId);
        if (plan is null) return null;
        if (input.Count > 60) throw new InventoryRuleException("Un plan lleva hasta 60 parámetros.");
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var keep = new HashSet<Guid>();
        for (var i = 0; i < input.Count; i++)
        {
            var p = input[i];
            var name = Cut(p.Name, 120) ?? throw new InventoryRuleException($"El parámetro {i + 1} necesita un nombre.");
            if (!names.Add(name)) throw new InventoryRuleException($"El parámetro \"{name}\" está repetido.");
            var kind = p.Kind?.Trim().ToLowerInvariant();
            if (!QualityParameterKinds.IsValid(kind)) throw new InventoryRuleException($"Tipo inválido en \"{name}\": number o check.");
            if (kind == QualityParameterKinds.Number && p.Min is { } min && p.Max is { } max && min > max)
                throw new InventoryRuleException($"En \"{name}\" el mínimo es mayor que el máximo.");

            QualityParameter entity;
            if (p.Id is { } id)
            {
                entity = plan.Parameters.FirstOrDefault(x => x.Id == id) ?? throw new InventoryRuleException($"El parámetro \"{name}\" no es de este plan.");
                entity.UpdatedAt = DateTime.UtcNow;
            }
            else
            {
                entity = new QualityParameter { QualityPlanId = plan.Id };
                db.QualityParameters.Add(entity);
            }
            entity.Name = name;
            entity.NameEn = Cut(p.NameEn, 120);
            entity.Unit = kind == QualityParameterKinds.Number ? Cut(p.Unit, 30) : null;
            entity.Kind = kind!;
            entity.Min = kind == QualityParameterKinds.Number ? p.Min : null;
            entity.Max = kind == QualityParameterKinds.Number ? p.Max : null;
            entity.IsRequired = p.IsRequired;
            entity.SortOrder = i;
            entity.IsActive = true;
            keep.Add(entity.Id);
        }
        foreach (var gone in plan.Parameters.Where(x => !keep.Contains(x.Id) && x.IsActive))
        {
            gone.IsActive = false;
            gone.UpdatedAt = DateTime.UtcNow;
        }
        plan.UpdatedAt = DateTime.UtcNow;
        plan.UpdatedBy = Cut(actor, 100);
        await db.SaveChangesAsync();
        return await GetPlanAsync(affiliateId, planId);
    }

    private static QualityPlanDto ToDto(QualityPlan p) =>
        new(p.Id, p.Name, p.NameEn, p.Description, p.IntervalDays, p.InventoryItemId, p.InventoryItem?.Name, p.IsPublic, p.IsActive, p.IsDemo,
            p.Parameters.Where(x => x.IsActive).OrderBy(x => x.SortOrder)
                .Select(x => new QualityParameterDto(x.Id, x.Name, x.NameEn, x.Unit, x.Kind, x.Min, x.Max, x.IsRequired, x.SortOrder, x.IsActive))
                .ToList());

    // ── Inspecciones ─────────────────────────────────────────────────────────

    /// <summary>Inspecciones por sujeto. business = solo las del negocio (sin sujeto). Sin filtro = todas.</summary>
    public async Task<IReadOnlyList<QualityInspectionDto>> ListInspectionsAsync(Guid affiliateId, Guid? assetId = null, Guid? vehicleId = null,
        Guid? lotId = null, bool businessOnly = false, Guid? planId = null, int take = 50)
    {
        var q = Query().Where(i => i.AffiliateId == affiliateId);
        if (assetId is { } a) q = q.Where(i => i.AssetId == a);
        if (vehicleId is { } v) q = q.Where(i => i.VehicleId == v);
        if (lotId is { } l) q = q.Where(i => i.InventoryLotId == l);
        if (businessOnly) q = q.Where(i => i.AssetId == null && i.VehicleId == null && i.InventoryLotId == null);
        if (planId is { } p) q = q.Where(i => i.QualityPlanId == p);
        var rows = await q.OrderByDescending(i => i.InspectedAt).ThenByDescending(i => i.CreatedAt)
            .Take(Math.Clamp(take, 1, 200)).ToListAsync();
        return await ToDtosAsync(rows);
    }

    public async Task<QualityInspectionDto?> GetInspectionAsync(Guid affiliateId, Guid inspectionId)
    {
        var row = await Query().FirstOrDefaultAsync(i => i.Id == inspectionId && i.AffiliateId == affiliateId);
        return row is null ? null : (await ToDtosAsync(new[] { row }))[0];
    }

    /// <param name="workOrderId">Solo desde una orden de servicio (WorkOrderService); la API pública no lo recibe.</param>
    public async Task<QualityInspectionDto> CreateInspectionAsync(Guid affiliateId, CreateQualityInspectionRequest r, string? actor,
        Guid? workOrderId = null)
    {
        if (new[] { r.AssetId, r.VehicleId, r.InventoryLotId }.Count(x => x is not null) > 1)
            throw new InventoryRuleException("La inspección es de un solo sujeto: un equipo, un vehículo, un lote o el negocio.");
        if (r.AssetId is { } assetId && !await db.Assets.AnyAsync(x => x.Id == assetId && x.AffiliateId == affiliateId))
            throw new InventoryRuleException("Equipo no encontrado.");
        if (r.VehicleId is { } vehicleId && !await db.Vehicles.AnyAsync(x => x.Id == vehicleId && x.AffiliateId == affiliateId))
            throw new InventoryRuleException("Vehículo no encontrado.");
        if (r.InventoryLotId is { } lotId && !await db.InventoryLots.AnyAsync(x => x.Id == lotId && x.AffiliateId == affiliateId))
            throw new InventoryRuleException("Lote no encontrado.");
        if (r.DoneByTeamMemberId is { } tid && !await db.TeamMembers.AnyAsync(t => t.Id == tid && t.AffiliateId == affiliateId))
            throw new InventoryRuleException("Miembro del equipo no encontrado.");
        var cert = Cut(r.CertificateUrl, 500);
        if (cert is not null && !(Uri.TryCreate(cert, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps))
            throw new InventoryRuleException("El certificado debe ser un enlace https.");
        var today = StockLedger.Today(await db.Affiliates.AsNoTracking().Where(x => x.Id == affiliateId).Select(x => x.Timezone).FirstOrDefaultAsync());
        if (r.InspectedAt > today) throw new InventoryRuleException("La fecha de la inspección no puede ser futura.");

        var inspection = new QualityInspection
        {
            AffiliateId = affiliateId, InspectedAt = r.InspectedAt, AssetId = r.AssetId, VehicleId = r.VehicleId, InventoryLotId = r.InventoryLotId,
            DoneByTeamMemberId = r.DoneByTeamMemberId, CertificateUrl = cert, IsPublic = r.IsPublic, Notes = Cut(r.Notes, 2000),
            CreatedBy = Cut(actor, 100), WorkOrderId = workOrderId,
        };
        var readings = r.Readings ?? Array.Empty<QualityReadingInput>();

        if (r.QualityPlanId is { } planId)
        {
            var plan = await db.QualityPlans.AsNoTracking().Include(p => p.Parameters)
                .FirstOrDefaultAsync(p => p.Id == planId && p.AffiliateId == affiliateId && p.IsActive)
                ?? throw new InventoryRuleException("Plan no encontrado o inactivo.");
            var parameters = plan.Parameters.Where(p => p.IsActive).ToDictionary(p => p.Id);
            if (readings.Select(x => x.ParameterId).Distinct().Count() != readings.Count)
                throw new InventoryRuleException("Hay un parámetro medido dos veces.");
            var anyFail = false;
            foreach (var input in readings)
            {
                if (!parameters.TryGetValue(input.ParameterId, out var p)) throw new InventoryRuleException("Hay una lectura de un parámetro que no es del plan.");
                bool conforms;
                if (p.Kind == QualityParameterKinds.Check)
                {
                    if (input.CheckValue is not { } check) throw new InventoryRuleException($"\"{p.Name}\" se responde con sí o no.");
                    conforms = check;
                }
                else
                {
                    if (input.NumericValue is not { } value) throw new InventoryRuleException($"\"{p.Name}\" necesita un valor.");
                    conforms = (p.Min is null || value >= p.Min) && (p.Max is null || value <= p.Max);
                }
                anyFail |= !conforms;
                inspection.Readings.Add(new QualityReading
                {
                    QualityParameterId = p.Id,
                    NumericValue = p.Kind == QualityParameterKinds.Number ? input.NumericValue : null,
                    CheckValue = p.Kind == QualityParameterKinds.Check ? input.CheckValue : null,
                    Conforms = conforms,
                });
            }
            var missing = parameters.Values.Where(p => p.IsRequired && readings.All(x => x.ParameterId != p.Id)).Select(p => p.Name).ToList();
            if (missing.Count > 0) throw new InventoryRuleException($"Faltan lecturas obligatorias: {string.Join(", ", missing)}.");
            inspection.QualityPlanId = plan.Id;
            inspection.Result = anyFail ? QualityResults.Fail : r.HasObservations ? QualityResults.Observations : QualityResults.Pass;
        }
        else
        {
            if (readings.Count > 0) throw new InventoryRuleException("Las lecturas van con un plan.");
            var result = r.Result?.Trim().ToLowerInvariant();
            if (!QualityResults.IsValid(result)) throw new InventoryRuleException("Sin plan, indica el resultado: pass, fail u observations.");
            inspection.Result = result!;
        }

        db.QualityInspections.Add(inspection);
        await db.SaveChangesAsync();
        return (await GetInspectionAsync(affiliateId, inspection.Id))!;
    }

    private IQueryable<QualityInspection> Query() => db.QualityInspections.AsNoTracking()
        .Include(i => i.QualityPlan).Include(i => i.Asset).ThenInclude(a => a!.InventoryItem)
        .Include(i => i.Readings).ThenInclude(x => x.QualityParameter);

    private async Task<IReadOnlyList<QualityInspectionDto>> ToDtosAsync(IReadOnlyList<QualityInspection> rows)
    {
        var memberIds = rows.Where(r => r.DoneByTeamMemberId != null).Select(r => r.DoneByTeamMemberId!.Value).Distinct().ToList();
        var members = memberIds.Count == 0 ? new Dictionary<Guid, string>()
            : await db.TeamMembers.AsNoTracking().Where(t => memberIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id, t => t.Name);
        return rows.Select(i => new QualityInspectionDto(
            i.Id, i.QualityPlanId, i.QualityPlan?.Name, i.InspectedAt, i.Result, i.CertificateUrl, i.IsPublic, i.Notes,
            i.AssetId != null ? QualitySubjects.Asset : i.VehicleId != null ? QualitySubjects.Vehicle
                : i.InventoryLotId != null ? QualitySubjects.Lot : QualitySubjects.Business,
            i.AssetId, i.Asset is null ? null : $"{i.Asset.InventoryItem?.Name} · {i.Asset.SerialNumber}",
            i.VehicleId, i.InventoryLotId, i.DoneByTeamMemberId,
            i.DoneByTeamMemberId is { } t && members.TryGetValue(t, out var n) ? n : null, i.CreatedBy, i.CreatedAt,
            i.Readings.OrderBy(x => x.QualityParameter?.SortOrder ?? 0)
                .Select(x => new QualityReadingDto(x.QualityParameterId, x.QualityParameter?.Name ?? "", x.QualityParameter?.Unit,
                    x.QualityParameter?.Kind ?? QualityParameterKinds.Number, x.QualityParameter?.Min, x.QualityParameter?.Max,
                    x.NumericValue, x.CheckValue, x.Conforms))
                .ToList())).ToList();
    }

    private static string? Cut(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var v = value.Trim();
        return v.Length <= max ? v : v[..max];
    }
}
