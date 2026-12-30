using System.Text.Json;
using Maalca.Application.Common;
using Maalca.Application.Common.DTOs;
using Maalca.Domain.Entities;
using Maalca.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Application.Services;

/// <summary>
/// Ruta amarrada (R1 de Rutas y flota): paradas ligadas por llave a un pedido o a una orden de servicio, la tripulación de
/// la ruta y la prueba de entrega (firma, quien recibe, fotos, serie entregada).
/// </summary>
public partial class RouteService
{
    private const int MaxDeliveryPhotos = 10;

    // Pedidos que se pueden rutear: aceptados y sin entregar. Un pedido pendiente todavía no es una venta.
    private static readonly OrderStatus[] RoutableOrderStatuses = { OrderStatus.Paid, OrderStatus.Preparing, OrderStatus.Ready };

    // ── Lo que falta por rutear ──────────────────────────────────────────────

    public async Task<UnroutedDto> GetUnroutedAsync(Guid affiliateId)
    {
        var routedOrders = _db.RouteStops.Where(s => s.AffiliateId == affiliateId && s.Status == "pending" && s.OrderId != null)
            .Select(s => s.OrderId!.Value);
        // Flota propia: los marcados "route" y los de un cliente del negocio sin envío por transportista ni mesa.
        var orders = await _db.Orders.AsNoTracking()
            .Where(o => o.AffiliateId == affiliateId && RoutableOrderStatuses.Contains(o.Status) && o.CustomerId != null
                && o.TableNumber == null && (o.FulfillmentType == null || o.FulfillmentType == OrderFulfillment.Route)
                && !routedOrders.Contains(o.Id))
            .OrderByDescending(o => o.FulfillmentType == OrderFulfillment.Route).ThenBy(o => o.ScheduledFor).ThenBy(o => o.CreatedAt)
            .Take(200).ToListAsync();

        var routedWork = _db.RouteStops.Where(s => s.AffiliateId == affiliateId && s.Status == "pending" && s.WorkOrderId != null)
            .Select(s => s.WorkOrderId!.Value);
        var work = await _db.WorkOrders.AsNoTracking().Include(w => w.CustomerSite)
            .Where(w => w.AffiliateId == affiliateId && w.CustomerId != null
                && (w.Status == WorkOrderStatuses.Unassigned || w.Status == WorkOrderStatuses.Assigned || w.Status == WorkOrderStatuses.InProgress)
                && !routedWork.Contains(w.Id))
            .OrderBy(w => w.ScheduledFor).ThenBy(w => w.CreatedAt)
            .Take(200).ToListAsync();

        var customerIds = orders.Select(o => o.CustomerId!.Value).Concat(work.Select(w => w.CustomerId!.Value)).Distinct().ToList();
        var customers = await _db.Customers.AsNoTracking().Where(c => c.AffiliateId == affiliateId && customerIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id);

        return new UnroutedDto(
            orders.Where(o => customers.ContainsKey(o.CustomerId!.Value)).Select(o =>
            {
                var c = customers[o.CustomerId!.Value];
                return new UnroutedOrderDto(o.Id, OrderCode(o.Id), c.Id, c.Name, c.Address, o.Total, o.Currency, o.Status.ToString(),
                    o.CreatedAt, o.ScheduledFor, o.FulfillmentType);
            }).ToList(),
            work.Where(w => customers.ContainsKey(w.CustomerId!.Value)).Select(w =>
            {
                var c = customers[w.CustomerId!.Value];
                return new UnroutedWorkOrderDto(w.Id, w.Type, w.Status, w.Title, c.Id, c.Name, w.CustomerSiteId, w.CustomerSite?.Name,
                    w.CustomerSite?.Address ?? c.Address, w.ScheduledFor, w.AssignedTeamMemberId);
            }).ToList());
    }

    // ── Paradas ligadas ──────────────────────────────────────────────────────

    public async Task<RouteDto?> AddStopAsync(Guid affiliateId, Guid routeId, AddRouteStopRequest request, string? actorId)
    {
        if (request.OrderId.HasValue == request.WorkOrderId.HasValue)
            throw new ArgumentException("Indica un pedido o una orden de servicio (uno solo).");
        var route = await LoadRouteAsync(affiliateId, routeId, track: true);
        if (route is null) return null;
        if (route.Status is not ("planned" or "loading" or "in_progress"))
            throw new InvalidOperationException("La ruta ya cerró o se canceló; no admite paradas.");
        if (route.Stops.Count >= 500) throw new ArgumentException("Una ruta no puede pasar de 500 paradas.");

        var stop = new RouteStop { AffiliateId = affiliateId, RouteId = route.Id, SortOrder = route.Stops.Select(s => s.SortOrder).DefaultIfEmpty(0).Max() + 1 };
        if (request.OrderId is { } orderId)
        {
            var order = await _db.Orders.FirstOrDefaultAsync(o => o.Id == orderId && o.AffiliateId == affiliateId)
                ?? throw new ArgumentException("El pedido no existe en este negocio.");
            if (order.Status == OrderStatus.Pending)
                throw new ArgumentException("Acepta el pedido antes de rutearlo.");
            if (!RoutableOrderStatuses.Contains(order.Status))
                throw new ArgumentException("Ese pedido ya se entregó o se canceló.");
            if (order.FulfillmentType is { } ft && ft != OrderFulfillment.Route)
                throw new ArgumentException("Ese pedido va por transportista, no con la flota propia.");
            if (order.CustomerId is not { } customerId || !await _db.Customers.AnyAsync(c => c.Id == customerId && c.AffiliateId == affiliateId))
                throw new ArgumentException("El pedido no tiene un cliente del negocio: enlázalo a un cliente para entregarlo en ruta.");
            if (await _db.RouteStops.AnyAsync(s => s.OrderId == orderId && s.Status == "pending"))
                throw new InvalidOperationException("Ese pedido ya está en otra parada pendiente.");
            order.FulfillmentType ??= OrderFulfillment.Route;
            order.UpdatedAt = DateTime.UtcNow;
            stop.Kind = RouteStopKinds.Delivery;
            stop.OrderId = orderId;
            stop.CustomerId = customerId;
        }
        else
        {
            var workOrderId = request.WorkOrderId!.Value;
            var w = await _db.WorkOrders.FirstOrDefaultAsync(x => x.Id == workOrderId && x.AffiliateId == affiliateId)
                ?? throw new ArgumentException("La orden de servicio no existe en este negocio.");
            if (!WorkOrderStatuses.IsOpen(w.Status)) throw new ArgumentException("Esa orden de servicio ya está cerrada.");
            if (w.CustomerId is not { } customerId) throw new ArgumentException("La orden de servicio no tiene cliente.");
            if (await _db.RouteStops.AnyAsync(s => s.WorkOrderId == workOrderId && s.Status == "pending"))
                throw new InvalidOperationException("Esa orden de servicio ya está en otra parada pendiente.");
            // Sin técnico asignado y un solo técnico en la tripulación: la orden es suya (la ve en Mis órdenes).
            if (w.AssignedTeamMemberId is null)
            {
                var techs = route.Crew.Where(c => c.Role == RouteCrewRoles.Technician).Select(c => c.TeamMemberId).ToList();
                if (techs.Count == 1)
                {
                    w.AssignedTeamMemberId = techs[0];
                    if (w.Status == WorkOrderStatuses.Unassigned) w.Status = WorkOrderStatuses.Assigned;
                    w.UpdatedAt = DateTime.UtcNow;
                    w.UpdatedBy = actorId;
                }
            }
            stop.Kind = RouteStopKinds.Service;
            stop.WorkOrderId = workOrderId;
            stop.CustomerId = customerId;
        }

        _db.RouteStops.Add(stop);
        route.UpdatedAt = DateTime.UtcNow;
        route.UpdatedBy = actorId;
        try { await _db.SaveChangesAsync(); }
        catch (DbUpdateException)
        {
            // Dos despachos a la vez: el índice único de parada pendiente dejó pasar solo una.
            _db.ChangeTracker.Clear();
            throw new InvalidOperationException("Ese pedido u orden ya quedó en otra parada pendiente.");
        }
        return await GetRouteAsync(affiliateId, routeId);
    }

    public async Task<RouteDto?> RemoveStopAsync(Guid affiliateId, Guid routeId, Guid stopId, string? actorId)
    {
        var route = await LoadRouteAsync(affiliateId, routeId, track: true);
        var stop = route?.Stops.FirstOrDefault(s => s.Id == stopId);
        if (route is null || stop is null) return null;
        if (stop.OrderId is null && stop.WorkOrderId is null)
            throw new ArgumentException("Esa parada es de un cliente suelto: quítala editando la lista de la ruta.");
        if (stop.Status != "pending") throw new InvalidOperationException("Esa parada ya se atendió; no se puede quitar.");
        if (route.Status is not ("planned" or "loading" or "in_progress"))
            throw new InvalidOperationException("La ruta ya cerró o se canceló.");
        if (await _db.Deliveries.AnyAsync(d => d.RouteStopId == stop.Id))
            throw new InvalidOperationException("Esa parada ya tiene una entrega registrada.");
        route.Stops.Remove(stop);
        _db.RouteStops.Remove(stop);
        route.UpdatedAt = DateTime.UtcNow;
        route.UpdatedBy = actorId;
        await _db.SaveChangesAsync();
        return await GetRouteAsync(affiliateId, routeId);
    }

    // ── Tripulación ──────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<RouteCrewMemberDto>?> GetCrewAsync(Guid affiliateId, Guid routeId)
    {
        var route = await LoadRouteAsync(affiliateId, routeId, track: false);
        if (route is null) return null;
        var names = await DriverNamesAsync(affiliateId, route.Crew.Select(c => (Guid?)c.TeamMemberId).Append(route.DriverId));
        return CrewDto(route, names);
    }

    public async Task<RouteDto?> SetCrewAsync(Guid affiliateId, Guid routeId, SetRouteCrewRequest request, string? actorId)
    {
        var route = await LoadRouteAsync(affiliateId, routeId, track: true);
        if (route is null) return null;
        if (route.Status is not ("planned" or "loading" or "in_progress"))
            throw new InvalidOperationException("La ruta ya cerró o se canceló.");

        var wanted = (request.Members ?? Array.Empty<RouteCrewInput>())
            .Select(m => new RouteCrewInput(m.TeamMemberId, (m.Role ?? "").Trim().ToLowerInvariant())).ToList();
        if (wanted.Count > 10) throw new ArgumentException("Una ruta lleva hasta 10 personas.");
        if (wanted.Any(m => !RouteCrewRoles.IsValid(m.Role)))
            throw new ArgumentException("Papel inválido (driver, technician o helper).");
        if (wanted.Select(m => m.TeamMemberId).Distinct().Count() != wanted.Count)
            throw new ArgumentException("Una persona va una sola vez en la ruta.");
        if (wanted.Count(m => m.Role == RouteCrewRoles.Driver) > 1)
            throw new ArgumentException("La ruta lleva un solo chofer.");
        var ids = wanted.Select(m => m.TeamMemberId).ToList();
        var active = await _db.TeamMembers.CountAsync(t => t.AffiliateId == affiliateId && t.IsActive && ids.Contains(t.Id));
        if (active != ids.Count) throw new ArgumentException("Alguien de la lista no existe en este negocio o está inactivo.");

        foreach (var gone in route.Crew.Where(c => !ids.Contains(c.TeamMemberId)).ToList())
        {
            route.Crew.Remove(gone);
            _db.RouteCrewMembers.Remove(gone);
        }
        foreach (var m in wanted)
        {
            var row = route.Crew.FirstOrDefault(c => c.TeamMemberId == m.TeamMemberId);
            if (row is null)
            {
                row = new RouteCrewMember { AffiliateId = affiliateId, RouteId = route.Id, TeamMemberId = m.TeamMemberId };
                _db.RouteCrewMembers.Add(row);
            }
            row.Role = m.Role;
        }
        // El chofer de la tripulación es el chofer de la ruta (una sola verdad: DriverId).
        if (wanted.FirstOrDefault(m => m.Role == RouteCrewRoles.Driver) is { } driver) route.DriverId = driver.TeamMemberId;
        else if (route.DriverId is { } current && ids.Count > 0 && !ids.Contains(current))
        {
            // Mandaron la tripulación sin chofer: el chofer actual sigue, como fila "driver".
            _db.RouteCrewMembers.Add(new RouteCrewMember { AffiliateId = affiliateId, RouteId = route.Id, TeamMemberId = current, Role = RouteCrewRoles.Driver });
        }
        route.UpdatedAt = DateTime.UtcNow;
        route.UpdatedBy = actorId;
        await _db.SaveChangesAsync();
        return await GetRouteAsync(affiliateId, routeId);
    }

    private static IReadOnlyList<RouteCrewMemberDto> CrewDto(DeliveryRoute r, Dictionary<Guid, string> names)
    {
        var list = r.Crew.OrderBy(c => c.Role == RouteCrewRoles.Driver ? 0 : c.Role == RouteCrewRoles.Technician ? 1 : 2)
            .Select(c => new RouteCrewMemberDto(c.TeamMemberId, names.GetValueOrDefault(c.TeamMemberId) ?? "—", c.Role)).ToList();
        // Rutas de antes de la tripulación: el chofer sale igual, desde DriverId.
        if (r.DriverId is { } d && list.All(c => c.TeamMemberId != d))
            list.Insert(0, new RouteCrewMemberDto(d, names.GetValueOrDefault(d) ?? "—", RouteCrewRoles.Driver));
        return list;
    }

    // ── Entrega de un pedido ─────────────────────────────────────────────────

    /// <summary>
    /// Entrega en ruta de un pedido. No mueve existencia: el pedido la descontó (y marcó sus series vendidas) al cobrarse.
    /// Las líneas salen del pedido; las unidades con serie del pedido van una por línea con su AssetId y dejan el evento
    /// "delivered" en la bitácora del equipo. Si el pedido es de pagar al recibir, el cobro en la parada usa el mismo cobro
    /// del pedido, que descuenta existencia una sola vez.
    /// </summary>
    private async Task<RegisterDeliveryResultDto> RegisterOrderDeliveryAsync(DeliveryRoute route, RouteStop stop, RegisterDeliveryRequest r,
        DeliveryProof proof, string? key, string? actorId, string? actorName)
    {
        var affiliateId = route.AffiliateId;
        var order = stop.Order ?? await _db.Orders.FirstAsync(o => o.Id == stop.OrderId);
        if (order.Status == OrderStatus.Canceled) throw new InvalidOperationException("El pedido fue cancelado: salta la parada.");
        if (order.Status == OrderStatus.Fulfilled) throw new InvalidOperationException("Ese pedido ya figura como entregado.");
        if (r.Items is { Count: > 0 } || r.Containers is { Count: > 0 } || r.AnaquelId.HasValue)
            throw new ArgumentException("En la entrega de un pedido las líneas salen del pedido: no se agregan productos ni envases.");

        if (r.PaymentAmount is > 0)
        {
            var payAtDoor = order.PaymentMethod == OrderService.PayAtPickupMethod && order.CollectedAt is null;
            if (!payAtDoor) throw new ArgumentException("Este pedido ya está cobrado; no se cobra en la parada.");
            if (_orders is null) throw new InvalidOperationException("El cobro del pedido no está disponible.");
            var method = (r.PaymentMethod ?? "cash").Trim().ToLowerInvariant() switch
            {
                "cash" => "cash",
                "transfer" => "other",
                _ => throw new ArgumentException("Método de pago inválido (cash o transfer)."),
            };
            await _orders.CollectPaymentAsync(affiliateId, order.Id, method, r.PaymentReference);
        }

        var now = DateTime.UtcNow;
        var at = r.DeliveredAt.HasValue ? NormalizeUtc(r.DeliveredAt.Value) : now;
        if (at > now.AddMinutes(5)) throw new ArgumentException("La fecha de la entrega no puede ser futura.");
        var who = actorName ?? actorId;
        var whoMapId = await PickupRequestService.MapIdAsync(_db, affiliateId, actorId);
        var customerId = stop.CustomerId!.Value;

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

        var assets = await _db.Assets.Where(a => a.AffiliateId == affiliateId && a.OrderId == order.Id).OrderBy(a => a.SerialNumber).ToListAsync();
        var pool = assets.GroupBy(a => a.InventoryItemId).ToDictionary(g => g.Key, g => new Queue<Asset>(g));
        foreach (var line in JsonArrayField.Parse<OrderItemDto>(order.ItemsJson))
        {
            Guid? itemId = Guid.TryParse(line.ItemId, out var g) ? g : null;
            var name = Trim(line.Name, 200) ?? "Producto";
            var left = (decimal)line.Qty;
            if (itemId is { } id && pool.TryGetValue(id, out var units))
                while (left >= 1 && units.Count > 0)
                {
                    var unit = units.Dequeue();
                    delivery.Items.Add(new DeliveryItem { ItemId = id, AssetId = unit.Id, Description = Trim($"{name} · {unit.SerialNumber}", 200)!, Quantity = 1, UnitPrice = line.Price });
                    left -= 1;
                }
            if (left > 0) delivery.Items.Add(new DeliveryItem { ItemId = itemId, Description = name, Quantity = left, UnitPrice = line.Price });
        }
        _db.Deliveries.Add(delivery);

        foreach (var unit in assets)
        {
            unit.CustomerId ??= customerId;
            unit.UpdatedAt = now;
            _db.AssetEvents.Add(new AssetEvent
            {
                AffiliateId = affiliateId, AssetId = unit.Id, Type = AssetEventTypes.Delivered, OccurredAt = at,
                CustomerId = unit.CustomerId, CustomerSiteId = unit.CustomerSiteId, DeliveryId = delivery.Id,
                Notes = Trim($"Entregado en ruta {route.Name}{(delivery.ReceivedBy is { } rb ? $"; recibió {rb}" : "")}", 1000),
                CreatedBy = Trim(who, 100),
            });
        }

        var previous = order.Status;
        order.Status = OrderStatus.Fulfilled;
        order.UpdatedAt = now;
        if (order.CustomerId is { } orderCustomer && await _db.Customers.FirstOrDefaultAsync(c => c.Id == orderCustomer) is { } customer)
        {
            // Igual que al marcar entregado en el panel: un pedido entregado cuenta como visita.
            customer.TotalVisits += 1;
            customer.LastVisit = now;
            customer.UpdatedAt = now;
        }
        stop.Status = "visited";
        stop.VisitedAt = at;

        try { await _db.SaveChangesAsync(); }
        catch (DbUpdateException) when (key is not null)
        {
            _db.ChangeTracker.Clear();
            var winner = await FindDeliveryByKeyAsync(affiliateId, key);
            if (winner is null) throw;
            return await DuplicateResultAsync(affiliateId, winner);
        }

        if (_orderNotifications is not null)
        {
            try
            {
                await _db.Entry(order).Reference(o => o.Affiliate).LoadAsync();
                await _orderNotifications.NotifyOrderFulfilledAsync(order);
                if (previous != OrderStatus.Ready) await _orderNotifications.NotifyCustomerPushAsync(order, "ready");
            }
            catch (Exception) { /* El aviso no deshace una entrega ya guardada. */ }
        }

        var balance = await _containers.GetBalanceAsync(affiliateId, customerId);
        return new RegisterDeliveryResultDto(ToDto(delivery, null, null, order.Id), false, balance);
    }

    private static string OrderCode(Guid id) => id.ToString("N")[..8].ToUpperInvariant();

    private static string? Trim(string? v, int max)
    {
        if (string.IsNullOrWhiteSpace(v)) return null;
        var t = v.Trim();
        return t.Length > max ? t[..max] : t;
    }

    /// <summary>Prueba de entrega validada: firma (https) con nombre, y hasta 10 fotos https. Nunca HTML ni otro esquema.</summary>
    private sealed record DeliveryProof(string? SignedByName, string? SignatureUrl, IReadOnlyList<string> Photos)
    {
        public static DeliveryProof Parse(RegisterDeliveryRequest r)
        {
            var signature = Https(r.SignatureUrl, "La firma");
            var photos = (r.Photos ?? Array.Empty<string>()).Select(p => Https(p, "Cada foto")).OfType<string>().ToList();
            if (photos.Count > MaxDeliveryPhotos) throw new ArgumentException($"Hasta {MaxDeliveryPhotos} fotos por entrega.");
            var name = Trim(r.SignedByName, 120);
            if (signature is not null && name is null) throw new ArgumentException("Escribe el nombre de quien firma.");
            return new DeliveryProof(name, signature, photos);
        }

        /// <summary>Hay firma o foto: alcanza para registrar una entrega que es solo constancia (sin productos ni cobro).</summary>
        public bool HasEvidence => SignatureUrl is not null || Photos.Count > 0;

        public void ApplyTo(Delivery d)
        {
            d.SignedByName = SignedByName;
            d.SignatureUrl = SignatureUrl;
            d.PhotosJson = Photos.Count > 0 ? JsonSerializer.Serialize(Photos) : null;
        }

        public static IReadOnlyList<string>? PhotosFrom(string? json) =>
            string.IsNullOrEmpty(json) ? null : JsonSerializer.Deserialize<List<string>>(json);

        private static string? Https(string? url, string what)
        {
            var v = Trim(url, 500);
            if (v is null) return null;
            if (!(Uri.TryCreate(v, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps))
                throw new ArgumentException($"{what} debe ser un enlace https.");
            return v;
        }
    }
}

/// <summary>Cómo sale un pedido. Null = como siempre (recoger, mesa, en el local); "shipping" = por transportista.</summary>
public static class OrderFulfillment
{
    /// <summary>Se entrega con la flota propia, en una parada de ruta.</summary>
    public const string Route = "route";
}
