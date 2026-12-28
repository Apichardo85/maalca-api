using Maalca.Application.Common;
using Maalca.Application.Common.DTOs;
using Maalca.Application.Common.Interfaces;
using Maalca.Domain.Entities;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Application.Services;

/// <summary>
/// Solicitudes de recogida (ver Embarques.cs). Crear una NUNCA crea ni busca un Customer: quien envía se liga a su cuenta
/// solo con el token de reclamo, jamás por coincidencia de teléfono o correo. El precio siempre lo calcula este servicio.
/// </summary>
public class PickupRequestService : IPickupRequestService
{
    // Más alto que el tope de interesados (40): el dueño publica el enlace en un grupo y llegan muchas juntas.
    private const int MaxPublicPerHour = 120;
    private const int MaxLines = 20;
    private const int MaxPackages = 300;
    private const int MaxSubscriptions = 5;
    private const int ListMax = 500;
    private const int FirstCode = 1001;
    private const decimal MaxPrice = 10_000_000m;

    private static readonly string[] OperatorChannels =
        { PickupRequestChannels.Phone, PickupRequestChannels.Counter, PickupRequestChannels.Operator };

    private readonly AppDbContext _db;
    private readonly IOwnerNotificationService _owner;
    private readonly ICustomerService _customers;

    public PickupRequestService(AppDbContext db, IOwnerNotificationService owner, ICustomerService customers)
    {
        _db = db;
        _owner = owner;
        _customers = customers;
    }

    // ── Formulario público ───────────────────────────────────────────────────

    public async Task<PickupFormDto?> GetFormAsync(string slug, string? routeCode)
    {
        var a = await PublicAffiliateAsync(slug);
        if (a is null) return null;

        var zones = await _db.ServiceZones.AsNoTracking().Where(z => z.AffiliateId == a.Id && z.IsActive)
            .OrderBy(z => z.SortOrder).ThenBy(z => z.Name).ToListAsync();
        var rates = await _db.CargoRates.AsNoTracking().Where(r => r.AffiliateId == a.Id && r.IsActive)
            .OrderBy(r => r.SortOrder).ThenBy(r => r.Name).ToListAsync();
        var routes = (await OpenRoutes(a).OrderBy(r => r.RouteDate).ThenBy(r => r.Name).Take(50).ToListAsync())
            .Select(r => new PublicPickupRouteDto(r.PublicCode!, r.Name, r.RouteDate, r.PickupZoneId, r.WindowStart, r.WindowEnd)).ToList();
        var code = NormalizeCode(routeCode);

        List<PublicZoneDto> Zones(string purpose) =>
            zones.Where(z => z.Purpose == purpose).Select(z => new PublicZoneDto(z.Id, z.Name, z.NameEn)).ToList();
        return new PickupFormDto(
            Business(a), Zones(ServiceZonePurposes.Pickup), Zones(ServiceZonePurposes.Destination),
            rates.Select(r => new PublicCargoRateDto(r.Id, r.Name, r.NameEn, r.Unit, r.Price, r.RegisteredPrice,
                r.DestinationZoneId, r.PromoNote, r.PromoNoteEn)).ToList(),
            routes, code is null ? null : routes.FirstOrDefault(r => r.Code == code),
            EmbarquesSettings.Parse(a.Settings).RecipientIdPolicy == RecipientIdPolicies.AtRequest);
    }

    public async Task<PickupEstimateDto?> EstimateAsync(string slug, PickupEstimateRequest request)
    {
        var a = await PublicAffiliateAsync(slug);
        if (a is null) return null;
        var input = request.Lines ?? Array.Empty<PickupLineInput>();
        if (input.Count > MaxLines) throw new ArgumentException($"Una solicitud admite {MaxLines} líneas máximo.");

        var rates = await RatesAsync(a.Id);
        var items = input.Select(l => new CargoQuoteItem(l.CargoRateId, l.Quantity)).ToList();
        var quote = CargoQuoteCalculator.Calculate(items, rates, request.DestinationZoneId);
        var registered = CargoQuoteCalculator.Calculate(items, rates, request.DestinationZoneId, isRegistered: true);
        return new PickupEstimateDto(quote.Lines, quote.Total, quote.NeedsQuote, quote.IsValid,
            registered.Total < quote.Total ? registered.Total : null);
    }

    public async Task<PrivatePhotoPathDto?> NewPhotoPathAsync(string slug, string? contentType)
    {
        var a = await PublicAffiliateAsync(slug);
        return a is null ? null
            : new PrivatePhotoPathDto(Pickups.NewPhotoPath(a.Id, Pickups.RequestPhoto, contentType), Pickups.MaxPhotoBytes);
    }

    public async Task<PublicPickupResultDto?> CreatePublicAsync(string slug, CreatePickupRequestRequest r)
    {
        var a = await PublicAffiliateAsync(slug);
        if (a is null) return null;
        // Bot: se le dice que sí y no se guarda nada, para que no pruebe otra cosa.
        if (!string.IsNullOrWhiteSpace(r.Website))
            return new PublicPickupResultDto(0, Pickups.DisplayCode(0), "", "", 0m, false);

        var key = r.IdempotencyKey?.Trim() ?? "";
        // De esta clave sale el token de reclamo: una clave corta se podría adivinar.
        if (key.Length is < 16 or > 90) throw new ArgumentException("idempotencyKey es obligatoria (16 a 90 caracteres).");
        var claimToken = Pickups.ClaimToken(a.Id, key);

        // Antes de validar: el reintento de algo ya guardado debe responder igual aunque la ruta se haya cerrado mientras tanto.
        if (await FindByKeyAsync(a.Id, Pickups.Hash(key)) is { } saved) return Result(saved.PickupRequest!, saved, claimToken);

        var draft = await BuildAsync(a, r, PickupRequestChannels.Link, operatorPrices: false);
        draft.IdempotencyKey = Pickups.Hash(key);
        draft.ClaimTokenHash = Pickups.Hash(claimToken);

        var (request, link, duplicate) = await SaveNewAsync(draft, MaxPublicPerHour);
        if (!duplicate)
            await _owner.NotifyAsync(a.Id, "pickup_request",
                "Nueva solicitud de recogida", $"{Pickups.DisplayCode(request.Code)} · {request.SenderName}",
                "New pickup request", $"{Pickups.DisplayCode(request.Code)} · {request.SenderName}",
                "embarques", request.Id);
        return Result(request, link, claimToken);
    }

    private static PublicPickupResultDto Result(PickupRequest p, TrackingLink link, string claimToken) =>
        new(p.Code, Pickups.DisplayCode(p.Code), link.Token, claimToken, p.EstimatedTotal, NeedsQuote(p));

    private Task<TrackingLink?> FindByKeyAsync(Guid affiliateId, string keyHash) =>
        _db.TrackingLinks.AsNoTracking().Include(l => l.PickupRequest!.Lines)
            .FirstOrDefaultAsync(l => l.AffiliateId == affiliateId && l.PickupRequest!.IdempotencyKey == keyHash);

    // ── Reclamo ──────────────────────────────────────────────────────────────

    public async Task<ClaimPickupResultDto?> ClaimAsync(string slug, string supabaseUserId, string? claimToken)
    {
        var a = await PublicAffiliateAsync(slug);
        if (a is null) return null;
        var token = claimToken?.Trim() ?? "";
        if (token.Length is 0 or > 100) throw new ArgumentException("Falta el token de reclamo.");

        if (await _db.TrackingLinks.AnyAsync(l => l.AffiliateId == a.Id && l.Token == token))
            throw new UnauthorizedAccessException("El enlace de seguimiento no sirve para reclamar la solicitud.");

        await using var tx = await _db.Database.BeginTransactionAsync();
        await Pickups.LockAsync(_db, a.Id);
        var hash = Pickups.Hash(token);
        var request = await _db.PickupRequests.Include(p => p.Lines).ThenInclude(l => l.CargoRate)
            .FirstOrDefaultAsync(p => p.AffiliateId == a.Id && p.ClaimTokenHash == hash);
        if (request is null) return null;
        if (request.ClaimedAt is not null) throw new InvalidOperationException("Esta solicitud ya fue reclamada.");

        var account = await _db.StoreCustomers.AsNoTracking()
            .FirstOrDefaultAsync(c => c.AffiliateId == a.Id && c.SupabaseUserId == supabaseUserId);
        if (account is null) throw new InvalidOperationException("Primero crea tu cuenta en este negocio.");
        // Sin aprobar no se gasta el token: podrá reclamarla cuando el negocio la apruebe.
        if (account.Status != StoreAccounts.Approved) throw new InvalidOperationException("Tu cuenta todavía no está aprobada por el negocio.");
        var customer = await StoreAccounts.LinkCustomerAsync(_db, _customers, a.Id, account.Id)
            ?? throw new InvalidOperationException("Tu cuenta todavía no está lista. Inténtalo de nuevo en un momento.");

        request.CustomerId = customer.Id;
        request.ClaimedAt = DateTime.UtcNow;
        request.UpdatedAt = DateTime.UtcNow;
        // El precio de registrado es la ventaja que se le ofreció al crear la cuenta: el estimado baja desde ya.
        if (request.Status is PickupRequestStatuses.Received or PickupRequestStatuses.Scheduled)
        {
            foreach (var l in request.Lines)
                if (l.EstimatedUnitPrice is { } price && l.CargoRate is { RegisteredPrice: { } registered } && registered < price)
                    l.EstimatedUnitPrice = registered;
            request.EstimatedTotal = TotalOf(request.Lines);
        }
        await _db.SaveChangesAsync();
        var tracking = await _db.TrackingLinks.Where(l => l.PickupRequestId == request.Id).Select(l => l.Token).FirstAsync();
        await tx.CommitAsync();
        return new ClaimPickupResultDto(request.Code, Pickups.DisplayCode(request.Code), tracking, request.EstimatedTotal);
    }

    // ── Seguimiento ──────────────────────────────────────────────────────────

    public async Task<PickupTrackingDto?> GetTrackingAsync(string token)
    {
        var link = await LinkAsync(token);
        if (link is null) return null;
        var a = link.Affiliate!;
        var r = await _db.PickupRequests.AsNoTracking()
            .Include(p => p.Lines).ThenInclude(l => l.CargoRate).Include(p => p.DestinationZone).Include(p => p.DeliveryRoute)
            .FirstAsync(p => p.Id == link.PickupRequestId);

        var stop = r.DeliveryRouteId is null ? null : await _db.RouteStops.AsNoTracking()
            .Where(s => s.PickupRequestId == r.Id && s.RouteId == r.DeliveryRouteId)
            .OrderByDescending(s => s.CreatedAt).FirstOrDefaultAsync();
        int? before = null;
        if (stop is { Status: "pending" } && r.DeliveryRoute!.Status == "in_progress")
            before = await _db.RouteStops.CountAsync(s => s.RouteId == stop.RouteId && s.Status == "pending" && s.SortOrder < stop.SortOrder);

        var delivery = stop is null ? null : await _db.Deliveries.AsNoTracking()
            .Include(d => d.Items).ThenInclude(i => i.CargoRate).FirstOrDefaultAsync(d => d.RouteStopId == stop.Id);
        TrackingReceiptDto? receipt = null;
        if (delivery is not null)
        {
            var pieces = await _db.ShipmentPieces.AsNoTracking().Where(p => p.PickupRequestId == r.Id)
                .OrderBy(p => p.Seq).Select(p => p.Code).ToListAsync();
            receipt = new TrackingReceiptDto(
                delivery.Items.OrderBy(i => i.CreatedAt).Select(i => new TrackingLineDto(i.Description, i.CargoRate?.NameEn, i.Quantity)).ToList(),
                pieces, RouteService.ItemsTotal(delivery), delivery.Surcharge ?? 0m,
                delivery.PaymentMethod, RouteService.IsPaymentPending(delivery));
        }

        var steps = new[]
        {
            new TrackingStepDto(PickupRequestStatuses.Received, r.CreatedAt),
            new TrackingStepDto(PickupRequestStatuses.Scheduled, stop?.CreatedAt),
            new TrackingStepDto(PickupRequestStatuses.PickedUp, delivery?.DeliveredAt),
        };
        return new PickupTrackingDto(
            Business(a), Pickups.DisplayCode(r.Code), r.Status, steps, steps.Last(s => s.At is not null).Key,
            r.DeliveryRoute?.RouteDate ?? r.PreferredDate,
            r.DeliveryRoute?.WindowStart ?? r.WindowStart, r.DeliveryRoute?.WindowEnd ?? r.WindowEnd,
            IsNext: before == 0, StopsBefore: before,
            r.DestinationZone?.Name, r.DestinationZone?.NameEn,
            r.Lines.OrderBy(l => l.SortOrder).Select(l => new TrackingLineDto(l.Description, l.CargoRate?.NameEn, l.DeclaredQty)).ToList(),
            r.EstimatedTotal, NeedsQuote(r), receipt);
    }

    public async Task<bool> SubscribeAsync(string token, TrackingSubscribeRequest r)
    {
        var link = await LinkAsync(token);
        if (link is null) return false;

        var channel = r.Channel?.Trim().ToLowerInvariant();
        var sub = new NotificationSubscription { TrackingLinkId = link.Id, Lang = r.Lang == "en" ? "en" : "es" };
        if (channel == NotificationChannels.WebPush)
        {
            if (!Uri.TryCreate(r.Endpoint, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps || r.Endpoint!.Length > 1000
                || string.IsNullOrWhiteSpace(r.P256dh) || r.P256dh.Length > 300 || string.IsNullOrWhiteSpace(r.Auth) || r.Auth.Length > 100)
                throw new ArgumentException("La suscripción de este dispositivo no es válida.");
            (sub.Channel, sub.Endpoint, sub.P256dh, sub.Auth) = (NotificationChannels.WebPush, r.Endpoint, r.P256dh, r.Auth);
        }
        else if (channel == NotificationChannels.Email)
        {
            sub.Channel = NotificationChannels.Email;
            sub.Email = Email(r.Email) ?? throw new ArgumentException("Escribe tu correo.");
        }
        else throw new ArgumentException("Canal no válido: webpush o email.");

        await using var tx = await _db.Database.BeginTransactionAsync();
        await Pickups.LockAsync(_db, link.AffiliateId);
        var existing = await _db.NotificationSubscriptions.Where(s => s.TrackingLinkId == link.Id).ToListAsync();
        var same = existing.FirstOrDefault(s => sub.Email is not null ? s.Email == sub.Email : s.Endpoint == sub.Endpoint);
        if (same is not null)
        {
            (same.P256dh, same.Auth, same.Lang, same.RevokedAt, same.UpdatedAt) = (sub.P256dh, sub.Auth, sub.Lang, null, DateTime.UtcNow);
        }
        else
        {
            // Un enlace compartido no puede servir para mandarle correos a medio mundo.
            if (existing.Count >= MaxSubscriptions) throw new ArgumentException("Este envío ya tiene el máximo de avisos activos.");
            _db.NotificationSubscriptions.Add(sub);
        }
        await _db.SaveChangesAsync();
        await tx.CommitAsync();
        return true;
    }

    // ── Dashboard ────────────────────────────────────────────────────────────

    public async Task<PickupRequestListDto> ListAsync(Guid affiliateId, PickupRequestFilter f)
    {
        var q = _db.PickupRequests.AsNoTracking().Where(p => p.AffiliateId == affiliateId);
        if (f.ZoneId is { } zone) q = q.Where(p => p.PickupZoneId == zone);
        if (!string.IsNullOrWhiteSpace(f.Status)) q = q.Where(p => p.Status == f.Status);
        // "Sin ruta" es lo que falta por asignar: llegar por el enlace de una ruta no la convierte en parada.
        if (f.HasRoute is { } hasRoute)
            q = hasRoute ? q.Where(p => p.Status == PickupRequestStatuses.Scheduled || p.Status == PickupRequestStatuses.PickedUp)
                         : q.Where(p => p.Status == PickupRequestStatuses.Received || p.Status == PickupRequestStatuses.Skipped);
        if (f.Date is { } date) q = q.Where(p => p.DeliveryRoute != null ? p.DeliveryRoute.RouteDate == date : p.PreferredDate == date);

        var byChannel = await q.GroupBy(p => p.Channel).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count);
        var ids = await q.OrderByDescending(p => p.CreatedAt).Take(ListMax).Select(p => p.Id).ToListAsync();
        return new PickupRequestListDto(await LoadDtosAsync(affiliateId, ids), byChannel);
    }

    public async Task<(PickupRequestDto Request, bool Duplicate)> CreateByOperatorAsync(
        Guid affiliateId, CreatePickupRequestRequest r, string? supabaseUserId)
    {
        var a = await _db.Affiliates.AsNoTracking().FirstAsync(x => x.Id == affiliateId);
        var channel = r.Channel?.Trim().ToLowerInvariant() ?? PickupRequestChannels.Operator;
        if (!OperatorChannels.Contains(channel)) throw new ArgumentException("Canal no válido: phone, counter u operator.");
        var key = Text(r.IdempotencyKey, "idempotencyKey", 90) is { } raw ? Pickups.Hash(raw) : null;
        if (key is not null && await FindByKeyAsync(affiliateId, key) is { } saved)
            return ((await LoadDtosAsync(affiliateId, new[] { saved.PickupRequestId!.Value }))[0], true);

        var draft = await BuildAsync(a, r, channel, operatorPrices: true);
        draft.IdempotencyKey = key;
        draft.CreatedByMapId = await MapIdAsync(_db, affiliateId, supabaseUserId);
        var (request, _, duplicate) = await SaveNewAsync(draft, maxPerHour: null);
        return ((await LoadDtosAsync(affiliateId, new[] { request.Id }))[0], duplicate);
    }

    public async Task<PickupRequestDto?> UpdateAsync(Guid affiliateId, Guid id, UpdatePickupRequestRequest r)
    {
        await using var tx = await _db.Database.BeginTransactionAsync();
        await Pickups.LockAsync(_db, affiliateId);
        var p = await _db.PickupRequests.Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == id && x.AffiliateId == affiliateId);
        if (p is null) return null;

        // Recogida ya hecha: lo contado en la puerta es un hecho. Solo se completan los datos de quien recibe (la cédula se
        // pide antes de cargar el contenedor).
        var closed = p.Status == PickupRequestStatuses.PickedUp;
        if (closed && (r.Status ?? r.SenderName ?? r.SenderPhone ?? r.SenderAddress ?? r.SenderEmail) is not null
            || closed && (r.PickupZoneId ?? r.DestinationZoneId) is not null
            || closed && (r.Lines is not null || r.PreferredDate is not null || r.WindowStart is not null || r.WindowEnd is not null))
            throw new InvalidOperationException("Esta solicitud ya fue recogida: solo se pueden completar los datos de quien recibe.");

        if (r.SenderName is not null) p.SenderName = Need(r.SenderName, "El nombre de quien envía", 120);
        if (r.SenderPhone is not null) p.SenderPhone = Phone(r.SenderPhone) ?? throw new ArgumentException("Falta el teléfono de quien envía.");
        if (r.SenderAddress is not null) p.SenderAddress = Need(r.SenderAddress, "La dirección de recogida", 300);
        if (r.SenderEmail is not null) p.SenderEmail = Email(r.SenderEmail);
        if (r.RecipientName is not null) p.RecipientName = Need(r.RecipientName, "El nombre de quien recibe", 120);
        if (r.RecipientPhone is not null) p.RecipientPhone = Phone(r.RecipientPhone);
        if (r.RecipientIdNumber is not null) p.RecipientIdNumber = Text(r.RecipientIdNumber, "La cédula", 30);
        if (r.PickupZoneId is { } pickup) p.PickupZoneId = await ZoneAsync(affiliateId, pickup, ServiceZonePurposes.Pickup);
        if (r.PreferredDate is not null) p.PreferredDate = r.PreferredDate;
        if (r.WindowStart is not null) p.WindowStart = r.WindowStart;
        if (r.WindowEnd is not null) p.WindowEnd = r.WindowEnd;
        CheckWindow(p.WindowStart, p.WindowEnd);

        var zoneChanged = r.DestinationZoneId is { } dest && dest != p.DestinationZoneId;
        if (zoneChanged) p.DestinationZoneId = await ZoneAsync(affiliateId, r.DestinationZoneId!.Value, ServiceZonePurposes.Destination);
        if (r.Lines is not null || zoneChanged)
        {
            // Cambiar el destino vuelve a cotizar lo mismo: hay tarifas que solo valen para una zona.
            var input = r.Lines ?? p.Lines.OrderBy(l => l.SortOrder)
                .Select(l => new PickupLineInput(l.CargoRateId, l.DeclaredQty, l.Description, l.EstimatedUnitPrice)).ToList();
            var lines = await BuildLinesAsync(affiliateId, input, p.DestinationZoneId, p.CustomerId is not null, operatorPrices: true);
            _db.PickupRequestLines.RemoveRange(p.Lines);
            foreach (var l in lines) { l.PickupRequestId = p.Id; _db.PickupRequestLines.Add(l); }
            p.EstimatedTotal = TotalOf(lines);
        }

        if (r.Status is not null)
        {
            var status = r.Status.Trim().ToLowerInvariant();
            if (status is not (PickupRequestStatuses.Received or PickupRequestStatuses.Cancelled))
                throw new ArgumentException("Estado no válido: cancelled, o received para devolverla al grupo.");
            await ReleaseStopAsync(p.Id);
            p.DeliveryRouteId = null;
            p.Status = status;
        }
        p.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        await tx.CommitAsync();
        return (await LoadDtosAsync(affiliateId, new[] { id }))[0];
    }

    /// <summary>Saca la solicitud de su ruta. Si el camión ya salió la parada queda como saltada, para que el cierre cuadre.</summary>
    private async Task ReleaseStopAsync(Guid requestId)
    {
        var stops = await _db.RouteStops.Include(s => s.Route)
            .Where(s => s.PickupRequestId == requestId && s.Status == "pending").ToListAsync();
        foreach (var stop in stops)
        {
            if (stop.Route!.Status is "planned" or "loading") { _db.RouteStops.Remove(stop); continue; }
            stop.Status = "skipped";
            stop.VisitedAt = DateTime.UtcNow;
            stop.Notes ??= "Solicitud retirada de la ruta";
        }
    }

    // ── Alta ─────────────────────────────────────────────────────────────────

    private async Task<PickupRequest> BuildAsync(Affiliate a, CreatePickupRequestRequest r, string channel, bool operatorPrices)
    {
        var request = new PickupRequest
        {
            AffiliateId = a.Id,
            Channel = channel,
            SenderName = Need(r.SenderName, "El nombre de quien envía", 120),
            SenderPhone = Phone(r.SenderPhone) ?? throw new ArgumentException("Falta el teléfono de quien envía."),
            SenderAddress = Need(r.SenderAddress, "La dirección de recogida", 300),
            SenderEmail = Email(r.SenderEmail),
            RecipientName = Need(r.RecipientName, "El nombre de quien recibe", 120),
            RecipientPhone = Phone(r.RecipientPhone),
            RecipientIdNumber = Text(r.RecipientIdNumber, "La cédula", 30),
            PhotoPath = Pickups.ValidPhotoPath(a.Id, Pickups.RequestPhoto, r.PhotoPath),
        };
        if (request.RecipientIdNumber is null
            && EmbarquesSettings.Parse(a.Settings).RecipientIdPolicy == RecipientIdPolicies.AtRequest)
            throw new ArgumentException("La cédula de quien recibe es obligatoria.");

        if (NormalizeCode(r.RouteCode) is { } code)
        {
            var route = await OpenRoutes(a).FirstOrDefaultAsync(x => x.PublicCode == code)
                ?? throw new ArgumentException("Esa ruta ya no recibe solicitudes. Elige una zona y una fecha.");
            request.DeliveryRouteId = route.Id;
            request.PickupZoneId = route.PickupZoneId;
            (request.PreferredDate, request.WindowStart, request.WindowEnd) = (route.RouteDate, route.WindowStart, route.WindowEnd);
        }
        else
        {
            request.PickupZoneId = await ZoneAsync(a.Id,
                r.PickupZoneId ?? throw new ArgumentException("Elige la zona de recogida."), ServiceZonePurposes.Pickup);
            var today = OnboardingService.LocalToday(a.Timezone);
            if (r.PreferredDate is { } day && (day < today || day > today.AddDays(180)))
                throw new ArgumentException("La fecha de recogida no es válida.");
            CheckWindow(r.WindowStart, r.WindowEnd);
            (request.PreferredDate, request.WindowStart, request.WindowEnd) = (r.PreferredDate, r.WindowStart, r.WindowEnd);
        }

        request.DestinationZoneId = await ZoneAsync(a.Id,
            r.DestinationZoneId ?? throw new ArgumentException("Elige la zona de destino."), ServiceZonePurposes.Destination);
        request.Lines = await BuildLinesAsync(a.Id, r.Lines, request.DestinationZoneId, registered: false, operatorPrices);
        request.EstimatedTotal = TotalOf(request.Lines);
        return request;
    }

    private async Task<List<PickupRequestLine>> BuildLinesAsync(
        Guid affiliateId, IReadOnlyList<PickupLineInput>? input, Guid? destinationZoneId, bool registered, bool operatorPrices)
    {
        if (input is null || input.Count == 0) throw new ArgumentException("Agrega al menos un bulto.");
        if (input.Count > MaxLines) throw new ArgumentException($"Una solicitud admite {MaxLines} líneas máximo.");

        var rates = await RatesAsync(affiliateId);
        var byId = rates.ToDictionary(r => r.Id);
        var quote = CargoQuoteCalculator.Calculate(
            input.Select(l => new CargoQuoteItem(l.CargoRateId, l.Quantity)), rates, destinationZoneId, registered);

        var lines = new List<PickupRequestLine>();
        var packages = 0;
        for (var i = 0; i < input.Count; i++)
        {
            var (line, priced) = (input[i], quote.Lines[i]);
            if (priced.Status is not (CargoQuoteLineStatuses.Priced or CargoQuoteLineStatuses.NeedsQuote))
                throw new ArgumentException(CargoQuoteCalculator.ErrorMessage(priced.Status));
            var rate = line.CargoRateId is { } id ? byId[id] : null;
            packages += CargoQuoteCalculator.PackagesOf(rate?.Unit, line.Quantity);

            // Solo el negocio puede ponerle precio a lo que se cotiza viendo la foto.
            var unitPrice = priced.UnitPrice;
            if (unitPrice is null && operatorPrices && line.UnitPrice is { } quoted)
                unitPrice = quoted is > 0 and <= MaxPrice ? Math.Round(quoted, 2) : throw new ArgumentException("El precio cotizado no es válido.");
            lines.Add(new PickupRequestLine
            {
                CargoRateId = rate?.Id, DeclaredQty = line.Quantity, EstimatedUnitPrice = unitPrice, SortOrder = i,
                Description = rate is null || rate.Unit == CargoRateUnits.Photo
                    ? Text(line.Description, "La descripción", 200) ?? rate?.Name ?? throw new ArgumentException("Describe qué quieres enviar.")
                    : rate.Name,
            });
        }
        if (packages > MaxPackages) throw new ArgumentException($"Una solicitud admite {MaxPackages} bultos máximo.");
        return lines;
    }

    private async Task<(PickupRequest Request, TrackingLink Link, bool Duplicate)> SaveNewAsync(PickupRequest draft, int? maxPerHour)
    {
        // El candado hace que dos envíos simultáneos (doble clic) se vean uno al otro y que el número no se repita.
        await using var tx = await _db.Database.BeginTransactionAsync();
        await Pickups.LockAsync(_db, draft.AffiliateId);

        if (draft.IdempotencyKey is not null && await FindByKeyAsync(draft.AffiliateId, draft.IdempotencyKey) is { } existing)
            return (existing.PickupRequest!, existing, true);
        if (maxPerHour is { } max)
        {
            var since = DateTime.UtcNow.AddHours(-1);
            if (await _db.PickupRequests.CountAsync(p => p.AffiliateId == draft.AffiliateId
                    && p.Channel == PickupRequestChannels.Link && p.CreatedAt >= since) >= max)
                throw new InvalidOperationException("Demasiadas solicitudes en este momento. Inténtalo de nuevo más tarde.");
        }

        draft.Code = (await _db.PickupRequests.Where(p => p.AffiliateId == draft.AffiliateId).MaxAsync(p => (int?)p.Code) ?? FirstCode - 1) + 1;
        var link = new TrackingLink { AffiliateId = draft.AffiliateId, PickupRequestId = draft.Id, Token = Pickups.NewTrackingToken() };
        _db.PickupRequests.Add(draft);
        _db.TrackingLinks.Add(link);
        await _db.SaveChangesAsync();
        await tx.CommitAsync();
        return (draft, link, false);
    }

    // ── Lectura ──────────────────────────────────────────────────────────────

    private async Task<List<PickupRequestDto>> LoadDtosAsync(Guid affiliateId, IReadOnlyList<Guid> ids)
    {
        var rows = await _db.PickupRequests.AsNoTracking()
            .Include(p => p.Lines).ThenInclude(l => l.CargoRate)
            .Include(p => p.PickupZone).Include(p => p.DestinationZone).Include(p => p.DeliveryRoute)
            .Where(p => p.AffiliateId == affiliateId && ids.Contains(p.Id))
            .OrderByDescending(p => p.CreatedAt).AsSplitQuery().ToListAsync();
        var tokens = await _db.TrackingLinks.AsNoTracking().Where(l => l.PickupRequestId != null && ids.Contains(l.PickupRequestId.Value))
            .ToDictionaryAsync(l => l.PickupRequestId!.Value, l => l.Token);
        return rows.Select(p => new PickupRequestDto(
            p.Id, p.Code, Pickups.DisplayCode(p.Code), p.Channel, p.Status, p.CreatedAt,
            p.DeliveryRouteId, p.DeliveryRoute?.Name, p.DeliveryRoute?.RouteDate,
            p.PickupZoneId, p.PickupZone?.Name, p.PreferredDate, p.WindowStart, p.WindowEnd,
            p.SenderName, p.SenderPhone, p.SenderEmail, p.SenderAddress,
            p.RecipientName, p.RecipientPhone, p.RecipientIdNumber, p.DestinationZoneId, p.DestinationZone?.Name,
            p.EstimatedTotal, NeedsQuote(p), p.PhotoPath, p.CustomerId is not null, tokens.GetValueOrDefault(p.Id),
            LineDtos(p))).ToList();
    }

    internal static List<PickupLineDto> LineDtos(PickupRequest p) =>
        p.Lines.OrderBy(l => l.SortOrder).Select(l => new PickupLineDto(
            l.Id, l.CargoRateId, l.Description, l.CargoRate?.NameEn, l.CargoRate?.Unit, l.DeclaredQty, l.EstimatedUnitPrice)).ToList();

    internal static bool NeedsQuote(PickupRequest p) => p.Lines.Any(l => l.EstimatedUnitPrice is null);

    /// <summary>Miembro del negocio que hace la operación, para guardarlo como llave. Null si es soporte de MaalCa.</summary>
    internal static Task<Guid?> MapIdAsync(AppDbContext db, Guid affiliateId, string? supabaseUserId) =>
        db.UserAffiliateMaps.AsNoTracking().Where(m => m.AffiliateId == affiliateId && m.SupabaseUserId == supabaseUserId)
            .Select(m => (Guid?)m.Id).FirstOrDefaultAsync();

    private static decimal TotalOf(IEnumerable<PickupRequestLine> lines) =>
        lines.Sum(l => Math.Round(l.DeclaredQty * (l.EstimatedUnitPrice ?? 0m), 2, MidpointRounding.AwayFromZero));

    private async Task<Affiliate?> PublicAffiliateAsync(string slug)
    {
        var a = await _db.Affiliates.AsNoTracking().FirstOrDefaultAsync(x => x.Slug == slug && x.Published);
        return a is not null && await HasModuleAsync(a) ? a : null;
    }

    private async Task<bool> HasModuleAsync(Affiliate a) =>
        (await ModuleAccess.GetActiveModulesAsync(_db, a)).Contains(Pickups.ModuleToken, StringComparer.OrdinalIgnoreCase);

    private async Task<TrackingLink?> LinkAsync(string token)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 64) return null;
        var link = await _db.TrackingLinks.AsNoTracking().Include(l => l.Affiliate).FirstOrDefaultAsync(l => l.Token == token);
        return link?.PickupRequestId is not null && await HasModuleAsync(link.Affiliate!) ? link : null;
    }

    private IQueryable<DeliveryRoute> OpenRoutes(Affiliate a)
    {
        var today = OnboardingService.LocalToday(a.Timezone);
        return _db.DeliveryRoutes.AsNoTracking().Where(r => r.AffiliateId == a.Id && r.AcceptsPublicRequests && r.PublicCode != null
            && r.RouteDate >= today && (r.Status == "planned" || r.Status == "loading"));
    }

    private Task<List<CargoRate>> RatesAsync(Guid affiliateId) =>
        _db.CargoRates.AsNoTracking().Where(r => r.AffiliateId == affiliateId).ToListAsync();

    private async Task<Guid> ZoneAsync(Guid affiliateId, Guid zoneId, string purpose) =>
        await _db.ServiceZones.AnyAsync(z => z.Id == zoneId && z.AffiliateId == affiliateId && z.Purpose == purpose && z.IsActive)
            ? zoneId
            : throw new ArgumentException(purpose == ServiceZonePurposes.Pickup ? "Esa zona de recogida no está disponible." : "Esa zona de destino no está disponible.");

    private static PublicBusinessDto Business(Affiliate a) => new(
        a.Name, a.Slug ?? "", string.IsNullOrWhiteSpace(a.LogoUrl) ? a.Logo : a.LogoUrl, a.PrimaryColor, a.Language ?? "es", a.Currency ?? "USD");

    // ── Validación ───────────────────────────────────────────────────────────

    internal static string? NormalizeCode(string? code) => string.IsNullOrWhiteSpace(code) ? null : code.Trim().ToLowerInvariant();

    internal static void CheckWindow(TimeOnly? start, TimeOnly? end)
    {
        if (start is { } s && end is { } e && s >= e) throw new ArgumentException("La hora de inicio debe ser antes que la de fin.");
    }

    private static string Need(string? value, string field, int max) =>
        Text(value, field, max) ?? throw new ArgumentException($"{field} es obligatorio.");

    private static string? Text(string? value, string field, int max)
    {
        var v = value?.Trim();
        if (string.IsNullOrEmpty(v)) return null;
        return v.Length <= max ? v : throw new ArgumentException($"{field} admite {max} caracteres máximo.");
    }

    private static string? Phone(string? value)
    {
        var v = Text(value, "El teléfono", 30);
        return v is null || PhoneRules.IsValid(v) ? v : throw new ArgumentException("El teléfono no es válido: escribe 10 dígitos.");
    }

    private static string? Email(string? value)
    {
        var v = Text(value, "El correo", 200)?.ToLowerInvariant();
        return v is null || (System.Net.Mail.MailAddress.TryCreate(v, out var m) && m.Address == v) ? v : throw new ArgumentException("El correo no es válido.");
    }
}
