using System.Reflection;
using Maalca.Application.Common.DTOs;
using Maalca.Application.Common.Interfaces;
using Maalca.Application.Common.Payments;
using Maalca.Application.Inventory;
using Maalca.Application.Services;
using Maalca.Domain.Entities;
using Maalca.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Tests.Integration;

/// <summary>
/// Inventario por unidad, F1: toda salida y entrada pasa por StockLedger, con el mismo resultado de antes en productos
/// sin rastreo y con la llave de lo que la causó. Contra Postgres de verdad para que corran las llaves y los checks.
/// </summary>
public class StockLedgerTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    private async Task<(Guid AffiliateId, Guid ItemId, Guid RecipeItemId, Guid DishId)> NewStoreAsync(decimal quantity = 10m)
    {
        await using var db = database.NewContext();
        var a = new Affiliate
        {
            Id = Guid.NewGuid(), Name = "Distribuidora Ejemplo", Slug = $"s-{Guid.NewGuid():N}", BusinessType = BusinessType.Retail,
            Published = true, IsActive = true, Settings = "{}", Country = "DO", Currency = "USD",
        };
        var item = new InventoryItem { AffiliateId = a.Id, Name = "Jeringas 5 ml", Quantity = quantity, UnitPrice = 25m, TrackStock = true };
        var flour = new InventoryItem { AffiliateId = a.Id, Name = "Harina", Quantity = 2m, Unit = "kg" };
        var dish = new Product { AffiliateId = a.Id, Name = "Pastelito", Price = 3m };
        db.AddRange(a, item, flour, dish);
        db.ProductIngredients.Add(new ProductIngredient { ProductId = dish.Id, InventoryItemId = flour.Id, Quantity = 0.5m });
        await db.SaveChangesAsync();
        return (a.Id, item.Id, flour.Id, dish.Id);
    }

    private static OrderService Orders(Maalca.Infrastructure.Data.AppDbContext db) => new(
        db, Silent<IOrderNotificationService>(), Silent<IOrderRealtimeNotifier>(), Silent<IPaymentProviderResolver>(), new CustomerService(db));

    [DbFact]
    public async Task Pos_sale_takes_stock_like_before_and_keeps_the_order_key()
    {
        var (aid, itemId, flourId, dishId) = await NewStoreAsync(quantity: 3m);
        await using (var db = database.NewContext())
        {
            var request = new CreatePosOrderRequest(
                new[] { new OrderItemDto(itemId.ToString(), "Jeringas 5 ml", 25m, 5), new OrderItemDto(dishId.ToString(), "Pastelito", 3m, 2) },
                131m, 0m, 131m, null, null, "USD", "Cash");
            Assert.NotNull(await Orders(db).CreatePosOrderAsync(aid, request));
        }

        await using var check = database.NewContext();
        var order = await check.Orders.SingleAsync(o => o.AffiliateId == aid);
        var item = await check.InventoryItems.SingleAsync(i => i.Id == itemId);
        var flour = await check.InventoryItems.SingleAsync(i => i.Id == flourId);
        Assert.Equal(0m, item.Quantity);   // pidió 5 con 3: queda en 0, como siempre
        Assert.Equal(1m, flour.Quantity);  // 2 kg − 0.5 × 2 platos

        var movements = await check.InventoryMovements.Where(m => m.AffiliateId == aid).OrderBy(m => m.Quantity).ToListAsync();
        Assert.Equal(2, movements.Count);
        Assert.All(movements, m =>
        {
            Assert.Equal("out", m.Type);
            Assert.Equal(InventoryMovementReasons.Sale, m.Reason);
            Assert.Equal(order.Id, m.OrderId);
            Assert.Null(m.InvoiceId);
        });
        var direct = movements.Single(m => m.InventoryItemId == itemId);
        Assert.Equal(5m, direct.Quantity); // guarda lo pedido, no lo que había
        Assert.Equal($"Venta — Pedido #{order.Id.ToString()[..8]}", direct.Notes);
        Assert.Equal($"Venta (receta) — Pedido #{order.Id.ToString()[..8]}", movements.Single(m => m.InventoryItemId == flourId).Notes);
    }

    [DbFact]
    public async Task Pos_credit_sale_keeps_the_invoice_key_instead_of_a_fake_order()
    {
        var (aid, itemId, _, _) = await NewStoreAsync();
        Guid customerId;
        await using (var db = database.NewContext())
        {
            var customer = new Customer { AffiliateId = aid, Name = "Clínica Norte", CreditDays = 30 };
            db.Customers.Add(customer);
            await db.SaveChangesAsync();
            customerId = customer.Id;
            var request = new CreatePosOrderRequest(
                new[] { new OrderItemDto(itemId.ToString(), "Jeringas 5 ml", 25m, 4) }, 100m, 0m, 100m, null, null, "USD", "Credit",
                CustomerId: customerId);
            await Orders(db).CreatePosOrderAsync(aid, request);
        }

        await using var check = database.NewContext();
        var invoice = await check.Invoices.SingleAsync(i => i.AffiliateId == aid);
        var movement = await check.InventoryMovements.SingleAsync(m => m.AffiliateId == aid);
        Assert.Equal(InventoryMovementReasons.PosInvoice, movement.Reason);
        Assert.Equal(invoice.Id, movement.InvoiceId);
        Assert.Null(movement.OrderId);
        Assert.Equal($"Venta — Factura #{invoice.Id.ToString()[..8]}", movement.Notes);
        Assert.Equal(6m, (await check.InventoryItems.SingleAsync(i => i.Id == itemId)).Quantity);
        Assert.False(await check.Orders.AnyAsync(o => o.AffiliateId == aid));
    }

    [DbFact]
    public async Task Manual_movements_add_and_clamp_like_before_as_adjustments()
    {
        var (aid, itemId, _, _) = await NewStoreAsync(quantity: 4m);
        await using (var db = database.NewContext())
        {
            var inventory = new InventoryService(db, null!);
            var inMovement = await inventory.CreateMovementAsync(aid, new InventoryMovement { InventoryItemId = itemId, Type = "in", Quantity = 6m, Notes = "Compra" });
            var outMovement = await inventory.CreateMovementAsync(aid, new InventoryMovement { InventoryItemId = itemId, Type = "out", Quantity = 50m });
            Assert.Equal("in", inMovement.Type);
            Assert.Equal(50m, outMovement.Quantity);
        }

        await using var check = database.NewContext();
        Assert.Equal(0m, (await check.InventoryItems.SingleAsync(i => i.Id == itemId)).Quantity);
        var movements = await check.InventoryMovements.Where(m => m.AffiliateId == aid).ToListAsync();
        Assert.Equal(2, movements.Count);
        Assert.All(movements, m => Assert.Equal(InventoryMovementReasons.Adjustment, m.Reason));
        Assert.Equal("Compra", movements.Single(m => m.Type == "in").Notes);
    }

    [DbFact]
    public async Task Deduct_available_records_only_what_there_was()
    {
        var (aid, itemId, _, _) = await NewStoreAsync(quantity: 2m);
        await using var db = database.NewContext();
        var item = await db.InventoryItems.SingleAsync(i => i.Id == itemId);
        var movement = StockLedger.Issue(db, item, 5m, StockSource.Adjustment(), null, StockShortage.DeductAvailable);
        await db.SaveChangesAsync();
        Assert.Equal(2m, movement.Quantity);
        Assert.Equal(0m, item.Quantity);
        Assert.Equal(aid, movement.AffiliateId);
    }

    [DbFact]
    public async Task A_movement_cannot_point_to_two_origins()
    {
        var (aid, itemId, _, _) = await NewStoreAsync();
        await using var db = database.NewContext();
        var order = new Order { AffiliateId = aid, ItemsJson = "[]", Currency = "USD", TrackingToken = Guid.NewGuid().ToString("N") };
        var customer = new Customer { AffiliateId = aid, Name = "Clínica" };
        var invoice = new Invoice { AffiliateId = aid, CustomerId = customer.Id, InvoiceNumber = "F-1", IssueDate = DateTime.UtcNow };
        db.AddRange(order, customer, invoice);
        await db.SaveChangesAsync();

        db.InventoryMovements.Add(new InventoryMovement
        {
            AffiliateId = aid, InventoryItemId = itemId, Type = "out", Quantity = 1, Reason = InventoryMovementReasons.Sale,
            OrderId = order.Id, InvoiceId = invoice.Id,
        });
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [DbFact]
    public async Task Lots_are_unique_per_product_and_never_negative()
    {
        var (aid, itemId, _, _) = await NewStoreAsync();
        await using (var db = database.NewContext())
        {
            db.InventoryLots.Add(new InventoryLot { AffiliateId = aid, InventoryItemId = itemId, LotNumber = "L-2401", ExpiresAt = new DateOnly(2027, 3, 31), QuantityOnHand = 100 });
            await db.SaveChangesAsync();
        }
        await using (var db = database.NewContext())
        {
            db.InventoryLots.Add(new InventoryLot { AffiliateId = aid, InventoryItemId = itemId, LotNumber = "L-2401", QuantityOnHand = 5 });
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }
        await using (var db = database.NewContext())
        {
            db.InventoryLots.Add(new InventoryLot { AffiliateId = aid, InventoryItemId = itemId, LotNumber = "L-2402", QuantityOnHand = -1 });
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }
    }

    [DbFact]
    public async Task Existing_products_and_spaces_get_the_old_behavior_by_default()
    {
        var (aid, itemId, _, _) = await NewStoreAsync();
        await using var db = database.NewContext();
        Assert.Equal(InventoryTrackingModes.None, (await db.InventoryItems.SingleAsync(i => i.Id == itemId)).TrackingMode);
        var affiliate = await db.Affiliates.SingleAsync(a => a.Id == aid);
        Assert.Equal(60, affiliate.InventoryExpiryAlertDays);
        Assert.Equal(0, affiliate.InventoryRemovalDays);
    }

    /// <summary>Doble que no hace nada: los avisos y el tiempo real no son parte de lo que se prueba aquí.</summary>
    private static T Silent<T>() where T : class => DispatchProxy.Create<T, SilentProxy>();

    public class SilentProxy : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            targetMethod?.ReturnType == typeof(Task) ? Task.CompletedTask : null;
    }
}
