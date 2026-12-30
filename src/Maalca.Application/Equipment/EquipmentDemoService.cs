using Maalca.Application.Inventory;
using Maalca.Domain.Entities;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Application.Equipment;

public record EquipmentDemoStatus(bool Loaded, int Assets);

/// <summary>
/// Ejemplo de Equipos (E5), a pedido del dueño desde la pantalla de Equipos: Equipos nace apagado y lo prende cualquier
/// tipo de negocio, así que el ejemplo no se siembra al crear el espacio sino cuando el dueño lo pide, y se quita igual.
/// Un producto por serie con tres equipos (uno en bodega, uno vendido con garantía y su preventivo por hacer, uno
/// rentado con un periodo por facturar), un plan de Calidad de 90 días y un cliente con su sede. Todo lo que tiene
/// IsDemo lo lleva; el cliente no tiene IsDemo, así que se reconoce por llave (las filas demo que lo apuntan).
/// El aviso diario ignora equipos demo y una renta demo nunca se factura (RentalService.BillAsync).
/// </summary>
public class EquipmentDemoService(AppDbContext db)
{
    public async Task<EquipmentDemoStatus> StatusAsync(Guid affiliateId)
    {
        var n = await db.Assets.CountAsync(a => a.AffiliateId == affiliateId && a.IsDemo);
        return new EquipmentDemoStatus(n > 0, n);
    }

    public async Task LoadAsync(Guid affiliateId, string? actor)
    {
        if ((await StatusAsync(affiliateId)).Loaded) throw new InventoryRuleException("El ejemplo de Equipos ya está cargado.");
        var affiliate = await db.Affiliates.AsNoTracking().FirstAsync(a => a.Id == affiliateId);
        var today = StockLedger.Today(affiliate.Timezone);
        var fx = string.Equals(affiliate.Currency, "DOP", StringComparison.OrdinalIgnoreCase) ? 60m : 1m;

        await using var tx = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync() : null;

        var plan = new QualityPlan
        {
            AffiliateId = affiliateId, Name = "Preventivo cada 90 días (ejemplo)", NameEn = "Preventive every 90 days (sample)",
            Description = "Plan de ejemplo: edítalo o crea el tuyo.", IntervalDays = 90, IsDemo = true,
        };
        var temp = new QualityParameter { QualityPlanId = plan.Id, Name = "Temperatura", NameEn = "Temperature", Unit = "°C", Kind = QualityParameterKinds.Number, Min = 2, Max = 8, SortOrder = 0 };
        var pressure = new QualityParameter { QualityPlanId = plan.Id, Name = "Presión", NameEn = "Pressure", Unit = "psi", Kind = QualityParameterKinds.Number, Min = 30, Max = 60, SortOrder = 1 };
        var alarm = new QualityParameter { QualityPlanId = plan.Id, Name = "La alarma funciona", NameEn = "Alarm works", Kind = QualityParameterKinds.Check, SortOrder = 2 };
        plan.Parameters.Add(temp);
        plan.Parameters.Add(pressure);
        plan.Parameters.Add(alarm);
        db.QualityPlans.Add(plan);
        // Plan y producto se apuntan entre sí: el plan va primero y su producto se le pone al final.
        await db.SaveChangesAsync();

        var item = new InventoryItem
        {
            AffiliateId = affiliateId, Name = "Equipo de ejemplo", Description = "Producto de ejemplo llevado por serie: bórralo con Quitar ejemplo.",
            Category = "Equipos", UnitPrice = 1500m * fx, Quantity = 0, IsDemo = true, IsPubliclyVisible = false, Status = "Active",
            TrackingMode = InventoryTrackingModes.Serial, WarrantyMonths = 12, RequiresInstallation = true, DefaultQualityPlanId = plan.Id,
        };
        db.InventoryItems.Add(item);

        var customer = new Customer
        {
            AffiliateId = affiliateId, Name = "Clínica de ejemplo",
            Notes = "Cliente de ejemplo de Equipos. Se quita con Quitar ejemplo en Equipos si no le agregas nada real.",
        };
        db.Customers.Add(customer);
        var site = new CustomerSite
        {
            AffiliateId = affiliateId, CustomerId = customer.Id, Name = "Sede principal (ejemplo)", Address = "Calle de ejemplo 1",
            ContactName = "Encargada de ejemplo", IsDemo = true,
        };
        db.CustomerSites.Add(site);

        var units = new[] { "EQ-DEMO-001", "EQ-DEMO-002", "EQ-DEMO-003" }
            .Select(sn => new Asset { AffiliateId = affiliateId, InventoryItemId = item.Id, SerialNumber = sn, IsDemo = true }).ToList();
        foreach (var u in units)
        {
            db.Assets.Add(u);
            StockLedger.ReceiveUnit(db, item, u, StockSource.Adjustment(), "Entrada de ejemplo");
            // Sin recepción real el libro la anota como devuelta; para el ejemplo es una entrada.
            db.ChangeTracker.Entries<AssetEvent>().Last(e => e.Entity.AssetId == u.Id).Entity.Type = AssetEventTypes.Received;
        }

        // Vendido hace 80 días, instalado y con garantía: el plan de 90 días le pone el próximo servicio en 10 días.
        var sold = units[1];
        var installed = today.AddDays(-80);
        Out(item, sold, StockSource.Adjustment(), "Venta de ejemplo");
        sold.Status = AssetStatuses.Sold;
        sold.Ownership = AssetOwnerships.Customer;
        sold.CustomerId = customer.Id;
        sold.CustomerSiteId = site.Id;
        sold.LocationNote = "Sala 2";
        sold.InstalledAt = installed;
        sold.WarrantyUntil = installed.AddMonths(12);
        db.AssetEvents.Add(new AssetEvent { AffiliateId = affiliateId, AssetId = sold.Id, Type = AssetEventTypes.Sold, CustomerId = customer.Id, CustomerSiteId = site.Id, OccurredAt = Utc(installed.AddDays(-2)), Notes = "Venta de ejemplo", CreatedBy = actor });
        db.AssetEvents.Add(new AssetEvent { AffiliateId = affiliateId, AssetId = sold.Id, Type = AssetEventTypes.Installed, CustomerId = customer.Id, CustomerSiteId = site.Id, OccurredAt = Utc(installed), CreatedBy = actor });
        db.WorkOrders.Add(new WorkOrder
        {
            AffiliateId = affiliateId, Type = WorkOrderTypes.Preventive, Status = WorkOrderStatuses.Unassigned, AssetId = sold.Id,
            CustomerId = customer.Id, CustomerSiteId = site.Id, QualityPlanId = plan.Id, ScheduledFor = installed.AddDays(90),
            Title = $"Preventivo {item.Name} · {sold.SerialNumber}", CreatedBy = "system", IsDemo = true,
        });

        // Rentado hace 40 días, mensual: un periodo cerrado queda en Por facturar. Inspección aprobada al instalarlo.
        var rented = units[2];
        var startsOn = today.AddDays(-40);
        var rental = new AssetRental
        {
            AffiliateId = affiliateId, AssetId = rented.Id, CustomerId = customer.Id, CustomerSiteId = site.Id, StartsOn = startsOn,
            Rate = 120m * fx, Cycle = AssetRentalCycles.Monthly, Deposit = 200m * fx, Notes = "Renta de ejemplo: no se factura.", IsDemo = true,
        };
        db.AssetRentals.Add(rental);
        Out(item, rented, StockSource.Rental(rental.Id, customer.Id), "Renta de ejemplo");
        rented.Status = AssetStatuses.Rented;
        rented.Ownership = AssetOwnerships.Rented;
        rented.CustomerId = customer.Id;
        rented.CustomerSiteId = site.Id;
        rented.LocationNote = "Laboratorio";
        rented.InstalledAt = startsOn;
        db.AssetEvents.Add(new AssetEvent { AffiliateId = affiliateId, AssetId = rented.Id, Type = AssetEventTypes.Rented, CustomerId = customer.Id, CustomerSiteId = site.Id, AssetRentalId = rental.Id, OccurredAt = Utc(startsOn), Notes = "Renta de ejemplo", CreatedBy = actor });
        var inspection = new QualityInspection
        {
            AffiliateId = affiliateId, QualityPlanId = plan.Id, AssetId = rented.Id, InspectedAt = startsOn, Result = QualityResults.Pass,
            Notes = "Inspección de ejemplo al instalar.", CreatedBy = actor,
        };
        inspection.Readings.Add(new QualityReading { QualityInspectionId = inspection.Id, QualityParameterId = temp.Id, NumericValue = 4.5m, Conforms = true });
        inspection.Readings.Add(new QualityReading { QualityInspectionId = inspection.Id, QualityParameterId = pressure.Id, NumericValue = 45m, Conforms = true });
        inspection.Readings.Add(new QualityReading { QualityInspectionId = inspection.Id, QualityParameterId = alarm.Id, CheckValue = true, Conforms = true });
        db.QualityInspections.Add(inspection);

        await db.SaveChangesAsync();
        plan.InventoryItemId = item.Id;
        await db.SaveChangesAsync();
        if (tx is not null) await tx.CommitAsync();
    }

    /// <summary>Quita el ejemplo. Lo que el dueño ya usó de verdad (una factura al cliente demo, una sede real) se queda.</summary>
    public async Task ClearAsync(Guid affiliateId)
    {
        await using var tx = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync() : null;
        var assetIds = await db.Assets.Where(a => a.AffiliateId == affiliateId && a.IsDemo).Select(a => a.Id).ToListAsync();
        var itemIds = await db.Assets.Where(a => assetIds.Contains(a.Id)).Select(a => a.InventoryItemId).Distinct().ToListAsync();
        itemIds = await db.InventoryItems.Where(i => itemIds.Contains(i.Id) && i.IsDemo && i.TrackingMode == InventoryTrackingModes.Serial
                                                     && !db.Assets.Any(a => a.InventoryItemId == i.Id && !a.IsDemo)).Select(i => i.Id).ToListAsync();
        var rentalIds = await db.AssetRentals.Where(r => r.AffiliateId == affiliateId && (r.IsDemo || assetIds.Contains(r.AssetId))).Select(r => r.Id).ToListAsync();
        if (await db.AssetRentalCharges.AnyAsync(c => rentalIds.Contains(c.AssetRentalId)))
            throw new InventoryRuleException("Una renta de ejemplo ya tiene un cobro: no se puede quitar el ejemplo.");
        var orderIds = await db.WorkOrders.Where(w => w.AffiliateId == affiliateId
                && (w.IsDemo || (w.AssetId != null && assetIds.Contains(w.AssetId.Value)) || (w.AssetRentalId != null && rentalIds.Contains(w.AssetRentalId.Value))))
            .Select(w => w.Id).ToListAsync();
        var customerIds = await db.CustomerSites.Where(s => s.AffiliateId == affiliateId && s.IsDemo).Select(s => s.CustomerId)
            .Union(db.AssetRentals.Where(r => rentalIds.Contains(r.Id)).Select(r => r.CustomerId))
            .Union(db.Assets.Where(a => assetIds.Contains(a.Id) && a.CustomerId != null).Select(a => a.CustomerId!.Value))
            .Distinct().ToListAsync();
        var planIds = await db.QualityPlans.Where(p => p.AffiliateId == affiliateId && p.IsDemo).Select(p => p.Id).ToListAsync();

        var inspectionIds = await db.QualityInspections.Where(i => (i.AssetId != null && assetIds.Contains(i.AssetId.Value))
                || (i.WorkOrderId != null && orderIds.Contains(i.WorkOrderId.Value))).Select(i => i.Id).ToListAsync();
        await db.QualityReadings.Where(r => inspectionIds.Contains(r.QualityInspectionId)).ExecuteDeleteAsync();
        await db.QualityInspections.Where(i => inspectionIds.Contains(i.Id)).ExecuteDeleteAsync();
        await db.AssetEvents.Where(e => assetIds.Contains(e.AssetId)).ExecuteDeleteAsync();
        await db.InventoryMovements.Where(m => (m.AssetId != null && assetIds.Contains(m.AssetId.Value)) || itemIds.Contains(m.InventoryItemId)
                || (m.AssetRentalId != null && rentalIds.Contains(m.AssetRentalId.Value)) || (m.WorkOrderId != null && orderIds.Contains(m.WorkOrderId.Value)))
            .ExecuteDeleteAsync();
        await db.WorkOrderParts.Where(p => orderIds.Contains(p.WorkOrderId)).ExecuteDeleteAsync();
        await db.WorkOrders.Where(w => orderIds.Contains(w.Id)).ExecuteDeleteAsync();
        await db.AssetRentals.Where(r => rentalIds.Contains(r.Id)).ExecuteDeleteAsync();
        await db.Assets.Where(a => assetIds.Contains(a.Id)).ExecuteDeleteAsync();

        // Planes demo: se sueltan de productos y equipos reales; se borran si ninguna inspección real los usa.
        await db.InventoryItems.Where(i => i.DefaultQualityPlanId != null && planIds.Contains(i.DefaultQualityPlanId.Value))
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.DefaultQualityPlanId, (Guid?)null));
        await db.Assets.Where(a => a.QualityPlanId != null && planIds.Contains(a.QualityPlanId.Value))
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.QualityPlanId, (Guid?)null));
        await db.InventoryItems.Where(i => itemIds.Contains(i.Id)).ExecuteDeleteAsync();
        var freePlans = await db.QualityPlans.Where(p => planIds.Contains(p.Id) && !db.QualityInspections.Any(i => i.QualityPlanId == p.Id)
                                                         && !db.WorkOrders.Any(w => w.QualityPlanId == p.Id)).Select(p => p.Id).ToListAsync();
        await db.QualityParameters.Where(p => freePlans.Contains(p.QualityPlanId)).ExecuteDeleteAsync();
        await db.QualityPlans.Where(p => freePlans.Contains(p.Id)).ExecuteDeleteAsync();
        await db.CustomerSites.Where(s => s.AffiliateId == affiliateId && s.IsDemo).ExecuteDeleteAsync();
        if (tx is not null) await tx.CommitAsync();

        // El cliente de ejemplo se borra solo si nada más lo apunta; si el dueño ya lo usó (factura, pedido...), se queda.
        // Order.CustomerId no tiene llave foránea, así que pedidos y facturas se miran a mano; lo demás lo frena Postgres.
        foreach (var id in customerIds)
        {
            await using var one = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync() : null;
            try
            {
                await db.Customers.Where(c => c.Id == id && c.AffiliateId == affiliateId
                        && !db.CustomerSites.Any(s => s.CustomerId == id) && !db.Assets.Any(a => a.CustomerId == id)
                        && !db.AssetRentals.Any(r => r.CustomerId == id) && !db.WorkOrders.Any(w => w.CustomerId == id)
                        && !db.Orders.Any(o => o.CustomerId == id) && !db.Invoices.Any(i => i.CustomerId == id))
                    .ExecuteDeleteAsync();
                if (one is not null) await one.CommitAsync();
            }
            catch (Exception) when (one is not null) { await one.RollbackAsync(); }
        }
    }

    private void Out(InventoryItem item, Asset unit, StockSource source, string notes)
    {
        item.Quantity = Math.Max(0, item.Quantity - 1);
        var movement = StockLedger.Record(db, item, "out", 1, source, notes);
        movement.AssetId = unit.Id;
    }

    private static DateTime Utc(DateOnly day) => day.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc);
}
