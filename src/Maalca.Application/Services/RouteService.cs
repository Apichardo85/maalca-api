using Maalca.Application.Inventory;
using Maalca.Application.Common;
using Maalca.Application.Common.DTOs;
using Maalca.Application.Common.Interfaces;
using Maalca.Domain.Entities;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Application.Services;

public partial class RouteService : IRouteService
{
    private static readonly string[] VehicleStatuses = { "disponible", "preparacion", "en_ruta", "entrega", "mantenimiento" };

    private readonly AppDbContext _db;
    private readonly IContainerService _containers;
    private readonly IAuditLogService _audit;

    private readonly IOrderService? _orders;
    private readonly IOrderNotificationService? _orderNotifications;

    public RouteService(AppDbContext db, IContainerService containers, IAuditLogService audit,
        IOrderService? orders = null, IOrderNotificationService? orderNotifications = null)
    {
        _db = db;
        _containers = containers;
        _audit = audit;
        _orders = orders;
        _orderNotifications = orderNotifications;
    }

    // ── Vehículos ────────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<VehicleDto>> GetVehiclesAsync(Guid affiliateId, bool includeInactive)
    {
        var q = _db.Vehicles.AsNoTracking().Where(v => v.AffiliateId == affiliateId);
        if (!includeInactive) q = q.Where(v => v.IsActive);
        var list = await q.OrderBy(v => v.Name).ThenBy(v => v.Plate).ToListAsync();
        var names = await DriverNamesAsync(affiliateId, list.Select(v => v.DriverId));
        return list.Select(v => ToDto(v, names)).ToList();
    }

    public async Task<VehicleDto> CreateVehicleAsync(Guid affiliateId, UpsertVehicleRequest request, string? actorId)
    {
        await ValidateVehicleAsync(affiliateId, request);
        var vehicle = new Vehicle { AffiliateId = affiliateId, CreatedBy = actorId };
        ApplyVehicle(vehicle, request);
        _db.Vehicles.Add(vehicle);
        await _db.SaveChangesAsync();
        return ToDto(vehicle, await DriverNamesAsync(affiliateId, new[] { vehicle.DriverId }));
    }

    public async Task<VehicleDto?> UpdateVehicleAsync(Guid affiliateId, Guid vehicleId, UpsertVehicleRequest request, string? actorId)
    {
        var vehicle = await _db.Vehicles.FirstOrDefaultAsync(v => v.Id == vehicleId && v.AffiliateId == affiliateId);
        if (vehicle is null) return null;
        await ValidateVehicleAsync(affiliateId, request);
        ApplyVehicle(vehicle, request);
        vehicle.UpdatedAt = DateTime.UtcNow;
        vehicle.UpdatedBy = actorId;
        await _db.SaveChangesAsync();
        return ToDto(vehicle, await DriverNamesAsync(affiliateId, new[] { vehicle.DriverId }));
    }

    // ── Rutas fijas (plantillas) ─────────────────────────────────────────────

    public async Task<IReadOnlyList<RouteTemplateDto>> GetTemplatesAsync(Guid affiliateId, bool includeInactive)
    {
        var q = _db.RouteTemplates.AsNoTracking().Include(t => t.Vehicle).Include(t => t.Stops)
            .Where(t => t.AffiliateId == affiliateId);
        if (!includeInactive) q = q.Where(t => t.IsActive);
        var list = await q.OrderBy(t => t.Name).ToListAsync();
        var names = await DriverNamesAsync(affiliateId, list.Select(t => t.DriverId));
        var customerIds = list.SelectMany(t => t.Stops).Select(s => s.CustomerId).Distinct().ToList();
        var customers = await _db.Customers.AsNoTracking()
            .Where(c => c.AffiliateId == affiliateId && customerIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id);
        return list.Select(t => ToDto(t, names, customers)).ToList();
    }

    public async Task<RouteTemplateDto> CreateTemplateAsync(Guid affiliateId, UpsertRouteTemplateRequest request, string? actorId)
    {
        await ValidateTemplateAsync(affiliateId, request);
        var template = new RouteTemplate { AffiliateId = affiliateId, CreatedBy = actorId };
        ApplyTemplate(template, request);
        await ReplaceTemplateStopsAsync(affiliateId, template, request.CustomerIds);
        _db.RouteTemplates.Add(template);
        await _db.SaveChangesAsync();
        return (await LoadTemplateDtoAsync(affiliateId, template.Id))!;
    }

    public async Task<RouteTemplateDto?> UpdateTemplateAsync(Guid affiliateId, Guid templateId, UpsertRouteTemplateRequest request, string? actorId)
    {
        var template = await _db.RouteTemplates.Include(t => t.Stops)
            .FirstOrDefaultAsync(t => t.Id == templateId && t.AffiliateId == affiliateId);
        if (template is null) return null;
        await ValidateTemplateAsync(affiliateId, request);
        ApplyTemplate(template, request);
        if (request.CustomerIds is not null) await ReplaceTemplateStopsAsync(affiliateId, template, request.CustomerIds);
        template.UpdatedAt = DateTime.UtcNow;
        template.UpdatedBy = actorId;
        await _db.SaveChangesAsync();
        return await LoadTemplateDtoAsync(affiliateId, templateId);
    }

    private async Task<RouteTemplateDto?> LoadTemplateDtoAsync(Guid affiliateId, Guid templateId)
    {
        var t = await _db.RouteTemplates.AsNoTracking().Include(x => x.Vehicle).Include(x => x.Stops)
            .FirstOrDefaultAsync(x => x.Id == templateId && x.AffiliateId == affiliateId);
        if (t is null) return null;
        var names = await DriverNamesAsync(affiliateId, new[] { t.DriverId });
        var ids = t.Stops.Select(s => s.CustomerId).ToList();
        var customers = await _db.Customers.AsNoTracking()
            .Where(c => c.AffiliateId == affiliateId && ids.Contains(c.Id)).ToDictionaryAsync(c => c.Id);
        return ToDto(t, names, customers);
    }

    private async Task ValidateTemplateAsync(Guid affiliateId, UpsertRouteTemplateRequest r)
    {
        if (string.IsNullOrWhiteSpace(r.Name) || r.Name.Trim().Length > 100)
            throw new ArgumentException("El nombre de la ruta es obligatorio (máx. 100 caracteres).");
        if (r.Days is not null && r.Days.Any(d => d is < 0 or > 6))
            throw new ArgumentException("Los días deben ir de 0 (domingo) a 6 (sábado).");
        if (r.VehicleId.HasValue)
        {
            var ok = await _db.Vehicles.AnyAsync(v => v.Id == r.VehicleId.Value && v.AffiliateId == affiliateId && v.IsActive);
            if (!ok) throw new ArgumentException("El vehículo no existe en este negocio o está inactivo.");
        }
        await EnsureDriverAsync(affiliateId, r.DriverId);
    }

    private static void ApplyTemplate(RouteTemplate t, UpsertRouteTemplateRequest r)
    {
        t.Name = r.Name.Trim();
        t.VehicleId = r.VehicleId;
        t.DriverId = r.DriverId;
        t.DaysMask = (r.Days ?? Array.Empty<int>()).Distinct().Aggregate(0, (mask, d) => mask | (1 << d));
        t.IsActive = r.IsActive;
        t.Notes = string.IsNullOrWhiteSpace(r.Notes) ? null : r.Notes.Trim();
    }

    private async Task ReplaceTemplateStopsAsync(Guid affiliateId, RouteTemplate template, IReadOnlyList<Guid>? customerIds)
    {
        var wanted = (customerIds ?? Array.Empty<Guid>()).ToList();
        if (wanted.Distinct().Count() != wanted.Count)
            throw new ArgumentException("Un cliente no puede estar dos veces en la misma ruta.");
        if (wanted.Count > 500) throw new ArgumentException("Una ruta no puede pasar de 500 paradas.");
        var found = await _db.Customers.AsNoTracking()
            .Where(c => c.AffiliateId == affiliateId && wanted.Contains(c.Id)).Select(c => c.Id).ToListAsync();
        if (found.Count != wanted.Count) throw new ArgumentException("Algún cliente de la lista no existe en este negocio.");

        foreach (var gone in template.Stops.Where(s => !wanted.Contains(s.CustomerId)).ToList())
        {
            template.Stops.Remove(gone);
            if (_db.Entry(gone).State != EntityState.Detached && _db.Entry(gone).State != EntityState.Added)
                _db.RouteTemplateStops.Remove(gone);
        }
        var tracked = _db.Entry(template).State != EntityState.Detached;
        for (var i = 0; i < wanted.Count; i++)
        {
            var stop = template.Stops.FirstOrDefault(s => s.CustomerId == wanted[i]);
            if (stop is null)
            {
                // DbSet.Add explícito por la misma razón que en ReplaceStopsAsync.
                stop = new RouteTemplateStop { AffiliateId = affiliateId, TemplateId = template.Id, CustomerId = wanted[i] };
                if (tracked) _db.RouteTemplateStops.Add(stop); // EF la agrega también a template.Stops
                else template.Stops.Add(stop);
            }
            stop.SortOrder = i + 1;
        }
    }

    /// <summary>
    /// Crea las rutas del día que faltan a partir de las rutas fijas activas (solo de hoy en adelante, máx. 14 días).
    /// Perezoso e idempotente: se llama al listar rutas. Una ruta cancelada ese día no se vuelve a crear (el índice único
    /// por plantilla+fecha lo impide). Falla abierto: si algo sale mal no bloquea el listado.
    /// </summary>
    private async Task EnsureTemplateRoutesAsync(Guid affiliateId, DateOnly start, DateOnly end)
    {
        try
        {
            var today = DeliveryInvoicing.Today();
            if (start < today) start = today;
            if (end > today.AddDays(14)) end = today.AddDays(14);
            if (start > end) return;

            var templates = await _db.RouteTemplates.AsNoTracking().Include(t => t.Stops)
                .Where(t => t.AffiliateId == affiliateId && t.IsActive && t.DaysMask != 0).ToListAsync();
            templates = templates.Where(t => t.Stops.Count > 0).ToList();
            if (templates.Count == 0) return;

            var ids = templates.Select(t => t.Id).ToList();
            var existing = await _db.DeliveryRoutes.AsNoTracking()
                .Where(r => r.TemplateId != null && ids.Contains(r.TemplateId.Value) && r.RouteDate >= start && r.RouteDate <= end)
                .Select(r => new { r.TemplateId, r.RouteDate }).ToListAsync();
            var have = existing.Select(e => (e.TemplateId!.Value, e.RouteDate)).ToHashSet();

            var vehicleIds = templates.Where(t => t.VehicleId.HasValue).Select(t => t.VehicleId!.Value).Distinct().ToList();
            var vehicleDrivers = vehicleIds.Count == 0
                ? new Dictionary<Guid, Guid?>()
                : await _db.Vehicles.AsNoTracking().Where(v => vehicleIds.Contains(v.Id)).ToDictionaryAsync(v => v.Id, v => v.DriverId);

            var added = false;
            for (var day = start; day <= end; day = day.AddDays(1))
            {
                foreach (var t in templates)
                {
                    if ((t.DaysMask & (1 << (int)day.DayOfWeek)) == 0 || have.Contains((t.Id, day))) continue;
                    var driverId = t.DriverId;
                    if (!driverId.HasValue && t.VehicleId.HasValue) vehicleDrivers.TryGetValue(t.VehicleId.Value, out driverId);
                    var route = new DeliveryRoute
                    {
                        AffiliateId = affiliateId, Name = t.Name, RouteDate = day, VehicleId = t.VehicleId,
                        DriverId = driverId, Notes = t.Notes, TemplateId = t.Id, CreatedBy = "ruta-fija",
                    };
                    foreach (var s in t.Stops.OrderBy(s => s.SortOrder))
                        route.Stops.Add(new RouteStop { AffiliateId = affiliateId, CustomerId = s.CustomerId, SortOrder = s.SortOrder });
                    _db.DeliveryRoutes.Add(route);
                    added = true;
                }
            }
            if (!added) return;

            try { await _db.SaveChangesAsync(); }
            catch (DbUpdateException)
            {
                // Otra petición creó las mismas rutas al mismo tiempo (índice único): no pasa nada.
                foreach (var entry in _db.ChangeTracker.Entries().Where(e => e.State == EntityState.Added).ToList())
                    entry.State = EntityState.Detached;
            }
        }
        catch (Exception)
        {
            // Crear rutas automáticas nunca debe impedir ver las que ya existen.
        }
    }

    // ── Rutas ────────────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<RouteDto>> GetRoutesAsync(Guid affiliateId, DateOnly? from, DateOnly? to, string? status, Guid? restrictDriverId = null)
    {
        // Rutas fijas: antes de listar, se crean las de hoy y mañana (o las del rango pedido) que falten.
        var today = DeliveryInvoicing.Today();
        await EnsureTemplateRoutesAsync(affiliateId, from ?? today, to ?? today.AddDays(1));

        var q = _db.DeliveryRoutes.AsNoTracking().Include(r => r.Vehicle).Include(r => r.Stops)
            .Where(r => r.AffiliateId == affiliateId);
        if (from.HasValue) q = q.Where(r => r.RouteDate >= from.Value);
        if (to.HasValue) q = q.Where(r => r.RouteDate <= to.Value);
        if (!string.IsNullOrWhiteSpace(status)) q = q.Where(r => r.Status == status);
        if (restrictDriverId.HasValue)
        {
            var who = restrictDriverId.Value;
            q = q.Where(r => r.DriverId == who || r.Crew.Any(c => c.TeamMemberId == who));
        }
        var list = await q.OrderByDescending(r => r.RouteDate).ThenBy(r => r.Name).Take(300).ToListAsync();
        var names = await DriverNamesAsync(affiliateId, list.Select(r => r.DriverId));
        // Listado: solo conteos de paradas, sin el detalle (el detalle se pide por ruta).
        return list.Select(r => ToDto(r, names, includeStops: false, customers: null)).ToList();
    }

    public async Task<RouteDto?> GetRouteAsync(Guid affiliateId, Guid routeId, Guid? restrictDriverId = null)
    {
        var route = await LoadRouteAsync(affiliateId, routeId, track: false, restrictDriverId);
        return route is null ? null : await ToFullDtoAsync(affiliateId, route);
    }

    public async Task<RouteDto> CreateRouteAsync(Guid affiliateId, UpsertRouteRequest request, string? actorId)
    {
        var (vehicle, driverId) = await ValidateRouteAsync(affiliateId, request);
        var route = new DeliveryRoute { AffiliateId = affiliateId, CreatedBy = actorId };
        ApplyRoute(route, request, vehicle, driverId);
        await ReplaceStopsAsync(affiliateId, route, request.CustomerIds);
        _db.DeliveryRoutes.Add(route);
        await _db.SaveChangesAsync();
        return (await GetRouteAsync(affiliateId, route.Id))!;
    }

    public async Task<RouteDto?> UpdateRouteAsync(Guid affiliateId, Guid routeId, UpsertRouteRequest request, string? actorId)
    {
        var route = await LoadRouteAsync(affiliateId, routeId, track: true);
        if (route is null) return null;
        if (route.Status is not ("planned" or "loading"))
            throw new InvalidOperationException("La ruta ya salió o está cerrada; no se puede editar.");

        var (vehicle, driverId) = await ValidateRouteAsync(affiliateId, request);
        ApplyRoute(route, request, vehicle, driverId);
        if (request.CustomerIds is not null) await ReplaceStopsAsync(affiliateId, route, request.CustomerIds);
        route.UpdatedAt = DateTime.UtcNow;
        route.UpdatedBy = actorId;
        await _db.SaveChangesAsync();
        return await GetRouteAsync(affiliateId, routeId);
    }

    public async Task<RouteDto?> StartRouteAsync(Guid affiliateId, Guid routeId, StartRouteRequest request, string? actorId, Guid? restrictDriverId = null)
    {
        var route = await LoadRouteAsync(affiliateId, routeId, track: true, restrictDriverId);
        if (route is null) return null;
        if (route.Status is not ("planned" or "loading"))
            throw new InvalidOperationException("Solo una ruta planificada puede salir.");
        if (route.Stops.Count == 0)
            throw new InvalidOperationException("La ruta no tiene paradas.");
        if (request.LoadedFull is < 0 or > 100_000)
            throw new ArgumentException("La cantidad cargada es inválida.");
        if (request.Odometer is < 0 or > 10_000_000)
            throw new ArgumentException("La lectura del odómetro es inválida.");
        if (request.Odometer.HasValue && !route.VehicleId.HasValue)
            throw new ArgumentException("La ruta no tiene vehículo: no lleva odómetro.");

        if (route.VehicleId.HasValue)
        {
            var busy = await _db.DeliveryRoutes.AnyAsync(r => r.AffiliateId == affiliateId && r.Id != route.Id
                && r.VehicleId == route.VehicleId && r.Status == "in_progress");
            if (busy) throw new InvalidOperationException("Ese vehículo ya está en otra ruta en curso.");
            var vehicle = await _db.Vehicles.FirstAsync(v => v.Id == route.VehicleId.Value);
            vehicle.Status = "en_ruta";
            if (request.Odometer is { } odo)
            {
                route.OdometerStart = Math.Round(odo, 1);
                if (vehicle.Odometer is null || odo > vehicle.Odometer) vehicle.Odometer = route.OdometerStart;
            }
        }

        route.Status = "in_progress";
        route.DepartedAt = DateTime.UtcNow;
        route.LoadedFull = request.LoadedFull ?? route.LoadedFull;
        route.UpdatedAt = DateTime.UtcNow;
        route.UpdatedBy = actorId;
        await _db.SaveChangesAsync();
        return await GetRouteAsync(affiliateId, routeId);
    }

    public async Task<RouteDto?> CancelRouteAsync(Guid affiliateId, Guid routeId, string? actorId)
    {
        var route = await LoadRouteAsync(affiliateId, routeId, track: true);
        if (route is null) return null;
        if (route.Status is not ("planned" or "loading"))
            throw new InvalidOperationException("Solo se puede cancelar una ruta que todavía no salió.");
        await ReturnRequestsToPoolAsync(route, includeScheduled: true);
        // Pedidos y órdenes de servicio vuelven a la lista por rutear.
        foreach (var linked in route.Stops.Where(st => st.Status == "pending" && (st.OrderId.HasValue || st.WorkOrderId.HasValue)))
        {
            linked.Status = "skipped";
            linked.Notes = "Ruta cancelada";
        }
        route.Status = "cancelled";
        route.ClosedAt = DateTime.UtcNow;
        route.UpdatedAt = DateTime.UtcNow;
        route.UpdatedBy = actorId;
        await _db.SaveChangesAsync();
        return await GetRouteAsync(affiliateId, routeId);
    }

    public async Task<RouteReconciliationDto?> CloseRouteAsync(Guid affiliateId, Guid routeId, CloseRouteRequest request, string? actorId, Guid? restrictDriverId = null)
    {
        var route = await LoadRouteAsync(affiliateId, routeId, track: true, restrictDriverId);
        if (route is null) return null;
        if (route.Status != "in_progress")
            throw new InvalidOperationException("Solo se puede cerrar una ruta en curso.");

        if (request.Odometer is { } end)
        {
            if (end is < 0 or > 10_000_000) throw new InvalidOperationException("La lectura del odómetro es inválida.");
            if (!route.VehicleId.HasValue) throw new InvalidOperationException("La ruta no tiene vehículo: no lleva odómetro.");
            if (route.OdometerStart is { } start && end < start)
                throw new InvalidOperationException($"El odómetro al cerrar ({end:N1}) no puede ser menor que al salir ({start:N1}).");
            route.OdometerEnd = Math.Round(end, 1);
        }
        var pending = route.Stops.Where(s => s.Status == "pending").ToList();
        if (pending.Count > 0 && !request.MarkPendingAsSkipped)
            throw new InvalidOperationException($"Quedan {pending.Count} paradas sin visitar; márcalas como saltadas para cerrar.");
        foreach (var s in pending) s.Status = "skipped";
        await MarkRequestsSkippedAsync(pending);
        await ReturnRequestsToPoolAsync(route, includeScheduled: false);

        route.Status = "completed";
        route.ClosedAt = DateTime.UtcNow;
        if (!string.IsNullOrWhiteSpace(request.Notes))
            route.Notes = string.IsNullOrWhiteSpace(route.Notes) ? request.Notes.Trim() : $"{route.Notes}\n{request.Notes.Trim()}";
        route.UpdatedAt = DateTime.UtcNow;
        route.UpdatedBy = actorId;
        if (route.VehicleId.HasValue)
        {
            var vehicle = await _db.Vehicles.FirstOrDefaultAsync(v => v.Id == route.VehicleId.Value);
            if (vehicle is not null)
            {
                vehicle.Status = "disponible";
                if (route.OdometerEnd is { } odoEnd && (vehicle.Odometer is null || odoEnd > vehicle.Odometer)) vehicle.Odometer = odoEnd;
            }
        }
        await _db.SaveChangesAsync();
        return await GetReconciliationAsync(affiliateId, routeId);
    }

    public async Task<RouteReconciliationDto?> GetReconciliationAsync(Guid affiliateId, Guid routeId, Guid? restrictDriverId = null)
    {
        var route = await LoadRouteAsync(affiliateId, routeId, track: false, restrictDriverId);
        if (route is null) return null;

        var stopIds = route.Stops.Select(s => s.Id).ToList();
        var deliveries = await _db.Deliveries.AsNoTracking().Include(d => d.Items)
            .Where(d => d.AffiliateId == affiliateId && stopIds.Contains(d.RouteStopId)).ToListAsync();
        var deliveryIds = deliveries.Select(d => d.Id).ToList();

        var moves = await _db.ContainerMovements.AsNoTracking()
            .Where(m => m.AffiliateId == affiliateId && m.DeliveryId != null && deliveryIds.Contains(m.DeliveryId.Value))
            .GroupBy(m => m.Type)
            .Select(g => new { Type = g.Key, Qty = g.Sum(m => m.Quantity) })
            .ToListAsync();
        int Sum(string type) => moves.Where(m => m.Type == type).Sum(m => m.Qty);

        var paymentIds = deliveries.Where(d => d.PaymentId.HasValue).Select(d => d.PaymentId!.Value).ToList();
        var payments = await _db.Payments.AsNoTracking().Where(p => paymentIds.Contains(p.Id)).ToListAsync();

        var delivered = Sum("delivery");
        var dto = new RouteReconciliationDto(
            route.Id, route.Status, route.LoadedFull,
            delivered, Sum("return"), Sum("damaged"),
            route.LoadedFull.HasValue ? route.LoadedFull.Value - delivered : null,
            route.Stops.Count,
            route.Stops.Count(s => s.Status == "visited"),
            route.Stops.Count(s => s.Status == "skipped"),
            route.Stops.Count(s => s.Status == "failed"),
            route.Stops.Count(s => s.Status == "pending"),
            deliveries.Sum(d => d.Items.Sum(i => Math.Round(i.Quantity * i.UnitPrice, 2))),
            payments.Where(p => p.Method == "cash").Sum(p => p.Amount),
            payments.Where(p => p.Method == "transfer").Sum(p => p.Amount));
        return await WithPickupsAsync(dto, route, deliveries);
    }

    // ── Entregas ─────────────────────────────────────────────────────────────

    public async Task<RegisterDeliveryResultDto?> RegisterDeliveryAsync(
        Guid affiliateId, Guid routeId, Guid stopId, RegisterDeliveryRequest r, string? actorId, string? actorName, Guid? restrictDriverId = null)
    {
        var route = await LoadRouteAsync(affiliateId, routeId, track: true, restrictDriverId);
        var stop = route?.Stops.FirstOrDefault(s => s.Id == stopId);
        if (route is null || stop is null) return null;
        var key = string.IsNullOrWhiteSpace(r.IdempotencyKey) ? null : r.IdempotencyKey.Trim();
        if (key is { Length: > 90 }) throw new ArgumentException("La clave de idempotencia es demasiado larga (máx. 90).");
        if (key is not null)
        {
            var existing = await FindDeliveryByKeyAsync(affiliateId, key);
            if (existing is not null) return await DuplicateResultAsync(affiliateId, existing);
        }

        if (route.Status != "in_progress")
            throw new InvalidOperationException("La ruta no está en curso; no se pueden registrar entregas.");
        if (stop.Status != "pending")
            throw new InvalidOperationException("Esa parada ya fue atendida.");
        if (stop.PickupRequestId is not null) return await RegisterPickupAsync(route, stop, r, key, actorId, actorName);
        if (stop.Kind == RouteStopKinds.Service)
            throw new InvalidOperationException("Esta parada es de servicio: se atiende terminando su orden de servicio.");
        var proof = DeliveryProof.Parse(r);
        if (stop.OrderId is not null) return await RegisterOrderDeliveryAsync(route, stop, r, proof, key, actorId, actorName);
        // El check de la base garantiza que toda parada que no es recogida tiene cliente.
        var customerId = stop.CustomerId!.Value;

        var items = (r.Items ?? Array.Empty<DeliveryItemInput>()).ToList();
        var lines = (r.Containers ?? Array.Empty<DeliveryContainerLine>()).ToList();
        foreach (var i in items)
        {
            if (string.IsNullOrWhiteSpace(i.Description) || i.Description.Trim().Length > 200)
                throw new ArgumentException("Cada producto necesita descripción (máx. 200 caracteres).");
            if (i.Quantity <= 0 || i.Quantity > 100_000) throw new ArgumentException("La cantidad de un producto es inválida.");
            if (i.UnitPrice < 0) throw new ArgumentException("El precio no puede ser negativo.");
        }
        foreach (var l in lines)
        {
            if (l.Delivered < 0 || l.Returned < 0 || l.Damaged < 0
                || l.Delivered > 10_000 || l.Returned > 10_000 || l.Damaged > 10_000)
                throw new ArgumentException("Las cantidades de envases son inválidas.");
        }
        lines = lines.Where(l => l.Delivered + l.Returned + l.Damaged > 0).ToList();
        if (lines.GroupBy(l => l.ContainerTypeId).Any(g => g.Count() > 1))
            throw new ArgumentException("Un tipo de envase solo puede aparecer una vez por entrega.");

        decimal? payAmount = r.PaymentAmount.HasValue ? Math.Round(r.PaymentAmount.Value, 2, MidpointRounding.AwayFromZero) : null;
        if (payAmount is <= 0) payAmount = null;
        var payMethod = (r.PaymentMethod ?? "cash").Trim().ToLowerInvariant();
        if (payMethod is not ("cash" or "transfer"))
            throw new ArgumentException("Método de pago inválido (cash o transfer).");

        // Una entrega puede ser solo la constancia (firma, foto o quién recibió): muchos negocios no venden en la puerta.
        if (items.Count == 0 && lines.Count == 0 && payAmount is null && !proof.HasEvidence && string.IsNullOrWhiteSpace(r.ReceivedBy))
            throw new ArgumentException("Registra al menos un producto, un envase, un cobro o la prueba de entrega (firma, foto o quién recibió).");

        if (lines.Count > 0)
        {
            var typeIds = lines.Select(l => l.ContainerTypeId).ToList();
            var valid = await _db.ContainerTypes.CountAsync(t => t.AffiliateId == affiliateId && t.IsActive && typeIds.Contains(t.Id));
            if (valid != typeIds.Count) throw new ArgumentException("Algún tipo de envase no existe o está desactivado.");
        }
        if (r.AnaquelId.HasValue)
        {
            var anaquel = await _db.Anaqueles.AsNoTracking()
                .FirstOrDefaultAsync(a => a.Id == r.AnaquelId.Value && a.AffiliateId == affiliateId)
                ?? throw new ArgumentException("El anaquel no existe en este negocio.");
            if (anaquel.CustomerId != customerId)
                throw new ArgumentException("El anaquel no pertenece al cliente de esta parada.");
        }

        var now = DateTime.UtcNow;
        var at = r.DeliveredAt.HasValue ? NormalizeUtc(r.DeliveredAt.Value) : now;
        if (at > now.AddMinutes(5)) throw new ArgumentException("La fecha de la entrega no puede ser futura.");
        var who = actorName ?? actorId;
        var whoMapId = await PickupRequestService.MapIdAsync(_db, affiliateId, actorId);

        var delivery = new Delivery
        {
            AffiliateId = affiliateId,
            RouteStopId = stop.Id,
            CustomerId = customerId,
            DeliveredAt = at,
            ReceivedBy = string.IsNullOrWhiteSpace(r.ReceivedBy) ? null : r.ReceivedBy.Trim(),
            Notes = string.IsNullOrWhiteSpace(r.Notes) ? null : r.Notes.Trim(),
            RegisteredBy = who,
            RegisteredByMapId = whoMapId,
            IdempotencyKey = key,
        };
        proof.ApplyTo(delivery);
        foreach (var i in items)
            delivery.Items.Add(new DeliveryItem
            {
                ItemId = i.ItemId,
                Description = i.Description.Trim(),
                Quantity = i.Quantity,
                UnitPrice = i.UnitPrice,
            });
        _db.Deliveries.Add(delivery);

        foreach (var l in lines)
        {
            void Add(string type, int qty)
            {
                if (qty <= 0) return;
                _db.ContainerMovements.Add(new ContainerMovement
                {
                    AffiliateId = affiliateId,
                    CustomerId = customerId,
                    ContainerTypeId = l.ContainerTypeId,
                    AnaquelId = r.AnaquelId,
                    DeliveryId = delivery.Id,
                    Type = type,
                    Quantity = qty,
                    OccurredAt = at,
                    RegisteredBy = who,
                });
            }
            Add("delivery", l.Delivered);
            Add("return", l.Returned);
            Add("damaged", l.Damaged);
        }

        Payment? payment = null;
        if (payAmount.HasValue)
        {
            // Cobro en ruta = abono a cuenta (sin factura): el saldo y la antigüedad lo aplican en orden FIFO.
            payment = new Payment
            {
                AffiliateId = affiliateId,
                CustomerId = customerId,
                Amount = payAmount.Value,
                Method = payMethod,
                PaidAt = at,
                Notes = $"Cobro en ruta: {route.Name}",
                RegisteredBy = who,
                IdempotencyKey = key is null ? null : $"{key}:pay",
            };
            _db.Payments.Add(payment);
            delivery.PaymentId = payment.Id;
        }

        // Cliente de contado (0 días de crédito explícitos en su contrato): la entrega se factura en el momento y el cobro
        // se liga a esa factura. Con crédito (o sin dato) las entregas se acumulan y se facturan por ciclo.
        Invoice? invoice = null;
        if (delivery.Items.Count > 0)
        {
            var creditDays = await _db.Customers.AsNoTracking()
                .Where(c => c.Id == customerId).Select(c => c.CreditDays).FirstOrDefaultAsync();
            if (creditDays == 0)
            {
                var invoiceLines = DeliveryInvoicing.BuildLines(delivery.Items);
                var linesTotal = invoiceLines.Sum(l => l.Total);
                var taxSettings = await ReceivablesSettingsService.LoadAsync(_db, affiliateId);
                var (subtotal, taxAmount, invoiceTotal) = DeliveryInvoicing.ApplyTax(linesTotal, taxSettings.TaxMode, taxSettings.TaxRate);
                if (linesTotal > 0)
                {
                    invoice = new Invoice
                    {
                        Id = Guid.NewGuid(),
                        AffiliateId = affiliateId,
                        CustomerId = customerId,
                        InvoiceNumber = DeliveryInvoicing.NewInvoiceNumber(),
                        Subtotal = subtotal,
                        Tax = taxAmount,
                        Total = invoiceTotal,
                        Status = "Pending",
                        IssueDate = at,
                        DueDate = at,
                        Notes = $"Entrega en ruta: {route.Name}",
                        CreatedAt = now,
                        CreatedBy = actorId,
                        Items = invoiceLines,
                    };
                    _db.Invoices.Add(invoice);
                    delivery.InvoiceId = invoice.Id;
                    if (payment is not null)
                    {
                        payment.InvoiceId = invoice.Id;
                        if (payment.Amount >= invoice.Total)
                        {
                            invoice.Status = "Paid";
                            invoice.PaidDate = at;
                        }
                    }
                }
            }
        }

        // Lotes y series bloquean sus filas: la entrega y su descuento de existencia van en una sola transacción.
        await using var stock = await StockLedger.BeginAsync(_db);
        await DecrementStockAsync(affiliateId, delivery, route.Name);

        stop.Status = "visited";
        stop.VisitedAt = at;

        try
        {
            await _db.SaveChangesAsync();
            await stock.CommitAsync();
        }
        catch (DbUpdateException) when (key is not null)
        {
            // Dos reintentos simultáneos con la misma clave: el índice único dejó pasar solo uno → devuelve el ganador.
            // La transacción quedó abortada por el error: se deshace antes de volver a leer.
            if (_db.Database.CurrentTransaction is not null) await _db.Database.RollbackTransactionAsync();
            _db.ChangeTracker.Clear();
            var winner = await FindDeliveryByKeyAsync(affiliateId, key);
            if (winner is null) throw;
            return await DuplicateResultAsync(affiliateId, winner);
        }

        if (invoice is not null)
            await _audit.LogAsync(affiliateId, "invoice.created", "Invoice", invoice.Id,
                $"Factura {invoice.InvoiceNumber} por {invoice.Total:N2}: entrega de contado en ruta {route.Name}", actorId, actorName);

        var balance = await _containers.GetBalanceAsync(affiliateId, customerId);
        return new RegisterDeliveryResultDto(ToDto(delivery, payment?.Amount, invoice?.InvoiceNumber), false, balance);
    }

    /// <summary>
    /// Descuenta del inventario lo que sale en una entrega de ruta. Antes solo los pedidos (online y POS)
    /// movían stock vía OrderService.DecrementStockAsync: una fábrica que reparte en camión vendía casi
    /// todo por acá y el inventario nunca bajaba. Se descuenta al ENTREGAR al cliente (la venta es la
    /// entrega), no al cargar el camión, que es un traslado interno. Los envases retornables se siguen
    /// llevando aparte en ContainerMovements: esto mueve el producto, no el botellón prestado.
    /// Mismo criterio que Retail en OrderService: el catálogo ES el InventoryItem, misma fila y mismo Id.
    /// </summary>
    private async Task DecrementStockAsync(Guid affiliateId, Delivery delivery, string routeName)
    {
        var itemIds = delivery.Items
            .Where(i => i.ItemId.HasValue && i.Quantity > 0)
            .Select(i => i.ItemId!.Value)
            .Distinct()
            .ToList();
        if (itemIds.Count == 0) return;

        var inventoryItems = await _db.InventoryItems
            .Where(inv => inv.AffiliateId == affiliateId && itemIds.Contains(inv.Id))
            .ToListAsync();
        if (inventoryItems.Count == 0) return;

        foreach (var line in delivery.Items)
        {
            if (!line.ItemId.HasValue || line.Quantity <= 0) continue;
            var inv = inventoryItems.FirstOrDefault(i => i.Id == line.ItemId.Value);
            // TrackStock apagado = el dueño no lleva stock de ese item (agua a granel, por ejemplo).
            if (inv is null || !inv.TrackStock) continue;

            await StockLedger.IssueAsync(_db, inv, line.Quantity, StockSource.RouteDelivery(delivery.Id), $"Entrega en ruta: {routeName}");
        }
    }

    public async Task<RouteDto?> SkipStopAsync(Guid affiliateId, Guid routeId, Guid stopId, SkipStopRequest request, string? actorId, Guid? restrictDriverId = null)
    {
        if (request.Status is not ("skipped" or "failed"))
            throw new ArgumentException("Estado inválido (skipped o failed).");
        var route = await LoadRouteAsync(affiliateId, routeId, track: true, restrictDriverId);
        var stop = route?.Stops.FirstOrDefault(s => s.Id == stopId);
        if (route is null || stop is null) return null;
        if (route.Status != "in_progress")
            throw new InvalidOperationException("La ruta no está en curso.");
        if (stop.Status != "pending")
            throw new InvalidOperationException("Esa parada ya fue atendida.");

        stop.Status = request.Status;
        stop.VisitedAt = DateTime.UtcNow;
        stop.Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim();
        await MarkRequestsSkippedAsync(new[] { stop });
        await PickupNotifications.EnqueueNextStopAsync(_db, route, stop.Id);
        route.UpdatedAt = DateTime.UtcNow;
        route.UpdatedBy = actorId;
        await _db.SaveChangesAsync();
        return await GetRouteAsync(affiliateId, routeId);
    }

    // ── Conductor (PWA) ──────────────────────────────────────────────────────

    /// <summary>
    /// Miembro del equipo que inició sesión: primero por llave (UserAffiliateMap.TeamMemberId de su cuenta en este negocio),
    /// y solo si esa cuenta no está enlazada a un miembro, por correo como respaldo (cómo funcionaba antes).
    /// </summary>
    public async Task<Guid?> FindDriverIdAsync(Guid affiliateId, string? supabaseUserId, string? email)
    {
        if (!string.IsNullOrWhiteSpace(supabaseUserId))
        {
            var linked = await _db.UserAffiliateMaps.AsNoTracking()
                .Where(m => m.AffiliateId == affiliateId && m.SupabaseUserId == supabaseUserId && m.TeamMemberId != null)
                .Select(m => m.TeamMemberId)
                .FirstOrDefaultAsync();
            if (linked is { } tmId)
                return await _db.TeamMembers.AsNoTracking().AnyAsync(t => t.Id == tmId && t.AffiliateId == affiliateId && t.IsActive)
                    ? tmId : null;
        }
        return await FindDriverIdByEmailAsync(affiliateId, email);
    }

    public async Task<Guid?> FindDriverIdByEmailAsync(Guid affiliateId, string? email)
    {
        if (string.IsNullOrWhiteSpace(email)) return null;
        var e = email.Trim().ToLowerInvariant();
        var id = await _db.TeamMembers.AsNoTracking()
            .Where(t => t.AffiliateId == affiliateId && t.IsActive && t.Email != null && t.Email.ToLower() == e)
            .Select(t => (Guid?)t.Id).FirstOrDefaultAsync();
        return id;
    }

    public async Task<IReadOnlyList<RouteDto>> GetMyRoutesAsync(Guid affiliateId, Guid driverId, DateOnly? date)
    {
        var day = date ?? DeliveryInvoicing.Today();
        await EnsureTemplateRoutesAsync(affiliateId, day, day);
        var list = await _db.DeliveryRoutes.AsNoTracking().Include(r => r.Vehicle).Include(r => r.Stops)
            .Where(r => r.AffiliateId == affiliateId && (r.DriverId == driverId || r.Crew.Any(c => c.TeamMemberId == driverId)) && r.RouteDate == day
                && (r.Status == "planned" || r.Status == "loading" || r.Status == "in_progress"))
            .OrderBy(r => r.Name).ToListAsync();
        var names = await DriverNamesAsync(affiliateId, list.Select(r => r.DriverId));
        return list.Select(r => ToDto(r, names, includeStops: false, customers: null)).ToList();
    }

    public async Task<DriverSheetDto?> GetDriverSheetAsync(Guid affiliateId, Guid routeId, Guid? restrictDriverId = null)
    {
        var route = await LoadRouteAsync(affiliateId, routeId, track: false, restrictDriverId);
        if (route is null) return null;

        var customerIds = route.Stops.Where(s => s.CustomerId.HasValue).Select(s => s.CustomerId!.Value).Distinct().ToList();
        var customers = await _db.Customers.AsNoTracking()
            .Where(c => c.AffiliateId == affiliateId && customerIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id);

        // Envases en poder de cada cliente.
        var typeNames = await _db.ContainerTypes.AsNoTracking().Where(t => t.AffiliateId == affiliateId)
            .ToDictionaryAsync(t => t.Id, t => t.Name);
        var moves = await _db.ContainerMovements.AsNoTracking()
            .Where(m => m.AffiliateId == affiliateId && customerIds.Contains(m.CustomerId))
            .GroupBy(m => new { m.CustomerId, m.ContainerTypeId })
            .Select(g => new
            {
                g.Key.CustomerId,
                g.Key.ContainerTypeId,
                Delivered = g.Where(m => m.Type == "delivery").Sum(m => m.Quantity),
                Returned = g.Where(m => m.Type == "return").Sum(m => m.Quantity),
                Damaged = g.Where(m => m.Type == "damaged").Sum(m => m.Quantity),
                Adjustments = g.Where(m => m.Type == "adjustment").Sum(m => m.Quantity),
            }).ToListAsync();
        var balanceByCustomer = moves.GroupBy(m => m.CustomerId).ToDictionary(
            g => g.Key,
            g => (IReadOnlyList<ContainerBalanceItemDto>)g.Select(m => new ContainerBalanceItemDto(
                m.ContainerTypeId, typeNames.TryGetValue(m.ContainerTypeId, out var n) ? n : "—",
                m.Delivered, m.Returned, m.Damaged, m.Adjustments,
                m.Delivered - m.Returned - m.Damaged + m.Adjustments)).OrderBy(x => x.ContainerTypeName).ToList());

        var anaquelesByCustomer = (await _db.Anaqueles.AsNoTracking()
                .Where(a => a.AffiliateId == affiliateId && a.CustomerId != null && customerIds.Contains(a.CustomerId.Value)
                    && a.Status != "fuera_servicio")
                .ToListAsync())
            .GroupBy(a => a.CustomerId!.Value)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<DriverAnaquelDto>)g.Select(a => new DriverAnaquelDto(a.Id, a.QrCode, a.Label, a.Location)).ToList());

        // Saldo y facturas abiertas: la misma matemática que el estado de cuenta (BillingCalculator).
        var invoices = await _db.Invoices.AsNoTracking()
            .Where(i => i.AffiliateId == affiliateId && customerIds.Contains(i.CustomerId)).ToListAsync();
        var payments = await _db.Payments.AsNoTracking()
            .Where(p => p.AffiliateId == affiliateId && p.CustomerId != null && customerIds.Contains(p.CustomerId.Value)).ToListAsync();
        var invByCustomer = invoices.GroupBy(i => i.CustomerId).ToDictionary(g => g.Key, g => g.ToList());
        var payByCustomer = payments.GroupBy(p => p.CustomerId!.Value).ToDictionary(g => g.Key, g => g.ToList());
        var asOf = DateTime.UtcNow;

        var contractByCustomer = (await _db.Contracts.AsNoTracking()
                .Where(c => c.AffiliateId == affiliateId && c.IsActive && customerIds.Contains(c.CustomerId))
                .ToListAsync())
            .GroupBy(c => c.CustomerId).ToDictionary(g => g.Key, g => g.OrderByDescending(c => c.StartDate).First());

        // Lista de precios del cliente (Mayorista, Miembro…). Antes solo contaba el precio acordado del contrato y,
        // si no había, el precio público: una lista asignada al cliente no llegaba nunca al camión, así que el dueño
        // tenía que teclear el precio uno por uno en cada contrato. Precedencia: contrato > lista del cliente > público.
        var priceListByCustomer = await ResolveCustomerPricesAsync(affiliateId, customers.Values);

        // Lo ya registrado en cada parada (entregas, envases y cobros), para la hoja impresa.
        var stopIds = route.Stops.Select(s => s.Id).ToList();
        var deliveries = await _db.Deliveries.AsNoTracking().Include(d => d.Items)
            .Where(d => d.AffiliateId == affiliateId && stopIds.Contains(d.RouteStopId)).ToListAsync();
        var deliveryIds = deliveries.Select(d => d.Id).ToList();
        var paymentIds = deliveries.Where(d => d.PaymentId != null).Select(d => d.PaymentId!.Value).ToList();
        var deliveryMoves = new List<(Guid DeliveryId, string Type, int Quantity)>();
        if (deliveryIds.Count > 0)
        {
            var moveRows = await _db.ContainerMovements.AsNoTracking()
                .Where(m => m.AffiliateId == affiliateId && m.DeliveryId != null && deliveryIds.Contains(m.DeliveryId.Value))
                .Select(m => new { DeliveryId = m.DeliveryId!.Value, m.Type, m.Quantity }).ToListAsync();
            deliveryMoves = moveRows.Select(m => (m.DeliveryId, m.Type, m.Quantity)).ToList();
        }
        var paymentsById = paymentIds.Count == 0
            ? new Dictionary<Guid, Payment>()
            : await _db.Payments.AsNoTracking().Where(p => p.AffiliateId == affiliateId && paymentIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id);
        var resultByStop = deliveries.GroupBy(d => d.RouteStopId).ToDictionary(g => g.Key, g =>
        {
            var dIds = g.Select(d => d.Id).ToHashSet();
            var dItems = g.SelectMany(d => d.Items)
                .Select(i => new DeliveryItemDto(i.ItemId, i.Description, i.Quantity, i.UnitPrice, Math.Round(i.Quantity * i.UnitPrice, 2), i.CargoRateId, i.PickupRequestLineId)).ToList();
            var stopMoves = deliveryMoves.Where(m => dIds.Contains(m.DeliveryId)).ToList();
            var stopPays = g.Where(d => d.PaymentId != null && paymentsById.ContainsKey(d.PaymentId.Value))
                .Select(d => paymentsById[d.PaymentId!.Value]).ToList();
            return new StopResultDto(
                dItems, dItems.Sum(i => i.LineTotal),
                stopMoves.Where(m => m.Type == "delivery").Sum(m => m.Quantity),
                stopMoves.Where(m => m.Type == "return").Sum(m => m.Quantity),
                stopMoves.Where(m => m.Type == "damaged").Sum(m => m.Quantity),
                stopPays.Sum(p => p.Amount),
                stopPays.Select(p => p.Method).Distinct().Count() == 1 ? stopPays[0].Method : (stopPays.Count > 1 ? "mixed" : null));
        });

        var pickups = await LoadPickupsAsync(affiliateId, route.Stops);
        var (pickupByStop, cargo) = await DriverPickupsAsync(route, pickups, deliveries);

        var stops = new List<DriverStopDto>();
        foreach (var s in route.Stops.OrderBy(s => s.SortOrder))
        {
            var customerId = s.CustomerId ?? Guid.Empty; // recogida: sin cliente, no encuentra nada en los diccionarios
            customers.TryGetValue(customerId, out var c);
            invByCustomer.TryGetValue(customerId, out var invs);
            payByCustomer.TryGetValue(customerId, out var pays);
            var billing = BillingCalculator.Compute(
                (invs ?? new()).Select(i => new BillingInvoice(i.Id, i.InvoiceNumber, i.Total, i.Status, i.IssueDate, i.DueDate, i.PaidDate, i.CreatedAt)),
                (pays ?? new()).Select(p => new BillingPayment(p.Id, p.InvoiceId, p.Amount, p.PaidAt, p.Method, p.Notes)),
                asOf);
            contractByCustomer.TryGetValue(customerId, out var contract);

            stops.Add(new DriverStopDto(
                StopDto(s, c, pickups),
                balanceByCustomer.TryGetValue(customerId, out var bal) ? bal : Array.Empty<ContainerBalanceItemDto>(),
                anaquelesByCustomer.TryGetValue(customerId, out var an) ? an : Array.Empty<DriverAnaquelDto>(),
                billing.Balance, billing.CreditOnAccount, billing.OpenInvoices.Any(o => o.IsOverdue), billing.OpenInvoices,
                contract?.ContractNumber, contract?.RacksLoaned ?? 0, contract?.BottlesLoaned ?? 0,
                contract?.CreditDays ?? c?.CreditDays,
                MergeAgreedPrices(contract?.AgreedPrices,
                    priceListByCustomer.TryGetValue(customerId, out var listPrices) ? listPrices : null),
                resultByStop.TryGetValue(s.Id, out var result) ? result : null,
                pickupByStop.GetValueOrDefault(s.Id)));
        }

        var types = await GetContainerTypesForSheetAsync(affiliateId);
        return new DriverSheetDto(route.Id, route.Name, route.RouteDate, route.Status, route.Vehicle?.Plate, route.LoadedFull,
            stops, types, DateTime.UtcNow, cargo, await DriverFleetAsync(affiliateId, route));
    }

    private async Task<DriverFleetDto> DriverFleetAsync(Guid affiliateId, DeliveryRoute route)
    {
        var planId = route.Vehicle?.InspectionPlanId;
        var plan = planId.HasValue
            ? await _db.QualityPlans.AsNoTracking().Where(p => p.Id == planId && p.AffiliateId == affiliateId && p.IsActive)
                .Select(p => new { p.Id, p.Name, p.NameEn }).FirstOrDefaultAsync()
            : null;
        var parameters = plan is null
            ? new List<Maalca.Application.Quality.QualityParameterDto>()
            : await _db.QualityParameters.AsNoTracking().Where(x => x.QualityPlanId == plan.Id && x.IsActive).OrderBy(x => x.SortOrder)
                .Select(x => new Maalca.Application.Quality.QualityParameterDto(x.Id, x.Name, x.NameEn, x.Unit, x.Kind, x.Min, x.Max,
                    x.IsRequired, x.SortOrder, x.IsActive)).ToListAsync();
        return new DriverFleetDto(route.VehicleId, route.Vehicle?.OdometerUnit ?? OdometerUnits.Km, route.Vehicle?.Odometer,
            route.OdometerStart, route.OdometerEnd, plan?.Id, plan?.Name, plan?.NameEn, parameters, route.PreDepartureInspectionId);
    }

    /// <summary>
    /// Precio de cada producto para los clientes de la hoja que tienen lista asignada (Customer.PriceListId).
    /// Usa el mismo cálculo que la tienda (PriceListPricing): precio fijo de la lista > descuento general > público.
    /// Sin ningún cliente con lista no toca la base.
    /// </summary>
    private async Task<Dictionary<Guid, Dictionary<Guid, decimal>>> ResolveCustomerPricesAsync(
        Guid affiliateId, IEnumerable<Customer> customers)
    {
        var result = new Dictionary<Guid, Dictionary<Guid, decimal>>();
        var withList = customers.Where(c => c.PriceListId.HasValue).ToList();
        if (withList.Count == 0) return result;

        var publicPrices = new Dictionary<Guid, decimal>();
        foreach (var row in await _db.InventoryItems.AsNoTracking()
                     .Where(i => i.AffiliateId == affiliateId)
                     .Select(i => new { i.Id, Price = i.UnitPrice }).ToListAsync())
            publicPrices[row.Id] = row.Price;
        foreach (var row in await _db.Products.AsNoTracking()
                     .Where(pr => pr.AffiliateId == affiliateId)
                     .Select(pr => new { pr.Id, pr.Price }).ToListAsync())
            publicPrices.TryAdd(row.Id, row.Price);
        if (publicPrices.Count == 0) return result;

        var contexts = new Dictionary<Guid, PriceListContext?>();
        foreach (var listId in withList.Select(c => c.PriceListId!.Value).Distinct())
            contexts[listId] = await PriceListPricing.LoadAsync(_db, affiliateId, listId);

        foreach (var c in withList)
        {
            // Lista borrada o apagada: el cliente vuelve al precio público, no se inventa nada.
            if (!contexts.TryGetValue(c.PriceListId!.Value, out var ctx) || ctx is null) continue;
            result[c.Id] = publicPrices.ToDictionary(kv => kv.Key, kv => PriceListPricing.Resolve(kv.Key, kv.Value, ctx));
        }
        return result;
    }

    /// <summary>
    /// Los precios que el camión debe cobrar a un cliente: la lista como base y encima lo pactado en su contrato,
    /// que siempre manda. Devuelve el mismo formato que ya leía la app del conductor ([{itemId, price}]).
    /// </summary>
    private static System.Text.Json.JsonElement? MergeAgreedPrices(string? contractJson, Dictionary<Guid, decimal>? listPrices)
    {
        var merged = listPrices is null
            ? new Dictionary<Guid, decimal>()
            : new Dictionary<Guid, decimal>(listPrices);

        if (!string.IsNullOrWhiteSpace(contractJson))
        {
            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(contractJson!);
                if (doc.RootElement.ValueKind == System.Text.Json.JsonValueKind.Array)
                    foreach (var entry in doc.RootElement.EnumerateArray())
                    {
                        if (!entry.TryGetProperty("itemId", out var idProp) || !entry.TryGetProperty("price", out var priceProp)) continue;
                        if (!Guid.TryParse(idProp.GetString(), out var itemId)) continue;
                        if (priceProp.ValueKind != System.Text.Json.JsonValueKind.Number) continue;
                        merged[itemId] = priceProp.GetDecimal();
                    }
            }
            catch (System.Text.Json.JsonException)
            {
                // Contrato con JSON corrupto: se ignora el pactado y queda la lista. Nunca tumba la hoja de ruta.
            }
        }

        if (merged.Count == 0) return null;
        var payload = merged.Select(kv => new { itemId = kv.Key.ToString(), price = kv.Value }).ToList();
        using var built = System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(payload));
        return built.RootElement.Clone();
    }

    private async Task<IReadOnlyList<ContainerTypeDto>> GetContainerTypesForSheetAsync(Guid affiliateId) =>
        await _containers.GetTypesAsync(affiliateId, includeInactive: false);

    // ── helpers ──────────────────────────────────────────────────────────────

    private Task<DeliveryRoute?> LoadRouteAsync(Guid affiliateId, Guid routeId, bool track, Guid? restrictDriverId = null)
    {
        var q = _db.DeliveryRoutes.Include(r => r.Vehicle)
            .Include(r => r.Stops).ThenInclude(s => s.WorkOrder).ThenInclude(w => w!.CustomerSite)
            .Include(r => r.Stops).ThenInclude(s => s.Order)
            .Include(r => r.Crew)
            .AsSplitQuery();
        if (restrictDriverId.HasValue)
        {
            var who = restrictDriverId.Value;
            q = q.Where(r => r.DriverId == who || r.Crew.Any(c => c.TeamMemberId == who));
        }
        if (!track) q = q.AsNoTracking();
        return q.FirstOrDefaultAsync(r => r.Id == routeId && r.AffiliateId == affiliateId);
    }

    private Task<Delivery?> FindDeliveryByKeyAsync(Guid affiliateId, string key) =>
        _db.Deliveries.AsNoTracking().Include(d => d.Items)
            .FirstOrDefaultAsync(d => d.AffiliateId == affiliateId && d.IdempotencyKey == key);

    private async Task<RegisterDeliveryResultDto> DuplicateResultAsync(Guid affiliateId, Delivery existing)
    {
        decimal? paid = null;
        if (existing.PaymentId.HasValue)
            paid = await _db.Payments.AsNoTracking().Where(p => p.Id == existing.PaymentId.Value).Select(p => (decimal?)p.Amount).FirstOrDefaultAsync();
        string? invoiceNumber = null;
        if (existing.InvoiceId.HasValue)
            invoiceNumber = await _db.Invoices.AsNoTracking().Where(i => i.Id == existing.InvoiceId.Value).Select(i => i.InvoiceNumber).FirstOrDefaultAsync();
        if (existing.CustomerId is not { } customerId)
            return new RegisterDeliveryResultDto(ToDto(existing, paid), true, null, await PickupResultAsync(existing));
        var balance = await _containers.GetBalanceAsync(affiliateId, customerId);
        return new RegisterDeliveryResultDto(ToDto(existing, paid, invoiceNumber), true, balance);
    }

    private async Task<Dictionary<Guid, string>> DriverNamesAsync(Guid affiliateId, IEnumerable<Guid?> ids)
    {
        var wanted = ids.Where(i => i.HasValue).Select(i => i!.Value).Distinct().ToList();
        if (wanted.Count == 0) return new();
        return await _db.TeamMembers.AsNoTracking()
            .Where(t => t.AffiliateId == affiliateId && wanted.Contains(t.Id))
            .ToDictionaryAsync(t => t.Id, t => t.Name);
    }

    private async Task EnsureDriverAsync(Guid affiliateId, Guid? driverId)
    {
        if (!driverId.HasValue) return;
        var ok = await _db.TeamMembers.AnyAsync(t => t.Id == driverId.Value && t.AffiliateId == affiliateId && t.IsActive);
        if (!ok) throw new ArgumentException("El conductor no existe en este negocio o está inactivo.");
    }

    private async Task ValidateVehicleAsync(Guid affiliateId, UpsertVehicleRequest r)
    {
        if (string.IsNullOrWhiteSpace(r.Plate) || r.Plate.Trim().Length > 20)
            throw new ArgumentException("La placa es obligatoria (máx. 20 caracteres).");
        if (r.Name is { Length: > 100 }) throw new ArgumentException("El nombre no puede pasar de 100 caracteres.");
        if (r.CapacityContainers is < 0 or > 100_000) throw new ArgumentException("Capacidad fuera de rango.");
        if (r.Status is not null && !VehicleStatuses.Contains(r.Status)) throw new ArgumentException("Estado de vehículo inválido.");
        if (r.OdometerUnit is not null && !OdometerUnits.IsValid(r.OdometerUnit)) throw new ArgumentException("Unidad del odómetro inválida (km o mi).");
        if (r.Odometer is < 0 or > 10_000_000) throw new ArgumentException("La lectura del odómetro es inválida.");
        if (r.CostPerDistance is < 0 or > 10_000) throw new ArgumentException("El costo por distancia está fuera de rango.");
        if (r.InspectionPlanId is { } plan && !await _db.QualityPlans.AnyAsync(p => p.Id == plan && p.AffiliateId == affiliateId && p.IsActive))
            throw new ArgumentException("El plan de inspección no existe o está inactivo.");
        await EnsureDriverAsync(affiliateId, r.DriverId);
    }

    private static void ApplyVehicle(Vehicle v, UpsertVehicleRequest r)
    {
        v.Plate = r.Plate.Trim().ToUpperInvariant();
        v.Name = string.IsNullOrWhiteSpace(r.Name) ? null : r.Name.Trim();
        v.CapacityContainers = r.CapacityContainers;
        v.DriverId = r.DriverId;
        v.Status = r.Status ?? v.Status;
        v.IsActive = r.IsActive;
        v.Notes = string.IsNullOrWhiteSpace(r.Notes) ? null : r.Notes.Trim();
        v.OdometerUnit = r.OdometerUnit ?? v.OdometerUnit;
        if (r.Odometer.HasValue) v.Odometer = Math.Round(r.Odometer.Value, 1);
        v.CostPerDistance = r.CostPerDistance is { } c ? Math.Round(c, 4) : null;
        v.InspectionPlanId = r.InspectionPlanId;
    }

    /// <summary>Valida el request y devuelve el vehículo y el conductor efectivo (el del request o, si falta, el del vehículo).</summary>
    private async Task<(Vehicle? vehicle, Guid? driverId)> ValidateRouteAsync(Guid affiliateId, UpsertRouteRequest r)
    {
        if (string.IsNullOrWhiteSpace(r.Name) || r.Name.Trim().Length > 100)
            throw new ArgumentException("El nombre de la ruta es obligatorio (máx. 100 caracteres).");
        Vehicle? vehicle = null;
        if (r.VehicleId.HasValue)
        {
            vehicle = await _db.Vehicles.AsNoTracking().FirstOrDefaultAsync(v => v.Id == r.VehicleId.Value && v.AffiliateId == affiliateId)
                ?? throw new ArgumentException("El vehículo no existe en este negocio.");
            if (!vehicle.IsActive || vehicle.Status == "mantenimiento")
                throw new ArgumentException("El vehículo está inactivo o en mantenimiento.");
        }
        var driverId = r.DriverId ?? vehicle?.DriverId;
        await EnsureDriverAsync(affiliateId, driverId);
        return (vehicle, driverId);
    }

    private static void ApplyRoute(DeliveryRoute route, UpsertRouteRequest r, Vehicle? vehicle, Guid? driverId)
    {
        route.Name = r.Name.Trim();
        route.RouteDate = r.RouteDate;
        route.VehicleId = vehicle?.Id;
        route.DriverId = driverId;
        route.Notes = string.IsNullOrWhiteSpace(r.Notes) ? null : r.Notes.Trim();
    }

    /// <summary>Deja las paradas de entrega igual a la lista (y su orden): quita las que sobran, agrega las nuevas,
    /// reordena. No toca las recogidas, que no se identifican por cliente.</summary>
    private async Task ReplaceStopsAsync(Guid affiliateId, DeliveryRoute route, IReadOnlyList<Guid>? customerIds)
    {
        var wanted = (customerIds ?? Array.Empty<Guid>()).ToList();
        if (wanted.Distinct().Count() != wanted.Count)
            throw new ArgumentException("Un cliente no puede estar dos veces en la misma ruta.");
        if (wanted.Count > 500) throw new ArgumentException("Una ruta no puede pasar de 500 paradas.");

        var found = await _db.Customers.AsNoTracking()
            .Where(c => c.AffiliateId == affiliateId && wanted.Contains(c.Id)).Select(c => c.Id).ToListAsync();
        if (found.Count != wanted.Count) throw new ArgumentException("Algún cliente de la lista no existe en este negocio.");

        // Solo las paradas de cliente suelto: las de pedido y las de servicio se agregan y quitan una por una.
        static bool Plain(RouteStop s) => s.Kind == RouteStopKinds.Delivery && s.OrderId is null;
        foreach (var gone in route.Stops.Where(s => Plain(s) && s.CustomerId is Guid c && !wanted.Contains(c)).ToList())
        {
            route.Stops.Remove(gone);
            if (_db.Entry(gone).State != EntityState.Detached && _db.Entry(gone).State != EntityState.Added)
                _db.RouteStops.Remove(gone);
        }
        var tracked = _db.Entry(route).State != EntityState.Detached;
        for (var i = 0; i < wanted.Count; i++)
        {
            var stop = route.Stops.FirstOrDefault(s => Plain(s) && s.CustomerId == wanted[i]);
            if (stop is null)
            {
                // DbSet.Add explícito: el Id viene asignado por BaseEntity y, en una ruta que ya existe, EF tomaría la
                // parada nueva por una existente (UPDATE de 0 filas → DbUpdateConcurrencyException).
                stop = new RouteStop { AffiliateId = affiliateId, RouteId = route.Id, CustomerId = wanted[i] };
                if (tracked) _db.RouteStops.Add(stop); // EF la agrega también a route.Stops
                else route.Stops.Add(stop);
            }
            stop.SortOrder = i + 1;
        }
        // Pedidos, servicios y recogidas van después de los clientes: sin esto, agregar clientes les repetiría el número de orden.
        var next = wanted.Count;
        foreach (var linked in route.Stops.Where(s => !Plain(s)).OrderBy(s => s.SortOrder)) linked.SortOrder = ++next;
    }

    private static DateTime NormalizeUtc(DateTime d) =>
        d.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(d, DateTimeKind.Utc) : d.ToUniversalTime();

    private async Task<RouteDto> ToFullDtoAsync(Guid affiliateId, DeliveryRoute route)
    {
        var names = await DriverNamesAsync(affiliateId, route.Crew.Select(c => (Guid?)c.TeamMemberId).Append(route.DriverId));
        var ids = route.Stops.Where(s => s.CustomerId.HasValue).Select(s => s.CustomerId!.Value).ToList();
        var customers = await _db.Customers.AsNoTracking().Where(c => c.AffiliateId == affiliateId && ids.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id);
        return ToDto(route, names, includeStops: true, customers, await LoadPickupsAsync(affiliateId, route.Stops));
    }

    private static RouteDto ToDto(DeliveryRoute r, Dictionary<Guid, string> driverNames, bool includeStops, Dictionary<Guid, Customer>? customers, PickupContext? pickups = null)
    {
        var stops = includeStops
            ? r.Stops.OrderBy(s => s.SortOrder).Select(s =>
            {
                customers!.TryGetValue(s.CustomerId ?? Guid.Empty, out var c);
                return StopDto(s, c, pickups ?? PickupContext.Empty);
            }).ToList()
            : new List<RouteStopDto>();
        return new RouteDto(
            r.Id, r.Name, r.RouteDate, r.VehicleId, r.Vehicle?.Plate,
            r.DriverId, r.DriverId.HasValue && driverNames.TryGetValue(r.DriverId.Value, out var dn) ? dn : null,
            r.Status, r.LoadedFull, r.DepartedAt, r.ClosedAt, r.Notes,
            r.Stops.Count, r.Stops.Count(s => s.Status != "pending"), stops,
            includeStops ? CrewDto(r, driverNames) : null,
            r.OdometerStart, r.OdometerEnd, r.Vehicle?.OdometerUnit, r.Vehicle?.InspectionPlanId, r.PreDepartureInspectionId);
    }

    private static RouteTemplateDto ToDto(RouteTemplate t, Dictionary<Guid, string> driverNames, Dictionary<Guid, Customer> customers) =>
        new(t.Id, t.Name, t.VehicleId, t.Vehicle?.Plate, t.DriverId,
            t.DriverId.HasValue && driverNames.TryGetValue(t.DriverId.Value, out var dn) ? dn : null,
            Enumerable.Range(0, 7).Where(i => (t.DaysMask & (1 << i)) != 0).ToList(),
            t.IsActive, t.Notes, t.Stops.Count,
            t.Stops.OrderBy(s => s.SortOrder).Select(s =>
            {
                customers.TryGetValue(s.CustomerId, out var c);
                return new RouteTemplateStopDto(s.CustomerId, c?.Name ?? "—", c?.Address, s.SortOrder);
            }).ToList());

    private static VehicleDto ToDto(Vehicle v, Dictionary<Guid, string> driverNames) =>
        new(v.Id, v.Plate, v.Name, v.CapacityContainers, v.DriverId,
            v.DriverId.HasValue && driverNames.TryGetValue(v.DriverId.Value, out var dn) ? dn : null,
            v.Status, v.IsActive, v.Notes, v.OdometerUnit, v.Odometer, v.CostPerDistance, v.InspectionPlanId);

    private static DeliveryDto ToDto(Delivery d, decimal? paymentAmount, string? invoiceNumber = null, Guid? orderId = null)
    {
        var items = d.Items.Select(i => new DeliveryItemDto(i.ItemId, i.Description, i.Quantity, i.UnitPrice, Math.Round(i.Quantity * i.UnitPrice, 2), i.CargoRateId, i.PickupRequestLineId, i.AssetId)).ToList();
        return new DeliveryDto(d.Id, d.RouteStopId, d.CustomerId, d.DeliveredAt, items, items.Sum(i => i.LineTotal),
            d.PaymentId, paymentAmount, d.ReceivedBy, d.Notes, d.InvoiceId, invoiceNumber,
            d.SignedByName, d.SignatureUrl, DeliveryProof.PhotosFrom(d.PhotosJson), orderId);
    }
}
