using System.Net.Http.Json;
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
/// anticipación del negocio (EquipmentPreventiveLeadDays), y le avisa al dueño (campana, push y correo con la lista). Una sola preventiva abierta por equipo
/// (índice único IX_WorkOrders_OneOpenPerAsset), así que correrlo cada hora, o dos veces a la vez, no duplica.
/// Al terminar la orden, su inspección mueve el próximo servicio y el ciclo sigue.
/// </summary>
public class EquipmentMaintenanceNotifier(
    AppDbContext db, IOwnerNotificationService owner, IHttpClientFactory? http, ILogger<EquipmentMaintenanceNotifier>? logger)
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
                .Select(a => new
                {
                    a.Id, a.CustomerId, a.CustomerSiteId, a.SerialNumber, ItemName = a.InventoryItem!.Name,
                    CustomerName = a.Customer != null ? a.Customer.Name : null, SiteName = a.CustomerSite != null ? a.CustomerSite.Name : null,
                }).ToListAsync(ct);
            var ids = new List<Guid>();
            var lines = new List<PreventiveEmailLine>();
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
                    lines.Add(new PreventiveEmailLine(a.ItemName, a.SerialNumber, a.CustomerName, a.SiteName, wo.ScheduledFor, wo.ScheduledFor is { } d && d < today));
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
            await EmailAsync(affiliate.Name, affiliate.Slug, affiliate.Language,
                string.IsNullOrWhiteSpace(affiliate.NotificationEmail) ? affiliate.ContactEmail : affiliate.NotificationEmail,
                lines.OrderBy(l => l.DueOn).ToList(), ct);
        }
        return created;
    }

    private record PreventiveEmailLine(string ItemName, string SerialNumber, string? CustomerName, string? SiteName, DateOnly? DueOn, bool Overdue);

    // Mismo contrato que el resto de /api/internal/notifications/*: secreto compartido; si falla queda en el log, no se reintenta
    // (la orden ya existe y el dueño la ve en el tablero).
    private async Task EmailAsync(string businessName, string? slug, string? language, string? to, IReadOnlyList<PreventiveEmailLine> lines, CancellationToken ct)
    {
        var baseUrl = Environment.GetEnvironmentVariable("MAALCA_WEB_URL");
        var secret = Environment.GetEnvironmentVariable("INTERNAL_NOTIFICATIONS_SECRET");
        if (http is null || lines.Count == 0 || string.IsNullOrWhiteSpace(to) || string.IsNullOrWhiteSpace(baseUrl) || string.IsNullOrWhiteSpace(secret)) return;
        try
        {
            var client = http.CreateClient();
            client.Timeout = TimeSpan.FromSeconds(10);
            using var request = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl.TrimEnd('/')}/api/internal/notifications/equipment-preventive")
            {
                Content = JsonContent.Create(new
                {
                    to,
                    businessName,
                    slug,
                    language = language == "en" ? "en" : "es",
                    lines = lines.Select(l => new
                    {
                        l.ItemName, l.SerialNumber, l.CustomerName, l.SiteName, dueOn = l.DueOn?.ToString("yyyy-MM-dd"), l.Overdue,
                    }),
                }),
            };
            request.Headers.Add("X-Internal-Secret", secret);
            var response = await client.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
                logger?.LogInformation("[EquipmentMaintenance] correo no enviado ({Status})", response.StatusCode);
        }
        catch (Exception ex) { logger?.LogWarning(ex, "[EquipmentMaintenance] correo falló"); }
    }
}
