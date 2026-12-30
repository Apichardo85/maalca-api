using System.Globalization;
using System.Text;
using Maalca.Application.Inventory;
using Maalca.Domain.Entities;
using Maalca.Domain.Enums;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Application.Services;

public record FuelEntryDto(Guid Id, Guid VehicleId, string VehiclePlate, Guid? RouteId, string? RouteName, Guid? TeamMemberId, string? TeamMemberName,
    DateTime FilledAt, decimal Quantity, string Unit, decimal TotalCost, decimal? Odometer, string? ReceiptUrl, string? Notes, Guid? ExpenseId);

/// <summary>Unit "l" o "gal". FilledAt por defecto ahora. El gasto (combustible) se crea solo, con la fecha local del negocio.</summary>
public record AddFuelEntryRequest(decimal Quantity, decimal TotalCost, string Unit = "l", decimal? Odometer = null, DateTime? FilledAt = null,
    string? ReceiptUrl = null, string? Vendor = null, string? PaymentMethod = null, string? Notes = null, Guid? TeamMemberId = null);

/// <summary>Una fila del reporte: una ruta, o la suma de las rutas de un chofer o de un vehículo.</summary>
public record FleetProfitRowDto(
    Guid? Key, string Label, int Routes, decimal? Distance, int RoutesWithoutOdometer,
    decimal Fuel, decimal Expenses, decimal Labor, decimal FixedCost, decimal TotalCost,
    decimal Revenue, decimal Margin, decimal? CostPerDistance, decimal? CostPerStop,
    int Stops, int StopsDone, int StopsSkipped, DateOnly? RouteDate = null, string? Vehicle = null, string? Driver = null);

public record FleetProfitabilityDto(string By, string Unit, string Currency, DateOnly From, DateOnly To,
    IReadOnlyList<FleetProfitRowDto> Rows, FleetProfitRowDto Totals);

/// <summary>
/// Flota y costo (R2 de Rutas y flota): cargas de combustible con su gasto, y la rentabilidad por ruta, chofer y vehículo.
/// El costo y el ingreso se calculan al pedirlos, no se guardan: corregir un gasto o una tarifa corrige el reporte.
/// </summary>
public class FleetService(AppDbContext db)
{
    private static readonly string[] PaymentMethods = { "cash", "transfer", "card" };

    // ── Combustible ──────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<FuelEntryDto>> ListFuelAsync(Guid affiliateId, Guid? vehicleId, Guid? routeId, DateOnly? from, DateOnly? to)
    {
        var q = db.FuelEntries.AsNoTracking().Include(f => f.Vehicle).Include(f => f.Route).Include(f => f.TeamMember)
            .Where(f => f.AffiliateId == affiliateId);
        if (vehicleId.HasValue) q = q.Where(f => f.VehicleId == vehicleId);
        if (routeId.HasValue) q = q.Where(f => f.RouteId == routeId);
        if (from is { } f0) q = q.Where(f => f.FilledAt >= f0.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        if (to is { } t0) q = q.Where(f => f.FilledAt < t0.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        var list = await q.OrderByDescending(f => f.FilledAt).Take(500).ToListAsync();
        return list.Select(ToDto).ToList();
    }

    /// <summary>
    /// Registra una carga. Con routeId, el vehículo es el de la ruta (y el chofer que la registra, si no se dice otro).
    /// Crea su gasto de combustible con VehicleId y RouteId y guarda la llave; sube el odómetro del vehículo si la lectura es mayor.
    /// </summary>
    public async Task<FuelEntryDto> AddFuelAsync(Guid affiliateId, Guid? vehicleId, Guid? routeId, AddFuelEntryRequest r, Guid? actorMemberId, string? actor)
    {
        DeliveryRoute? route = null;
        if (routeId is { } rid)
        {
            route = await db.DeliveryRoutes.FirstOrDefaultAsync(x => x.Id == rid && x.AffiliateId == affiliateId)
                ?? throw new ArgumentException("La ruta no existe en este negocio.");
            if (route.Status is "cancelled") throw new ArgumentException("La ruta está cancelada.");
            vehicleId ??= route.VehicleId ?? throw new ArgumentException("La ruta no tiene vehículo.");
            if (route.VehicleId != vehicleId) throw new ArgumentException("Ese vehículo no es el de la ruta.");
        }
        var vehicle = await db.Vehicles.FirstOrDefaultAsync(v => v.Id == vehicleId && v.AffiliateId == affiliateId)
            ?? throw new ArgumentException("El vehículo no existe en este negocio.");

        var unit = (r.Unit ?? FuelUnits.Liters).Trim().ToLowerInvariant();
        if (!FuelUnits.IsValid(unit)) throw new ArgumentException("Unidad inválida (l o gal).");
        if (r.Quantity is <= 0 or > 10_000) throw new ArgumentException("La cantidad de combustible es inválida.");
        if (r.TotalCost is <= 0 or > 1_000_000) throw new ArgumentException("El monto de la carga es inválido.");
        if (r.Odometer is < 0 or > 10_000_000) throw new ArgumentException("La lectura del odómetro es inválida.");
        if (r.PaymentMethod is { } pm && !PaymentMethods.Contains(pm)) throw new ArgumentException("Método de pago no válido (cash, transfer o card).");
        var receipt = Https(r.ReceiptUrl);
        var now = DateTime.UtcNow;
        var at = r.FilledAt is { } fa ? (fa.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(fa, DateTimeKind.Utc) : fa.ToUniversalTime()) : now;
        if (at > now.AddMinutes(5)) throw new ArgumentException("La fecha de la carga no puede ser futura.");

        var memberId = r.TeamMemberId ?? actorMemberId ?? route?.DriverId;
        if (memberId is { } m && !await db.TeamMembers.AnyAsync(t => t.Id == m && t.AffiliateId == affiliateId))
            throw new ArgumentException("Miembro del equipo no encontrado.");

        var timezone = await db.Affiliates.AsNoTracking().Where(a => a.Id == affiliateId).Select(a => a.Timezone).FirstOrDefaultAsync();
        var amount = Math.Round(r.TotalCost, 2);
        var expense = new Expense
        {
            AffiliateId = affiliateId, Category = "combustible", Amount = amount, ExpenseDate = LocalDate(at, timezone),
            Description = Cut($"Combustible {vehicle.Plate}{(route is null ? "" : $" · {route.Name}")}", 200)!,
            Vendor = Cut(r.Vendor, 120), PaymentMethod = r.PaymentMethod, Notes = Cut(r.Notes, 500),
            VehicleId = vehicle.Id, RouteId = route?.Id, CreatedBy = Cut(actor, 100),
        };
        var entry = new FuelEntry
        {
            AffiliateId = affiliateId, VehicleId = vehicle.Id, RouteId = route?.Id, TeamMemberId = memberId, FilledAt = at,
            Quantity = Math.Round(r.Quantity, 3), Unit = unit, TotalCost = amount, Odometer = r.Odometer is { } o ? Math.Round(o, 1) : null,
            ReceiptUrl = receipt, Notes = Cut(r.Notes, 500), ExpenseId = expense.Id, CreatedBy = Cut(actor, 100),
        };
        if (entry.Odometer is { } odo && (vehicle.Odometer is null || odo > vehicle.Odometer))
        {
            vehicle.Odometer = odo;
            vehicle.UpdatedAt = now;
        }
        db.Expenses.Add(expense);
        db.FuelEntries.Add(entry);
        await db.SaveChangesAsync();
        return (await ListFuelAsync(affiliateId, null, null, null, null)).First(x => x.Id == entry.Id);
    }

    /// <summary>Borra la carga y da de baja su gasto (los gastos se desactivan, no se borran).</summary>
    public async Task<bool> DeleteFuelAsync(Guid affiliateId, Guid fuelEntryId, string? actor)
    {
        var entry = await db.FuelEntries.FirstOrDefaultAsync(f => f.Id == fuelEntryId && f.AffiliateId == affiliateId);
        if (entry is null) return false;
        if (entry.ExpenseId is { } eid && await db.Expenses.FirstOrDefaultAsync(e => e.Id == eid) is { } expense)
        {
            expense.IsActive = false;
            expense.UpdatedAt = DateTime.UtcNow;
            expense.UpdatedBy = Cut(actor, 100);
        }
        db.FuelEntries.Remove(entry);
        await db.SaveChangesAsync();
        return true;
    }

    // ── Rentabilidad ─────────────────────────────────────────────────────────

    /// <summary>
    /// Rutas en curso o cerradas del rango, por ruta, chofer o vehículo. Costo = combustible de la ruta + gastos con llave a
    /// la ruta (sin contar dos veces los de combustible) + tiempo de la tripulación (ponche que cae en la ruta por su tarifa;
    /// sin ponche, de la salida al cierre) + distancia por el costo fijo del vehículo. Ingreso = subtotal sin impuesto de
    /// los pedidos entregados + lo entregado o recogido sin pedido. Distancia = odómetro final − inicial, en la unidad pedida.
    /// </summary>
    public async Task<FleetProfitabilityDto> ProfitabilityAsync(Guid affiliateId, string? by, DateOnly from, DateOnly to, string? unit)
    {
        var groupBy = (by ?? "route").Trim().ToLowerInvariant();
        if (groupBy is not ("route" or "driver" or "vehicle")) throw new ArgumentException("Agrupar por route, driver o vehicle.");
        var reportUnit = (unit ?? OdometerUnits.Km).Trim().ToLowerInvariant();
        if (!OdometerUnits.IsValid(reportUnit)) throw new ArgumentException("Unidad inválida (km o mi).");
        if (to < from) throw new ArgumentException("La fecha final es anterior a la inicial.");
        if (to.DayNumber - from.DayNumber > 370) throw new ArgumentException("El rango no puede pasar de un año.");

        var currency = await db.Affiliates.AsNoTracking().Where(a => a.Id == affiliateId).Select(a => a.Currency).FirstOrDefaultAsync() ?? "USD";
        var routes = await db.DeliveryRoutes.AsNoTracking().Include(r => r.Vehicle).Include(r => r.Stops).Include(r => r.Crew)
            .AsSplitQuery()
            .Where(r => r.AffiliateId == affiliateId && r.RouteDate >= from && r.RouteDate <= to
                && (r.Status == "in_progress" || r.Status == "completed"))
            .OrderBy(r => r.RouteDate).ThenBy(r => r.Name).ToListAsync();
        var routeIds = routes.Select(r => r.Id).ToList();
        var stopIds = routes.SelectMany(r => r.Stops).Select(s => s.Id).ToList();

        var fuel = await db.FuelEntries.AsNoTracking().Where(f => f.RouteId != null && routeIds.Contains(f.RouteId.Value)).ToListAsync();
        var fuelExpenseIds = fuel.Where(f => f.ExpenseId.HasValue).Select(f => f.ExpenseId!.Value).ToHashSet();
        var expenses = (await db.Expenses.AsNoTracking().Where(e => e.IsActive && e.RouteId != null && routeIds.Contains(e.RouteId.Value)).ToListAsync())
            .Where(e => !fuelExpenseIds.Contains(e.Id)).ToList();
        var deliveries = await db.Deliveries.AsNoTracking().Include(d => d.Items).Where(d => stopIds.Contains(d.RouteStopId)).ToListAsync();
        var orderIds = routes.SelectMany(r => r.Stops).Where(s => s.OrderId.HasValue).Select(s => s.OrderId!.Value).ToList();
        var orderSubtotals = await db.Orders.AsNoTracking().Where(o => orderIds.Contains(o.Id)).ToDictionaryAsync(o => o.Id, o => o.Subtotal);

        var memberIds = routes.SelectMany(r => r.Crew.Select(c => c.TeamMemberId).Append(r.DriverId ?? Guid.Empty)).Where(g => g != Guid.Empty).Distinct().ToList();
        var members = await db.TeamMembers.AsNoTracking().Where(t => memberIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id);
        var windowFrom = routes.Select(r => r.DepartedAt).Where(d => d.HasValue).Select(d => d!.Value).DefaultIfEmpty(DateTime.UtcNow).Min().AddDays(-1);
        var punches = await db.TimeEntries.AsNoTracking()
            .Where(e => memberIds.Contains(e.TeamMemberId) && (e.ClockOut == null || e.ClockOut >= windowFrom)).ToListAsync();

        var now = DateTime.UtcNow;
        var perRoute = new List<(DeliveryRoute Route, FleetProfitRowDto Row)>();
        foreach (var r in routes)
        {
            var stopsOfRoute = r.Stops.Select(s => s.Id).ToHashSet();
            var routeDeliveries = deliveries.Where(d => stopsOfRoute.Contains(d.RouteStopId)).ToList();
            var orderByStop = r.Stops.Where(s => s.OrderId.HasValue).ToDictionary(s => s.Id, s => s.OrderId!.Value);
            decimal revenue = 0;
            foreach (var d in routeDeliveries)
                revenue += orderByStop.TryGetValue(d.RouteStopId, out var oid)
                    ? orderSubtotals.GetValueOrDefault(oid)
                    : d.Items.Sum(i => Math.Round(i.Quantity * i.UnitPrice, 2));

            var fuelCost = fuel.Where(f => f.RouteId == r.Id).Sum(f => f.TotalCost);
            var otherCost = expenses.Where(e => e.RouteId == r.Id).Sum(e => e.Amount);

            decimal labor = 0;
            if (r.DepartedAt is { } start)
            {
                var end = r.ClosedAt ?? now;
                var crew = r.Crew.Select(c => c.TeamMemberId).Append(r.DriverId ?? Guid.Empty).Where(g => g != Guid.Empty).Distinct();
                foreach (var memberId in crew)
                {
                    var rate = members.TryGetValue(memberId, out var tm) ? tm.HourlyRate ?? 0 : 0;
                    if (rate <= 0) continue;
                    var mine = punches.Where(p => p.TeamMemberId == memberId).ToList();
                    var hours = mine.Count > 0
                        ? mine.Sum(p => Overlap(p.ClockIn, p.ClockOut ?? now, start, end))
                        : (decimal)(end - start).TotalHours;
                    // Con ponche pero ninguno dentro de la ruta: cuenta la duración de la ruta (salió sin marcar).
                    if (mine.Count > 0 && hours == 0) hours = (decimal)(end - start).TotalHours;
                    labor += Math.Round(hours * rate, 2);
                }
            }

            decimal? distanceVehicle = r.OdometerStart is { } os && r.OdometerEnd is { } oe && oe >= os ? oe - os : null;
            var vehicleUnit = r.Vehicle?.OdometerUnit ?? OdometerUnits.Km;
            var distance = distanceVehicle is { } dv ? Convert(dv, vehicleUnit, reportUnit) : (decimal?)null;
            var fixedCost = distanceVehicle is { } dv2 && r.Vehicle?.CostPerDistance is { } cpd ? Math.Round(dv2 * cpd, 2) : 0;
            var total = fuelCost + otherCost + labor + fixedCost;
            var done = r.Stops.Count(s => s.Status == "visited");
            var skipped = r.Stops.Count(s => s.Status is "skipped" or "failed");
            var driverName = r.DriverId is { } did && members.TryGetValue(did, out var dm) ? dm.Name : null;
            perRoute.Add((r, new FleetProfitRowDto(r.Id, r.Name, 1, distance, distance is null ? 1 : 0,
                fuelCost, otherCost, labor, fixedCost, total, revenue, revenue - total,
                distance is > 0 ? Math.Round(total / distance.Value, 4) : null, done > 0 ? Math.Round(total / done, 2) : null,
                r.Stops.Count, done, skipped, r.RouteDate, r.Vehicle?.Plate, driverName)));
        }

        IReadOnlyList<FleetProfitRowDto> rows = groupBy switch
        {
            "driver" => perRoute.GroupBy(x => x.Route.DriverId)
                .Select(g => Sum(g.Key, g.First().Row.Driver ?? "Sin chofer", g.Select(x => x.Row))).OrderByDescending(x => x.Margin).ToList(),
            "vehicle" => perRoute.GroupBy(x => x.Route.VehicleId)
                .Select(g => Sum(g.Key, g.First().Row.Vehicle ?? "Sin vehículo", g.Select(x => x.Row))).OrderByDescending(x => x.Margin).ToList(),
            _ => perRoute.Select(x => x.Row).ToList(),
        };
        return new FleetProfitabilityDto(groupBy, reportUnit, currency, from, to, rows, Sum(null, "Total", perRoute.Select(x => x.Row)));
    }

    public static string ToCsv(FleetProfitabilityDto report)
    {
        var inv = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.AppendLine($"Nombre,Fecha,Vehículo,Chofer,Rutas,Distancia ({report.Unit}),Sin odómetro,Combustible,Otros gastos,Tiempo,Costo fijo,Costo total,Ingreso,Margen,Costo por {report.Unit},Costo por parada,Paradas,Hechas,Saltadas");
        foreach (var r in report.Rows.Append(report.Totals))
            sb.AppendLine(string.Join(",", new[]
            {
                Csv(r.Label), r.RouteDate?.ToString("yyyy-MM-dd") ?? "", Csv(r.Vehicle), Csv(r.Driver), r.Routes.ToString(inv),
                r.Distance?.ToString("0.0", inv) ?? "", r.RoutesWithoutOdometer.ToString(inv), N(r.Fuel), N(r.Expenses), N(r.Labor), N(r.FixedCost),
                N(r.TotalCost), N(r.Revenue), N(r.Margin), r.CostPerDistance?.ToString("0.0000", inv) ?? "", r.CostPerStop?.ToString("0.00", inv) ?? "",
                r.Stops.ToString(inv), r.StopsDone.ToString(inv), r.StopsSkipped.ToString(inv),
            }));
        return sb.ToString();

        static string N(decimal v) => v.ToString("0.00", CultureInfo.InvariantCulture);
        // Sin fórmulas: una celda que empieza con = + - @ se abre como texto.
        static string Csv(string? v)
        {
            if (string.IsNullOrEmpty(v)) return "";
            var t = v.IndexOfAny(new[] { '=', '+', '-', '@' }) == 0 ? "'" + v : v;
            return t.Contains(',') || t.Contains('"') || t.Contains('\n') ? $"\"{t.Replace("\"", "\"\"")}\"" : t;
        }
    }

    private static FleetProfitRowDto Sum(Guid? key, string label, IEnumerable<FleetProfitRowDto> items)
    {
        var list = items.ToList();
        var withDistance = list.Where(x => x.Distance.HasValue).ToList();
        decimal? distance = withDistance.Count > 0 ? withDistance.Sum(x => x.Distance!.Value) : null;
        var total = list.Sum(x => x.TotalCost);
        var done = list.Sum(x => x.StopsDone);
        // El costo por distancia solo con las rutas que tienen odómetro: si no, se diluye con costos sin distancia.
        var costWithDistance = withDistance.Sum(x => x.TotalCost);
        return new FleetProfitRowDto(key, label, list.Sum(x => x.Routes), distance, list.Sum(x => x.RoutesWithoutOdometer),
            list.Sum(x => x.Fuel), list.Sum(x => x.Expenses), list.Sum(x => x.Labor), list.Sum(x => x.FixedCost), total,
            list.Sum(x => x.Revenue), list.Sum(x => x.Margin),
            distance is > 0 ? Math.Round(costWithDistance / distance.Value, 4) : null, done > 0 ? Math.Round(total / done, 2) : null,
            list.Sum(x => x.Stops), done, list.Sum(x => x.StopsSkipped));
    }

    private static decimal Overlap(DateTime a1, DateTime a2, DateTime b1, DateTime b2)
    {
        var start = a1 > b1 ? a1 : b1;
        var end = a2 < b2 ? a2 : b2;
        return end > start ? (decimal)(end - start).TotalHours : 0;
    }

    private static decimal Convert(decimal value, string fromUnit, string toUnit) =>
        fromUnit == toUnit ? value
        : fromUnit == OdometerUnits.Mi ? Math.Round(value * OdometerUnits.KmPerMile, 1)
        : Math.Round(value / OdometerUnits.KmPerMile, 1);

    private static DateOnly LocalDate(DateTime utc, string? timezone)
    {
        try
        {
            var tz = TimeZoneInfo.FindSystemTimeZoneById(string.IsNullOrWhiteSpace(timezone) ? "America/Santo_Domingo" : timezone);
            return DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utc, tz));
        }
        catch (Exception) { return DateOnly.FromDateTime(utc); }
    }

    private static FuelEntryDto ToDto(FuelEntry f) => new(f.Id, f.VehicleId, f.Vehicle?.Plate ?? "—", f.RouteId, f.Route?.Name,
        f.TeamMemberId, f.TeamMember?.Name, f.FilledAt, f.Quantity, f.Unit, f.TotalCost, f.Odometer, f.ReceiptUrl, f.Notes, f.ExpenseId);

    private static string? Https(string? url)
    {
        var v = Cut(url, 500);
        if (v is null) return null;
        if (!(Uri.TryCreate(v, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps))
            throw new ArgumentException("El recibo debe ser un enlace https.");
        return v;
    }

    private static string? Cut(string? v, int max)
    {
        if (string.IsNullOrWhiteSpace(v)) return null;
        var t = v.Trim();
        return t.Length > max ? t[..max] : t;
    }
}
