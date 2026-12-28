using System.Net;
using Maalca.Application.Common;
using Maalca.Application.Common.DTOs;
using Maalca.Application.Common.Interfaces;
using Maalca.Application.Services;
using Maalca.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Maalca.Tests.Integration;

/// <summary>Embarques de punta a punta contra Postgres: solicitud, parada, puerta, cobro, avisos, reclamo y cierre.</summary>
public class PickupFlowTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    private static string NewKey() => Guid.NewGuid().ToString();

    private static CreatePickupRequestRequest Ana(Company c, string? key = null, params PickupLineInput[] lines) => new(
        key ?? NewKey(), "Ana Rodríguez", "+1 607-555-0142", "412 W Water St, Elmira, NY", null,
        "Rosa Rodríguez", null, null, c.Santiago, lines.Length > 0 ? lines : [new PickupLineInput(c.Box, 3)], RouteCode: Company.RouteCode);

    private async Task<PublicPickupResultDto> SendAsync(Company c, CreatePickupRequestRequest? request = null)
    {
        await using var db = database.NewContext();
        return (await TestDatabase.Requests(db).CreatePublicAsync(c.Slug, request ?? Ana(c)))!;
    }

    private async Task<T> With<T>(Func<Maalca.Infrastructure.Data.AppDbContext, Task<T>> action)
    {
        await using var db = database.NewContext();
        return await action(db);
    }

    /// <summary>Pone las solicitudes en la ruta y la saca a la calle. Devuelve las paradas en orden.</summary>
    private async Task<IReadOnlyList<RouteStopDto>> StartRouteAsync(Company c, params int[] codes)
    {
        var ids = await With(db => db.PickupRequests.Where(p => p.AffiliateId == c.Id && codes.Contains(p.Code)).OrderBy(p => p.Code).Select(p => p.Id).ToListAsync());
        await With(db => TestDatabase.PickupRoutes(db).AddPickupStopsAsync(c.Id, c.RouteId, new AddPickupStopsRequest(ids), null));
        return (await With(db => TestDatabase.Routes(db).StartRouteAsync(c.Id, c.RouteId, new StartRouteRequest(), null)))!.Stops;
    }

    private Task<RegisterDeliveryResultDto?> RegisterAsync(Company c, Guid stopId, RegisterDeliveryRequest r) =>
        With(db => TestDatabase.Routes(db).RegisterDeliveryAsync(c.Id, c.RouteId, stopId, r, null, "chofer@example.com"));

    private Task<RouteReconciliationDto?> ReconcileAsync(Company c) => With(db => TestDatabase.Routes(db).GetReconciliationAsync(c.Id, c.RouteId));

    // ── Solicitud ────────────────────────────────────────────────────────────

    [DbFact]
    public async Task Public_request_is_priced_by_the_api_and_creates_no_customer()
    {
        var c = await Company.CreateAsync(database);
        var result = await SendAsync(c);
        Assert.Equal((225m, false), (result.EstimatedTotal, result.NeedsQuote));

        await using var db = database.NewContext();
        var saved = await db.PickupRequests.SingleAsync(p => p.AffiliateId == c.Id);
        Assert.Equal(("link", "received", (Guid?)null, (Guid?)c.Elmira), (saved.Channel, saved.Status, saved.CustomerId, saved.PickupZoneId));
        Assert.Equal(0, await db.Customers.CountAsync(x => x.AffiliateId == c.Id));
        Assert.Equal(result.TrackingToken, (await db.TrackingLinks.SingleAsync(l => l.PickupRequestId == saved.Id)).Token);
        // Ni el token de reclamo ni la clave quedan legibles en la base.
        Assert.NotEqual(result.ClaimToken, saved.ClaimTokenHash);
        Assert.Equal(Pickups.Hash(result.ClaimToken), saved.ClaimTokenHash);
    }

    [DbFact]
    public async Task Double_click_and_retry_leave_one_request_with_the_same_tokens()
    {
        var c = await Company.CreateAsync(database);
        var request = Ana(c);
        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => SendAsync(c, request)));
        Assert.Single(results.Distinct());

        // El reintento responde igual aunque la ruta ya no reciba solicitudes.
        await With(db => db.DeliveryRoutes.Where(r => r.Id == c.RouteId).ExecuteUpdateAsync(s => s.SetProperty(r => r.AcceptsPublicRequests, false)));
        Assert.Equal(results[0], await SendAsync(c, request));
        Assert.Equal(1, await With(db => db.PickupRequests.CountAsync(p => p.AffiliateId == c.Id)));
    }

    [DbFact]
    public async Task Simultaneous_requests_never_share_a_number()
    {
        var c = await Company.CreateAsync(database);
        var codes = (await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => SendAsync(c)))).Select(r => r.Code).Order();
        Assert.Equal(Enumerable.Range(1001, 8), codes);
    }

    [DbFact]
    public async Task Public_side_disappears_without_the_module()
    {
        var c = await Company.CreateAsync(database, withModule: false);
        await using var db = database.NewContext();
        var svc = TestDatabase.Requests(db);
        Assert.Null(await svc.GetFormAsync(c.Slug, null));
        Assert.Null(await svc.CreatePublicAsync(c.Slug, Ana(c)));
        Assert.Null(await svc.EstimateAsync(c.Slug, new PickupEstimateRequest([new PickupLineInput(c.Box, 1)])));
    }

    [DbFact]
    public async Task Honeypot_answers_ok_and_saves_nothing()
    {
        var c = await Company.CreateAsync(database);
        Assert.NotNull(await SendAsync(c, Ana(c) with { Website = "http://spam" }));
        Assert.Equal(0, await With(db => db.PickupRequests.CountAsync(p => p.AffiliateId == c.Id)));
    }

    [DbFact]
    public async Task Rejects_foreign_rates_photos_and_missing_id_when_the_company_asks_for_it()
    {
        var (mine, other) = (await Company.CreateAsync(database, """{"embarques":{"recipientIdPolicy":"at_request"}}"""), await Company.CreateAsync(database));
        await Assert.ThrowsAsync<ArgumentException>(() => SendAsync(mine)); // sin cédula
        var ok = Ana(mine) with { RecipientIdNumber = "001-0000000-1" };
        await Assert.ThrowsAsync<ArgumentException>(() => SendAsync(mine, ok with { Lines = [new PickupLineInput(other.Box, 1)] }));
        await Assert.ThrowsAsync<ArgumentException>(() => SendAsync(mine, ok with { DestinationZoneId = other.Santiago }));
        await Assert.ThrowsAsync<ArgumentException>(() => SendAsync(mine, ok with { PhotoPath = Pickups.NewPhotoPath(other.Id, Pickups.RequestPhoto, "image/png") }));
        await Assert.ThrowsAsync<ArgumentException>(() => SendAsync(mine, ok with { PhotoPath = $"embarques/{mine.Id}/requests/../../x.png" }));
        Assert.NotNull(await SendAsync(mine, ok with { PhotoPath = Pickups.NewPhotoPath(mine.Id, Pickups.RequestPhoto, "image/png") }));
    }

    [DbFact]
    public async Task Hourly_cap_stops_the_link_but_not_the_operator()
    {
        var c = await Company.CreateAsync(database);
        await With(async db =>
        {
            for (var i = 0; i < 120; i++)
                db.PickupRequests.Add(new PickupRequest { AffiliateId = c.Id, Code = i + 1, SenderName = "x", SenderPhone = "x", SenderAddress = "x", RecipientName = "x" });
            return await db.SaveChangesAsync();
        });
        await Assert.ThrowsAsync<InvalidOperationException>(() => SendAsync(c));
        var (request, _) = await With(db => TestDatabase.Requests(db).CreateByOperatorAsync(c.Id, Ana(c) with { Channel = "phone" }, null));
        Assert.Equal(("phone", 121), (request.Channel, request.Code));
    }

    // ── Paradas ──────────────────────────────────────────────────────────────

    [DbFact]
    public async Task Database_rejects_a_pickup_stop_with_a_customer()
    {
        var c = await Company.CreateAsync(database);
        await SendAsync(c);
        await using var db = database.NewContext();
        var customer = new Customer { AffiliateId = c.Id, Name = "Cliente" };
        db.Customers.Add(customer);
        await db.SaveChangesAsync();
        db.RouteStops.Add(new RouteStop
        {
            AffiliateId = c.Id, RouteId = c.RouteId, Kind = RouteStopKinds.Pickup, CustomerId = customer.Id,
            PickupRequestId = await db.PickupRequests.Where(p => p.AffiliateId == c.Id).Select(p => p.Id).SingleAsync(),
        });
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Contains("CK_RouteStop_KindSubject", error.InnerException!.Message);
    }

    [DbFact]
    public async Task A_request_cannot_ride_two_routes()
    {
        var c = await Company.CreateAsync(database);
        await SendAsync(c);
        var (id, second) = await With(async db =>
        {
            var route = new DeliveryRoute { AffiliateId = c.Id, Name = "Otra", RouteDate = DateOnly.FromDateTime(DateTime.UtcNow) };
            db.DeliveryRoutes.Add(route);
            await db.SaveChangesAsync();
            return (await db.PickupRequests.Where(p => p.AffiliateId == c.Id).Select(p => p.Id).SingleAsync(), route.Id);
        });
        async Task<bool> Try(Guid routeId)
        {
            try { await With(db => TestDatabase.PickupRoutes(db).AddPickupStopsAsync(c.Id, routeId, new AddPickupStopsRequest([id]), null)); return true; }
            catch (InvalidOperationException) { return false; }
        }
        Assert.Single(await Task.WhenAll(Try(c.RouteId), Try(second)), ok => ok);
        Assert.Equal(1, await With(db => db.RouteStops.CountAsync(s => s.PickupRequestId == id)));
    }

    // ── Puerta ───────────────────────────────────────────────────────────────

    [DbFact]
    public async Task Ana_declares_three_boxes_and_hands_over_two_and_a_bicycle()
    {
        var c = await Company.CreateAsync(database);
        var sent = await SendAsync(c);
        var stop = Assert.Single(await StartRouteAsync(c, sent.Code));
        Assert.Equal(("pickup", (Guid?)null, "Ana Rodríguez", "+1 607-555-0142"), (stop.Kind, stop.CustomerId, stop.CustomerName, stop.CustomerPhone));

        var declared = await With(db => db.PickupRequestLines.Where(l => l.PickupRequest!.AffiliateId == c.Id).Select(l => l.Id).SingleAsync());
        // El chofer manda un precio cualquiera: no cuenta, manda el tarifario.
        var register = new RegisterDeliveryRequest(
            [new DeliveryItemInput(null, "Caja", 2, 1m, c.Box, declared), new DeliveryItemInput(null, "Bicicleta", 4, 0m, c.CubicFoot)],
            PaymentMethod: "cash", IdempotencyKey: NewKey());
        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => RegisterAsync(c, stop.Id, register)));

        Assert.Single(results, r => !r!.Duplicate);
        Assert.All(results, r =>
        {
            Assert.Equal((202m, 202m, -23m), (r!.Pickup!.Total, r.Pickup.PaymentAmount, r.Pickup.Difference));
            Assert.Equal([$"{sent.Code}-1", $"{sent.Code}-2", $"{sent.Code}-3"], r.Pickup.Pieces.Select(p => p.Code));
        });

        await using var db = database.NewContext();
        var delivery = await db.Deliveries.Include(d => d.Items).SingleAsync(d => d.AffiliateId == c.Id);
        Assert.Null(delivery.CustomerId);
        Assert.Equal([declared, null], delivery.Items.OrderBy(i => i.CreatedAt).Select(i => i.PickupRequestLineId));
        Assert.Equal(1, await db.Payments.CountAsync(p => p.AffiliateId == c.Id));
        Assert.Equal("picked_up", (await db.PickupRequests.SingleAsync(p => p.AffiliateId == c.Id)).Status);

        // Cerrada la parada, el teléfono sale enmascarado en la ruta y en la hoja del chofer.
        var sheet = (await TestDatabase.Routes(db).GetDriverSheetAsync(c.Id, c.RouteId))!;
        Assert.Equal("607-•••-0142", sheet.Stops[0].Stop.CustomerPhone);
        Assert.Equal(3, sheet.Stops[0].Pickup!.Result!.Pieces.Count);
        Assert.Equal(["cash", "transfer", "pay_at_destination"], sheet.Cargo!.PaymentMethods);
        Assert.Equal(3, (await TestDatabase.PickupRoutes(db).GetLabelsAsync(c.Id, c.RouteId, stop.Id))!.Count);
    }

    [DbFact]
    public async Task Zelle_counts_only_after_the_owner_confirms_it()
    {
        var c = await Company.CreateAsync(database,
            """{"embarques":{"paymentMethods":["cash","zelle","pay_at_destination"],"zelleContact":"pagos@example.com","payAtDestinationSurcharge":5}}""");
        var (one, two) = (await SendAsync(c), await SendAsync(c));
        var stops = await StartRouteAsync(c, one.Code, two.Code);
        DeliveryItemInput[] boxes = [new(null, "Caja", 3, 0m, c.Box)];

        await Assert.ThrowsAsync<ArgumentException>(() => RegisterAsync(c, stops[0].Id, new(boxes, PaymentMethod: "zelle"))); // sin referencia ni foto
        await Assert.ThrowsAsync<ArgumentException>(() => RegisterAsync(c, stops[0].Id, new(boxes, PaymentMethod: "cashapp", PaymentReference: "x"))); // no activa
        var zelle = await RegisterAsync(c, stops[0].Id, new(boxes, PaymentMethod: "zelle", PaymentReference: "ZX-1"));
        Assert.True(zelle!.Pickup!.PaymentPending);
        var inRd = await RegisterAsync(c, stops[1].Id, new(boxes, PaymentMethod: "pay_at_destination"));
        Assert.Equal((225m, 15m, 240m), (inRd!.Pickup!.Total, inRd.Pickup.Surcharge, inRd.Pickup.PaymentAmount));

        var before = (await ReconcileAsync(c))!;
        Assert.Equal((0m, 0m, 1, 225m, 240m), (before.CollectedCash, before.CollectedZelle, before.PaymentsToConfirm, before.AmountToConfirm, before.CollectedAtDestination));
        Assert.Equal((465m, 6, 6), (before.SalesTotal, before.PackagesDeclared, before.PackagesCollected));
        Assert.Equal(0, await With(db => db.Payments.CountAsync(p => p.AffiliateId == c.Id)));

        Task<RouteReconciliationDto?> Confirm(bool received) =>
            With(db => TestDatabase.PickupRoutes(db).ConfirmPaymentAsync(c.Id, c.RouteId, stops[0].Id, received, null, null));
        await Task.WhenAll(Confirm(true), Confirm(true)); // doble toque
        var after = (await ReconcileAsync(c))!;
        Assert.Equal((0m, 225m, 0), (after.CollectedCash, after.CollectedZelle, after.PaymentsToConfirm));
        Assert.Equal(225m, await With(db => db.Payments.Where(p => p.AffiliateId == c.Id).SumAsync(p => p.Amount)));

        var undone = (await Confirm(false))!;
        Assert.Equal((0m, 1), (undone.CollectedZelle, undone.PaymentsToConfirm));
        Assert.Equal([-225m, 225m], await With(db => db.Payments.Where(p => p.AffiliateId == c.Id).OrderBy(p => p.Amount).Select(p => p.Amount).ToListAsync()));
        await Assert.ThrowsAsync<ArgumentException>(() => With(db =>
            TestDatabase.PickupRoutes(db).ConfirmPaymentAsync(c.Id, c.RouteId, stops[1].Id, true, null, null)));
    }

    [DbFact]
    public async Task Mixed_route_keeps_deliveries_exactly_as_before()
    {
        var c = await Company.CreateAsync(database);
        var customerId = await With(async db =>
        {
            var customer = new Customer { AffiliateId = c.Id, Name = "Colmado", Phone = "8095550100", Address = "Calle 1" };
            db.Customers.Add(customer);
            await db.SaveChangesAsync();
            return customer.Id;
        });
        var sent = await SendAsync(c);
        var requestId = await With(db => db.PickupRequests.Where(p => p.AffiliateId == c.Id).Select(p => p.Id).SingleAsync());
        await With(db => TestDatabase.PickupRoutes(db).AddPickupStopsAsync(c.Id, c.RouteId, new AddPickupStopsRequest([requestId]), null));
        // Agregar clientes después no borra la recogida ni repite el orden.
        await With(db => TestDatabase.Routes(db).UpdateRouteAsync(c.Id, c.RouteId,
            new UpsertRouteRequest("Elmira", DateOnly.FromDateTime(DateTime.UtcNow).AddDays(3), CustomerIds: [customerId]), null));
        var stops = (await With(db => TestDatabase.Routes(db).StartRouteAsync(c.Id, c.RouteId, new StartRouteRequest(), null)))!.Stops;
        Assert.Equal([("delivery", 1), ("pickup", 2)], stops.Select(s => (s.Kind, s.SortOrder)));

        var delivery = await RegisterAsync(c, stops[0].Id, new([new DeliveryItemInput(null, "Agua", 10, 2.5m)], PaymentAmount: 25m));
        Assert.Null(delivery!.Pickup);
        Assert.NotNull(delivery.Balance);
        await Assert.ThrowsAsync<InvalidOperationException>(() => With(db => TestDatabase.Routes(db).CloseRouteAsync(c.Id, c.RouteId, new CloseRouteRequest(), null)));
        var closed = (await With(db => TestDatabase.Routes(db).CloseRouteAsync(c.Id, c.RouteId, new CloseRouteRequest(MarkPendingAsSkipped: true), null)))!;
        Assert.Equal((25m, 25m, 0m, 1, 1), (closed.SalesTotal, closed.CollectedCash, closed.CollectedTransfer, closed.StopsVisited, closed.StopsSkipped));
        Assert.Equal(("skipped", "8095550100"), (
            await With(db => db.PickupRequests.Where(p => p.Id == requestId).Select(p => p.Status).SingleAsync()),
            (await With(db => TestDatabase.Routes(db).GetRouteAsync(c.Id, c.RouteId)))!.Stops[0].CustomerPhone));
    }

    [DbFact]
    public async Task Cancelling_the_route_returns_its_requests_to_the_pool()
    {
        var c = await Company.CreateAsync(database);
        await SendAsync(c);
        await SendAsync(c); // llegó por el enlace, nunca fue parada
        var first = await With(db => db.PickupRequests.Where(p => p.AffiliateId == c.Id).OrderBy(p => p.Code).Select(p => p.Id).FirstAsync());
        await With(db => TestDatabase.PickupRoutes(db).AddPickupStopsAsync(c.Id, c.RouteId, new AddPickupStopsRequest([first]), null));
        await With(db => TestDatabase.Routes(db).CancelRouteAsync(c.Id, c.RouteId, null));
        var requests = await With(db => db.PickupRequests.Where(p => p.AffiliateId == c.Id).ToListAsync());
        Assert.All(requests, p => Assert.Equal(("received", (Guid?)null), (p.Status, p.DeliveryRouteId)));
    }

    [DbFact]
    public async Task Operator_quotes_edits_and_takes_back_a_request()
    {
        var c = await Company.CreateAsync(database);
        await SendAsync(c, Ana(c, null, new PickupLineInput(null, 1, "Nevera")));
        await using var db = database.NewContext();
        var svc = TestDatabase.Requests(db);
        var pending = Assert.Single((await svc.ListAsync(c.Id, new PickupRequestFilter(HasRoute: false))).Items);
        Assert.Equal((0m, true), (pending.EstimatedTotal, pending.NeedsQuote));

        var quoted = (await svc.UpdateAsync(c.Id, pending.Id, new UpdatePickupRequestRequest(Lines: [new(null, 1, "Nevera", 180m), new(c.Box, 1)])))!;
        Assert.Equal((255m, false), (quoted.EstimatedTotal, quoted.NeedsQuote));
        await With(x => TestDatabase.PickupRoutes(x).AddPickupStopsAsync(c.Id, c.RouteId, new AddPickupStopsRequest([pending.Id]), null));
        db.ChangeTracker.Clear();
        var back = (await svc.UpdateAsync(c.Id, pending.Id, new UpdatePickupRequestRequest(Status: "received")))!;
        Assert.Equal(("received", (Guid?)null), (back.Status, back.DeliveryRouteId));
        Assert.Equal(0, await db.RouteStops.CountAsync(s => s.PickupRequestId == pending.Id));
        Assert.Null(await svc.UpdateAsync((await Company.CreateAsync(database)).Id, pending.Id, new UpdatePickupRequestRequest(Status: "cancelled")));
    }

    // ── Reclamo ──────────────────────────────────────────────────────────────

    [DbFact]
    public async Task Claim_needs_its_own_token_and_works_once()
    {
        var c = await Company.CreateAsync(database);
        var sent = await SendAsync(c);
        Task<ClaimPickupResultDto?> Claim(string token) => With(db => TestDatabase.Requests(db).ClaimAsync(c.Slug, "supabase-ana", token));

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Claim(sent.TrackingToken));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Claim(sent.ClaimToken)); // sin cuenta
        await With(async db =>
        {
            db.StoreCustomers.Add(new StoreCustomer { AffiliateId = c.Id, SupabaseUserId = "supabase-ana", Email = "ana@example.com", Name = "Ana", Status = "pending" });
            return await db.SaveChangesAsync();
        });
        await Assert.ThrowsAsync<InvalidOperationException>(() => Claim(sent.ClaimToken)); // sin aprobar no gasta el token
        await With(db => db.StoreCustomers.Where(s => s.AffiliateId == c.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, "approved")));

        Assert.Equal(210m, (await Claim(sent.ClaimToken))!.EstimatedTotal); // 3 × $70, precio de registrado
        await Assert.ThrowsAsync<InvalidOperationException>(() => Claim(sent.ClaimToken));
        Assert.Null(await Claim("no-existe"));
        await using var check = database.NewContext();
        var saved = await check.PickupRequests.SingleAsync(p => p.AffiliateId == c.Id);
        Assert.Equal((await check.StoreCustomers.SingleAsync(s => s.AffiliateId == c.Id)).CustomerId, saved.CustomerId);
        Assert.NotNull(saved.CustomerId);

        var stop = Assert.Single(await StartRouteAsync(c, sent.Code));
        var door = await RegisterAsync(c, stop.Id, new([new DeliveryItemInput(null, "Caja", 3, 0m, c.Box)], PaymentMethod: "cash"));
        Assert.Equal(210m, door!.Pickup!.Total);
    }

    // ── Seguimiento y avisos ─────────────────────────────────────────────────

    [DbFact]
    public async Task Tracking_follows_the_steps_without_personal_data()
    {
        var c = await Company.CreateAsync(database);
        var sent = await SendAsync(c);
        Task<PickupTrackingDto?> Track() => With(db => TestDatabase.Requests(db).GetTrackingAsync(sent.TrackingToken));

        Assert.Equal("received", (await Track())!.CurrentStep);
        var stop = Assert.Single(await StartRouteAsync(c, sent.Code));
        var next = (await Track())!;
        Assert.Equal(("scheduled", true, 0), (next.CurrentStep, next.IsNext, next.StopsBefore));
        await RegisterAsync(c, stop.Id, new([new DeliveryItemInput(null, "Caja", 2, 0m, c.Box)], PaymentMethod: "cash"));
        var done = (await Track())!;
        Assert.Equal(("picked_up", 150m, 2), (done.CurrentStep, done.Receipt!.Total, done.Receipt.Pieces.Count));

        var json = System.Text.Json.JsonSerializer.Serialize(done);
        foreach (var secret in new[] { "555", "Water St", "Ana", "Rosa" }) Assert.DoesNotContain(secret, json);
        Assert.Null(await With(db => TestDatabase.Requests(db).GetTrackingAsync("nada")));
    }

    [DbFact]
    public async Task En_route_notice_goes_out_once_even_if_the_queue_resends()
    {
        var c = await Company.CreateAsync(database, """{"embarques":{"autoNotifyNextStop":true}}""");
        var (one, two) = (await SendAsync(c), await SendAsync(c));
        foreach (var s in new[] { one, two })
            Assert.True(await With(db => TestDatabase.Requests(db).SubscribeAsync(s.TrackingToken, new TrackingSubscribeRequest("email", Email: "Ana@Example.com"))));
        var stops = await StartRouteAsync(c, one.Code, two.Code);

        await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => With(db => TestDatabase.PickupRoutes(db).NotifyEnRouteAsync(c.Id, c.RouteId, stops[0].Id))));
        await RegisterAsync(c, stops[0].Id, new([new DeliveryItemInput(null, "Caja", 1, 0m, c.Box)], PaymentMethod: "cash")); // avisa sola a la segunda
        await With(db => TestDatabase.PickupRoutes(db).NotifyEnRouteAsync(c.Id, c.RouteId, stops[1].Id)); // el chofer toca igual

        var queued = await With(db => db.NotificationDeliveries.Where(d => d.RouteStop!.RouteId == c.RouteId)
            .Select(d => new { d.EventKind, Stop = d.RouteStop!.SortOrder }).ToListAsync());
        Assert.Equal(["en_route-1", "en_route-2", "picked_up-1", "scheduled-1", "scheduled-2"], queued.Select(q => $"{q.EventKind}-{q.Stop}").Order());

        var web = new FakeWeb();
        Environment.SetEnvironmentVariable("MAALCA_WEB_URL", "https://web.test");
        Environment.SetEnvironmentVariable("INTERNAL_NOTIFICATIONS_SECRET", "s");
        Task<int> Process() => With(db => new PickupNotificationSender(db, web, new NoTestMode(), NullLogger<PickupNotificationSender>.Instance).ProcessPendingAsync(default));
        web.Status = HttpStatusCode.BadGateway;
        Assert.Equal(0, await Process());
        web.Status = HttpStatusCode.OK;
        Assert.Equal(0, await Process()); // recién falló: espera antes de reintentar
        await With(db => db.NotificationDeliveries.Where(d => d.SentAt == null).ExecuteUpdateAsync(s => s.SetProperty(d => d.UpdatedAt, DateTime.UtcNow.AddMinutes(-3))));
        web.Calls = 0;
        Assert.Equal(5, (await Task.WhenAll(Process(), Process())).Sum()); // dos instancias a la vez
        Assert.Equal(5, web.Calls);
        Assert.Equal(0, await Process());
    }

    private sealed class FakeWeb : HttpMessageHandler, IHttpClientFactory
    {
        public int Calls;
        public HttpStatusCode Status;
        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref Calls);
            return Task.FromResult(new HttpResponseMessage(Status) { Content = new StringContent("{}") });
        }
    }

    private sealed class NoTestMode : ITestModeHeader
    {
        public Task ApplyAsync(HttpRequestMessage request, Guid affiliateId) => Task.CompletedTask;
    }

    // ── Anuncio ──────────────────────────────────────────────────────────────

    [DbFact]
    public async Task Announcement_builds_a_link_that_does_not_change()
    {
        var c = await Company.CreateAsync(database);
        var routeId = await With(async db =>
        {
            var route = new DeliveryRoute { AffiliateId = c.Id, Name = "Elmira", RouteDate = new DateOnly(2030, 1, 19) };
            db.DeliveryRoutes.Add(route);
            await db.SaveChangesAsync();
            return route.Id;
        });
        Task<RouteAnnouncementDto?> Put(UpdateRouteAnnouncementRequest r) => With(db => TestDatabase.PickupRoutes(db).UpdateAnnouncementAsync(c.Id, routeId, r, null));

        await Assert.ThrowsAsync<ArgumentException>(() => Put(new(true)));
        var on = (await Put(new(true, c.Elmira, new(9, 0), new(14, 0))))!;
        Assert.Equal("elm19-2", on.PublicCode); // elm19 ya es de la otra ruta
        Assert.Contains("el sábado 19 de enero recogemos en Elmira, de 9:00 AM a 2:00 PM", on.TextEs);
        Assert.EndsWith($"/{c.Slug}/r/elm19-2", on.Url);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Put(new(true, c.Elmira, PublicCode: "ELM19")));
        Assert.Null((await Put(new(false, c.Elmira)))!.Url);
        Assert.Equal("elm19-2", (await Put(new(true, c.Elmira)))!.PublicCode);
    }
}
