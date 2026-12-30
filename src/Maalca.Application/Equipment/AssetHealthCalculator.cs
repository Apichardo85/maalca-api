using Maalca.Domain.Entities;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Application.Equipment;

/// <summary>Lo que hace falta saber de un equipo para calcular su salud y su próximo servicio.</summary>
public record AssetHealthFacts(
    string? HealthOverride, string Ownership, bool RequiresInstallation, DateOnly? InstalledAt, DateOnly? WarrantyUntil,
    Guid? PlanId, int? PlanIntervalDays, DateOnly? LastPlanInspection, string? LastInspectionResult, bool OpenDownCorrective = false);

/// <summary>Salud calculada y por qué. Reasons son códigos estables que la pantalla traduce.</summary>
public record AssetHealthResult(string Health, DateOnly? NextServiceDue, bool ServiceOverdue, IReadOnlyList<string> Reasons);

/// <summary>
/// Salud del equipo, calculada y no guardada (plan "Equipos en venta y renta"): fuera de uso si el dueño lo marcó;
/// caída si su última inspección no cumple; atención si el preventivo está vencido, la garantía vence en 30 días, la
/// última inspección dejó observaciones o le falta la instalación que su producto pide; bien en lo demás.
/// Próximo servicio = última inspección del plan + días del plan; si nunca tuvo, fecha de instalación + días.
/// Una orden correctiva abierta marcada "sin funcionar" también lo deja caído (E3).
/// </summary>
public static class AssetHealthCalculator
{
    public const int WarrantyWarningDays = 30;

    public static class Reasons
    {
        public const string MarkedOutOfService = "marked_out_of_service";
        public const string LastInspectionFailed = "last_inspection_failed";
        public const string OpenCorrectiveDown = "open_corrective_down";
        public const string LastInspectionObservations = "last_inspection_observations";
        public const string ServiceOverdue = "service_overdue";
        public const string WarrantyExpiring = "warranty_expiring";
        public const string PendingInstallation = "pending_installation";
    }

    public static AssetHealthResult Compute(AssetHealthFacts f, DateOnly today)
    {
        DateOnly? next = f.PlanIntervalDays is { } days && (f.LastPlanInspection ?? f.InstalledAt) is { } from
            ? from.AddDays(days)
            : null;
        var overdue = next is { } n && n < today;
        var reasons = new List<string>();

        if (f.HealthOverride == AssetHealthStates.OutOfService)
            return new AssetHealthResult(AssetHealthStates.OutOfService, next, overdue, new[] { Reasons.MarkedOutOfService });

        if (f.OpenDownCorrective) reasons.Add(Reasons.OpenCorrectiveDown);
        if (f.LastInspectionResult == QualityResults.Fail) reasons.Add(Reasons.LastInspectionFailed);
        if (overdue) reasons.Add(Reasons.ServiceOverdue);
        if (f.LastInspectionResult == QualityResults.Observations) reasons.Add(Reasons.LastInspectionObservations);
        if (f.WarrantyUntil is { } w && w >= today && w <= today.AddDays(WarrantyWarningDays)) reasons.Add(Reasons.WarrantyExpiring);
        if (f.RequiresInstallation && f.Ownership != AssetOwnerships.Own && f.InstalledAt is null) reasons.Add(Reasons.PendingInstallation);

        var health = reasons.Contains(Reasons.LastInspectionFailed) || reasons.Contains(Reasons.OpenCorrectiveDown) ? AssetHealthStates.Down
            : reasons.Count > 0 ? AssetHealthStates.Attention
            : AssetHealthStates.Ok;
        return new AssetHealthResult(health, next, overdue, reasons);
    }

    /// <summary>
    /// Hechos de salud de los equipos de la consulta, en una sola ida a la base. Plan efectivo = el del equipo o, si no
    /// tiene, el plan por defecto de su producto (solo si está activo).
    /// </summary>
    public static async Task<Dictionary<Guid, AssetHealthFacts>> FactsAsync(AppDbContext db, IQueryable<Asset> assets)
    {
        var rows = await assets
            .Select(a => new
            {
                a.Id, a.HealthOverride, a.Ownership, a.InventoryItem!.RequiresInstallation, a.InstalledAt, a.WarrantyUntil,
                PlanId = a.QualityPlanId ?? a.InventoryItem!.DefaultQualityPlanId,
            })
            .Select(a => new
            {
                a.Id, a.HealthOverride, a.Ownership, a.RequiresInstallation, a.InstalledAt, a.WarrantyUntil, a.PlanId,
                Plan = db.QualityPlans.Where(p => p.Id == a.PlanId && p.IsActive).Select(p => new { p.Id, p.IntervalDays }).FirstOrDefault(),
                LastPlanInspection = db.QualityInspections.Where(i => i.AssetId == a.Id && i.QualityPlanId == a.PlanId)
                    .Max(i => (DateOnly?)i.InspectedAt),
                LastResult = db.QualityInspections.Where(i => i.AssetId == a.Id)
                    .OrderByDescending(i => i.InspectedAt).ThenByDescending(i => i.CreatedAt)
                    .Select(i => i.Result).FirstOrDefault(),
                DownCorrective = db.WorkOrders.Any(w => w.AssetId == a.Id && w.Type == WorkOrderTypes.Corrective && w.AssetDown
                    && (w.Status == WorkOrderStatuses.Unassigned || w.Status == WorkOrderStatuses.Assigned || w.Status == WorkOrderStatuses.InProgress)),
            })
            .ToListAsync();
        return rows.ToDictionary(r => r.Id, r => new AssetHealthFacts(r.HealthOverride, r.Ownership, r.RequiresInstallation,
            r.InstalledAt, r.WarrantyUntil, r.Plan?.Id, r.Plan?.IntervalDays, r.LastPlanInspection, r.LastResult, r.DownCorrective));
    }
}
