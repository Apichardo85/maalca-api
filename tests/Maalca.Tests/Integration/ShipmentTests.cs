using System.Reflection;
using Maalca.Application.Common.DTOs;
using Maalca.Application.Common.Interfaces;
using Maalca.Application.Common.Payments;
using Maalca.Application.Services;
using Maalca.Domain.Entities;
using Maalca.Domain.Enums;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Tests.Integration;

/// <summary>Rutas y flota, R4: transportistas del negocio (Domex), envíos por pedido y lo que ve el cliente en su enlace.</summary>
public class ShipmentTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    private async Task<(Guid Aid, Guid CustomerId, Guid OrderId, string Token)> NewOrderAsync()
    {
        await using var db = database.NewContext();
        var a = new Affiliate
        {
            Id = Guid.NewGuid(), Name = "Brechen Ejemplo", Slug = $"sh-{Guid.NewGuid():N}", BusinessType = BusinessType.Retail,
            Published = true, IsActive = true, Settings = "{}", Country = "DO", Currency = "USD", Timezone = "America/Santo_Domingo",
        };
        var item = new InventoryItem { AffiliateId = a.Id, Name = "Guantes de nitrilo", Quantity = 50, UnitPrice = 12m, Status = "Active", IsPubliclyVisible = true };
        var customer = new Customer { AffiliateId = a.Id, Name = "Clínica Sur" };
        db.AddRange(a, item, customer);
        await db.SaveChangesAsync();
        var dto = await Orders(db).CreatePosOrderAsync(a.Id, new CreatePosOrderRequest(
            new[] { new OrderItemDto(item.Id.ToString(), "Guantes de nitrilo", 12m, 2) }, 24m, 0m, 24m, null, null, "USD", "Cash", CustomerId: customer.Id));
        var order = await db.Orders.SingleAsync(o => o.Id == dto!.Id);
        order.TrackingToken ??= $"tk{Guid.NewGuid():N}";
        await db.SaveChangesAsync();
        return (a.Id, customer.Id, order.Id, order.TrackingToken);
    }

    [DbFact]
    public async Task Carrier_link_is_https_with_a_fixed_site_and_the_tracking_number_escaped()
    {
        var (aid, _, _, _) = await NewOrderAsync();
        await using var db = database.NewContext();
        var svc = new ShipmentService(db);
        await Assert.ThrowsAsync<ArgumentException>(() => svc.CreateCarrierAsync(aid, new UpsertCarrierRequest("X", "http://domex.test/{guia}"), "t"));
        await Assert.ThrowsAsync<ArgumentException>(() => svc.CreateCarrierAsync(aid, new UpsertCarrierRequest("X", "https://{guia}.evil.test/"), "t"));
        await Assert.ThrowsAsync<ArgumentException>(() => svc.CreateCarrierAsync(aid, new UpsertCarrierRequest("X", "https://domex.test/rastreo"), "t"));
        var domex = await svc.CreateCarrierAsync(aid, new UpsertCarrierRequest("Domex", "https://domex.test/rastreo?guia={guia}"), "t");
        Assert.Equal("https://domex.test/rastreo?guia=AB%2F1%26x%3D2", ShipmentService.BuildUrl(domex.TrackingUrlTemplate, "AB/1&x=2"));
    }

    [DbFact]
    public async Task Shipping_by_carrier_fulfills_the_order_and_the_customer_link_shows_the_carrier_tracking()
    {
        var (aid, _, orderId, token) = await NewOrderAsync();
        await using (var db = database.NewContext())
        {
            var svc = new ShipmentService(db);
            var domex = await svc.CreateCarrierAsync(aid, new UpsertCarrierRequest("Domex", "https://domex.test/rastreo?guia={guia}"), "t");
            var shipment = await svc.CreateAsync(aid, orderId, new CreateShipmentRequest(domex.Id, "DX-778899", 6.50m), "t");
            Assert.Equal("https://domex.test/rastreo?guia=DX-778899", shipment!.TrackingUrl);
            var order = await db.Orders.SingleAsync(o => o.Id == orderId);
            Assert.Equal(OrderStatus.Fulfilled, order.Status);
            Assert.Equal("shipping", order.FulfillmentType);
            // El pedido guarda el código de la lista fija; el nombre se lee por Shipment → Carrier.
            Assert.Equal("other", order.ShippingCarrier);
            Assert.Equal("DX-778899", order.TrackingNumber);
        }

        await using (var db = database.NewContext())
        {
            var tracking = await Orders(db).GetTrackingAsync(token);
            Assert.Equal("shipped", tracking!.DeliveryStatus);
            Assert.Equal("https://domex.test/rastreo?guia=DX-778899", tracking.TrackingUrl);
            Assert.Equal("Domex", tracking.ShippingCarrier);
            var list = await Orders(db).GetOrdersAsync(aid);
            Assert.Equal("Domex", list.Single(o => o.Id == orderId).ShippingCarrier);
            var id = (await new ShipmentService(db).ListAsync(aid, orderId, null, null, null)).Single().Id;
            await new ShipmentService(db).UpdateAsync(aid, id, new UpdateShipmentRequest(Status: "delivered"), "t");
            Assert.Equal("delivered", (await Orders(db).GetTrackingAsync(token))!.DeliveryStatus);
        }
    }

    [DbFact]
    public async Task The_orders_list_says_whether_the_carrier_delivered_the_package()
    {
        var (aid, _, orderId, _) = await NewOrderAsync();
        await using var db = database.NewContext();
        var svc = new ShipmentService(db);
        Assert.Null((await Orders(db).GetOrdersAsync(aid)).Single(o => o.Id == orderId).ShipmentStatus);
        var domex = await svc.CreateCarrierAsync(aid, new UpsertCarrierRequest("Domex", "https://domex.test/rastreo?guia={guia}"), "t");
        var shipment = await svc.CreateAsync(aid, orderId, new CreateShipmentRequest(domex.Id, "DX-1"), "t");
        var listed = (await Orders(db).GetOrdersAsync(aid)).Single(o => o.Id == orderId);
        Assert.Equal("Fulfilled", listed.Status); // ventas y visitas siguen contando el despacho
        Assert.Equal("shipped", listed.ShipmentStatus); // pero el paquete aún va en camino
        await svc.UpdateAsync(aid, shipment!.Id, new UpdateShipmentRequest(Status: "delivered"), "t");
        Assert.Equal("delivered", (await Orders(db).GetOrdersAsync(aid)).Single(o => o.Id == orderId).ShipmentStatus);
    }

    [DbFact]
    public async Task An_order_on_a_route_is_not_shipped_by_carrier_and_its_link_follows_the_route()
    {
        var (aid, _, orderId, token) = await NewOrderAsync();
        await using var db = database.NewContext();
        var routes = TestDatabase.Routes(db);
        var route = await routes.CreateRouteAsync(aid, new UpsertRouteRequest("Ruta Sur", DateOnly.FromDateTime(DateTime.UtcNow)), "t");
        await routes.AddStopAsync(aid, route.Id, new AddRouteStopRequest(OrderId: orderId), "t");
        var svc = new ShipmentService(db);
        var domex = await svc.CreateCarrierAsync(aid, new UpsertCarrierRequest("Domex"), "t");
        await Assert.ThrowsAsync<ArgumentException>(() => svc.CreateAsync(aid, orderId, new CreateShipmentRequest(domex.Id, "DX-1"), "t"));
        Assert.Equal("scheduled", (await Orders(db).GetTrackingAsync(token))!.DeliveryStatus);

        await routes.StartRouteAsync(aid, route.Id, new StartRouteRequest(), "t");
        Assert.Equal("en_route", (await Orders(db).GetTrackingAsync(token))!.DeliveryStatus);
        var stopId = (await routes.GetRouteAsync(aid, route.Id))!.Stops.Single().Id;
        await routes.RegisterDeliveryAsync(aid, route.Id, stopId, new RegisterDeliveryRequest(ReceivedBy: "Marta Gil"), "t", "Chofer");
        var tracking = await Orders(db).GetTrackingAsync(token);
        Assert.Equal("delivered", tracking!.DeliveryStatus);
        Assert.Equal("Marta Gil", tracking.ReceivedBy);
    }

    [DbFact]
    public async Task Links_are_keys_a_bad_carrier_code_is_rejected_and_deleting_the_customer_keeps_the_order()
    {
        var (aid, customerId, orderId, _) = await NewOrderAsync();
        await using (var db = database.NewContext())
        {
            var order = await db.Orders.SingleAsync(o => o.Id == orderId);
            order.ShippingCarrier = "Domex"; // un nombre libre ya no cabe en el código de la lista fija
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }
        await using (var db = database.NewContext())
        {
            var order = await db.Orders.SingleAsync(o => o.Id == orderId);
            order.PriceListId = Guid.NewGuid(); // lista que no existe: la FK lo rechaza
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }
        await using (var db = database.NewContext())
        {
            await db.Customers.Where(c => c.Id == customerId).ExecuteDeleteAsync();
            var order = await db.Orders.AsNoTracking().SingleAsync(o => o.Id == orderId);
            Assert.Null(order.CustomerId); // SetNull: el pedido queda, sin ficha
        }
    }

    [DbFact]
    public async Task A_route_delivery_keeps_who_registered_it_by_member_key()
    {
        var (aid, _, orderId, _) = await NewOrderAsync();
        await using var db = database.NewContext();
        var map = new UserAffiliateMap
        {
            SupabaseUserId = $"chofer-{Guid.NewGuid():N}", Email = "chofer@ejemplo.test", AffiliateId = aid, Role = AffiliateRole.Staff, CreatedAt = DateTime.UtcNow,
        };
        db.UserAffiliateMaps.Add(map);
        await db.SaveChangesAsync();
        var routes = TestDatabase.Routes(db);
        var route = await routes.CreateRouteAsync(aid, new UpsertRouteRequest("Ruta Norte", DateOnly.FromDateTime(DateTime.UtcNow)), "t");
        await routes.AddStopAsync(aid, route.Id, new AddRouteStopRequest(OrderId: orderId), "t");
        await routes.StartRouteAsync(aid, route.Id, new StartRouteRequest(), "t");
        var stopId = (await routes.GetRouteAsync(aid, route.Id))!.Stops.Single().Id;
        await routes.RegisterDeliveryAsync(aid, route.Id, stopId, new RegisterDeliveryRequest(ReceivedBy: "Ana"), map.SupabaseUserId, "Chofer Uno");
        var delivery = await db.Deliveries.AsNoTracking().SingleAsync(d => d.RouteStopId == stopId);
        Assert.Equal(map.Id, delivery.RegisteredByMapId);
        Assert.Equal("Chofer Uno", delivery.RegisteredBy);
    }

    private static OrderService Orders(AppDbContext db) => new(
        db, Silent<IOrderNotificationService>(), Silent<IOrderRealtimeNotifier>(), new NoPayments(), new CustomerService(db));

    private static T Silent<T>() where T : class => DispatchProxy.Create<T, StockLedgerTests.SilentProxy>();

    /// <summary>Sin pasarela: la página de seguimiento pregunta si se puede pagar en línea y la respuesta es no.</summary>
    private sealed class NoPayments : IPaymentProviderResolver
    {
        public IPaymentProvider For(Affiliate affiliate) => DispatchProxy.Create<IPaymentProvider, NotReady>();
    }

    public class NotReady : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            targetMethod?.ReturnType == typeof(bool) ? false : targetMethod?.ReturnType == typeof(Task) ? Task.CompletedTask : null;
    }
}
