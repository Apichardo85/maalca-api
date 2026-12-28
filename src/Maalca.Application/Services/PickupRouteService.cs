using System.Text.RegularExpressions;
using Maalca.Application.Common;
using Maalca.Application.Common.DTOs;
using Maalca.Application.Common.Interfaces;
using Maalca.Domain.Entities;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Application.Services;

/// <summary>Ver IPickupRouteService. El registro en la puerta y el cuadre siguen en RouteService, que es quien ya los hacía.</summary>
public partial class PickupRouteService : IPickupRouteService
{
    private const int MaxStopsPerRoute = 500;

    private readonly AppDbContext _db;
    private readonly IRouteService _routes;

    public PickupRouteService(AppDbContext db, IRouteService routes)
    {
        _db = db;
        _routes = routes;
    }

    public async Task<RouteDto?> AddPickupStopsAsync(Guid affiliateId, Guid routeId, AddPickupStopsRequest request, string? actorId)
    {
        var ids = (request.PickupRequestIds ?? Array.Empty<Guid>()).ToList();
        if (ids.Count == 0) throw new ArgumentException("Elige al menos una solicitud.");
        if (ids.Distinct().Count() != ids.Count) throw new ArgumentException("Una solicitud no puede ir dos veces.");

        // Con el candado, dos operadores no pueden poner la misma solicitud en dos rutas.
        await using var tx = await _db.Database.BeginTransactionAsync();
        await Pickups.LockAsync(_db, affiliateId);
        var route = await _db.DeliveryRoutes.Include(r => r.Stops).FirstOrDefaultAsync(r => r.Id == routeId && r.AffiliateId == affiliateId);
        if (route is null) return null;
        if (route.Status is not ("planned" or "loading"))
            throw new InvalidOperationException("La ruta ya salió o está cerrada; no se le pueden agregar recogidas.");
        if (route.Stops.Count + ids.Count > MaxStopsPerRoute) throw new ArgumentException($"Una ruta no puede pasar de {MaxStopsPerRoute} paradas.");

        var requests = await _db.PickupRequests.Where(p => p.AffiliateId == affiliateId && ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id);
        if (requests.Count != ids.Count) throw new ArgumentException("Alguna solicitud no existe en este negocio.");
        var taken = requests.Values.Where(p => p.Status is not (PickupRequestStatuses.Received or PickupRequestStatuses.Skipped))
            .Select(p => Pickups.DisplayCode(p.Code)).ToList();
        if (taken.Count > 0) throw new InvalidOperationException($"Ya están en una ruta, recogidas o canceladas: {string.Join(", ", taken)}.");

        var order = route.Stops.Select(s => s.SortOrder).DefaultIfEmpty(0).Max();
        foreach (var id in ids)
        {
            var stop = new RouteStop
            {
                AffiliateId = affiliateId, RouteId = route.Id, Kind = RouteStopKinds.Pickup, PickupRequestId = id, SortOrder = ++order,
            };
            _db.RouteStops.Add(stop);
            var p = requests[id];
            p.Status = PickupRequestStatuses.Scheduled;
            p.DeliveryRouteId = route.Id;
            p.UpdatedAt = DateTime.UtcNow;
            await PickupNotifications.EnqueueAsync(_db, id, NotificationEventKinds.Scheduled, stop.Id);
        }
        route.UpdatedAt = DateTime.UtcNow;
        route.UpdatedBy = actorId;
        await _db.SaveChangesAsync();
        await tx.CommitAsync();
        return await _routes.GetRouteAsync(affiliateId, routeId);
    }

    // ── Anuncio ──────────────────────────────────────────────────────────────

    public async Task<RouteAnnouncementDto?> GetAnnouncementAsync(Guid affiliateId, Guid routeId)
    {
        var route = await _db.DeliveryRoutes.AsNoTracking().Include(r => r.Affiliate).Include(r => r.PickupZone)
            .FirstOrDefaultAsync(r => r.Id == routeId && r.AffiliateId == affiliateId);
        return route is null ? null : ToDto(route);
    }

    public async Task<RouteAnnouncementDto?> UpdateAnnouncementAsync(
        Guid affiliateId, Guid routeId, UpdateRouteAnnouncementRequest r, string? actorId)
    {
        await using var tx = await _db.Database.BeginTransactionAsync();
        await Pickups.LockAsync(_db, affiliateId);
        var route = await _db.DeliveryRoutes.FirstOrDefaultAsync(x => x.Id == routeId && x.AffiliateId == affiliateId);
        if (route is null) return null;

        if (r.AcceptsPublicRequests)
        {
            if (route.Status is not ("planned" or "loading"))
                throw new InvalidOperationException("La ruta ya salió o está cerrada; no puede recibir solicitudes.");
            if (r.PickupZoneId is null) throw new ArgumentException("Elige la zona donde recoge esta ruta.");
        }
        if (r.PickupZoneId is { } zone && !await _db.ServiceZones.AnyAsync(z => z.Id == zone && z.AffiliateId == affiliateId
                && z.Purpose == ServiceZonePurposes.Pickup && z.IsActive))
            throw new ArgumentException("Esa zona de recogida no está disponible.");
        PickupRequestService.CheckWindow(r.WindowStart, r.WindowEnd);

        // El código no cambia solo: el enlace ya puede estar pegado en un grupo.
        var code = PickupRequestService.NormalizeCode(r.PublicCode) ?? route.PublicCode;
        if (code is not null && !CodePattern().IsMatch(code))
            throw new ArgumentException("El código del enlace lleva de 3 a 40 letras, números o guiones.");
        if (code is null && r.AcceptsPublicRequests) code = await NewCodeAsync(route);
        if (code is not null && await _db.DeliveryRoutes.AnyAsync(x => x.AffiliateId == affiliateId && x.PublicCode == code && x.Id != routeId))
            throw new InvalidOperationException("Otra ruta ya usa ese código.");

        route.PublicCode = code;
        route.AcceptsPublicRequests = r.AcceptsPublicRequests;
        route.PickupZoneId = r.PickupZoneId;
        route.WindowStart = r.WindowStart;
        route.WindowEnd = r.WindowEnd;
        route.UpdatedAt = DateTime.UtcNow;
        route.UpdatedBy = actorId;
        await _db.SaveChangesAsync();
        await tx.CommitAsync();
        return await GetAnnouncementAsync(affiliateId, routeId);
    }

    /// <summary>"Elmira" del día 19 → elm19; si ya existe, elm19-2.</summary>
    private async Task<string> NewCodeAsync(DeliveryRoute route)
    {
        var letters = new string(route.Name.ToLowerInvariant().Where(char.IsAsciiLetterLower).Take(3).ToArray());
        var root = $"{(letters.Length == 3 ? letters : "ruta")}{route.RouteDate.Day:00}";
        var used = (await _db.DeliveryRoutes.Where(r => r.AffiliateId == route.AffiliateId && r.PublicCode != null && r.PublicCode.StartsWith(root))
            .Select(r => r.PublicCode!).ToListAsync()).ToHashSet();
        var code = root;
        for (var n = 2; used.Contains(code); n++) code = $"{root}-{n}";
        return code;
    }

    // Los nombres van escritos aquí porque el contenedor corre sin los datos de cultura del sistema garantizados.
    private static readonly string[] DaysEs = { "domingo", "lunes", "martes", "miércoles", "jueves", "viernes", "sábado" };
    private static readonly string[] DaysEn = { "Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday" };
    private static readonly string[] MonthsEs = { "enero", "febrero", "marzo", "abril", "mayo", "junio", "julio", "agosto", "septiembre", "octubre", "noviembre", "diciembre" };
    private static readonly string[] MonthsEn = { "January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December" };

    private static RouteAnnouncementDto ToDto(DeliveryRoute r)
    {
        if (!r.AcceptsPublicRequests || r.PublicCode is null)
            return new RouteAnnouncementDto(false, r.PublicCode, r.PickupZoneId, r.WindowStart, r.WindowEnd, null, null, null);

        var web = (Environment.GetEnvironmentVariable("MAALCA_WEB_URL") ?? "https://maalca.com").TrimEnd('/');
        var url = $"{web}/{r.Affiliate!.Slug}/r/{r.PublicCode}";
        var (d, dow) = (r.RouteDate, (int)r.RouteDate.DayOfWeek);
        static string Hour(TimeOnly t) => t.ToString("h:mm tt", System.Globalization.CultureInfo.InvariantCulture);
        var (hoursEs, hoursEn) = r.WindowStart is { } s && r.WindowEnd is { } e
            ? ($", de {Hour(s)} a {Hour(e)}", $", {Hour(s)} to {Hour(e)}") : ("", "");
        var (zoneEs, zoneEn) = (r.PickupZone?.Name ?? r.Name, r.PickupZone?.NameEn ?? r.PickupZone?.Name ?? r.Name);
        return new RouteAnnouncementDto(true, r.PublicCode, r.PickupZoneId, r.WindowStart, r.WindowEnd, url,
            $"{r.Affiliate.Name}: el {DaysEs[dow]} {d.Day} de {MonthsEs[d.Month - 1]} recogemos en {zoneEs}{hoursEs}. Pide tu recogida aquí: {url}",
            $"{r.Affiliate.Name}: we're picking up in {zoneEn} on {DaysEn[dow]}, {MonthsEn[d.Month - 1]} {d.Day}{hoursEn}. Request your pickup here: {url}");
    }

    // ── Chofer ───────────────────────────────────────────────────────────────

    public async Task<NotifyEnRouteResultDto?> NotifyEnRouteAsync(Guid affiliateId, Guid routeId, Guid stopId, Guid? restrictDriverId = null)
    {
        await using var tx = await _db.Database.BeginTransactionAsync();
        await Pickups.LockAsync(_db, affiliateId);
        var stop = await PickupStopAsync(affiliateId, routeId, stopId, restrictDriverId);
        if (stop is null) return null;
        if (stop.Route!.Status != "in_progress") throw new InvalidOperationException("La ruta no está en curso.");
        // La cola sin señal puede mandar el aviso cuando la parada ya se atendió: avisar tarde confunde, así que no se manda.
        if (stop.Status != "pending") return new NotifyEnRouteResultDto(0);
        var queued = await PickupNotifications.EnqueueAsync(_db, stop.PickupRequestId!.Value, NotificationEventKinds.EnRoute, stop.Id);
        await _db.SaveChangesAsync();
        await tx.CommitAsync();
        return new NotifyEnRouteResultDto(queued);
    }

    public async Task<IReadOnlyList<PieceLabelDto>?> GetLabelsAsync(Guid affiliateId, Guid routeId, Guid stopId, Guid? restrictDriverId = null)
    {
        var stop = await PickupStopAsync(affiliateId, routeId, stopId, restrictDriverId);
        if (stop is null) return null;
        var request = await _db.PickupRequests.AsNoTracking().Include(p => p.DestinationZone).Include(p => p.Affiliate)
            .FirstAsync(p => p.Id == stop.PickupRequestId);
        var pieces = await _db.ShipmentPieces.AsNoTracking().Include(p => p.DeliveryItem)
            .Where(p => p.PickupRequestId == request.Id).OrderBy(p => p.Seq).ToListAsync();
        return pieces.Select(p => new PieceLabelDto(
            p.Code, p.Code, p.Seq, pieces.Count, p.DeliveryItem!.Description, request.Affiliate!.Name, request.RecipientName,
            request.DestinationZone?.Name, p.CreatedAt)).ToList();
    }

    public async Task<PrivatePhotoPathDto?> NewPaymentProofPathAsync(
        Guid affiliateId, Guid routeId, Guid stopId, string? contentType, Guid? restrictDriverId = null) =>
        await PickupStopAsync(affiliateId, routeId, stopId, restrictDriverId) is null ? null
            : new PrivatePhotoPathDto(Pickups.NewPhotoPath(affiliateId, Pickups.PaymentPhoto, contentType), Pickups.MaxPhotoBytes);

    private Task<RouteStop?> PickupStopAsync(Guid affiliateId, Guid routeId, Guid stopId, Guid? restrictDriverId) =>
        _db.RouteStops.AsNoTracking().Include(s => s.Route).FirstOrDefaultAsync(s =>
            s.Id == stopId && s.RouteId == routeId && s.AffiliateId == affiliateId && s.Kind == RouteStopKinds.Pickup
            && (restrictDriverId == null || s.Route!.DriverId == restrictDriverId));

    // ── Pagos por confirmar ──────────────────────────────────────────────────

    public async Task<RouteReconciliationDto?> ConfirmPaymentAsync(
        Guid affiliateId, Guid routeId, Guid stopId, bool received, string? supabaseUserId, string? actorName)
    {
        await using var tx = await _db.Database.BeginTransactionAsync();
        await Pickups.LockAsync(_db, affiliateId);
        var delivery = await _db.Deliveries.Include(d => d.RouteStop).ThenInclude(s => s!.PickupRequest)
            .FirstOrDefaultAsync(d => d.AffiliateId == affiliateId && d.RouteStopId == stopId && d.RouteStop!.RouteId == routeId);
        if (delivery is null) return null;
        if (!RouteService.NeedsConfirmation(delivery.PaymentMethod))
            throw new ArgumentException("Solo los pagos por Zelle o Cash App se confirman aquí.");

        if (received != delivery.PaymentConfirmedAt.HasValue)
        {
            // El libro de cobros no se edita ni se borra: desmarcar registra un movimiento contrario. La fecha es la de hoy
            // en los dos casos, para no cambiarle el total a un día que el dueño ya cerró.
            var code = Pickups.DisplayCode(delivery.RouteStop!.PickupRequest!.Code);
            var payment = new Payment
            {
                AffiliateId = affiliateId,
                Amount = received ? delivery.PaymentAmount ?? 0m : -(delivery.PaymentAmount ?? 0m),
                Method = delivery.PaymentMethod!,
                Notes = received ? $"Recogida {code}: pago confirmado" : $"Recogida {code}: se desmarcó el pago",
                RegisteredBy = actorName ?? supabaseUserId,
            };
            _db.Payments.Add(payment);
            delivery.PaymentId = received ? payment.Id : null;
            delivery.PaymentConfirmedAt = received ? DateTime.UtcNow : null;
            delivery.PaymentConfirmedByMapId = received ? await PickupRequestService.MapIdAsync(_db, affiliateId, supabaseUserId) : null;
            delivery.UpdatedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync();
        }
        await tx.CommitAsync();
        return await _routes.GetReconciliationAsync(affiliateId, routeId);
    }

    [GeneratedRegex(@"^[a-z0-9][a-z0-9-]{2,39}\z")] private static partial Regex CodePattern();
}
