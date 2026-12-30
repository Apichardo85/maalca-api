using Maalca.Application.Common;
using Maalca.Application.Common.Interfaces;
using Maalca.Application.Inventory;
using Maalca.Domain.Entities;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Maalca.Application.Equipment;

public record PreventiveCreated(Guid AffiliateId, IReadOnlyList<Guid> WorkOrderIds);

/// <summary>
/// Aviso diario de preventivos (Equipos E3). Para cada negocio con el módulo "equipment" y su hora local pasada de las
/// 7:00, crea la orden preventiva de cada equipo en manos de un cliente cuyo próximo servicio cae dentro de los días de
/// anticipación del negocio (EquipmentPreventiveLeadDays), y le avisa al dueño. Una sola preventiva abierta por equipo
/// (índice único IX_WorkOrders_OneOpenPerAsset), así que correrlo cada hora, o dos veces a la vez, no duplica.
/// Al terminar la orden, su inspección mueve el próximo servicio y el ciclo sigue.
/// </summary>
public class EquipmentMaintenanceNotifier(AppDbContext db, IOwnerNotificationService owner, ILogger<EquipmentMaintenanceNotifier>? logger)
{
    public const int SendFromLocalHour = 7;

    public async Task<IReadOnlyList<PreventiveCreated>> ProcessAsync(DateTime? utcNow = null, CancellationToken ct = default)
    {
        var now = utcNow ?? DateTime.UtcNow;
        var withPlans = db.Assets
            .Where(a => (a.Ownership == AssetOwnerships.Customer || a.Ownership == AssetOwnerships.Rented) && !a.IsDemo
                        && (a.QualityPlanId != null || a.InventoryItem!.DefaultQualityPlanId != null))
            .Select(a => a.AffiliateId);
        var affiliates = await db.Affiliates.AsNoTracking().Where(a => a.IsActive && withPlans.Contains(a.Id)).ToListAsync(ct);

        var created = new List<PreventiveCreated>();
        foreach (var affiliate in affiliates)
        {
            if (StockLedger.LocalNow(affiliate.Timezone, now).Hour < SendFromLocalHour) continue;
            if (!(await ModuleAccess.GetActiveModulesAsync(db, affiliate)).Contains("equipment")) continue;
            var today = StockLedger.Today(affiliate.Timezone, now);
            var horizon = today.AddDays(affiliate.EquipmentPreventiveLeadDays);

            var assets = db.Assets.AsNoTracking()
                .Where(a => a.AffiliateId == affiliate.Id && !a.IsDemo && a.HealthOverride == null
                            && (a.Ownership == AssetOwnerships.Customer || a.Ownership == AssetOwnerships.Rented)
                            && !db.WorkOrders.Any(w => w.AssetId == a.Id && w.Type == WorkOrderTypes.Preventive
                                && (w.Status == WorkOrderStatuses.Unassigned || w.Status == WorkOrderStatuses.Assigned || w.Status == WorkOrderStatuses.InProgress)));
            var facts = await AssetHealthCalculator.FactsAsync(db, assets);
            var due = facts.Where(kv => kv.Value.PlanId is not null && AssetHealthCalculator.Compute(kv.Value, today).NextServiceDue is { } next && next <= horizon)
                .Select(kv => kv.Key).ToList();
            if (due.Count == 0) continue;

            var info = await db.Assets.AsNoTracking().Where(a => due.Contains(a.Id))
                .Select(a => new { a.Id, a.CustomerId, a.CustomerSiteId, a.SerialNumber, ItemName = a.InventoryItem!.Name }).ToListAsync(ct);
            var ids = new List<Guid>();
            foreach (var a in info)
            {
                var f = facts[a.Id];
                var wo = new WorkOrder
                {
                    AffiliateId = affiliate.Id, Type = WorkOrderTypes.Preventive, Status = WorkOrderStatuses.Unassigned, AssetId = a.Id,
                    CustomerId = a.CustomerId, CustomerSiteId = a.CustomerSiteId, QualityPlanId = f.PlanId,
                    ScheduledFor = AssetHealthCalculator.Compute(f, today).NextServiceDue, Title = $"Preventivo {a.ItemName} · {a.SerialNumber}",
                    CreatedBy = "system",
                };
                db.WorkOrders.Add(wo);
                try
                {
                    await db.SaveChangesAsync(ct);
                    ids.Add(wo.Id);
                }
                catch (DbUpdateException)
                {
                    // Otro ciclo la creó a la vez: el índice único la frena; se sigue con el resto.
                    db.Entry(wo).State = EntityState.Detached;
                }
            }
            if (ids.Count == 0) continue;
            created.Add(new PreventiveCreated(affiliate.Id, ids));
            try
            {
                await owner.NotifyAsync(affiliate.Id, "equipment_preventive",
                    $"Equipos: {ids.Count} preventivo{(ids.Count == 1 ? "" : "s")} por hacer", "Asigna técnico y fecha en Órdenes de servicio.",
                    $"Equipment: {ids.Count} preventive service{(ids.Count == 1 ? "" : "s")} due", "Assign a technician and date in Work orders.",
                    "work-orders", null);
            }
            catch (Exception ex) { logger?.LogWarning(ex, "[EquipmentMaintenance] campana/push falló para {AffiliateId}", affiliate.Id); }
        }
        return created;
    }
}
