using Maalca.Application.Common;
using Maalca.Application.Common.Interfaces;
using Maalca.Application.Inventory;
using Maalca.Application.Services;
using Maalca.Domain.Entities;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Application.Equipment;

public record AssetRentalChargeDto(Guid Id, DateOnly PeriodStart, DateOnly PeriodEnd, decimal Amount, bool Prorated, Guid? InvoiceId, string? InvoiceNumber);
public record AssetRentalDto(Guid Id, Guid AssetId, string AssetLabel, Guid CustomerId, string CustomerName, Guid? CustomerSiteId, string? SiteName,
    DateOnly StartsOn, DateOnly? PlannedEndOn, DateOnly? EndedOn, decimal Rate, string Cycle, decimal Deposit, decimal? DepositReturned,
    string Status, string? Notes, bool IsDemo, DateTime CreatedAt, IReadOnlyList<AssetRentalChargeDto> Charges, int UnbilledPeriods);
public record CreateAssetRentalRequest(Guid AssetId, Guid CustomerId, DateOnly StartsOn, decimal Rate, string Cycle = AssetRentalCycles.Monthly,
    decimal Deposit = 0, Guid? CustomerSiteId = null, DateOnly? PlannedEndOn = null, string? Notes = null);
/// <summary>CreateRemovalOrder = false: el cliente lo trajo y entra a bodega ahora mismo, sin orden de retiro.</summary>
public record EndAssetRentalRequest(DateOnly? EndedOn = null, decimal? DepositReturned = null, bool CreateRemovalOrder = true, string? Notes = null);
public record RentalPeriodDto(Guid AssetRentalId, string AssetLabel, Guid CustomerId, string CustomerName, DateOnly PeriodStart, DateOnly PeriodEnd,
    decimal Amount, bool Prorated, bool IsDemo = false);
public record BillRentalPeriod(Guid AssetRentalId, DateOnly PeriodStart);
/// <summary>Periods null = todo lo que está por facturar.</summary>
public record BillRentalsRequest(IReadOnlyList<BillRentalPeriod>? Periods = null);
public record BilledRentalDto(Guid AssetRentalId, DateOnly PeriodStart, DateOnly PeriodEnd, decimal Total, Guid InvoiceId, string InvoiceNumber);

/// <summary>
/// Rentas de equipos (plan "Equipos en venta y renta", fase E4). Rentar saca la unidad de bodega por StockLedger (la
/// existencia baja y el movimiento lleva la llave de la renta) y abre la orden de entrega o de instalación. Terminar
/// abre la orden de retiro: al terminarla, su inspección decide si el equipo vuelve a bodega bien o fuera de uso.
/// El cobro es por periodo vencido, una factura por renta y periodo, a Cuentas por cobrar.
/// </summary>
public class RentalService(AppDbContext db, IAuditLogService? audit = null)
{
    // ── Lectura ──────────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<AssetRentalDto>> ListAsync(Guid affiliateId, string? status = null, Guid? assetId = null, Guid? customerId = null)
    {
        var q = Query().Where(r => r.AffiliateId == affiliateId);
        if (!string.IsNullOrWhiteSpace(status)) q = q.Where(r => r.Status == status);
        if (assetId is { } a) q = q.Where(r => r.AssetId == a);
        if (customerId is { } c) q = q.Where(r => r.CustomerId == c);
        var rows = await q.OrderByDescending(r => r.Status == AssetRentalStatuses.Active).ThenByDescending(r => r.StartsOn).Take(500).ToListAsync();
        return await ToDtosAsync(affiliateId, rows);
    }

    public async Task<AssetRentalDto?> GetAsync(Guid affiliateId, Guid rentalId)
    {
        var r = await Query().FirstOrDefaultAsync(x => x.Id == rentalId && x.AffiliateId == affiliateId);
        return r is null ? null : (await ToDtosAsync(affiliateId, new[] { r }))[0];
    }

    /// <summary>Periodos cerrados sin factura de todas las rentas activas o terminadas.</summary>
    public async Task<IReadOnlyList<RentalPeriodDto>> UnbilledAsync(Guid affiliateId)
    {
        var today = await TodayAsync(affiliateId);
        var rentals = await Query().Where(r => r.AffiliateId == affiliateId && r.Status != AssetRentalStatuses.Canceled).ToListAsync();
        return rentals.SelectMany(r => Pending(r, today).Select(p => new RentalPeriodDto(r.Id, Label(r.Asset), r.CustomerId, r.Customer?.Name ?? "",
                p.Start, p.End, p.Amount, p.Prorated, r.IsDemo)))
            .OrderBy(p => p.PeriodStart).ThenBy(p => p.CustomerName).ToList();
    }

    // ── Escritura ────────────────────────────────────────────────────────────

    public async Task<AssetRentalDto> CreateAsync(Guid affiliateId, CreateAssetRentalRequest r, string? actor)
    {
        var cycle = r.Cycle?.Trim().ToLowerInvariant();
        if (!AssetRentalCycles.IsValid(cycle)) throw new InventoryRuleException("Ciclo inválido: weekly o monthly.");
        if (r.Rate <= 0) throw new InventoryRuleException("La tarifa debe ser mayor que 0.");
        if (r.Deposit < 0) throw new InventoryRuleException("El depósito no puede ser negativo.");
        if (r.PlannedEndOn is { } pe && pe < r.StartsOn) throw new InventoryRuleException("El fin acordado es antes del inicio.");
        if (!await db.Customers.AnyAsync(c => c.Id == r.CustomerId && c.AffiliateId == affiliateId)) throw new InventoryRuleException("Cliente no encontrado.");
        if (r.CustomerSiteId is { } sid && !await db.CustomerSites.AnyAsync(s => s.Id == sid && s.CustomerId == r.CustomerId))
            throw new InventoryRuleException("La sede no es de este cliente.");
        var today = await TodayAsync(affiliateId);
        if (r.StartsOn > today.AddDays(60)) throw new InventoryRuleException("La renta empieza dentro de los próximos 60 días como mucho.");

        await using var stock = await StockLedger.BeginAsync(db);
        try
        {
            var asset = (await db.Assets
                .FromSqlInterpolated($@"SELECT * FROM ""Assets"" WHERE ""Id"" = {r.AssetId} AND ""AffiliateId"" = {affiliateId} FOR UPDATE")
                .ToListAsync()).FirstOrDefault() ?? throw new InventoryRuleException("Equipo no encontrado.");
            if (asset.Status != AssetStatuses.InStock || asset.Ownership != AssetOwnerships.Own)
                throw new InventoryRuleException("Solo se renta un equipo propio que esté en bodega.");
            if (asset.HealthOverride == AssetHealthStates.OutOfService) throw new InventoryRuleException("El equipo está fuera de uso.");
            var item = (await db.InventoryItems
                .FromSqlInterpolated($@"SELECT * FROM ""InventoryItems"" WHERE ""Id"" = {asset.InventoryItemId} FOR UPDATE").ToListAsync()).First();

            var rental = new AssetRental
            {
                AffiliateId = affiliateId, AssetId = asset.Id, CustomerId = r.CustomerId, CustomerSiteId = r.CustomerSiteId, StartsOn = r.StartsOn,
                PlannedEndOn = r.PlannedEndOn, Rate = Math.Round(r.Rate, 2), Cycle = cycle!, Deposit = Math.Round(r.Deposit, 2),
                Notes = Cut(r.Notes, 1000), CreatedBy = Cut(actor, 100),
            };
            db.AssetRentals.Add(rental);

            asset.Status = AssetStatuses.Rented;
            asset.Ownership = AssetOwnerships.Rented;
            asset.CustomerId = r.CustomerId;
            asset.CustomerSiteId = r.CustomerSiteId;
            asset.InstalledAt = null;
            asset.UpdatedAt = DateTime.UtcNow;
            item.Quantity = Math.Max(0, item.Quantity - 1);
            var movement = StockLedger.Record(db, item, "out", 1, StockSource.Rental(rental.Id, r.CustomerId), $"Renta a partir del {r.StartsOn:dd/MM/yyyy}");
            movement.AssetId = asset.Id;
            db.AssetEvents.Add(new AssetEvent
            {
                AffiliateId = affiliateId, AssetId = asset.Id, Type = AssetEventTypes.Rented, CustomerId = r.CustomerId, CustomerSiteId = r.CustomerSiteId,
                AssetRentalId = rental.Id, CreatedBy = Cut(actor, 100), Notes = $"{rental.Rate:N2} {(cycle == AssetRentalCycles.Weekly ? "por semana" : "por mes")}",
            });
            db.WorkOrders.Add(new WorkOrder
            {
                AffiliateId = affiliateId, Type = item.RequiresInstallation ? WorkOrderTypes.Installation : WorkOrderTypes.Delivery,
                Status = WorkOrderStatuses.Unassigned, AssetId = asset.Id, CustomerId = r.CustomerId, CustomerSiteId = r.CustomerSiteId,
                AssetRentalId = rental.Id, ScheduledFor = r.StartsOn,
                Title = $"{(item.RequiresInstallation ? "Instalar" : "Entregar")} {item.Name} · {asset.SerialNumber} (renta)", CreatedBy = "system",
            });
            await db.SaveChangesAsync();
            await stock.CommitAsync();
            return (await GetAsync(affiliateId, rental.Id))!;
        }
        catch
        {
            db.ChangeTracker.Clear();
            throw;
        }
    }

    /// <summary>Termina la renta: se cobra hasta EndedOn. Abre la orden de retiro, o recibe el equipo ya si el cliente lo trajo.</summary>
    public async Task<AssetRentalDto?> EndAsync(Guid affiliateId, Guid rentalId, EndAssetRentalRequest r, string? actor)
    {
        var rental = await db.AssetRentals.Include(x => x.Asset).ThenInclude(a => a!.InventoryItem)
            .FirstOrDefaultAsync(x => x.Id == rentalId && x.AffiliateId == affiliateId);
        if (rental is null) return null;
        if (rental.Status != AssetRentalStatuses.Active) throw new InventoryRuleException("La renta no está activa.");
        var today = await TodayAsync(affiliateId);
        var endedOn = r.EndedOn ?? today;
        if (endedOn < rental.StartsOn) throw new InventoryRuleException("La renta no puede terminar antes de empezar.");
        if (endedOn > today) throw new InventoryRuleException("La fecha de fin no puede ser futura.");
        var lastBilled = await db.AssetRentalCharges.Where(c => c.AssetRentalId == rentalId).MaxAsync(c => (DateOnly?)c.PeriodEnd);
        if (lastBilled is { } lb && endedOn < lb) throw new InventoryRuleException($"Ya está facturado hasta el {lb:dd/MM/yyyy}: termina ese día o después.");
        if (r.DepositReturned is { } dr && (dr < 0 || dr > rental.Deposit)) throw new InventoryRuleException("El depósito devuelto va de 0 al depósito recibido.");

        await using var stock = await StockLedger.BeginAsync(db);
        try
        {
            rental.Status = AssetRentalStatuses.Ended;
            rental.EndedOn = endedOn;
            rental.DepositReturned = r.DepositReturned;
            if (r.Notes is not null) rental.Notes = Cut(string.Join("\n", new[] { rental.Notes, r.Notes }.Where(n => !string.IsNullOrWhiteSpace(n))), 1000);
            rental.UpdatedAt = DateTime.UtcNow;
            rental.UpdatedBy = Cut(actor, 100);
            await CancelOpenOrdersAsync(rental.Id, "Renta terminada");

            if (r.CreateRemovalOrder)
            {
                var plan = rental.Asset!.QualityPlanId ?? rental.Asset.InventoryItem?.DefaultQualityPlanId;
                if (plan is { } pid && !await db.QualityPlans.AnyAsync(p => p.Id == pid && p.IsActive)) plan = null;
                db.WorkOrders.Add(new WorkOrder
                {
                    AffiliateId = affiliateId, Type = WorkOrderTypes.Removal, Status = WorkOrderStatuses.Unassigned, AssetId = rental.AssetId,
                    CustomerId = rental.CustomerId, CustomerSiteId = rental.CustomerSiteId, AssetRentalId = rental.Id, QualityPlanId = plan,
                    ScheduledFor = endedOn, Title = $"Retirar {rental.Asset.InventoryItem?.Name} · {rental.Asset.SerialNumber} (fin de renta)", CreatedBy = "system",
                });
            }
            else
                await ReceiveBackAsync(rental, $"Devuelto al terminar la renta el {endedOn:dd/MM/yyyy}");

            await db.SaveChangesAsync();
            await stock.CommitAsync();
        }
        catch
        {
            db.ChangeTracker.Clear();
            throw;
        }
        return await GetAsync(affiliateId, rentalId);
    }

    /// <summary>Anula una renta sin cobros (registrada por error): el equipo vuelve a bodega como si no hubiera salido.</summary>
    public async Task<AssetRentalDto?> CancelAsync(Guid affiliateId, Guid rentalId, string? actor)
    {
        var rental = await db.AssetRentals.Include(x => x.Asset).FirstOrDefaultAsync(x => x.Id == rentalId && x.AffiliateId == affiliateId);
        if (rental is null) return null;
        if (rental.Status != AssetRentalStatuses.Active) throw new InventoryRuleException("La renta no está activa.");
        if (await db.AssetRentalCharges.AnyAsync(c => c.AssetRentalId == rentalId))
            throw new InventoryRuleException("La renta ya tiene cobros: termínala en vez de anularla.");
        await using var stock = await StockLedger.BeginAsync(db);
        try
        {
            rental.Status = AssetRentalStatuses.Canceled;
            rental.UpdatedAt = DateTime.UtcNow;
            rental.UpdatedBy = Cut(actor, 100);
            await CancelOpenOrdersAsync(rental.Id, "Renta anulada");
            await ReceiveBackAsync(rental, "Renta anulada");
            await db.SaveChangesAsync();
            await stock.CommitAsync();
        }
        catch
        {
            db.ChangeTracker.Clear();
            throw;
        }
        return await GetAsync(affiliateId, rentalId);
    }

    /// <summary>
    /// Factura los periodos pedidos (o todo lo que está por facturar): una factura por renta y periodo, Pendiente, con
    /// el vencimiento del crédito del cliente. Un candado por negocio evita dos corridas a la vez y el índice único por
    /// renta y periodo impide cobrar dos veces el mismo periodo.
    /// </summary>
    public async Task<IReadOnlyList<BilledRentalDto>> BillAsync(Guid affiliateId, BillRentalsRequest request, string? actorId, string? actorName)
    {
        var today = await TodayAsync(affiliateId);
        await using var tx = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync() : null;
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({LockKey(affiliateId)})");

        var rentals = await db.AssetRentals.Include(r => r.Charges).Include(r => r.Customer)
            .Include(r => r.Asset).ThenInclude(a => a!.InventoryItem)
            .Where(r => r.AffiliateId == affiliateId && r.Status != AssetRentalStatuses.Canceled)
            .ToListAsync();
        var wanted = request.Periods?.Select(p => (p.AssetRentalId, p.PeriodStart)).ToHashSet();
        var settings = await ReceivablesSettingsService.LoadAsync(db, affiliateId);
        var now = DateTime.UtcNow;
        var billed = new List<(BilledRentalDto Row, string Customer)>();

        foreach (var rental in rentals)
        {
            foreach (var p in Pending(rental, today))
            {
                if (wanted is not null && !wanted.Contains((rental.Id, p.Start))) continue;
                // Una renta de ejemplo enseña "Por facturar" pero nunca crea una cuenta por cobrar real.
                if (rental.IsDemo)
                {
                    if (wanted is not null) throw new InventoryRuleException("Es una renta de ejemplo: no se factura.");
                    continue;
                }
                var label = Label(rental.Asset);
                var (subtotal, tax, total) = DeliveryInvoicing.ApplyTax(p.Amount, settings.TaxMode, settings.TaxRate);
                var invoice = new Invoice
                {
                    Id = Guid.NewGuid(), AffiliateId = affiliateId, CustomerId = rental.CustomerId, InvoiceNumber = DeliveryInvoicing.NewInvoiceNumber(),
                    Subtotal = subtotal, Tax = tax, Total = total, Status = "Pending", IssueDate = now,
                    DueDate = rental.Customer?.CreditDays is { } days ? now.AddDays(days) : null,
                    Notes = $"Renta de {label} del {p.Start:dd/MM/yyyy} al {p.End:dd/MM/yyyy}{(p.Prorated ? " (proporcional)" : "")}",
                    CreatedAt = now, CreatedBy = actorId,
                    Items = new List<InvoiceItem>
                    {
                        new() { Description = $"Renta {label} · {p.Start:dd/MM/yyyy} al {p.End:dd/MM/yyyy}", Quantity = 1, UnitPrice = p.Amount, Total = p.Amount },
                    },
                };
                db.Invoices.Add(invoice);
                db.AssetRentalCharges.Add(new AssetRentalCharge
                {
                    AssetRentalId = rental.Id, PeriodStart = p.Start, PeriodEnd = p.End, Amount = p.Amount, Prorated = p.Prorated, InvoiceId = invoice.Id,
                });
                billed.Add((new BilledRentalDto(rental.Id, p.Start, p.End, total, invoice.Id, invoice.InvoiceNumber), rental.Customer?.Name ?? ""));
            }
        }
        if (billed.Count > 0) await db.SaveChangesAsync();
        if (tx is not null) await tx.CommitAsync();

        if (audit is not null)
            foreach (var (row, customer) in billed)
                await audit.LogAsync(affiliateId, "invoice.created", "Invoice", row.InvoiceId,
                    $"Factura {row.InvoiceNumber} de {customer} por {row.Total:N2}: renta del {row.PeriodStart:dd/MM/yyyy} al {row.PeriodEnd:dd/MM/yyyy}",
                    actorId, actorName);
        return billed.Select(b => b.Row).ToList();
    }

    /// <summary>Al terminar la orden de retiro de una renta: el equipo vuelve a bodega (WorkOrderService). No guarda.</summary>
    public async Task ReceiveFromRemovalAsync(Guid rentalId, bool failedInspection)
    {
        var rental = await db.AssetRentals.Include(r => r.Asset).FirstAsync(r => r.Id == rentalId);
        if (rental.Asset!.Status != AssetStatuses.Rented) return;
        await ReceiveBackAsync(rental, "Retirado al terminar la renta");
        if (failedInspection) rental.Asset.HealthOverride = AssetHealthStates.OutOfService;
    }

    // ── Periodos ─────────────────────────────────────────────────────────────

    public record Period(DateOnly Start, DateOnly End, decimal Amount, bool Prorated);

    /// <summary>
    /// Periodos cerrados sin cobro. Activa: los que terminaron antes de hoy. Terminada: todos hasta EndedOn, el último
    /// prorrateado por días si quedó corto. Cobro por periodo vencido.
    /// </summary>
    public static IEnumerable<Period> Pending(AssetRental r, DateOnly today)
    {
        if (r.Status == AssetRentalStatuses.Canceled) yield break;
        var charged = r.Charges.Select(c => c.PeriodStart).ToHashSet();
        for (var i = 0; i < 520; i++)
        {
            var start = PeriodStart(r, i);
            var fullEnd = PeriodStart(r, i + 1).AddDays(-1);
            if (r.Status == AssetRentalStatuses.Ended && r.EndedOn is { } ended)
            {
                if (start > ended) yield break;
                var end = fullEnd <= ended ? fullEnd : ended;
                if (!charged.Contains(start)) yield return Amount(r, start, end, fullEnd);
            }
            else
            {
                if (fullEnd >= today) yield break;
                if (!charged.Contains(start)) yield return Amount(r, start, fullEnd, fullEnd);
            }
        }
    }

    private static DateOnly PeriodStart(AssetRental r, int i) =>
        r.Cycle == AssetRentalCycles.Weekly ? r.StartsOn.AddDays(7 * i) : r.StartsOn.AddMonths(i);

    private static Period Amount(AssetRental r, DateOnly start, DateOnly end, DateOnly fullEnd)
    {
        if (end == fullEnd) return new Period(start, end, r.Rate, false);
        var days = end.DayNumber - start.DayNumber + 1;
        var periodDays = fullEnd.DayNumber - start.DayNumber + 1;
        return new Period(start, end, Math.Round(r.Rate * days / periodDays, 2, MidpointRounding.AwayFromZero), true);
    }

    // ── Apoyo ────────────────────────────────────────────────────────────────

    private async Task ReceiveBackAsync(AssetRental rental, string note)
    {
        var asset = rental.Asset ?? await db.Assets.FirstAsync(a => a.Id == rental.AssetId);
        var item = (await db.InventoryItems
            .FromSqlInterpolated($@"SELECT * FROM ""InventoryItems"" WHERE ""Id"" = {asset.InventoryItemId} FOR UPDATE").ToListAsync()).First();
        StockLedger.ReceiveUnit(db, item, asset, StockSource.Rental(rental.Id), note);
    }

    private async Task CancelOpenOrdersAsync(Guid rentalId, string reason)
    {
        foreach (var w in await db.WorkOrders.Where(w => w.AssetRentalId == rentalId
                     && (w.Status == WorkOrderStatuses.Unassigned || w.Status == WorkOrderStatuses.Assigned || w.Status == WorkOrderStatuses.InProgress)).ToListAsync())
        {
            w.Status = WorkOrderStatuses.Canceled;
            w.CanceledAt = DateTime.UtcNow;
            w.CancelReason = reason;
            w.UpdatedAt = DateTime.UtcNow;
        }
    }

    private IQueryable<AssetRental> Query() => db.AssetRentals.AsNoTracking()
        .Include(r => r.Asset).ThenInclude(a => a!.InventoryItem).Include(r => r.Customer).Include(r => r.CustomerSite).Include(r => r.Charges);

    private async Task<IReadOnlyList<AssetRentalDto>> ToDtosAsync(Guid affiliateId, IReadOnlyList<AssetRental> rows)
    {
        var today = await TodayAsync(affiliateId);
        var invoiceIds = rows.SelectMany(r => r.Charges).Where(c => c.InvoiceId != null).Select(c => c.InvoiceId!.Value).Distinct().ToList();
        var numbers = invoiceIds.Count == 0 ? new Dictionary<Guid, string>()
            : await db.Invoices.AsNoTracking().Where(i => invoiceIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id, i => i.InvoiceNumber);
        return rows.Select(r => new AssetRentalDto(r.Id, r.AssetId, Label(r.Asset), r.CustomerId, r.Customer?.Name ?? "", r.CustomerSiteId, r.CustomerSite?.Name,
            r.StartsOn, r.PlannedEndOn, r.EndedOn, r.Rate, r.Cycle, r.Deposit, r.DepositReturned, r.Status, r.Notes, r.IsDemo, r.CreatedAt,
            r.Charges.OrderBy(c => c.PeriodStart).Select(c => new AssetRentalChargeDto(c.Id, c.PeriodStart, c.PeriodEnd, c.Amount, c.Prorated, c.InvoiceId,
                c.InvoiceId is { } iid && numbers.TryGetValue(iid, out var n) ? n : null)).ToList(),
            Pending(r, today).Count())).ToList();
    }

    private static string Label(Asset? a) => a is null ? "" : $"{a.InventoryItem?.Name} · {a.SerialNumber}";

    private static long LockKey(Guid affiliateId) => BitConverter.ToInt64(affiliateId.ToByteArray(), 0);

    private async Task<DateOnly> TodayAsync(Guid affiliateId) =>
        StockLedger.Today(await db.Affiliates.AsNoTracking().Where(x => x.Id == affiliateId).Select(x => x.Timezone).FirstOrDefaultAsync());

    private static string? Cut(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var v = value.Trim();
        return v.Length <= max ? v : v[..max];
    }
}
