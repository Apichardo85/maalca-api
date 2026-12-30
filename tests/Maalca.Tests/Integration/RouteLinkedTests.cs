using System.Reflection;
using Maalca.Application.Common.DTOs;
using Maalca.Application.Common.Interfaces;
using Maalca.Application.Common.Payments;
using Maalca.Application.Equipment;
using Maalca.Application.Inventory;
using Maalca.Application.Services;
using Maalca.Domain.Entities;
using Maalca.Domain.Enums;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Tests.Integration;

/// <summary>Rutas y flota, R1: paradas con pedido u orden de servicio, tripulación, prueba de entrega y chofer con llave.</summary>
public class RouteLinkedTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    private sealed record Store(Guid Aid, Guid ItemId, Guid CustomerId, Guid DriverId, Guid TechId);

    private async Task<Store> NewStoreAsync(params string[] serials)
    {
        await using var db = database.NewContext();
        var a = new Affiliate
        {
            Id = Guid.NewGuid(), Name = "Brechen Ejemplo", Slug = $"rt-{Guid.NewGuid():N}", BusinessType = BusinessType.Retail,
            Published = true, IsActive = true, Settings = "{}", Country = "DO", Currency = "USD", Timezone = "America/Santo_Domingo",
        };
        var item = new InventoryItem
        {
            AffiliateId = a.Id, Name = "Monitor de signos vitales", Quantity = 0, UnitPrice = 900m, TrackStock = true,
            IsPubliclyVisible = true, Status = "Active",
        };
        var customer = new Customer { AffiliateId = a.Id, Name = "Clínica San Rafael", Address = "Av. Duarte 10" };
        var driver = new TeamMember { AffiliateId = a.Id, Name = "Chofer Uno", Role = "Staff", JoinDate = DateTime.UtcNow };
        var tech = new TeamMember { AffiliateId = a.Id, Name = "Técnica Dos", Role = "Staff", JoinDate = DateTime.UtcNow };
        db.AddRange(a, item, customer, driver, tech);
        await db.SaveChangesAsync();
        var units = new InventoryUnitService(db);
        await units.SetTrackingAsync(a.Id, item.Id, new TrackingRequest(InventoryTrackingModes.Serial), "test");
        if (serials.Length > 0)
            await units.CreateReceiptAsync(a.Id, new CreateReceiptRequest(
                new[] { new ReceiptLineRequest(item.Id, serials.Length, 500m, Serials: serials) }, Reference: "FAC-RT"), "test");
        return new Store(a.Id, item.Id, customer.Id, driver.Id, tech.Id);
    }

    private async Task<Guid> SellAsync(Store s, int qty = 1)
    {
        await using var db = database.NewContext();
        var dto = await Orders(db).CreatePosOrderAsync(s.Aid, new CreatePosOrderRequest(
            new[] { new OrderItemDto(s.ItemId.ToString(), "Monitor de signos vitales", 900m, qty) }, 900m * qty, 0m, 900m * qty, null, null, "USD", "Cash",
            CustomerId: s.CustomerId));
        return dto!.Id;
    }

    private async Task<Guid> NewRouteAsync(Store s)
    {
        await using var db = database.NewContext();
        var route = await TestDatabase.Routes(db).CreateRouteAsync(s.Aid,
            new UpsertRouteRequest("Ruta Este", DateOnly.FromDateTime(DateTime.UtcNow), DriverId: s.DriverId), "test");
        return route.Id;
    }

    [DbFact]
    public async Task An_order_stop_delivers_the_order_with_proof_and_serial_without_moving_stock_again()
    {
        var s = await NewStoreAsync("SN-1", "SN-2");
        var orderId = await SellAsync(s);
        var routeId = await NewRouteAsync(s);

        await using (var db = database.NewContext())
        {
            var routes = TestDatabase.Routes(db);
            var unrouted = await routes.GetUnroutedAsync(s.Aid);
            Assert.Contains(unrouted.Orders, o => o.Id == orderId);

            var route = await routes.AddStopAsync(s.Aid, routeId, new AddRouteStopRequest(OrderId: orderId), "test");
            var stop = Assert.Single(route!.Stops);
            Assert.Equal(orderId, stop.OrderId);
            Assert.Equal(s.CustomerId, stop.CustomerId);
            Assert.Null(stop.OrderAmountDue); // ya cobrado: el chofer no cobra en la puerta
            Assert.DoesNotContain((await routes.GetUnroutedAsync(s.Aid)).Orders, o => o.Id == orderId);
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                routes.AddStopAsync(s.Aid, routeId, new AddRouteStopRequest(OrderId: orderId), "test"));
        }

        decimal before;
        await using (var db = database.NewContext())
            before = (await db.InventoryItems.SingleAsync(i => i.Id == s.ItemId)).Quantity;

        await using (var db = database.NewContext())
        {
            var routes = TestDatabase.Routes(db);
            await routes.StartRouteAsync(s.Aid, routeId, new StartRouteRequest(), "test");
            var stopId = (await routes.GetRouteAsync(s.Aid, routeId))!.Stops.Single().Id;
            await Assert.ThrowsAsync<ArgumentException>(() => routes.RegisterDeliveryAsync(s.Aid, routeId, stopId,
                new RegisterDeliveryRequest(SignedByName: "Ana", SignatureUrl: "http://inseguro.test/firma.png"), "test", "Chofer Uno"));
            var result = await routes.RegisterDeliveryAsync(s.Aid, routeId, stopId, new RegisterDeliveryRequest(
                ReceivedBy: "Ana Pérez", SignedByName: "Ana Pérez", SignatureUrl: "https://media.test/firma.png",
                Photos: new[] { "https://media.test/foto1.jpg" }), "test", "Chofer Uno");
            Assert.NotNull(result);
            Assert.Equal(orderId, result!.Delivery.OrderId);
            var line = Assert.Single(result.Delivery.Items);
            Assert.NotNull(line.AssetId);
            Assert.Equal("https://media.test/firma.png", result.Delivery.SignatureUrl);
        }

        await using (var db = database.NewContext())
        {
            Assert.Equal(before, (await db.InventoryItems.SingleAsync(i => i.Id == s.ItemId)).Quantity);
            Assert.Equal(OrderStatus.Fulfilled, (await db.Orders.SingleAsync(o => o.Id == orderId)).Status);
            var asset = await db.Assets.SingleAsync(a => a.OrderId == orderId);
            var delivered = await db.AssetEvents.SingleAsync(e => e.AssetId == asset.Id && e.Type == AssetEventTypes.Delivered);
            Assert.NotNull(delivered.DeliveryId);
            Assert.Equal(s.CustomerId, delivered.CustomerId);
            Assert.Equal("visited", (await db.RouteStops.SingleAsync(x => x.RouteId == routeId)).Status);
        }

        // La constancia se ve en el detalle de la ruta del panel, por llave de parada.
        await using (var db = database.NewContext())
        {
            var proof = (await TestDatabase.Routes(db).GetRouteAsync(s.Aid, routeId))!.Stops.Single().Proof;
            Assert.NotNull(proof);
            Assert.Equal("Ana Pérez", proof!.SignedByName);
            Assert.Equal("https://media.test/firma.png", proof.SignatureUrl);
            Assert.Single(proof.Photos);
        }
    }

    [DbFact]
    public async Task A_plain_stop_can_be_delivered_with_only_the_proof()
    {
        var s = await NewStoreAsync();
        var routeId = await NewRouteAsync(s);
        await using var db = database.NewContext();
        var routes = TestDatabase.Routes(db);
        await routes.UpdateRouteAsync(s.Aid, routeId, new UpsertRouteRequest("Ruta Este", DateOnly.FromDateTime(DateTime.UtcNow),
            DriverId: s.DriverId, CustomerIds: new[] { s.CustomerId }), "test");
        await routes.StartRouteAsync(s.Aid, routeId, new StartRouteRequest(), "test");
        var stopId = (await routes.GetRouteAsync(s.Aid, routeId))!.Stops.Single().Id;

        // Sin nada que conste, sigue rechazada.
        await Assert.ThrowsAsync<ArgumentException>(() =>
            routes.RegisterDeliveryAsync(s.Aid, routeId, stopId, new RegisterDeliveryRequest(), "test", "Chofer Uno"));
        var result = await routes.RegisterDeliveryAsync(s.Aid, routeId, stopId, new RegisterDeliveryRequest(
            ReceivedBy: "Recepción", SignedByName: "Luis Gómez", SignatureUrl: "https://media.test/firma2.png"), "test", "Chofer Uno");
        Assert.NotNull(result);
        Assert.Empty(result!.Delivery.Items);
        var stop = (await routes.GetRouteAsync(s.Aid, routeId))!.Stops.Single();
        Assert.Equal("visited", stop.Status);
        Assert.Equal("Recepción", stop.Proof!.ReceivedBy);
        Assert.Empty(stop.Proof.Photos);
    }

    [DbFact]
    public async Task A_service_stop_is_closed_by_its_work_order_and_the_crew_technician_sees_the_route()
    {
        var s = await NewStoreAsync();
        var routeId = await NewRouteAsync(s);
        Guid workOrderId;
        await using (var db = database.NewContext())
        {
            var w = new WorkOrder { AffiliateId = s.Aid, Type = WorkOrderTypes.Installation, CustomerId = s.CustomerId, Title = "Instalar monitor" };
            db.WorkOrders.Add(w);
            await db.SaveChangesAsync();
            workOrderId = w.Id;

            var routes = TestDatabase.Routes(db);
            var crewed = await routes.SetCrewAsync(s.Aid, routeId, new SetRouteCrewRequest(new[]
                { new RouteCrewInput(s.DriverId, "driver"), new RouteCrewInput(s.TechId, "technician") }), "test");
            Assert.Equal(2, crewed!.Crew!.Count);
            var route = await routes.AddStopAsync(s.Aid, routeId, new AddRouteStopRequest(WorkOrderId: workOrderId), "test");
            var stop = Assert.Single(route!.Stops);
            Assert.Equal("service", stop.Kind);
            Assert.Equal(workOrderId, stop.WorkOrderId);
            Assert.Single(await routes.GetRoutesAsync(s.Aid, null, null, null, restrictDriverId: s.TechId));
        }

        await using (var db = database.NewContext())
        {
            var w = await db.WorkOrders.SingleAsync(x => x.Id == workOrderId);
            Assert.Equal(s.TechId, w.AssignedTeamMemberId);
            var routes = TestDatabase.Routes(db);
            await routes.StartRouteAsync(s.Aid, routeId, new StartRouteRequest(), "test");
            var stopId = (await routes.GetRouteAsync(s.Aid, routeId))!.Stops.Single().Id;
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                routes.RegisterDeliveryAsync(s.Aid, routeId, stopId, new RegisterDeliveryRequest(ReceivedBy: "x"), "test", "Chofer Uno"));
            await new WorkOrderService(db).CompleteAsync(s.Aid, workOrderId, new CompleteWorkOrderRequest(ResolutionNotes: "Instalado"), s.TechId, "test");
        }

        await using (var check = database.NewContext())
            Assert.Equal("visited", (await check.RouteStops.SingleAsync(x => x.RouteId == routeId)).Status);
    }

    [DbFact]
    public async Task Cancelling_the_route_puts_the_order_back_to_route()
    {
        var s = await NewStoreAsync("SN-9");
        var orderId = await SellAsync(s);
        var routeId = await NewRouteAsync(s);
        await using var db = database.NewContext();
        var routes = TestDatabase.Routes(db);
        await routes.AddStopAsync(s.Aid, routeId, new AddRouteStopRequest(OrderId: orderId), "test");
        await routes.CancelRouteAsync(s.Aid, routeId, "test");
        Assert.Contains((await routes.GetUnroutedAsync(s.Aid)).Orders, o => o.Id == orderId);
        var other = await NewRouteAsync(s);
        Assert.Single((await routes.AddStopAsync(s.Aid, other, new AddRouteStopRequest(OrderId: orderId), "test"))!.Stops);
    }

    [DbFact]
    public async Task Editing_the_customer_list_keeps_order_and_service_stops()
    {
        var s = await NewStoreAsync("SN-7");
        var orderId = await SellAsync(s);
        var routeId = await NewRouteAsync(s);
        await using var db = database.NewContext();
        var other = new Customer { AffiliateId = s.Aid, Name = "Farmacia Luz" };
        db.Customers.Add(other);
        await db.SaveChangesAsync();
        var routes = TestDatabase.Routes(db);
        await routes.AddStopAsync(s.Aid, routeId, new AddRouteStopRequest(OrderId: orderId), "test");
        var route = await routes.UpdateRouteAsync(s.Aid, routeId, new UpsertRouteRequest("Ruta Este", DateOnly.FromDateTime(DateTime.UtcNow),
            DriverId: s.DriverId, CustomerIds: new[] { other.Id }), "test");
        Assert.Equal(2, route!.Stops.Count);
        Assert.Equal(other.Id, route.Stops.OrderBy(x => x.SortOrder).First().CustomerId);
        Assert.Equal(orderId, route.Stops.OrderBy(x => x.SortOrder).Last().OrderId);
    }

    [DbFact]
    public async Task A_member_with_history_is_deactivated_instead_of_deleted()
    {
        var s = await NewStoreAsync();
        await NewRouteAsync(s);
        await using var db = database.NewContext();
        var team = new TeamService(db);
        Assert.True(await team.DeleteTeamMemberAsync(s.Aid, s.DriverId));
        Assert.True(await team.DeleteTeamMemberAsync(s.Aid, s.TechId));
        await using var check = database.NewContext();
        Assert.False((await check.TeamMembers.SingleAsync(t => t.Id == s.DriverId)).IsActive);
        Assert.False(await check.TeamMembers.AnyAsync(t => t.Id == s.TechId));
    }

    private static OrderService Orders(AppDbContext db) => new(
        db, Silent<IOrderNotificationService>(), Silent<IOrderRealtimeNotifier>(), Silent<IPaymentProviderResolver>(), new CustomerService(db));

    private static T Silent<T>() where T : class => DispatchProxy.Create<T, StockLedgerTests.SilentProxy>();
}
