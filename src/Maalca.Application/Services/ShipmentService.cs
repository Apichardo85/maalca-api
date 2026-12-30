using Maalca.Application.Common.Interfaces;
using Maalca.Domain.Entities;
using Maalca.Domain.Enums;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Application.Services;

public record CarrierDto(Guid Id, string Name, string? TrackingUrlTemplate, string? Phone, bool IsActive);
/// <summary>TrackingUrlTemplate: https con {guia} donde va el número, ej. https://ejemplo.com/rastreo?guia={guia}.</summary>
public record UpsertCarrierRequest(string Name, string? TrackingUrlTemplate = null, string? Phone = null, bool IsActive = true);
public record ShipmentDto(Guid Id, Guid OrderId, string OrderCode, Guid CarrierId, string CarrierName, string TrackingNumber, string? TrackingUrl,
    decimal? Cost, string Status, DateTime ShippedAt, DateTime? DeliveredAt, string? Notes, string? CustomerName);
public record CreateShipmentRequest(Guid CarrierId, string TrackingNumber, decimal? Cost = null, string? Notes = null);
/// <summary>Status "delivered" o "returned" (o volver a "shipped" si se marcó por error). Lo que no viene, queda igual.</summary>
public record UpdateShipmentRequest(string? Status = null, string? TrackingNumber = null, decimal? Cost = null, string? Notes = null);

/// <summary>
/// Envíos por transportista (R4 de Rutas y flota). Manual: el despacho elige el transportista del negocio y escribe la
/// guía. El pedido sigue llevando el último transportista, guía y fecha (lo que ya leen la página de seguimiento, el
/// panel y los avisos), así que lo de antes sigue funcionando; el detalle por paquete vive en Shipment.
/// </summary>
public class ShipmentService(AppDbContext db, IOrderNotificationService? notifications = null)
{
    private static readonly OrderStatus[] Shippable = { OrderStatus.Paid, OrderStatus.Preparing, OrderStatus.Ready, OrderStatus.Fulfilled };

    // ── Transportistas ───────────────────────────────────────────────────────

    public async Task<IReadOnlyList<CarrierDto>> ListCarriersAsync(Guid affiliateId, bool includeInactive) =>
        await db.Carriers.AsNoTracking().Where(c => c.AffiliateId == affiliateId && (includeInactive || c.IsActive))
            .OrderBy(c => c.Name).Select(c => new CarrierDto(c.Id, c.Name, c.TrackingUrlTemplate, c.Phone, c.IsActive)).ToListAsync();

    public async Task<CarrierDto> CreateCarrierAsync(Guid affiliateId, UpsertCarrierRequest r, string? actor)
    {
        var (name, template, phone) = Validate(r);
        if (await db.Carriers.AnyAsync(c => c.AffiliateId == affiliateId && c.Name.ToLower() == name.ToLower()))
            throw new ArgumentException("Ya existe un transportista con ese nombre.");
        var c = new Carrier { AffiliateId = affiliateId, Name = name, TrackingUrlTemplate = template, Phone = phone, IsActive = r.IsActive, CreatedBy = actor };
        db.Carriers.Add(c);
        await db.SaveChangesAsync();
        return new CarrierDto(c.Id, c.Name, c.TrackingUrlTemplate, c.Phone, c.IsActive);
    }

    public async Task<CarrierDto?> UpdateCarrierAsync(Guid affiliateId, Guid carrierId, UpsertCarrierRequest r, string? actor)
    {
        var (name, template, phone) = Validate(r);
        var c = await db.Carriers.FirstOrDefaultAsync(x => x.Id == carrierId && x.AffiliateId == affiliateId);
        if (c is null) return null;
        if (await db.Carriers.AnyAsync(x => x.AffiliateId == affiliateId && x.Id != carrierId && x.Name.ToLower() == name.ToLower()))
            throw new ArgumentException("Ya existe un transportista con ese nombre.");
        c.Name = name;
        c.TrackingUrlTemplate = template;
        c.Phone = phone;
        c.IsActive = r.IsActive;
        c.UpdatedAt = DateTime.UtcNow;
        c.UpdatedBy = actor;
        await db.SaveChangesAsync();
        return new CarrierDto(c.Id, c.Name, c.TrackingUrlTemplate, c.Phone, c.IsActive);
    }

    // ── Envíos ───────────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<ShipmentDto>> ListAsync(Guid affiliateId, Guid? orderId, string? status, DateOnly? from, DateOnly? to)
    {
        var q = db.Shipments.AsNoTracking().Include(s => s.Carrier).Include(s => s.Order).Where(s => s.AffiliateId == affiliateId);
        if (orderId.HasValue) q = q.Where(s => s.OrderId == orderId);
        if (!string.IsNullOrWhiteSpace(status)) q = q.Where(s => s.Status == status);
        if (from is { } f) q = q.Where(s => s.ShippedAt >= f.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        if (to is { } t) q = q.Where(s => s.ShippedAt < t.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        var list = await q.OrderByDescending(s => s.ShippedAt).Take(500).ToListAsync();
        return list.Select(Dto).ToList();
    }

    /// <summary>
    /// Despacha un pedido (o un paquete más del pedido). Primer despacho: el pedido queda entregado al transportista
    /// (Fulfilled), cuenta la visita del cliente y salen los avisos de "va en camino", igual que el despacho de siempre.
    /// </summary>
    public async Task<ShipmentDto?> CreateAsync(Guid affiliateId, Guid orderId, CreateShipmentRequest r, string? actor)
    {
        var order = await db.Orders.Include(o => o.Affiliate).FirstOrDefaultAsync(o => o.Id == orderId && o.AffiliateId == affiliateId);
        if (order is null) return null;
        if (!Shippable.Contains(order.Status)) throw new ArgumentException("Solo se despachan pedidos aceptados que no se cancelaron.");
        if (order.FulfillmentType == OrderFulfillment.Route)
            throw new ArgumentException("Ese pedido va con la flota propia, no por transportista.");
        if (await db.RouteStops.AnyAsync(s => s.OrderId == orderId && s.Status == "pending"))
            throw new ArgumentException("Ese pedido está en una parada de ruta pendiente: quítalo de la ruta primero.");
        var carrier = await db.Carriers.FirstOrDefaultAsync(c => c.Id == r.CarrierId && c.AffiliateId == affiliateId && c.IsActive)
            ?? throw new ArgumentException("El transportista no existe en este negocio o está inactivo.");
        var number = Number(r.TrackingNumber);
        if (r.Cost is < 0 or > 1_000_000) throw new ArgumentException("El costo del envío es inválido.");

        var now = DateTime.UtcNow;
        var shipment = new Shipment
        {
            AffiliateId = affiliateId, OrderId = orderId, CarrierId = carrier.Id, TrackingNumber = number,
            Cost = r.Cost is { } c ? Math.Round(c, 2) : null, Notes = Cut(r.Notes, 500), ShippedAt = now, CreatedBy = Cut(actor, 100),
        };
        db.Shipments.Add(shipment);

        var firstTime = order.ShippedAt is null;
        var previous = order.Status;
        order.FulfillmentType ??= OrderService.ShippingFulfillment;
        // El pedido guarda solo el código de la lista fija; el transportista propio se lee por Shipment → Carrier.
        order.ShippingCarrier = "other";
        order.TrackingNumber = number;
        order.ShippedAt ??= now;
        order.Status = OrderStatus.Fulfilled;
        order.UpdatedAt = now;
        if (previous != OrderStatus.Fulfilled && order.CustomerId is { } customerId
            && await db.Customers.FirstOrDefaultAsync(x => x.Id == customerId) is { } customer)
        {
            customer.TotalVisits += 1;
            customer.LastVisit = now;
            customer.UpdatedAt = now;
        }
        await db.SaveChangesAsync();

        if (firstTime && notifications is not null)
        {
            try
            {
                await notifications.NotifyOrderShippedAsync(order);
                await notifications.NotifyCustomerPushAsync(order, "shipped");
            }
            catch (Exception) { /* El aviso no deshace un despacho guardado. */ }
        }
        shipment.Carrier = carrier;
        shipment.Order = order;
        return Dto(shipment);
    }

    public async Task<ShipmentDto?> UpdateAsync(Guid affiliateId, Guid shipmentId, UpdateShipmentRequest r, string? actor)
    {
        var s = await db.Shipments.Include(x => x.Carrier).Include(x => x.Order).FirstOrDefaultAsync(x => x.Id == shipmentId && x.AffiliateId == affiliateId);
        if (s is null) return null;
        if (r.Status is { } status)
        {
            status = status.Trim().ToLowerInvariant();
            if (!ShipmentStatuses.IsValid(status)) throw new ArgumentException("Estado inválido (shipped, delivered o returned).");
            s.Status = status;
            s.DeliveredAt = status == ShipmentStatuses.Delivered ? s.DeliveredAt ?? DateTime.UtcNow : null;
        }
        if (r.TrackingNumber is not null)
        {
            s.TrackingNumber = Number(r.TrackingNumber);
            // El pedido muestra la guía del último paquete despachado.
            var latest = await db.Shipments.Where(x => x.OrderId == s.OrderId).OrderByDescending(x => x.ShippedAt).Select(x => x.Id).FirstAsync();
            if (latest == s.Id && s.Order is not null) s.Order.TrackingNumber = s.TrackingNumber;
        }
        if (r.Cost is { } cost)
        {
            if (cost is < 0 or > 1_000_000) throw new ArgumentException("El costo del envío es inválido.");
            s.Cost = Math.Round(cost, 2);
        }
        if (r.Notes is not null) s.Notes = Cut(r.Notes, 500);
        s.UpdatedAt = DateTime.UtcNow;
        s.UpdatedBy = Cut(actor, 100);
        await db.SaveChangesAsync();
        return Dto(s);
    }

    /// <summary>Enlace de rastreo del último paquete de un pedido con transportista del negocio, o null.</summary>
    public static async Task<(string? Url, string? Status, DateTime? DeliveredAt, string? CarrierName)> LatestForOrderAsync(AppDbContext db, Guid orderId)
    {
        var s = await db.Shipments.AsNoTracking().Include(x => x.Carrier).Where(x => x.OrderId == orderId)
            .OrderByDescending(x => x.ShippedAt).FirstOrDefaultAsync();
        return s is null ? (null, null, null, null)
            : (BuildUrl(s.Carrier?.TrackingUrlTemplate, s.TrackingNumber), s.Status, s.DeliveredAt, s.Carrier?.Name);
    }

    /// <summary>Nombre del transportista del último envío de cada pedido, por la llave Shipment.OrderId → Carrier.</summary>
    public static async Task<Dictionary<Guid, string>> CarrierNamesAsync(AppDbContext db, IReadOnlyCollection<Guid> orderIds)
    {
        if (orderIds.Count == 0) return new Dictionary<Guid, string>();
        var rows = await db.Shipments.AsNoTracking().Where(x => orderIds.Contains(x.OrderId) && x.Carrier != null)
            .Select(x => new { x.OrderId, x.ShippedAt, Name = x.Carrier!.Name }).ToListAsync();
        return rows.GroupBy(x => x.OrderId).ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.ShippedAt).First().Name);
    }

    /// <summary>La plantilla ya se validó https al guardarse; la guía va escapada, así que no puede cambiar el sitio.</summary>
    public static string? BuildUrl(string? template, string? number) =>
        string.IsNullOrWhiteSpace(template) || string.IsNullOrWhiteSpace(number) ? null
        : template.Replace("{guia}", Uri.EscapeDataString(number.Trim()), StringComparison.OrdinalIgnoreCase);

    private static ShipmentDto Dto(Shipment s) => new(s.Id, s.OrderId, s.OrderId.ToString("N")[..8].ToUpperInvariant(), s.CarrierId,
        s.Carrier?.Name ?? "—", s.TrackingNumber, BuildUrl(s.Carrier?.TrackingUrlTemplate, s.TrackingNumber), s.Cost, s.Status,
        s.ShippedAt, s.DeliveredAt, s.Notes, s.Order?.CustomerName);

    private static (string Name, string? Template, string? Phone) Validate(UpsertCarrierRequest r)
    {
        var name = r.Name?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 60) throw new ArgumentException("El nombre del transportista es obligatorio (máx. 60).");
        var template = string.IsNullOrWhiteSpace(r.TrackingUrlTemplate) ? null : r.TrackingUrlTemplate.Trim();
        if (template is not null)
        {
            if (template.Length > 300) throw new ArgumentException("El enlace de rastreo es demasiado largo (máx. 300).");
            if (!template.Contains("{guia}", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("El enlace de rastreo debe llevar {guia} donde va el número.");
            // Dos guías distintas tienen que dar el mismo sitio: {guia} va en la ruta o la consulta, nunca en el dominio.
            var a = BuildUrl(template, "AAA111");
            var b = BuildUrl(template, "BBB222");
            if (!(Uri.TryCreate(a, UriKind.Absolute, out var ua) && Uri.TryCreate(b, UriKind.Absolute, out var ub)
                  && ua.Scheme == Uri.UriSchemeHttps && !string.IsNullOrEmpty(ua.Host) && ua.Host == ub.Host && ua.Port == ub.Port
                  && string.IsNullOrEmpty(ua.UserInfo)))
                throw new ArgumentException("El enlace de rastreo debe ser https, con el sitio del transportista fijo y {guia} después.");
        }
        var phone = Cut(r.Phone, 30);
        return (name, template, phone);
    }

    private static string Number(string? v)
    {
        var n = v?.Trim() ?? "";
        if (n.Length < 3 || n.Length > 80) throw new ArgumentException("La guía no es válida (3 a 80 caracteres).");
        return n;
    }

    private static string? Cut(string? v, int max)
    {
        if (string.IsNullOrWhiteSpace(v)) return null;
        var t = v.Trim();
        return t.Length > max ? t[..max] : t;
    }
}
