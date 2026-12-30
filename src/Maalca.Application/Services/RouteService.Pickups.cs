using Maalca.Application.Common;
using Maalca.Application.Common.DTOs;
using Maalca.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Application.Services;

/// <summary>Paradas de recogida (Embarques) dentro del reparto de siempre. Una ruta sin recogidas no pasa por aquí.</summary>
public partial class RouteService
{
    private const int MaxPickupItems = 40;
    private const int MaxPickupPieces = 300;
    private const decimal MaxPickupPrice = 10_000_000m;

    internal static decimal ItemsTotal(Delivery d) =>
        d.Items.Sum(i => Math.Round(i.Quantity * i.UnitPrice, 2, MidpointRounding.AwayFromZero));

    /// <summary>Zelle y Cash App no tienen API: el dueño los confirma después de verlos en su banco.</summary>
    internal static bool NeedsConfirmation(string? method) =>
        method is EmbarquesPaymentMethods.Zelle or EmbarquesPaymentMethods.CashApp;

    internal static bool IsPaymentPending(Delivery d) => NeedsConfirmation(d.PaymentMethod) && d.PaymentConfirmedAt is null;

    // ── Registro en la puerta ────────────────────────────────────────────────

    private async Task<RegisterDeliveryResultDto> RegisterPickupAsync(
        DeliveryRoute route, RouteStop stop, RegisterDeliveryRequest r, string? key, string? actorId, string? actorName)
    {
        var affiliateId = route.AffiliateId;
        await using var tx = await _db.Database.BeginTransactionAsync();
        await Pickups.LockAsync(_db, affiliateId);
        // Se cargaron antes del candado: otro envío del mismo registro pudo terminar mientras este esperaba.
        if (key is not null && await FindDeliveryByKeyAsync(affiliateId, key) is { } winner)
            return await DuplicateResultAsync(affiliateId, winner);
        await _db.Entry(stop).ReloadAsync();
        if (_db.Entry(stop).State == EntityState.Detached || stop.Status != "pending")
            throw new InvalidOperationException("Esa parada ya fue atendida.");

        if (r.Containers is { Count: > 0 } || r.AnaquelId is not null)
            throw new ArgumentException("Una recogida no lleva envases ni anaquel.");
        var input = r.Items ?? Array.Empty<DeliveryItemInput>();
        if (input.Count == 0) throw new ArgumentException("Cuenta al menos un bulto. Si no había nada que recoger, salta la parada.");
        if (input.Count > MaxPickupItems) throw new ArgumentException($"Una recogida admite {MaxPickupItems} líneas máximo.");

        var request = await _db.PickupRequests.Include(p => p.Lines).FirstAsync(p => p.Id == stop.PickupRequestId);
        var settings = EmbarquesSettings.Parse(await _db.Affiliates.AsNoTracking()
            .Where(a => a.Id == affiliateId).Select(a => a.Settings).FirstOrDefaultAsync());
        var declared = request.Lines.ToDictionary(l => l.Id);
        var rates = await _db.CargoRates.AsNoTracking().Where(c => c.AffiliateId == affiliateId).ToListAsync();
        // Lo que se declaró con una tarifa se cobra con ella aunque el dueño la haya apagado después.
        foreach (var rate in rates.Where(c => request.Lines.Any(l => l.CargoRateId == c.Id))) rate.IsActive = true;
        var rateById = rates.ToDictionary(c => c.Id);

        var method = r.PaymentMethod?.Trim().ToLowerInvariant();
        if (method is null || !settings.PaymentMethods.Contains(method))
            throw new ArgumentException("Elige una forma de cobro que el negocio tenga activa.");

        var quote = CargoQuoteCalculator.Calculate(
            input.Select(i => new CargoQuoteItem(i.CargoRateId, i.Quantity)), rates, request.DestinationZoneId,
            isRegistered: request.CustomerId is not null,
            payAtDestination: method == EmbarquesPaymentMethods.PayAtDestination, settings.PayAtDestinationSurcharge);

        var now = DateTime.UtcNow;
        var at = r.DeliveredAt.HasValue ? NormalizeUtc(r.DeliveredAt.Value) : now;
        if (at > now.AddMinutes(5)) throw new ArgumentException("La fecha de la recogida no puede ser futura.");
        var who = actorName ?? actorId;
        var delivery = new Delivery
        {
            // CustomerId se queda null aunque la solicitud esté reclamada: con él, la facturación por ciclo volvería a cobrarla.
            AffiliateId = affiliateId, RouteStopId = stop.Id, DeliveredAt = at,
            ReceivedBy = Clip(r.ReceivedBy, 100), Notes = Clip(r.Notes, 1000), RegisteredBy = who, IdempotencyKey = key,
            PaymentMethod = method,
        };

        var seq = 0;
        for (var i = 0; i < input.Count; i++)
        {
            var (line, priced) = (input[i], quote.Lines[i]);
            if (priced.Status is not (CargoQuoteLineStatuses.Priced or CargoQuoteLineStatuses.NeedsQuote))
                throw new ArgumentException(CargoQuoteCalculator.ErrorMessage(priced.Status));
            PickupRequestLine? declaredLine = null;
            if (line.PickupRequestLineId is { } lineId && !declared.TryGetValue(lineId, out declaredLine))
                throw new ArgumentException("Una de las líneas no pertenece a esta solicitud.");
            var rate = line.CargoRateId is { } rateId ? rateById[rateId] : null;

            // Sin precio fijo manda lo que cotizó el negocio; si no lo hizo, lo que acordó el chofer en la puerta.
            var unitPrice = priced.UnitPrice ?? declaredLine?.EstimatedUnitPrice ?? Math.Round(line.UnitPrice, 2, MidpointRounding.AwayFromZero);
            var description = rate is not null && rate.Unit != CargoRateUnits.Photo ? rate.Name
                : Clip(line.Description, 200) ?? declaredLine?.Description ?? rate?.Name ?? throw new ArgumentException("Describe el bulto que no está en el tarifario.");
            if (unitPrice is <= 0 or > MaxPickupPrice) throw new ArgumentException($"Ponle precio a: {description}.");

            var item = new DeliveryItem
            {
                DeliveryId = delivery.Id, CargoRateId = rate?.Id, PickupRequestLineId = declaredLine?.Id,
                Description = description, Quantity = line.Quantity, UnitPrice = unitPrice,
                CreatedAt = now.AddMilliseconds(i), // conserva el orden en que se contó
            };
            delivery.Items.Add(item);
            for (var n = CargoQuoteCalculator.PackagesOf(rate?.Unit, line.Quantity); n > 0; n--)
            {
                if (++seq > MaxPickupPieces) throw new ArgumentException($"Una recogida admite {MaxPickupPieces} bultos máximo.");
                _db.ShipmentPieces.Add(new ShipmentPiece
                {
                    AffiliateId = affiliateId, PickupRequestId = request.Id, DeliveryItemId = item.Id, Seq = seq, Code = $"{request.Code}-{seq}",
                });
            }
        }

        var total = ItemsTotal(delivery);
        ApplyPickupPayment(delivery, r, total, quote.Surcharge, route, request, at, who, key);
        _db.Deliveries.Add(delivery);

        stop.Status = "visited";
        stop.VisitedAt = at;
        request.Status = PickupRequestStatuses.PickedUp;
        request.UpdatedAt = now;
        await PickupNotifications.EnqueueAsync(_db, request.Id, NotificationEventKinds.PickedUp, stop.Id);
        await PickupNotifications.EnqueueNextStopAsync(_db, route, stop.Id);
        await _db.SaveChangesAsync();
        await tx.CommitAsync();

        var paid = delivery.PaymentId is null ? (decimal?)null : delivery.PaymentAmount;
        return new RegisterDeliveryResultDto(ToDto(delivery, paid), false, null, await PickupResultAsync(delivery));
    }

    private void ApplyPickupPayment(
        Delivery delivery, RegisterDeliveryRequest r, decimal total, decimal surcharge, DeliveryRoute route, PickupRequest request,
        DateTime at, string? who, string? key)
    {
        if (delivery.PaymentMethod == EmbarquesPaymentMethods.PayAtDestination)
        {
            // Se cobra en destino: se guarda lo acordado, sin Payment, porque ese dinero todavía no entró.
            delivery.Surcharge = surcharge;
            delivery.PaymentAmount = total + surcharge;
            return;
        }

        var amount = r.PaymentAmount is { } asked ? Math.Round(asked, 2, MidpointRounding.AwayFromZero) : total;
        if (amount <= 0 || amount > total) throw new ArgumentException($"El cobro debe ser mayor que 0 y no pasar del total ({total:0.00}).");
        delivery.PaymentAmount = amount;

        if (NeedsConfirmation(delivery.PaymentMethod))
        {
            delivery.PaymentReference = Clip(r.PaymentReference, 100);
            delivery.PaymentProofPath = Pickups.ValidPhotoPath(route.AffiliateId, Pickups.PaymentPhoto, r.PaymentProofPath);
            if (delivery.PaymentReference is null && delivery.PaymentProofPath is null)
                throw new ArgumentException("Escribe la referencia del pago o toma la foto del comprobante.");
            return; // el Payment nace cuando el dueño lo confirma
        }

        var payment = new Payment
        {
            AffiliateId = route.AffiliateId, Amount = amount, Method = delivery.PaymentMethod!, PaidAt = at,
            Notes = $"Recogida {Pickups.DisplayCode(request.Code)}: {route.Name}", RegisteredBy = who,
            IdempotencyKey = key is null ? null : $"{key}:pay",
        };
        _db.Payments.Add(payment);
        delivery.PaymentId = payment.Id;
    }

    private async Task<PickupResultDto?> PickupResultAsync(Delivery d)
    {
        var results = await PickupResultsAsync(new[] { d });
        return results.GetValueOrDefault(d.RouteStopId);
    }

    /// <summary>Lo registrado en cada recogida, por parada.</summary>
    private async Task<Dictionary<Guid, PickupResultDto>> PickupResultsAsync(IReadOnlyCollection<Delivery> deliveries)
    {
        var stopIds = deliveries.Select(d => d.RouteStopId).ToList();
        var requests = await _db.RouteStops.AsNoTracking().Where(s => stopIds.Contains(s.Id) && s.PickupRequestId != null)
            .Select(s => new { s.Id, s.PickupRequest!.Code, s.PickupRequest.EstimatedTotal }).ToDictionaryAsync(s => s.Id);
        var deliveryIds = deliveries.Select(d => d.Id).ToList();
        var pieces = (await _db.ShipmentPieces.AsNoTracking().Where(p => deliveryIds.Contains(p.DeliveryItem!.DeliveryId))
                .OrderBy(p => p.Seq).Select(p => new { p.DeliveryItem!.DeliveryId, p.Code, p.DeliveryItem.Description }).ToListAsync())
            .ToLookup(p => p.DeliveryId, p => new PickupPieceDto(p.Code, p.Description));
        return deliveries.Where(d => requests.ContainsKey(d.RouteStopId)).ToDictionary(d => d.RouteStopId, d =>
        {
            var (request, total, surcharge) = (requests[d.RouteStopId], ItemsTotal(d), d.Surcharge ?? 0m);
            return new PickupResultDto(Pickups.DisplayCode(request.Code), total, surcharge, total + surcharge,
                request.EstimatedTotal, total - request.EstimatedTotal, d.PaymentMethod, d.PaymentAmount ?? 0m,
                IsPaymentPending(d), d.PaymentReference, pieces[d.Id].ToList());
        });
    }

    // ── Estado de la solicitud cuando cambia la ruta ─────────────────────────

    private async Task MarkRequestsSkippedAsync(IEnumerable<RouteStop> stops)
    {
        var ids = stops.Where(s => s.PickupRequestId.HasValue).Select(s => s.PickupRequestId!.Value).ToList();
        if (ids.Count == 0) return;
        foreach (var p in await _db.PickupRequests.Where(p => ids.Contains(p.Id) && p.Status == PickupRequestStatuses.Scheduled).ToListAsync())
        {
            p.Status = PickupRequestStatuses.Skipped;
            p.UpdatedAt = DateTime.UtcNow;
        }
    }

    /// <summary>La ruta ya no recogerá: lo que no llegó a atender vuelve al grupo sin ruta, para que nadie se quede esperando.</summary>
    private async Task ReturnRequestsToPoolAsync(DeliveryRoute route, bool includeScheduled)
    {
        var requests = await _db.PickupRequests.Where(p => p.AffiliateId == route.AffiliateId && p.DeliveryRouteId == route.Id
            && (p.Status == PickupRequestStatuses.Received || (includeScheduled && p.Status == PickupRequestStatuses.Scheduled))).ToListAsync();
        foreach (var p in requests)
        {
            p.Status = PickupRequestStatuses.Received;
            p.DeliveryRouteId = null;
            p.UpdatedAt = DateTime.UtcNow;
        }
    }

    // ── Lectura ──────────────────────────────────────────────────────────────

    /// <summary>
    /// Lo que la lectura de paradas necesita además de la parada: las solicitudes de recogida (y si toca enmascarar el teléfono)
    /// y la prueba de entrega de las paradas atendidas. Sin recogidas ni paradas atendidas no toca la base.
    /// </summary>
    private sealed record PickupContext(Dictionary<Guid, PickupRequest> Requests, EmbarquesSettingsDto Settings, Dictionary<Guid, StopProofDto>? Proofs = null)
    {
        public static readonly PickupContext Empty = new(new(), EmbarquesSettings.Defaults);
    }

    private async Task<PickupContext> LoadPickupsAsync(Guid affiliateId, IEnumerable<RouteStop> stops)
    {
        var list = stops as IReadOnlyCollection<RouteStop> ?? stops.ToList();
        var proofs = await LoadProofsAsync(affiliateId, list);
        var ids = list.Where(s => s.PickupRequestId.HasValue).Select(s => s.PickupRequestId!.Value).ToList();
        if (ids.Count == 0) return proofs.Count == 0 ? PickupContext.Empty : PickupContext.Empty with { Proofs = proofs };
        var requests = await _db.PickupRequests.AsNoTracking().Include(p => p.Lines).ThenInclude(l => l.CargoRate).Include(p => p.DestinationZone)
            .Where(p => p.AffiliateId == affiliateId && ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id);
        var settings = await _db.Affiliates.AsNoTracking().Where(a => a.Id == affiliateId).Select(a => a.Settings).FirstOrDefaultAsync();
        return new PickupContext(requests, EmbarquesSettings.Parse(settings), proofs);
    }

    /// <summary>Constancia de cada parada atendida: la entrega más reciente con quién recibió, firma o fotos. Por llave de parada.</summary>
    private async Task<Dictionary<Guid, StopProofDto>> LoadProofsAsync(Guid affiliateId, IReadOnlyCollection<RouteStop> stops)
    {
        var visited = stops.Where(s => s.Status == "visited").Select(s => s.Id).ToList();
        if (visited.Count == 0) return new();
        var rows = await _db.Deliveries.AsNoTracking()
            .Where(d => d.AffiliateId == affiliateId && visited.Contains(d.RouteStopId)
                && ((d.ReceivedBy != null && d.ReceivedBy != "") || d.SignatureUrl != null || d.PhotosJson != null))
            .Select(d => new { d.Id, d.RouteStopId, d.DeliveredAt, d.ReceivedBy, d.SignedByName, d.SignatureUrl, d.PhotosJson })
            .ToListAsync();
        return rows.GroupBy(d => d.RouteStopId).ToDictionary(g => g.Key, g =>
        {
            var d = g.OrderByDescending(x => x.DeliveredAt).First();
            return new StopProofDto(d.Id, d.DeliveredAt, d.ReceivedBy, d.SignedByName, d.SignatureUrl, DeliveryProof.PhotosFrom(d.PhotosJson) ?? Array.Empty<string>());
        });
    }

    private static RouteStopDto StopDto(RouteStop s, Customer? c, PickupContext pickups)
    {
        if (s.PickupRequestId is { } id && pickups.Requests.TryGetValue(id, out var p))
        {
            var phone = s.Status != "pending" && pickups.Settings.HidePhoneOnClose ? Pickups.MaskPhone(p.SenderPhone) : p.SenderPhone;
            return new RouteStopDto(s.Id, null, p.SenderName, phone, p.SenderAddress, s.SortOrder, s.Status, s.VisitedAt, s.Notes,
                s.ArrivedAt, s.DepartedAt, null, null, s.Kind, p.Id, p.Code, Proof: pickups.Proofs?.GetValueOrDefault(s.Id));
        }
        // Parada de servicio: la sede de la orden manda en la dirección y el punto (equipo instalado en una sucursal).
        var site = s.WorkOrder?.CustomerSite;
        return new RouteStopDto(s.Id, s.CustomerId, c?.Name ?? "—", site?.ContactPhone ?? c?.Phone, site?.Address ?? c?.Address,
            s.SortOrder, s.Status, s.VisitedAt, s.Notes,
            s.ArrivedAt, s.DepartedAt, site?.GpsLat ?? c?.GpsLat, site?.GpsLng ?? c?.GpsLng, s.Kind,
            OrderId: s.OrderId, OrderCode: s.OrderId is { } oid ? oid.ToString("N")[..8].ToUpperInvariant() : null,
            WorkOrderId: s.WorkOrderId, WorkOrderType: s.WorkOrder?.Type, WorkOrderStatus: s.WorkOrder?.Status,
            WorkOrderTitle: s.WorkOrder?.Title, SiteName: site?.Name,
            // Pedido con pago contra entrega aún sin cobrar: lo que el chofer cobra en la puerta. Si ya está pagado, nada.
            OrderAmountDue: s.Order is { } o && o.PaymentMethod == OrderService.PayAtPickupMethod && o.CollectedAt is null ? o.Total : null,
            Proof: pickups.Proofs?.GetValueOrDefault(s.Id));
    }

    /// <summary>Lo declarado y lo registrado de cada recogida, más el tarifario y las formas de cobro, para la hoja del chofer.</summary>
    private async Task<(Dictionary<Guid, DriverPickupDto> ByStop, DriverCargoDto? Cargo)> DriverPickupsAsync(
        DeliveryRoute route, PickupContext pickups, IReadOnlyCollection<Delivery> deliveries)
    {
        if (pickups.Requests.Count == 0) return (new(), null);
        var results = await PickupResultsAsync(deliveries);
        var stopIds = route.Stops.Where(s => s.PickupRequestId.HasValue).Select(s => s.Id).ToList();
        var notified = (await _db.NotificationDeliveries.AsNoTracking()
            .Where(n => n.RouteStopId != null && stopIds.Contains(n.RouteStopId.Value) && n.EventKind == NotificationEventKinds.EnRoute)
            .Select(n => n.RouteStopId!.Value).Distinct().ToListAsync()).ToHashSet();
        var byStop = route.Stops.Where(s => s.PickupRequestId is { } id && pickups.Requests.ContainsKey(id)).ToDictionary(s => s.Id, s =>
        {
            var p = pickups.Requests[s.PickupRequestId!.Value];
            return new DriverPickupDto(p.Id, Pickups.DisplayCode(p.Code), PickupRequestService.LineDtos(p), p.EstimatedTotal,
                PickupRequestService.NeedsQuote(p), p.RecipientName, p.DestinationZoneId, p.DestinationZone?.Name,
                p.CustomerId is not null, p.PhotoPath, notified.Contains(s.Id), results.GetValueOrDefault(s.Id));
        });

        // Activas, más las apagadas que alguien ya declaró: esas se siguen cobrando.
        var declared = pickups.Requests.Values.SelectMany(p => p.Lines).Where(l => l.CargoRateId.HasValue).Select(l => l.CargoRateId!.Value).ToList();
        var rates = await _db.CargoRates.AsNoTracking()
            .Where(c => c.AffiliateId == route.AffiliateId && (c.IsActive || declared.Contains(c.Id)))
            .OrderBy(c => c.SortOrder).ThenBy(c => c.Name).ToListAsync();
        var s = pickups.Settings;
        return (byStop, new DriverCargoDto(rates.Select(EmbarquesService.ToDto).ToList(), s.PaymentMethods, s.PayAtDestinationSurcharge,
            s.PaymentMethods.Contains(EmbarquesPaymentMethods.Zelle) ? s.ZelleContact : null,
            s.PaymentMethods.Contains(EmbarquesPaymentMethods.CashApp) ? s.CashAppTag : null));
    }

    /// <summary>Agrega al cuadre lo de Embarques. Sin recogidas lo devuelve igual, con los campos nuevos en cero.</summary>
    private async Task<RouteReconciliationDto> WithPickupsAsync(RouteReconciliationDto dto, DeliveryRoute route, List<Delivery> deliveries)
    {
        var pickupStops = route.Stops.Where(s => s.PickupRequestId.HasValue).ToDictionary(s => s.Id);
        if (pickupStops.Count == 0) return dto;

        var context = await LoadPickupsAsync(route.AffiliateId, pickupStops.Values);
        var done = deliveries.Where(d => pickupStops.ContainsKey(d.RouteStopId)).ToList();
        var ids = done.Select(d => d.Id).ToList();
        decimal Confirmed(string method) => done.Where(d => d.PaymentMethod == method && d.PaymentConfirmedAt is not null).Sum(d => d.PaymentAmount ?? 0m);
        var toConfirm = done.Where(IsPaymentPending).ToList();

        return dto with
        {
            SalesTotal = dto.SalesTotal + done.Sum(d => d.Surcharge ?? 0m),
            CollectedAtDestination = done.Where(d => d.PaymentMethod == EmbarquesPaymentMethods.PayAtDestination).Sum(d => d.PaymentAmount ?? 0m),
            CollectedZelle = Confirmed(EmbarquesPaymentMethods.Zelle),
            CollectedCashApp = Confirmed(EmbarquesPaymentMethods.CashApp),
            PaymentsToConfirm = toConfirm.Count,
            AmountToConfirm = toConfirm.Sum(d => d.PaymentAmount ?? 0m),
            PackagesDeclared = context.Requests.Values.SelectMany(p => p.Lines).Sum(l => CargoQuoteCalculator.PackagesOf(l.CargoRate?.Unit, l.DeclaredQty)),
            PackagesCollected = await _db.ShipmentPieces.CountAsync(p => ids.Contains(p.DeliveryItem!.DeliveryId)),
            PickupPayments = done.Where(d => NeedsConfirmation(d.PaymentMethod)).OrderBy(d => pickupStops[d.RouteStopId].SortOrder).Select(d =>
            {
                var p = context.Requests[pickupStops[d.RouteStopId].PickupRequestId!.Value];
                return new PickupPaymentDto(d.RouteStopId, Pickups.DisplayCode(p.Code), p.SenderName, d.PaymentMethod!, d.PaymentAmount ?? 0m,
                    d.PaymentReference, d.PaymentProofPath, d.PaymentConfirmedAt);
            }).ToList(),
        };
    }

    private static string? Clip(string? value, int max)
    {
        var v = value?.Trim();
        return string.IsNullOrEmpty(v) ? null : v.Length > max ? v[..max] : v;
    }
}
