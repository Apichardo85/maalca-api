using Maalca.Application.Common;
using Maalca.Application.Inventory;
using Maalca.Application.Common.DTOs;
using Maalca.Application.Common.Interfaces;
using Maalca.Application.Common.Payments;
using Maalca.Domain.Entities;
using Maalca.Domain.Enums;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Application.Services;

/// <summary>
/// Pedidos reales del storefront público. Cobro (cuando el afiliado tiene Connect activo) vía
/// Checkout Session en modo "payment", ejecutada CON el header Stripe-Account de la cuenta
/// conectada del afiliado (RequestOptions.StripeAccount) — eso la convierte en un direct
/// charge: el dinero entra directo a la cuenta del afiliado, MaalCa nunca la toca.
///
/// Dos caminos confirman el pago, y ambos convergen en MarkPaidAsync: (1) ConfirmCheckoutAsync,
/// síncrono, cuando el cliente vuelve del Checkout — feedback inmediato en el navegador; (2)
/// ConfirmFromWebhookAsync, vía el evento checkout.session.completed suscrito en el webhook de
/// Connect (StripeConnectService) — la red de seguridad si el cliente cierra la pestaña antes
/// de volver. El webhook es la fuente de verdad real; el síncrono es solo UX más rápida.
/// </summary>
public class OrderService : IOrderService
{
    private readonly AppDbContext _db;
    private readonly IOrderNotificationService _notifications;
    private readonly IOrderRealtimeNotifier _realtime;
    private readonly IPaymentProviderResolver _payments;
    // Un solo lugar resuelve "quién es este cliente" (CustomerService, tarea #244). Antes este
    // servicio tenía su propia copia y las dos comparaban el teléfono como texto.
    private readonly ICustomerService _customers;

    public OrderService(AppDbContext db, IOrderNotificationService notifications, IOrderRealtimeNotifier realtime,
        IPaymentProviderResolver payments, ICustomerService customers)
    {
        _db = db;
        _notifications = notifications;
        _realtime = realtime;
        _payments = payments;
        _customers = customers;
    }

    public const string ShippingFulfillment = "shipping";

    public async Task<CreateOrderResponseDto?> CreateOrderAsync(string affiliateSlug, CreateOrderRequest request, string? storeUserId = null)
    {
        var affiliate = await _db.Affiliates.FirstOrDefaultAsync(a => a.Slug == affiliateSlug && a.Published);
        if (affiliate is null) return null;

        // Módulo "orders" apagado = nadie está atendiendo pedidos: no se crea ninguno (ni pickup, ni mesa, ni
        // con tarjeta), aunque alguien tenga la página abierta de antes o llame al endpoint directo.
        // Mismo criterio que las reservas (PublicBookingService): ModulosActivos explícito manda y null
        // cae al default por tipo de negocio.
        var activeModules = await ModuleAccess.GetActiveModulesAsync(_db, affiliate);
        if (!activeModules.Contains("orders", StringComparer.OrdinalIgnoreCase))
            throw new ArgumentException("Este negocio no está recibiendo pedidos en línea por ahora. Contáctalo directamente.");

        // Modo cotización: la tienda no vende directo; el carrito se manda como solicitud de cotización.
        if (!StoreSaleModes.AllowsBuy(affiliate.StoreSaleMode))
            throw new ArgumentException("Esta tienda trabaja por cotización: envía tu carrito como solicitud de cotización.");

        if (request.Items.Count == 0) throw new ArgumentException("Order must have at least one item.");

        // El navegador NO es fuente de verdad de precios: nombre y precio salen del catálogo del
        // afiliado, y subtotal/total se recalculan aquí. Sin esto, un cliente podía mandar
        // price=0.01 y Stripe cobraba eso (UnitAmount se arma con estos valores).
        // Cerrado ahora => el pedido solo se acepta programado para la próxima apertura, y el menú
        // que se valida es el de esa fecha (no el de hoy).
        var payments = _payments.For(affiliate);
        var isShipping = string.Equals(request.FulfillmentType?.Trim(), ShippingFulfillment, StringComparison.OrdinalIgnoreCase);
        // Un envío no depende del horario de la tienda (se despacha cuando abran): no se programa.
        var scheduledFor = isShipping ? null : ResolveSchedule(affiliate, request);

        // Lista de precios del cliente (miembro/mayorista): sale de su cuenta en ESTA tienda (sesión iniciada en
        // /{slug}), nunca del navegador. Invitado, pendiente, rechazado o lista pausada = precio público.
        StoreAccounts.ResolvedAccount? storeAccount = null;
        if (!string.IsNullOrEmpty(storeUserId) && activeModules.Contains(StoreAccounts.ModuleToken, StringComparer.OrdinalIgnoreCase))
            storeAccount = await StoreAccounts.ResolveAsync(_db, affiliate.Id, storeUserId);
        var priceList = storeAccount?.PriceList;

        // Impuesto de venta: con tasa configurada lo calcula el API (lo que mande la página se ignora); sin tasa,
        // el comportamiento de siempre (el de la página, acotado en RepriceItemsAsync).
        decimal? taxRate = affiliate.SalesTaxRate is decimal configuredRate && configuredRate > 0 ? configuredRate : null;
        var taxExempt = priceList?.TaxExempt ?? false;

        var priced = await RepriceItemsAsync(affiliate.Id, request.Items, taxRate is null ? request.Tax : 0m, request.Tip, scheduledFor,
            request.CustomerEmail, request.CustomerPhone, priceList);

        var tableNumber = await ValidateTableAsync(affiliate, request);
        var pickupTax = taxRate is decimal pickupRate ? SalesTax.Compute(pickupRate, priced.Subtotal, 0m, false, taxExempt) : priced.Tax;
        if (request.PayAtPickup) await ValidatePickupAsync(affiliate, request, tableNumber, priced.Subtotal + pickupTax + priced.Tip);

        // Envío a domicilio: método activo del negocio, dirección completa, terrestre si hay perfumes, y pago online
        // obligatorio (no hay "pagar al recibir": el negocio despacha lo que ya cobró).
        ShippingMethod? shippingMethod = null;
        ShippingAddressDto? shipTo = null;
        decimal shippingCost = 0;
        if (isShipping)
        {
            if (!activeModules.Contains("shipping", StringComparer.OrdinalIgnoreCase))
                throw new ArgumentException("Este negocio no hace envíos por ahora: elige recoger en tienda.");
            if (tableNumber is not null) throw new ArgumentException("Un pedido de mesa no se envía.");
            if (request.PayAtPickup) throw new ArgumentException("Los envíos se pagan en línea al hacer el pedido.");
            if (!payments.IsReady(affiliate) || string.IsNullOrEmpty(request.SuccessUrl) || string.IsNullOrEmpty(request.CancelUrl))
                throw new ArgumentException("Este negocio todavía no cobra en línea: elige recoger en tienda.");
            shippingMethod = request.ShippingMethodId is { } smId
                ? await _db.ShippingMethods.FirstOrDefaultAsync(m => m.Id == smId && m.AffiliateId == affiliate.Id && m.IsActive)
                : null;
            if (shippingMethod is null) throw new ArgumentException("Elige un método de envío.");
            if (priced.HasHazmat && !shippingMethod.AllowsHazmat)
                throw new ArgumentException("Tu pedido incluye productos que solo pueden viajar por tierra (como perfumes). Elige un envío terrestre.");
            shipTo = ValidateShipTo(request.ShipTo, request.CustomerName);
            if (!ShippingPricing.ServesState(shippingMethod.States, shipTo?.State))
                throw new ArgumentException($"El envío \"{shippingMethod.Name}\" no llega a ese estado. Elige otro método.");
            if (string.IsNullOrWhiteSpace(request.CustomerEmail) && string.IsNullOrWhiteSpace(request.CustomerPhone))
                throw new ArgumentException("Déjanos un correo o teléfono para avisarte del envío.");
            shippingCost = ShippingPricing.Cost(shippingMethod.Price, shippingMethod.FreeOverAmount, priced.Subtotal, shippingMethod.WeightRates, priced.WeightOz);
        }
        // Envío a otro estado: sin impuesto (el negocio solo recauda en su estado, ver Affiliate.SalesTaxState).
        if (isShipping && taxRate is not null && !string.IsNullOrEmpty(affiliate.SalesTaxState)
            && !string.Equals(shipTo?.State, affiliate.SalesTaxState, StringComparison.OrdinalIgnoreCase))
            taxExempt = true;
        var tax = taxRate is decimal orderRate
            ? SalesTax.Compute(orderRate, priced.Subtotal, shippingCost, affiliate.SalesTaxOnShipping, taxExempt)
            : priced.Tax;
        // Con sesión de tienda, el cliente es el de la cuenta (correo verificado), aunque escriba otro teléfono.
        var customer = (storeAccount is not null ? await LinkStoreAccountCustomerAsync(affiliate.Id, storeAccount.StoreCustomerId) : null)
            ?? await LinkCustomerAsync(affiliate.Id, request.CustomerName, request.CustomerPhone, request.CustomerEmail);

        var order = new Order
        {
            AffiliateId = affiliate.Id,
            CustomerName = request.CustomerName,
            CustomerPhone = request.CustomerPhone,
            CustomerEmail = request.CustomerEmail,
            Notes = request.Notes,
            ItemsJson = JsonArrayField.Serialize(priced.Items),
            Subtotal = priced.Subtotal,
            Tax = tax,
            TaxRate = taxRate is not null && !taxExempt ? taxRate : null,
            Tip = priced.Tip,
            Total = priced.Subtotal + tax + priced.Tip + shippingCost,
            Currency = string.IsNullOrWhiteSpace(request.Currency) ? (string.IsNullOrWhiteSpace(affiliate.Currency) ? "USD" : affiliate.Currency.ToUpperInvariant()) : request.Currency.ToUpperInvariant(),
            Status = OrderStatus.Pending,
            TableNumber = tableNumber,
            CustomerId = customer?.Id,
            PriceListId = priceList?.Id,
            PriceListName = priceList?.Name,
            StoreCustomerId = storeAccount?.StoreCustomerId,
            FulfillmentType = isShipping ? ShippingFulfillment : null,
            ShippingMethodId = shippingMethod?.Id,
            ShippingMethodName = shippingMethod?.Name,
            ShippingCost = shippingCost,
            ShipToName = shipTo?.Name,
            ShipToLine1 = shipTo?.Line1,
            ShipToLine2 = shipTo?.Line2,
            ShipToCity = shipTo?.City,
            ShipToState = shipTo?.State,
            ShipToZip = shipTo?.Zip,
            Channel = tableNumber is null ? "Online" : "Table",
            PaymentMethod = tableNumber is not null && request.PayAtTable ? PayAtTableMethod
                : tableNumber is null && request.PayAtPickup ? PayAtPickupMethod : null,
            ScheduledFor = scheduledFor,
            TrackingToken = NewTrackingToken(),
        };
        _db.Orders.Add(order);
        await _db.SaveChangesAsync();

        // Pagar al mesero: sin Stripe. Queda Pending y le aparece al personal en el panel
        // (realtime) para que lo acepte; no entra a cocina hasta entonces.
        if (order.PaymentMethod == PayAtTableMethod || order.PaymentMethod == PayAtPickupMethod)
        {
            await _notifications.NotifyPayAtTableRequestedAsync(order);
            order.Affiliate = affiliate;
            await _notifications.NotifyOrderReceivedAsync(order);
            // Con el historial del cliente: la Estación muestra "Cliente nuevo" / "No vino ×N" al instante.
            await _realtime.NotifyOrderUpdatedAsync(affiliate.Id, ToDto(order, customer));
            return new CreateOrderResponseDto(order.Id, CheckoutUrl: null, TrackingToken: order.TrackingToken);
        }

        // Sin pasarela lista: el pedido queda guardado igual (visible en el panel admin), pero
        // no hay cobro online — el storefront cae al botón de WhatsApp de siempre.
        if (!payments.IsReady(affiliate))
            return new CreateOrderResponseDto(order.Id, CheckoutUrl: null, TrackingToken: order.TrackingToken);

        if (string.IsNullOrEmpty(request.SuccessUrl) || string.IsNullOrEmpty(request.CancelUrl))
            return new CreateOrderResponseDto(order.Id, CheckoutUrl: null, TrackingToken: order.TrackingToken);

        var checkout = await payments.CreateCheckoutAsync(affiliate, new PaymentCheckoutRequest(
            order.Id, order.Currency,
            PaymentLines.For(priced.Items, tax, priced.Tip, shippingCost, ShippingLineLabel(order)),
            request.SuccessUrl, request.CancelUrl,
            CustomerEmail: request.CustomerEmail,
            // La sesión caduca poco antes de que venza la reserva de stock (StripeReservationMinutes): nadie
            // puede pagar unidades que ya se liberaron para otro cliente.
            ExpiresAt: DateTime.UtcNow.AddMinutes(StripeSessionMinutes),
            CollectPhone: true));

        order.StripeCheckoutSessionId = checkout.CheckoutId;
        await _db.SaveChangesAsync();

        return new CreateOrderResponseDto(order.Id, checkout.Url);
    }

    private static string ShippingLineLabel(Order order) =>
        string.IsNullOrWhiteSpace(order.ShippingMethodName) ? "Shipping" : $"Shipping ({order.ShippingMethodName})";

    private static ShippingAddressDto ValidateShipTo(ShippingAddressDto? a, string? customerName)
    {
        string Cut(string? v, int max) { var t = v?.Trim() ?? ""; return t.Length > max ? t[..max] : t; }
        if (a is null) throw new ArgumentException("Falta la dirección de envío.");
        var line1 = Cut(a.Line1, 200);
        var city = Cut(a.City, 100);
        var state = Cut(a.State, 50).ToUpperInvariant();
        var zip = Cut(a.Zip, 20);
        if (line1.Length < 3 || city.Length < 2 || state.Length < 2)
            throw new ArgumentException("Completa la dirección de envío (calle, ciudad y estado).");
        if (!System.Text.RegularExpressions.Regex.IsMatch(zip, @"^\d{5}(-\d{4})?$"))
            throw new ArgumentException("El código postal (ZIP) no es válido.");
        var name = Cut(string.IsNullOrWhiteSpace(a.Name) ? customerName : a.Name, 120);
        if (name.Length < 2) throw new ArgumentException("¿A nombre de quién va el envío?");
        var line2 = Cut(a.Line2, 200);
        return new ShippingAddressDto(name, line1, line2.Length == 0 ? null : line2, city, state, zip);
    }

    // Stripe exige que la sesión dure al menos 30 min; 31 deja margen por la latencia de la llamada. La
    // reserva de stock dura 1 min más que la sesión, así que mientras se puede pagar, la unidad sigue apartada.
    private const int StripeSessionMinutes = 31;
    internal const int StripeReservationMinutes = StripeSessionMinutes + 1;

    /// <summary>
    /// Unidades apartadas por pedidos que todavía no descontaron stock: "pagar al recoger" abiertos (24 h) y
    /// checkouts de Stripe vigentes (<see cref="StripeReservationMinutes"/>). Lo usan la validación del pedido
    /// y el catálogo público, para que "Quedan N" coincida con lo que el API aceptará.
    /// <paramref name="excludeCustomerId"/>: los pedidos pendientes del MISMO cliente no cuentan, para que
    /// quien abandonó un checkout pueda reintentar sin bloquearse a sí mismo. Se identifica por la LLAVE del
    /// cliente (Orders.CustomerId); antes se comparaba el teléfono/correo escrito en cada pedido, así que un
    /// formato distinto del mismo número hacía que el cliente se bloqueara a sí mismo.
    /// </summary>
    internal static async Task<Dictionary<Guid, decimal>> ReservedUnitsAsync(
        AppDbContext db, Guid affiliateId, Guid? excludeCustomerId = null)
    {
        var now = DateTime.UtcNow;
        var pickupSince = now.AddHours(-24);
        var stripeSince = now.AddMinutes(-StripeReservationMinutes);

        var open = await db.Orders
            .Where(o => o.AffiliateId == affiliateId && o.CollectedAt == null
                        && o.Status != OrderStatus.Canceled && o.Status != OrderStatus.Fulfilled
                        && ((o.PaymentMethod == PayAtPickupMethod && o.CreatedAt >= pickupSince)
                            || (o.PaymentMethod == null && o.Status == OrderStatus.Pending
                                && o.StripeCheckoutSessionId != null && o.CreatedAt >= stripeSince)))
            .Select(o => new { o.ItemsJson, o.CustomerId })
            .ToListAsync();

        var reserved = new Dictionary<Guid, decimal>();
        foreach (var o in open)
        {
            if (excludeCustomerId is not null && o.CustomerId == excludeCustomerId) continue;
            foreach (var line in JsonArrayField.Parse<OrderItemDto>(o.ItemsJson))
                if (Guid.TryParse(line.ItemId, out var id))
                    reserved[id] = reserved.GetValueOrDefault(id) + line.Qty;
        }
        return reserved;
    }

    private const int MaxQtyPerLine = 99;
    private const int MaxQtyPerLineWholesale = 999;

    // Sin tasa configurada (Affiliate.SalesTaxRate null) el impuesto viene de la página y aquí solo se acota.
    // Con tasa, CreateOrderAsync lo calcula con SalesTax.Compute y este tope no interviene (llega 0).
    private const decimal MaxTaxFractionOfSubtotal = 0.25m;

    private sealed record PricedOrder(
        IReadOnlyList<OrderItemDto> Items, decimal Subtotal, decimal Tax, decimal Tip, decimal Total, bool HasHazmat = false, decimal WeightOz = 0m);

    /// <summary>
    /// Reconstruye las líneas del pedido con nombre y precio del catálogo real del afiliado
    /// (Product, Service o InventoryItem publicado y activo — mismo criterio que
    /// PublicCatalogService), ignorando los precios que mandó el navegador. Rechaza artículos
    /// ajenos, ocultos, inactivos o inexistentes, cantidades fuera de rango y montos negativos.
    /// </summary>
    private async Task<PricedOrder> RepriceItemsAsync(
        Guid affiliateId, IReadOnlyList<OrderItemDto> requested, decimal clientTax, decimal clientTip,
        DateOnly? scheduledFor = null, string? contactEmail = null, string? contactPhone = null,
        PriceListContext? priceList = null)
    {
        // Con lista de precios (mayorista) se permiten cantidades de caja grandes; el público sigue con el tope de siempre.
        var maxLine = priceList is null ? MaxQtyPerLine : MaxQtyPerLineWholesale;
        if (requested.Any(i => i.Qty < 1 || i.Qty > maxLine))
            throw new ArgumentException($"Cantidad inválida (debe ser entre 1 y {maxLine}).");
        if (clientTax < 0 || clientTip < 0)
            throw new ArgumentException("Impuesto y propina no pueden ser negativos.");

        var ids = new List<Guid>(requested.Count);
        foreach (var line in requested)
        {
            if (!Guid.TryParse(line.ItemId, out var id))
                throw new ArgumentException("Artículo inválido.");
            ids.Add(id);
        }
        var distinctIds = ids.Distinct().ToList();

        var catalog = new Dictionary<Guid, (string Name, decimal Price)>();

        var products = await _db.Products
            .Where(p => p.AffiliateId == affiliateId && distinctIds.Contains(p.Id)
                        && p.IsPubliclyVisible && p.Status == "Active")
            .Select(p => new { p.Id, p.Name, p.Price, p.WeekDays })
            .ToListAsync();
        foreach (var p in products) catalog[p.Id] = (p.Name, p.Price);

        // Disponibilidad por día de la semana (Product.WeekDays, tokens monday..sunday): un plato
        // del sábado no se puede pedir un martes aunque alguien tenga la página abierta desde
        // el sábado. Se evalúa en la zona horaria del NEGOCIO. Sin WeekDays = todos los días.
        // Periods (desayuno/almuerzo/cena) NO se hace cumplir acá a propósito: el rango por
        // defecto de cada período no coincide con el horario real de cada negocio.
        var restricted = products.Where(p => !string.IsNullOrWhiteSpace(p.WeekDays)).ToList();
        if (restricted.Count > 0)
        {
            // Programado: el día de la fecha elegida. Inmediato: hoy en la zona del negocio.
            DayOfWeek dow;
            if (scheduledFor is { } sf)
            {
                dow = sf.DayOfWeek;
            }
            else
            {
                var ianaTz = await _db.Affiliates.Where(a => a.Id == affiliateId).Select(a => a.Timezone).FirstOrDefaultAsync();
                var tz = TimeZoneInfo.Utc;
                if (!string.IsNullOrWhiteSpace(ianaTz))
                {
                    try { tz = TimeZoneInfo.FindSystemTimeZoneById(ianaTz); }
                    catch (Exception) { /* zona inválida: cae a UTC */ }
                }
                dow = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, tz).DayOfWeek;
            }
            var day = dow.ToString().ToLowerInvariant();
            foreach (var p in restricted)
            {
                var days = TokenList.Parse(p.WeekDays);
                if (!days.Contains(day, StringComparer.OrdinalIgnoreCase))
                    throw new ArgumentException(scheduledFor is null
                        ? $"\"{p.Name}\" no está disponible hoy."
                        : $"\"{p.Name}\" no está disponible el día para el que programaste el pedido.");
            }
        }

        var services = await _db.Services
            .Where(s => s.AffiliateId == affiliateId && distinctIds.Contains(s.Id)
                        && s.IsPubliclyVisible && s.Status == "Active")
            .Select(s => new { s.Id, s.Name, s.Price })
            .ToListAsync();
        foreach (var s in services) catalog.TryAdd(s.Id, (s.Name, s.Price));

        var inventory = await _db.InventoryItems
            .Where(i => i.AffiliateId == affiliateId && distinctIds.Contains(i.Id)
                        && i.IsPubliclyVisible && i.Status == "Active")
            .Select(i => new
            {
                i.Id, i.Name, Price = i.UnitPrice, i.TrackStock, i.Quantity,
                i.MinOrderQty, i.OrderQtyMultiple, i.MaxPerOrder, i.Hazmat, i.VolumeTiers, i.WeightOz, i.PriceOnRequest,
            })
            .ToListAsync();
        // "Precio bajo consulta": no se compra directo, ni aunque alguien llame al endpoint con el id.
        if (inventory.FirstOrDefault(i => i.PriceOnRequest) is { } quoted)
            throw new ArgumentException($"\"{quoted.Name}\" tiene precio bajo consulta: pide una cotización.");
        // Precio por cantidad: el escalón se decide con el TOTAL pedido de ese producto (sumando líneas).
        var tierUnitPrice = new Dictionary<Guid, decimal>();
        foreach (var inv in inventory.Where(i => !string.IsNullOrEmpty(i.VolumeTiers)))
        {
            var tiers = RetailAttributes.ParseTiers(inv.VolumeTiers);
            if (tiers.Count == 0) continue;
            var wanted = requested.Where(r => Guid.TryParse(r.ItemId, out var rid) && rid == inv.Id).Sum(r => r.Qty);
            if (RetailAttributes.TierPrice(tiers, wanted) is decimal tp) tierUnitPrice[inv.Id] = tp;
        }
        foreach (var i in inventory) catalog.TryAdd(i.Id, (i.Name, i.Price));

        // Reglas de cantidad del producto (mínimo, múltiplos de caja, máximo) sobre lo pedido en total de ese
        // producto. Opt-in: un producto sin reglas no cambia nada.
        foreach (var inv in inventory.Where(i => i.MinOrderQty is not null || i.OrderQtyMultiple is not null || i.MaxPerOrder is not null))
        {
            var wanted = requested.Where(r => Guid.TryParse(r.ItemId, out var rid) && rid == inv.Id).Sum(r => r.Qty);
            RetailAttributes.ValidateQuantity(inv.Name, wanted, inv.MinOrderQty, inv.OrderQtyMultiple, inv.MaxPerOrder);
        }
        var hasHazmat = inventory.Any(i => !string.IsNullOrEmpty(i.Hazmat));
        var weightByItem = inventory.Where(i => i.WeightOz is > 0).ToDictionary(i => i.Id, i => i.WeightOz!.Value);
        decimal totalWeightOz = 0m;
        for (var w = 0; w < requested.Count; w++)
            if (weightByItem.TryGetValue(ids[w], out var oz)) totalWeightOz += oz * requested[w].Qty;

        // Control de stock opt-in (InventoryItem.TrackStock): el pedido no puede superar lo que queda.
        // El stock real se descuenta al pagar (Stripe / POS) o al cobrar un "pagar al recoger"; mientras
        // un pedido sigue abierto sin cobrar (recoger, o checkout de Stripe vigente), sus unidades
        // cuentan como reservadas para que dos clientes no se lleven la misma última unidad.
        var trackedInventory = inventory.Where(i => i.TrackStock).ToList();
        if (trackedInventory.Count > 0)
        {
            // Sin crear al cliente: acá todavía se está validando, el pedido puede no aceptarse.
            var excludeCustomerId = (await _customers.FindCustomerAsync(affiliateId, contactPhone, contactEmail))?.Id;
            var reserved = await ReservedUnitsAsync(_db, affiliateId, excludeCustomerId);
            // Por lote: lo que está en cuarentena, retirado, vencido o pasado de su fecha de retiro no se vende.
            var unsellable = await StockLedger.UnsellableAsync(_db, affiliateId, trackedInventory.Select(i => i.Id).ToList());

            foreach (var inv in trackedInventory)
            {
                var wanted = requested.Where(r => Guid.TryParse(r.ItemId, out var rid) && rid == inv.Id).Sum(r => r.Qty);
                var available = Math.Max(0, inv.Quantity - reserved.GetValueOrDefault(inv.Id) - unsellable.GetValueOrDefault(inv.Id));
                if (wanted > available)
                    throw new ArgumentException(available <= 0
                        ? $"\"{inv.Name}\" está agotado."
                        : $"\"{inv.Name}\": solo quedan {Math.Floor(available)}.");
            }
        }

        var lines = new List<OrderItemDto>(requested.Count);
        decimal subtotal = 0;
        for (var idx = 0; idx < requested.Count; idx++)
        {
            var req = requested[idx];
            if (!catalog.TryGetValue(ids[idx], out var entry))
                throw new ArgumentException("Uno de los artículos ya no está disponible.");
            // Precio de la lista del cliente (miembro/mayorista) si aplica; si no, el público.
            var unitPrice = PriceListPricing.Resolve(ids[idx], entry.Price, priceList);
            // Con escalón de volumen alcanzado se cobra el menor de los dos (nunca sube el precio de su lista).
            if (tierUnitPrice.TryGetValue(ids[idx], out var tierPrice) && tierPrice < unitPrice) unitPrice = tierPrice;
            lines.Add(new OrderItemDto(req.ItemId, entry.Name, unitPrice, req.Qty, req.Notes));
            subtotal += unitPrice * req.Qty;
        }

        subtotal = Math.Round(subtotal, 2);
        var tax = Math.Round(clientTax, 2);
        var tip = Math.Round(clientTip, 2);
        if (tax > Math.Round(subtotal * MaxTaxFractionOfSubtotal, 2))
            throw new ArgumentException("Impuesto inválido para este pedido.");
        if (priceList?.MinOrderAmount is decimal minOrder && subtotal < minOrder)
            throw new ArgumentException($"Con tu lista de precios ({priceList.Name}) el pedido mínimo es de {minOrder:0.00}.");

        return new PricedOrder(lines, subtotal, tax, tip, subtotal + tax + tip, hasHazmat, totalWeightOz);
    }

    public async Task<OrderDto?> CreatePosOrderAsync(Guid affiliateId, CreatePosOrderRequest request)
    {
        var affiliate = await _db.Affiliates.FindAsync(affiliateId);
        if (affiliate is null) return null;
        if (request.Items.Count == 0) throw new ArgumentException("Order must have at least one item.");

        // Venta a crédito: no es un cobro de mostrador, es una factura por cobrar (entra a Contratos y cobros).
        if (string.Equals(request.PaymentMethod, "Credit", StringComparison.OrdinalIgnoreCase))
            return await CreatePosCreditSaleAsync(affiliate, request);

        var order = new Order
        {
            AffiliateId = affiliateId,
            CustomerName = request.CustomerName,
            Notes = request.Notes,
            ItemsJson = JsonArrayField.Serialize(request.Items),
            Subtotal = request.Subtotal,
            Tax = request.Tax,
            Tip = request.Tip,
            Total = request.Total,
            Currency = string.IsNullOrWhiteSpace(request.Currency) ? (string.IsNullOrWhiteSpace(affiliate.Currency) ? "USD" : affiliate.Currency.ToUpperInvariant()) : request.Currency.ToUpperInvariant(),
            // A diferencia de CreateOrderAsync (Pending -> espera Stripe Checkout), el POS entra
            // directo Paid: el cobro presencial (efectivo/tarjeta externa) ya pasó en el
            // mostrador antes de tocar "Cobrar" aquí.
            Status = OrderStatus.Paid,
            Channel = "POS",
            PaymentMethod = request.PaymentMethod,
        };
        await AttachPosCustomerAsync(order, request.CustomerId, request.PriceListName);
        _db.Orders.Add(order);
        await using (var stock = await StockLedger.BeginAsync(_db))
        {
            await DecrementStockAsync(order);
            await _db.SaveChangesAsync();
            await stock.CommitAsync();
        }

        await _notifications.NotifyOrderConfirmedAsync(order);
        var dto = ToDto(order);
        // Mismo canal realtime que un pedido online recién pagado — aparece igual de "Nuevo"
        // en el Kitchen Display, sin que la cocina tenga que saber de dónde vino.
        await _realtime.NotifyOrderUpdatedAsync(affiliateId, dto);
        return dto;
    }

    /// <summary>Venta a crédito desde el POS: crea una factura Pendiente (vence según los días de crédito del cliente) y
    /// descuenta el inventario. No crea Order: así no se cuenta dos veces (Facturado y Mostrador) en ventas y utilidad.</summary>
    private async Task<OrderDto?> CreatePosCreditSaleAsync(Affiliate affiliate, CreatePosOrderRequest request)
    {
        if (request.CustomerId is not { } customerId)
            throw new ArgumentException("Elige el cliente al que le vendes a crédito.");
        var customer = await _db.Customers.AsNoTracking()
            .Where(c => c.Id == customerId && c.AffiliateId == affiliate.Id)
            .Select(c => new { c.Id, c.Name, c.Phone, c.CreditDays }).FirstOrDefaultAsync();
        if (customer is null) throw new ArgumentException("Cliente no encontrado.");
        if (customer.CreditDays == 0)
            throw new ArgumentException("Este cliente es de contado (0 días de crédito). Cóbrale en efectivo o transferencia.");
        var creditDays = customer.CreditDays ?? 15;

        var lines = request.Items
            .Where(i => i.Qty > 0 && i.Price >= 0)
            .Select(i => new InvoiceItem
            {
                Id = Guid.NewGuid(),
                Description = i.Name.Trim(),
                Quantity = i.Qty,
                UnitPrice = i.Price,
                Total = Math.Round(i.Qty * i.Price, 2, MidpointRounding.AwayFromZero),
            }).ToList();
        if (lines.Count == 0) throw new ArgumentException("La venta no tiene productos.");

        var settings = await ReceivablesSettingsService.LoadAsync(_db, affiliate.Id);
        var (subtotal, tax, total) = DeliveryInvoicing.ApplyTax(lines.Sum(l => l.Total), settings.TaxMode, settings.TaxRate);
        var now = DateTime.UtcNow;
        var invoice = new Invoice
        {
            Id = Guid.NewGuid(),
            AffiliateId = affiliate.Id,
            CustomerId = customer.Id,
            InvoiceNumber = DeliveryInvoicing.NewInvoiceNumber(),
            Subtotal = subtotal,
            Tax = tax,
            Total = total,
            Status = "Pending",
            IssueDate = now,
            DueDate = now.AddDays(creditDays),
            Notes = string.IsNullOrWhiteSpace(request.Notes) ? "Venta a crédito en mostrador" : $"Venta a crédito en mostrador. {request.Notes.Trim()}",
            CreatedAt = now,
            Items = lines,
        };
        _db.Invoices.Add(invoice);

        // Baja el inventario con el mismo mecanismo que una venta normal. El movimiento queda con la llave de la
        // factura (antes se armaba un Order falso con Id = Invoice.Id y la nota decía "Pedido").
        await using (var stock = await StockLedger.BeginAsync(_db))
        {
            await DecrementStockAsync(affiliate.Id, JsonArrayField.Serialize(request.Items),
                StockSource.PosInvoice(invoice.Id, invoice.CustomerId), $"Factura #{invoice.Id.ToString()[..8]}");
            await _db.SaveChangesAsync();
            await stock.CommitAsync();
        }

        // Mismo formato de respuesta que una venta normal, para el recibo del POS (Pending = aún sin cobrar).
        var receipt = new Order
        {
            Id = invoice.Id,
            AffiliateId = affiliate.Id,
            CustomerId = customer.Id,
            CustomerName = customer.Name,
            CustomerPhone = customer.Phone,
            ItemsJson = JsonArrayField.Serialize(request.Items),
            Subtotal = subtotal,
            Tax = tax,
            Tip = 0,
            Total = total,
            Currency = string.IsNullOrWhiteSpace(affiliate.Currency) ? "USD" : affiliate.Currency.ToUpperInvariant(),
            Status = OrderStatus.Pending,
            Channel = "POS",
            PaymentMethod = "Credit",
            CreatedAt = now,
        };
        return ToDto(receipt);
    }

    /// <summary>Venta del POS a nombre de un cliente: queda en su ficha (CustomerId) con su contacto y, si el POS
    /// aplicó una lista de precios, su nombre (el panel muestra la etiqueta igual que en la tienda).</summary>
    private async Task AttachPosCustomerAsync(Order order, Guid? customerId, string? priceListName)
    {
        order.PriceListName = Clean(priceListName);
        if (customerId is not { } id) return;
        var c = await _db.Customers.AsNoTracking()
            .Where(x => x.Id == id && x.AffiliateId == order.AffiliateId)
            .Select(x => new { x.Id, x.Name, x.Phone }).FirstOrDefaultAsync();
        if (c is null) return;
        order.CustomerId = c.Id;
        order.CustomerName ??= c.Name;
        order.CustomerPhone ??= c.Phone;
        // El correo no se copia: el pedido confirmado le mandaría al cliente un correo por una venta de mostrador.
    }

    public async Task<CreateOrderResponseDto?> CreatePosCheckoutAsync(Guid affiliateId, CreatePosCheckoutRequest request)
    {
        var affiliate = await _db.Affiliates.FindAsync(affiliateId);
        if (affiliate is null) return null;
        if (request.Items.Count == 0) throw new ArgumentException("Order must have at least one item.");

        // A diferencia del storefront público (que cae calladito a WhatsApp si no hay Connect),
        // acá el staff está parado frente al cliente esperando cobrar — mejor fallar visible con
        // un mensaje accionable que devolver un CheckoutUrl null sin explicación.
        var payments = _payments.For(affiliate);
        if (!payments.IsReady(affiliate))
            throw new InvalidOperationException("Conecta Stripe en Configuración antes de cobrar con QR.");

        var order = new Order
        {
            AffiliateId = affiliateId,
            CustomerName = request.CustomerName,
            Notes = request.Notes,
            ItemsJson = JsonArrayField.Serialize(request.Items),
            Subtotal = request.Subtotal,
            Tax = request.Tax,
            Tip = request.Tip,
            Total = request.Total,
            Currency = string.IsNullOrWhiteSpace(request.Currency) ? (string.IsNullOrWhiteSpace(affiliate.Currency) ? "USD" : affiliate.Currency.ToUpperInvariant()) : request.Currency.ToUpperInvariant(),
            Status = OrderStatus.Pending,
            Channel = "POS",
            PaymentMethod = "Card",
        };
        await AttachPosCustomerAsync(order, request.CustomerId, request.PriceListName);
        _db.Orders.Add(order);
        await _db.SaveChangesAsync();

        var checkout = await payments.CreateCheckoutAsync(affiliate, new PaymentCheckoutRequest(
            order.Id, order.Currency, PaymentLines.For(request.Items, request.Tax, request.Tip),
            request.SuccessUrl, request.CancelUrl));

        order.StripeCheckoutSessionId = checkout.CheckoutId;
        await _db.SaveChangesAsync();

        return new CreateOrderResponseDto(order.Id, checkout.Url);
    }

    public async Task<IReadOnlyList<OrderDto>> GetOrdersAsync(Guid affiliateId)
    {
        var orders = await _db.Orders
            .Where(o => o.AffiliateId == affiliateId)
            .OrderByDescending(o => o.CreatedAt)
            .ToListAsync();

        // Historial de cada cliente en una sola consulta (no N+1) para los indicadores de confianza.
        var customerIds = orders.Where(o => o.CustomerId != null).Select(o => o.CustomerId!.Value).Distinct().ToList();
        var customers = customerIds.Count == 0
            ? new Dictionary<Guid, Maalca.Domain.Entities.Customer>()
            : await _db.Customers.Where(c => c.AffiliateId == affiliateId && customerIds.Contains(c.Id))
                .ToDictionaryAsync(c => c.Id);

        // Título de la propuesta de origen, por la llave Order.ProposalId (una sola consulta).
        var proposalIds = orders.Where(o => o.ProposalId != null).Select(o => o.ProposalId!.Value).Distinct().ToList();
        var titles = proposalIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await _db.Proposals.AsNoTracking().Where(p => p.AffiliateId == affiliateId && proposalIds.Contains(p.Id))
                .ToDictionaryAsync(p => p.Id, p => p.Title);

        // Último envío por transportista de cada pedido despachado, por la llave Shipment.OrderId (una sola consulta).
        var shippedIds = orders.Where(o => o.ShippedAt != null).Select(o => o.Id).ToList();
        var shipments = shippedIds.Count == 0
            ? new Dictionary<Guid, (string Status, string? Carrier, string? Url)>()
            : (await _db.Shipments.AsNoTracking().Where(x => x.AffiliateId == affiliateId && shippedIds.Contains(x.OrderId))
                    .Select(x => new { x.OrderId, x.Status, x.ShippedAt, Carrier = x.Carrier!.Name, x.Carrier.TrackingUrlTemplate, x.TrackingNumber }).ToListAsync())
                .GroupBy(x => x.OrderId).ToDictionary(g => g.Key, g =>
                {
                    var last = g.OrderByDescending(x => x.ShippedAt).First();
                    return (Status: last.Status, Carrier: (string?)last.Carrier, Url: ShipmentService.BuildUrl(last.TrackingUrlTemplate, last.TrackingNumber));
                });

        return orders.Select(o =>
        {
            var dto = ToDto(o, o.CustomerId is { } cid && customers.TryGetValue(cid, out var c) ? c : null);
            if (shipments.TryGetValue(o.Id, out var shipment))
                dto = dto with { ShipmentStatus = shipment.Status, ShippingCarrier = shipment.Carrier ?? dto.ShippingCarrier, TrackingUrl = shipment.Url ?? dto.TrackingUrl };
            return o.ProposalId is { } pid && titles.TryGetValue(pid, out var t) ? dto with { ProposalTitle = t } : dto;
        }).ToList();
    }

    public async Task<OrderDto?> UpdateStatusAsync(Guid affiliateId, Guid orderId, string status, int? estimatedMinutes = null)
    {
        var order = await _db.Orders.Include(o => o.Affiliate)
            .FirstOrDefaultAsync(o => o.Id == orderId && o.AffiliateId == affiliateId);
        if (order is null) return null;
        if (!Enum.TryParse<OrderStatus>(status, ignoreCase: true, out var parsed))
            throw new ArgumentException($"Invalid status '{status}'.");

        // Aceptar / "Marcar pagado" desde el panel (Pending -> Paid) pasa por el mismo camino que el pago con
        // Stripe: descuenta inventario, enlaza al cliente y avisa. Antes solo cambiaba el estado y el stock
        // nunca se descontaba. PaymentMethod queda como PayAtTable (mesa) o Manual (cobro fuera de Stripe).
        if (parsed == OrderStatus.Paid && order.Status == OrderStatus.Pending)
        {
            order.PaymentMethod ??= "Manual";
            if (estimatedMinutes is > 0 and <= 240) order.EstimatedReadyAt = DateTime.UtcNow.AddMinutes(estimatedMinutes.Value);
            // Aceptar ES reconocer: silencia la alarma de la Estación de pedidos en todos los
            // dispositivos sin que haga falta una segunda llamada a AcknowledgeAsync.
            order.AcknowledgedAt ??= DateTime.UtcNow;
            await MarkPaidAsync(order, null);
            await _notifications.NotifyCustomerPushAsync(order, "accepted");
            return ToDto(order);
        }

        var previousStatus = order.Status;
        order.Status = parsed;
        order.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        if (parsed == OrderStatus.Fulfilled)
        {
            // Un pedido entregado cuenta como visita del cliente (antes TotalVisits solo subía con citas/filas/reservas).
            if (previousStatus != OrderStatus.Fulfilled && order.CustomerId is { } customerId)
            {
                var customer = await _db.Customers.FirstOrDefaultAsync(c => c.Id == customerId);
                if (customer is not null)
                {
                    customer.TotalVisits += 1;
                    customer.LastVisit = DateTime.UtcNow;
                    customer.UpdatedAt = DateTime.UtcNow;
                    await _db.SaveChangesAsync();
                }
            }
            await _notifications.NotifyOrderFulfilledAsync(order);
            // Si pasó por "Listo" el cliente ya recibió el aviso: no se repite al entregar.
            if (previousStatus != OrderStatus.Ready)
                await _notifications.NotifyCustomerPushAsync(order, "ready");
        }
        else if (parsed == OrderStatus.Ready)
        {
            // Listo para recoger/servir: aviso push al cliente (si activó "Avísame") y el enlace de seguimiento lo muestra.
            if (previousStatus != OrderStatus.Ready)
                await _notifications.NotifyCustomerPushAsync(order, "ready");
        }
        else if (parsed == OrderStatus.Canceled)
            await _notifications.NotifyCustomerPushAsync(order, "canceled");

        var dto = ToDto(order);
        await _realtime.NotifyOrderUpdatedAsync(affiliateId, dto);
        return dto;
    }

    public async Task<OrderDto?> SetEstimateAsync(Guid affiliateId, Guid orderId, int minutes)
    {
        if (minutes is < 1 or > 240) throw new ArgumentException("Minutes must be between 1 and 240.");
        var order = await _db.Orders.FirstOrDefaultAsync(o => o.Id == orderId && o.AffiliateId == affiliateId);
        if (order is null) return null;
        var previousEta = order.EstimatedReadyAt;
        order.EstimatedReadyAt = DateTime.UtcNow.AddMinutes(minutes);
        order.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        if (previousEta is not null && order.EstimatedReadyAt > previousEta)
            await _notifications.NotifyCustomerPushAsync(order, "delayed");
        var dto = ToDto(order);
        await _realtime.NotifyOrderUpdatedAsync(affiliateId, dto);
        return dto;
    }

    public async Task<OrderDto?> AcknowledgeAsync(Guid affiliateId, Guid orderId)
    {
        var order = await _db.Orders.FirstOrDefaultAsync(o => o.Id == orderId && o.AffiliateId == affiliateId);
        if (order is null) return null;
        // No-op si ya estaba reconocido (p. ej. otra tablet de la estación llegó primero) — no
        // pisa el timestamp original ni dispara un UpdatedAt/notificación de más.
        if (order.AcknowledgedAt is null)
        {
            order.AcknowledgedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync();
        }
        var dto = ToDto(order);
        await _realtime.NotifyOrderUpdatedAsync(affiliateId, dto);
        return dto;
    }

    public async Task<OrderTrackingDto?> GetTrackingAsync(string token)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 64) return null;
        var order = await _db.Orders.Include(o => o.Affiliate).FirstOrDefaultAsync(o => o.TrackingToken == token);
        if (order?.Affiliate is null) return null;
        var a = order.Affiliate;
        // Pedido terminado hace más de 24 h: el enlace deja de mostrar el detalle. Un envío despachado sigue
        // visible 30 días (va en camino varios días y el cliente necesita su número de rastreo).
        var expired = order.ShippedAt is { } shippedAt
            ? shippedAt < DateTime.UtcNow.AddDays(-30)
            : order.Status is OrderStatus.Fulfilled or OrderStatus.Canceled
              && (order.UpdatedAt ?? order.CreatedAt) < DateTime.UtcNow.AddHours(-24);
        var payAtVenue = order.PaymentMethod is PayAtPickupMethod or PayAtTableMethod;
        var (deliveryStatus, deliveredAt, receivedBy, carrierUrl, carrierName) = await DeliveryStateAsync(order);
        return new OrderTrackingDto(
            a.Name, a.Slug, string.IsNullOrWhiteSpace(a.LogoUrl) ? a.Logo : a.LogoUrl, a.PrimaryColor, a.Address, a.WhatsApp,
            order.Status.ToString(), payAtVenue, order.CollectedAt is not null,
            order.TableNumber, order.ScheduledFor?.ToString("yyyy-MM-dd"),
            order.CreatedAt, order.UpdatedAt ?? order.CreatedAt, order.EstimatedReadyAt,
            expired ? Array.Empty<OrderItemDto>() : JsonArrayField.Parse<OrderItemDto>(order.ItemsJson),
            order.Subtotal, order.Tax, order.Tip, order.Total, order.Currency, expired,
            CanPayOnline: CanPayOnline(order, a),
            Language: a.Language == "en" ? "en" : "es",
            FulfillmentType: order.FulfillmentType,
            ShippingMethodName: order.ShippingMethodName,
            ShippingCost: order.ShippingCost,
            ShipTo: expired ? null : ShipToOf(order),
            ShippingCarrier: carrierName ?? order.ShippingCarrier,
            TrackingNumber: order.TrackingNumber,
            TrackingUrl: carrierUrl ?? ShippingPricing.TrackingUrl(order.ShippingCarrier, order.TrackingNumber),
            ShippedAt: order.ShippedAt,
            OrderCode: order.Id.ToString("N")[..8].ToUpperInvariant(),
            DeliveryStatus: deliveryStatus,
            DeliveredAt: deliveredAt,
            ReceivedBy: expired ? null : receivedBy);
    }

    /// <summary>
    /// Dónde va la entrega del pedido: por la ruta (parada pendiente en una ruta planificada o en curso, o la entrega
    /// registrada con quién recibió) o por transportista (último paquete, con el enlace de rastreo del negocio).
    /// </summary>
    private async Task<(string? Status, DateTime? DeliveredAt, string? ReceivedBy, string? CarrierUrl, string? CarrierName)> DeliveryStateAsync(Order order)
    {
        var stop = await _db.RouteStops.AsNoTracking().Include(s => s.Route)
            .Where(s => s.OrderId == order.Id && s.Status != "skipped" && s.Status != "failed")
            .OrderByDescending(s => s.Status == "visited").FirstOrDefaultAsync();
        if (stop is not null)
        {
            if (stop.Status == "visited")
            {
                var d = await _db.Deliveries.AsNoTracking().Where(x => x.RouteStopId == stop.Id).OrderByDescending(x => x.DeliveredAt).FirstOrDefaultAsync();
                return ("delivered", d?.DeliveredAt ?? stop.VisitedAt, d?.ReceivedBy, null, null);
            }
            if (stop.Route?.Status == "in_progress") return ("en_route", null, null, null, null);
            if (stop.Route?.Status is "planned" or "loading") return ("scheduled", null, null, null, null);
        }
        var (url, shipmentStatus, shipmentDelivered, carrierName) = await ShipmentService.LatestForOrderAsync(_db, order.Id);
        if (shipmentStatus == ShipmentStatuses.Delivered) return ("delivered", shipmentDelivered, null, url, carrierName);
        if (shipmentStatus is not null || order.ShippedAt is not null) return ("shipped", null, null, url, carrierName);
        return (null, null, null, null, null);
    }

    /// <summary>
    /// Despacho manual de un envío: el negocio compró la etiqueta por su cuenta y anota paquetería + número de
    /// rastreo. El pedido pasa a Fulfilled (cuenta como visita) y el cliente recibe el aviso push "va en camino".
    /// Se puede llamar otra vez para corregir el número sin repetir el aviso.
    /// </summary>
    public async Task<TaxSettingsDto?> GetTaxSettingsAsync(Guid affiliateId)
    {
        var a = await _db.Affiliates.AsNoTracking().FirstOrDefaultAsync(x => x.Id == affiliateId);
        return a is null ? null : new TaxSettingsDto(a.SalesTaxRate, a.SalesTaxOnShipping, a.SalesTaxState);
    }

    public async Task<TaxSettingsDto?> UpdateTaxSettingsAsync(Guid affiliateId, TaxSettingsDto request)
    {
        var a = await _db.Affiliates.FirstOrDefaultAsync(x => x.Id == affiliateId);
        if (a is null) return null;
        if (request.Rate is < 0 or > 25) throw new ArgumentException("La tasa debe estar entre 0 y 25%.");
        a.SalesTaxRate = request.Rate is decimal newRate && newRate > 0 ? Math.Round(newRate, 3) : null;
        var state = request.State?.Trim().ToUpperInvariant();
        if (!string.IsNullOrEmpty(state) && !System.Text.RegularExpressions.Regex.IsMatch(state, "^[A-Z]{2}$"))
            throw new ArgumentException("El estado debe ser de 2 letras (ej. NJ).");
        a.SalesTaxOnShipping = request.TaxShipping;
        a.SalesTaxState = string.IsNullOrEmpty(state) ? null : state;
        a.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return new TaxSettingsDto(a.SalesTaxRate, a.SalesTaxOnShipping, a.SalesTaxState);
    }

    public async Task<OrderDto?> MarkShippedAsync(Guid affiliateId, Guid orderId, string carrier, string trackingNumber)
    {
        var order = await _db.Orders.Include(o => o.Affiliate)
            .FirstOrDefaultAsync(o => o.Id == orderId && o.AffiliateId == affiliateId);
        if (order is null) return null;
        if (order.FulfillmentType != ShippingFulfillment) throw new ArgumentException("Este pedido no es para envío.");
        if (order.Status is OrderStatus.Pending or OrderStatus.Canceled)
            throw new ArgumentException("Solo se despachan pedidos pagados.");
        var c = carrier?.Trim().ToLowerInvariant() ?? "";
        if (!ShippingPricing.Carriers.Contains(c)) throw new ArgumentException("Elige la paquetería.");
        var number = trackingNumber?.Trim() ?? "";
        if (number.Length < 4 || number.Length > 80) throw new ArgumentException("El número de rastreo no es válido.");

        var firstTime = order.ShippedAt is null;
        var previousStatus = order.Status;
        order.ShippingCarrier = c;
        order.TrackingNumber = number;
        order.ShippedAt ??= DateTime.UtcNow;
        order.Status = OrderStatus.Fulfilled;
        order.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        if (previousStatus != OrderStatus.Fulfilled && order.CustomerId is { } customerId)
        {
            var customer = await _db.Customers.FirstOrDefaultAsync(x => x.Id == customerId);
            if (customer is not null)
            {
                customer.TotalVisits += 1;
                customer.LastVisit = DateTime.UtcNow;
                customer.UpdatedAt = DateTime.UtcNow;
                await _db.SaveChangesAsync();
            }
        }
        if (firstTime)
        {
            await _notifications.NotifyOrderShippedAsync(order);
            await _notifications.NotifyCustomerPushAsync(order, "shipped");
        }

        var dto = ToDto(order);
        await _realtime.NotifyOrderUpdatedAsync(affiliateId, dto);
        return dto;
    }

    private bool CanPayOnline(Order order, Affiliate a) =>
        _payments.For(a).IsReady(a)
        && order.CollectedAt is null && order.Status != OrderStatus.Canceled
        && (order.PaymentMethod is PayAtPickupMethod or PayAtTableMethod || order.Status == OrderStatus.Pending)
        && order.Status != OrderStatus.Fulfilled;

    public async Task<bool> SubscribeTrackingPushAsync(string token, PushSubscribeRequest request)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 64) return false;
        if (string.IsNullOrWhiteSpace(request.Endpoint) || request.Endpoint.Length > 1000
            || string.IsNullOrWhiteSpace(request.P256dh) || request.P256dh.Length > 300
            || string.IsNullOrWhiteSpace(request.Auth) || request.Auth.Length > 100)
            throw new ArgumentException("Suscripción de push inválida.");
        var orderId = await _db.Orders.Where(o => o.TrackingToken == token).Select(o => (Guid?)o.Id).FirstOrDefaultAsync();
        if (orderId is null) return false;

        var existing = await _db.Set<OrderPushSubscription>().Where(s => s.OrderId == orderId.Value).ToListAsync();
        var same = existing.FirstOrDefault(s => s.Endpoint == request.Endpoint);
        if (same is not null)
        {
            same.P256dh = request.P256dh; same.Auth = request.Auth; same.Lang = request.Lang == "en" ? "en" : "es";
            same.UpdatedAt = DateTime.UtcNow;
        }
        else
        {
            if (existing.Count >= 3) throw new ArgumentException("Too many devices for this order.");
            _db.Set<OrderPushSubscription>().Add(new OrderPushSubscription
            {
                OrderId = orderId.Value, Endpoint = request.Endpoint, P256dh = request.P256dh, Auth = request.Auth,
                Lang = request.Lang == "en" ? "en" : "es",
            });
        }
        await _db.SaveChangesAsync();
        return true;
    }

    public async Task<TrackingPayResponseDto?> CreateOnlinePaymentAsync(string token, string successUrl, string cancelUrl)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 64) return null;
        if (string.IsNullOrWhiteSpace(successUrl) || string.IsNullOrWhiteSpace(cancelUrl))
            throw new ArgumentException("Return URLs are required.");
        var order = await _db.Orders.Include(o => o.Affiliate).FirstOrDefaultAsync(o => o.TrackingToken == token);
        if (order?.Affiliate is null) return null;
        if (!CanPayOnline(order, order.Affiliate))
            throw new ArgumentException("Online payment is not available for this order.");

        // Los precios ya fueron recalculados desde el catálogo al crear el pedido (RepriceItemsAsync): se reusan tal cual.
        var checkout = await _payments.For(order.Affiliate).CreateCheckoutAsync(order.Affiliate, new PaymentCheckoutRequest(
            order.Id, order.Currency,
            PaymentLines.For(JsonArrayField.Parse<OrderItemDto>(order.ItemsJson), order.Tax, order.Tip, order.ShippingCost, ShippingLineLabel(order)),
            successUrl, cancelUrl,
            CustomerEmail: order.CustomerEmail));

        order.StripeCheckoutSessionId = checkout.CheckoutId;
        await _db.SaveChangesAsync();
        return new TrackingPayResponseDto(checkout.Url!);
    }

    public async Task<OrderTrackingDto?> ConfirmOnlinePaymentAsync(string token, string sessionId)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 64) return null;
        var id = await _db.Orders.Where(o => o.TrackingToken == token).Select(o => (Guid?)o.Id).FirstOrDefaultAsync();
        if (id is null) return null;
        await ConfirmCheckoutAsync(id.Value, sessionId);
        return await GetTrackingAsync(token);
    }

    /// <summary>Un pedido "pagar al recoger/mesero" que se paga online queda cobrado (CollectedMethod = Online).</summary>
    private async Task SettleOnlinePaymentAsync(Order order, string? paymentIntentId,
        string? name = null, string? email = null, string? phone = null)
    {
        var payAtVenue = order.PaymentMethod is PayAtPickupMethod or PayAtTableMethod;
        if (order.Status == OrderStatus.Pending)
            await MarkPaidAsync(order, paymentIntentId, name, email, phone);
        if (payAtVenue && order.CollectedAt is null)
        {
            order.CollectedAt = DateTime.UtcNow;
            order.CollectedMethod = "Online";
            order.StripePaymentIntentId ??= paymentIntentId;
            order.UpdatedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync();
            await _realtime.NotifyOrderUpdatedAsync(order.AffiliateId, ToDto(order));
        }
    }

    internal static string NewTrackingToken() =>
        Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public async Task<OrderDto?> CollectPaymentAsync(Guid affiliateId, Guid orderId, string method, string? reference = null)
    {
        var order = await _db.Orders.FirstOrDefaultAsync(o => o.Id == orderId && o.AffiliateId == affiliateId);
        if (order is null) return null;
        var normalized = method?.Trim().ToLowerInvariant() switch
        {
            "cash" => "Cash", "card" => "Card", "other" => "Other",
            _ => throw new ArgumentException("Method must be Cash, Card or Other."),
        };
        if (order.PaymentMethod is not (PayAtPickupMethod or PayAtTableMethod))
            throw new ArgumentException("This order was already paid online.");
        if (order.Status is OrderStatus.Pending or OrderStatus.Canceled)
            throw new ArgumentException("Accept the order before collecting payment.");
        if (order.CollectedAt is not null) return ToDto(order);

        order.CollectedAt = DateTime.UtcNow;
        order.CollectedMethod = normalized;
        order.CollectedReference = string.IsNullOrWhiteSpace(reference) ? null : reference.Trim();
        order.UpdatedAt = DateTime.UtcNow;
        // Cobrado en el local = venta real: aquí se descuenta el stock (antes un "pagar al recoger" nunca lo tocaba).
        await using (var stock = await StockLedger.BeginAsync(_db))
        {
            await DecrementStockAsync(order);
            await _db.SaveChangesAsync();
            await stock.CommitAsync();
        }

        var dto = ToDto(order);
        await _realtime.NotifyOrderUpdatedAsync(affiliateId, dto);
        return dto;
    }

    public async Task<OrderDto?> ConfirmCheckoutAsync(Guid orderId, string checkoutSessionId)
    {
        var order = await _db.Orders.Include(o => o.Affiliate).FirstOrDefaultAsync(o => o.Id == orderId);
        if (order is null || order.Affiliate is null) return null;
        if (order.StripeCheckoutSessionId != checkoutSessionId) return null; // no confiar en el id sin validarlo contra el pedido

        var payAtVenue = order.PaymentMethod is PayAtPickupMethod or PayAtTableMethod;
        if (order.Status == OrderStatus.Pending || (payAtVenue && order.CollectedAt is null))
        {
            var status = await _payments.For(order.Affiliate).GetCheckoutStatusAsync(order.Affiliate, checkoutSessionId);

            if (status.Paid)
                await SettleOnlinePaymentAsync(order, status.PaymentReference,
                    status.CustomerName, status.CustomerEmail, status.CustomerPhone);
        }

        return ToDto(order);
    }

    public async Task ConfirmFromWebhookAsync(string checkoutSessionId, string? paymentIntentId,
        string? customerName = null, string? customerEmail = null, string? customerPhone = null)
    {
        // Busca por StripeCheckoutSessionId, no por Id de pedido — el webhook solo trae el id de
        // la Session de Stripe, no el nuestro (nunca lo mandamos en la URL del webhook).
        var order = await _db.Orders.Include(o => o.Affiliate)
            .FirstOrDefaultAsync(o => o.StripeCheckoutSessionId == checkoutSessionId);
        if (order is null) return;
        var payAtVenue = order.PaymentMethod is PayAtPickupMethod or PayAtTableMethod;
        if (order.Status != OrderStatus.Pending && !(payAtVenue && order.CollectedAt is null)) return; // ya confirmado por el camino síncrono

        await SettleOnlinePaymentAsync(order, paymentIntentId, customerName, customerEmail, customerPhone);
    }

    private async Task MarkPaidAsync(Order order, string? paymentIntentId,
        string? stripeName = null, string? stripeEmail = null, string? stripePhone = null)
    {
        order.Status = OrderStatus.Paid;
        order.StripePaymentIntentId = paymentIntentId;
        order.UpdatedAt = DateTime.UtcNow;

        // Lo que el cliente escribió antes de pagar manda; lo que Stripe capturó en el Checkout
        // (nombre de la tarjeta, correo, teléfono) solo completa lo que falte.
        if (string.IsNullOrWhiteSpace(order.CustomerName)) order.CustomerName = Clean(stripeName);
        if (string.IsNullOrWhiteSpace(order.CustomerEmail)) order.CustomerEmail = Clean(stripeEmail);
        if (string.IsNullOrWhiteSpace(order.CustomerPhone)) order.CustomerPhone = Clean(stripePhone);
        if (order.CustomerId is null)
        {
            var customer = await LinkCustomerAsync(order.AffiliateId, order.CustomerName, order.CustomerPhone, order.CustomerEmail);
            order.CustomerId = customer?.Id;
        }
        await using (var stock = await StockLedger.BeginAsync(_db))
        {
            await DecrementStockAsync(order);
            await _db.SaveChangesAsync();
            await stock.CommitAsync();
        }

        await _notifications.NotifyOrderConfirmedAsync(order);
        // Pedido recién pagado — aparece como "Nuevo" en el Kitchen Display.
        await _realtime.NotifyOrderUpdatedAsync(order.AffiliateId, ToDto(order));
    }

    /// <summary>
    /// Descuenta stock real de InventoryItem cuando un pedido pasa a Paid — antes de esto, un
    /// negocio de Retail podía vender el mismo último producto N veces sin que el sistema se
    /// enterara (ni Product.Stock ni InventoryItem.Quantity se tocaban en ningún camino de
    /// creación de Order). Solo afecta ItemId que resuelvan a un InventoryItem real del mismo
    /// afiliado (Retail) — Product (Restaurant) y Service (Barber/Service) no llevan control de
    /// stock por diseño, así que sus items simplemente no matchean y no pasa nada. Nunca deja
    /// Quantity negativo (clamp a 0) para no mostrar stock "negativo" en la UI.
    /// </summary>
    private async Task DecrementStockAsync(Order order)
    {
        // Order.CustomerId no tiene llave foránea (es historial): solo se pasa si el cliente existe en este negocio,
        // porque la unidad con serie vendida sí queda enlazada por llave al cliente.
        Guid? customerId = order.CustomerId is { } cid
            && await _db.Customers.AnyAsync(c => c.Id == cid && c.AffiliateId == order.AffiliateId) ? cid : null;
        await DecrementStockAsync(order.AffiliateId, order.ItemsJson, StockSource.Sale(order.Id, customerId), $"Pedido #{order.Id.ToString()[..8]}");
    }

    private async Task DecrementStockAsync(Guid affiliateId, string itemsJson, StockSource source, string label)
    {
        var items = JsonArrayField.Parse<OrderItemDto>(itemsJson);
        if (items.Count == 0) return;

        var itemIds = items
            .Select(i => Guid.TryParse(i.ItemId, out var g) ? g : (Guid?)null)
            .Where(g => g.HasValue)
            .Select(g => g!.Value)
            .Distinct()
            .ToList();
        if (itemIds.Count == 0) return;

        // Camino directo (Retail): el Catálogo ES InventoryItem, misma fila/Id (task #175).
        var inventoryItems = await _db.InventoryItems
            .Where(inv => inv.AffiliateId == affiliateId && itemIds.Contains(inv.Id))
            .ToListAsync();

        foreach (var item in items)
        {
            if (!Guid.TryParse(item.ItemId, out var itemId)) continue;
            var inv = inventoryItems.FirstOrDefault(i => i.Id == itemId);
            if (inv is null) continue;

            await StockLedger.IssueAsync(_db, inv, item.Qty, source, $"Venta — {label}");
        }

        // Camino de receta (Restaurante): itemId es un Product (plato), no un InventoryItem
        // directo — se resuelve vía ProductIngredient a los ingredientes reales y se descuenta
        // Quantity(receta) x cantidad vendida. Sin esto un plato nunca tocaba ningún ingrediente
        // (task #291/#292 — la causa concreta de "el módulo de inventario es una mierda" para
        // Restaurante, a diferencia de Retail arriba).
        var recipeLines = await _db.ProductIngredients
            .Where(pi => itemIds.Contains(pi.ProductId))
            .ToListAsync();
        if (recipeLines.Count == 0) return;

        var ingredientIds = recipeLines.Select(pi => pi.InventoryItemId).Distinct().ToList();
        var ingredientItems = await _db.InventoryItems
            .Where(inv => inv.AffiliateId == affiliateId && ingredientIds.Contains(inv.Id))
            .ToListAsync();

        foreach (var item in items)
        {
            if (!Guid.TryParse(item.ItemId, out var productId)) continue;
            foreach (var line in recipeLines.Where(pi => pi.ProductId == productId))
            {
                var inv = ingredientItems.FirstOrDefault(i => i.Id == line.InventoryItemId);
                if (inv is null) continue;

                // InventoryItem.Quantity es decimal (antes int + Math.Ceiling) — se descuenta la
                // fracción exacta de la receta (ej. 0.5 kg por plato), sin redondear.
                var consumed = line.Quantity * item.Qty;
                if (consumed <= 0) continue;

                await StockLedger.IssueAsync(_db, inv, consumed, source, $"Venta (receta) — {label}");
            }
        }
    }

    private static string? Clean(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();

    /// <summary>Cliente (Customers) de una cuenta de tienda. Se resuelve con la llave de contacto de la
    /// CUENTA (su correo verificado y su teléfono), no con lo que el cliente escribió en el formulario del
    /// pedido — así quien ya compró como invitado con ese mismo teléfono conserva su historial al abrir
    /// cuenta, en vez de quedar partido en dos registros. Null si la cuenta no tiene correo (cae al enlace normal).</summary>
    private Task<Maalca.Domain.Entities.Customer?> LinkStoreAccountCustomerAsync(Guid affiliateId, Guid storeCustomerId)
        => StoreAccounts.LinkCustomerAsync(_db, _customers, affiliateId, storeCustomerId);

    /// <summary>Cliente del pedido, reconocido por su llave de contacto. La implementación vive en
    /// CustomerService (tarea #244): este servicio tenía una copia que comparaba el teléfono como
    /// texto, así que el mismo cliente se duplicaba al escribirlo con otro formato.</summary>
    private Task<Maalca.Domain.Entities.Customer?> LinkCustomerAsync(Guid affiliateId, string? name, string? phone, string? email)
        => _customers.ResolveOrCreateCustomerAsync(affiliateId, name ?? string.Empty, phone, email);

    private const string PayAtTableMethod = "PayAtTable";
    internal const string PayAtPickupMethod = "PayAtPickup";
    private const int MaxPendingPickupPerContact = 2;

    /// <summary>Pedido para recoger pagando en el local: sin cobro online no hay otra barrera, así que
    /// exige contacto real, limita los pendientes por contacto (anti-spam) y aplica las reglas de
    /// confianza del negocio (ver PickupTrustDecision).</summary>
    private async Task ValidatePickupAsync(Affiliate affiliate, CreateOrderRequest request, string? tableNumber, decimal total)
    {
        if (tableNumber is not null) throw new ArgumentException("Pay-at-pickup cannot be combined with a table number.");
        var name = request.CustomerName?.Trim();
        var phone = request.CustomerPhone?.Trim();
        var email = request.CustomerEmail?.Trim();
        if (string.IsNullOrEmpty(name) || (string.IsNullOrEmpty(phone) && string.IsNullOrEmpty(email)))
            throw new ArgumentException("Para pedir y pagar al recoger necesitamos tu nombre y un teléfono o correo.");
        // "El mismo cliente" es una LLAVE, no un teléfono escrito: se resuelve una vez (SIN crearlo,
        // el pedido todavía puede rechazarse) y tanto el anti-spam como las reglas de confianza
        // cuentan por Orders.CustomerId. Antes bastaba cambiar el formato del número para esquivar
        // el límite de pendientes y para aparecer como cliente nuevo sin "No vino" encima.
        var known = await _customers.FindCustomerAsync(affiliate.Id, phone, email);
        var since = DateTime.UtcNow.AddHours(-3);
        var pending = known is null ? 0 : await _db.Orders.CountAsync(o =>
            o.AffiliateId == affiliate.Id && o.CustomerId == known.Id &&
            o.PaymentMethod == PayAtPickupMethod && o.Status == OrderStatus.Pending && o.CreatedAt >= since);
        if (pending >= MaxPendingPickupPerContact)
            throw new ArgumentException("Ya tienes pedidos pendientes. Espera a que el negocio los confirme.");
        var stripeReady = _payments.For(affiliate).IsReady(affiliate);
        var blocked = PickupTrustDecision(affiliate.PickupNoShowRequiresCard, affiliate.PickupNewCustomerLimit,
            known?.TotalVisits ?? 0, known?.NoShows ?? 0, total, stripeReady,
            english: string.Equals(request.Language, "en", StringComparison.OrdinalIgnoreCase),
            contact: string.IsNullOrWhiteSpace(affiliate.WhatsApp) ? null : affiliate.WhatsApp.Trim());
        if (blocked is not null) throw new ArgumentException(blocked);
    }

    /// <summary>
    /// Regla de confianza para "pagar al recoger" (pura, sin BD — se prueba aislada). Devuelve null
    /// si se permite, o el mensaje para el cliente si no. Verificar el teléfono no evita que alguien
    /// no venga; lo que protege es pedir tarjeta a quien ya falló o a un cliente nuevo con pedido grande.
    /// El mensaje NO revela si ese teléfono tiene un "No vino" (se dice igual para cualquier caso).
    /// </summary>
    internal static string? PickupTrustDecision(bool noShowRequiresCard, decimal? newCustomerLimit,
        int visits, int noShows, decimal total, bool stripeReady, bool english = false, string? contact = null)
    {
        var payOnline = (stripeReady, english, contact) switch
        {
            (true, false, _) => "Puedes completarlo pagando con tarjeta.",
            (true, true, _) => "You can complete it by paying by card.",
            (false, false, { } c) => $"Escríbele al negocio por WhatsApp al {c} para coordinarlo.",
            (false, true, { } c) => $"Message the business on WhatsApp at {c} to arrange it.",
            (false, false, null) => "Comunícate directamente con el negocio para hacerlo.",
            (false, true, null) => "Please contact the business directly to arrange it.",
        };
        if (noShowRequiresCard && noShows > 0)
            return english
                ? $"This business requires prepayment for this order. {payOnline}"
                : $"Para este pedido el negocio requiere pago por adelantado. {payOnline}";
        if (newCustomerLimit is decimal limit && visits == 0 && total > limit)
            return english
                ? $"For your first order, pay-at-pickup is available up to ${limit:0.00}. {payOnline}"
                : $"En tu primer pedido, pagar al recoger está disponible hasta ${limit:0.00}. {payOnline}";
        return null;
    }

    public async Task<OrderDto?> MarkNoShowAsync(Guid affiliateId, Guid orderId)
    {
        var order = await _db.Orders.FirstOrDefaultAsync(o => o.Id == orderId && o.AffiliateId == affiliateId);
        if (order is null) return null;
        if (order.PaymentMethod != PayAtPickupMethod)
            throw new ArgumentException("Solo los pedidos para pagar al recoger se pueden marcar como \"No vino\".");
        if (order.CollectedAt is not null || order.Status == OrderStatus.Fulfilled)
            throw new ArgumentException("Este pedido ya se cobró o entregó.");
        Maalca.Domain.Entities.Customer? customer = null;
        if (order.NoShowAt is null)
        {
            order.NoShowAt = DateTime.UtcNow;
            order.Status = OrderStatus.Canceled;
            order.UpdatedAt = DateTime.UtcNow;
            if (order.CustomerId is { } cid)
            {
                customer = await _db.Customers.FirstOrDefaultAsync(c => c.Id == cid);
                if (customer is not null) { customer.NoShows += 1; customer.UpdatedAt = DateTime.UtcNow; }
            }
            await _db.SaveChangesAsync();
        }
        customer ??= order.CustomerId is { } id2 ? await _db.Customers.FirstOrDefaultAsync(c => c.Id == id2) : null;
        var dto = ToDto(order, customer);
        await _realtime.NotifyOrderUpdatedAsync(affiliateId, dto);
        return dto;
    }

    /// <summary>Deshacer un "No vino": el cliente recupera su historial. Con reactivate (por defecto, error de
    /// marcado) el pedido vuelve a "Listo"; sin él solo se quita la marca y el pedido sigue cancelado.</summary>
    public async Task<OrderDto?> UndoNoShowAsync(Guid affiliateId, Guid orderId, bool reactivate = true)
    {
        var order = await _db.Orders.FirstOrDefaultAsync(o => o.Id == orderId && o.AffiliateId == affiliateId);
        if (order is null) return null;
        Maalca.Domain.Entities.Customer? customer = order.CustomerId is { } cid
            ? await _db.Customers.FirstOrDefaultAsync(c => c.Id == cid) : null;
        if (order.NoShowAt is not null)
        {
            order.NoShowAt = null;
            order.Status = reactivate ? OrderStatus.Ready : OrderStatus.Canceled;
            order.UpdatedAt = DateTime.UtcNow;
            if (customer is not null && customer.NoShows > 0) { customer.NoShows -= 1; customer.UpdatedAt = DateTime.UtcNow; }
            await _db.SaveChangesAsync();
        }
        var dto = ToDto(order, customer);
        await _realtime.NotifyOrderUpdatedAsync(affiliateId, dto);
        return dto;
    }

    public async Task<PickupRulesDto?> GetPickupRulesAsync(Guid affiliateId)
    {
        var a = await _db.Affiliates.FirstOrDefaultAsync(x => x.Id == affiliateId);
        return a is null ? null : new PickupRulesDto(a.PickupNewCustomerLimit, a.PickupNoShowRequiresCard);
    }

    public async Task<PickupRulesDto?> UpdatePickupRulesAsync(Guid affiliateId, PickupRulesDto request)
    {
        var a = await _db.Affiliates.FirstOrDefaultAsync(x => x.Id == affiliateId);
        if (a is null) return null;
        if (request.NewCustomerLimit is decimal l && (l < 0 || l > 10000))
            throw new ArgumentException("El límite debe estar entre $0 y $10,000.");
        a.PickupNewCustomerLimit = request.NewCustomerLimit is decimal v ? Math.Round(v, 2) : null;
        a.PickupNoShowRequiresCard = request.NoShowRequiresCard;
        a.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return new PickupRulesDto(a.PickupNewCustomerLimit, a.PickupNoShowRequiresCard);
    }
    private const int MaxTableLength = 20;
    private const int MaxPendingPayAtTablePerTable = 3;

    /// <summary>
    /// Valida el pedido de mesa y devuelve el número normalizado (o null si no es de mesa).
    /// Solo Restaurante. El tope de pedidos "pagar al mesero" pendientes por mesa evita que
    /// alguien fotografíe el QR y llene el panel de pedidos falsos sin pasar por Stripe.
    /// </summary>
    private async Task<string?> ValidateTableAsync(Affiliate affiliate, CreateOrderRequest request)
    {
        var table = request.TableNumber?.Trim();
        if (string.IsNullOrEmpty(table))
        {
            if (request.PayAtTable) throw new ArgumentException("Pay-at-table requires a table number.");
            return null;
        }

        if (affiliate.BusinessType != BusinessType.Restaurant)
            throw new ArgumentException("Table orders are only available for restaurants.");
        if (table.Length > MaxTableLength || !table.All(c => char.IsLetterOrDigit(c) || c == '-' || c == ' '))
            throw new ArgumentException("Invalid table number.");

        if (request.PayAtTable)
        {
            var since = DateTime.UtcNow.AddHours(-2);
            var pending = await _db.Orders.CountAsync(o =>
                o.AffiliateId == affiliate.Id && o.TableNumber == table &&
                o.PaymentMethod == PayAtTableMethod && o.Status == OrderStatus.Pending &&
                o.CreatedAt >= since);
            if (pending >= MaxPendingPayAtTablePerTable)
                throw new ArgumentException("Too many pending orders for this table. Please ask your server.");
        }

        return table;
    }

    private static readonly Dictionary<string, string> DiaLabelEs = new()
    {
        ["lunes"] = "el lunes", ["martes"] = "el martes", ["miercoles"] = "el miércoles", ["jueves"] = "el jueves",
        ["viernes"] = "el viernes", ["sabado"] = "el sábado", ["domingo"] = "el domingo",
    };

    /// <summary>
    /// Regla de "cerrado": con Horario y zona horaria configurados, si el negocio está cerrado ahora
    /// el pedido debe venir programado (<c>ScheduledFor</c>) para la próxima apertura. Abierto, o
    /// sin horario configurado, devuelve null (pedido para ahora). Lo mismo que la web valida al
    /// instante; esto cubre pestañas abiertas desde hace horas y llamadas directas al API.
    /// </summary>
    private static DateOnly? ResolveSchedule(Affiliate affiliate, CreateOrderRequest request)
    {
        var hours = BusinessHoursCheck.Evaluate(
            JsonArrayField.Parse<HorarioEntryDto>(affiliate.Horario), affiliate.Timezone, DateTime.UtcNow);
        if (!hours.Known || hours.IsOpen) return null;

        if (hours.NextOpenDate is not { } next)
            throw new ArgumentException("Estamos cerrados por ahora y no hay una próxima apertura configurada.");

        var when = hours.DaysAhead switch
        {
            0 => "hoy",
            1 => "mañana",
            _ => hours.NextDayToken is not null && DiaLabelEs.TryGetValue(hours.NextDayToken, out var label) ? label : "la próxima apertura",
        };
        var hint = $"Estamos cerrados. Programa tu pedido para {when} a las {hours.NextOpensAt}.";

        if (!string.IsNullOrWhiteSpace(request.TableNumber))
            throw new ArgumentException("Los pedidos de mesa solo se pueden hacer mientras estamos abiertos.");
        if (!DateOnly.TryParseExact(request.ScheduledFor, "yyyy-MM-dd", out var requested))
            throw new ArgumentException(hint);
        if (requested != next)
            throw new ArgumentException("La fecha del pedido programado ya no es válida. Actualiza la página e inténtalo de nuevo.");
        return requested;
    }

    private static OrderDto ToDto(Order o) => ToDto(o, null);

    private static OrderDto ToDto(Order o, Maalca.Domain.Entities.Customer? customer) => new(
        o.Id,
        o.CustomerName,
        o.CustomerPhone,
        o.CustomerEmail,
        o.Notes,
        JsonArrayField.Parse<OrderItemDto>(o.ItemsJson),
        o.Subtotal,
        o.Tax,
        o.Total,
        o.Currency,
        o.Status.ToString(),
        o.CreatedAt,
        o.Channel,
        o.PaymentMethod,
        o.Tip,
        o.TableNumber,
        o.ScheduledFor?.ToString("yyyy-MM-dd"),
        o.CollectedAt,
        o.CollectedMethod,
        o.EstimatedReadyAt,
        o.AcknowledgedAt,
        o.CollectedReference,
        o.NoShowAt,
        customer?.TotalVisits,
        customer?.NoShows,
        o.PriceListName,
        o.FulfillmentType,
        o.ShippingMethodName,
        o.ShippingCost,
        ShipToOf(o),
        o.ShippingCarrier,
        o.TrackingNumber,
        ShippingPricing.TrackingUrl(o.ShippingCarrier, o.TrackingNumber),
        o.ShippedAt,
        o.TaxRate,
        o.LabelUrl,
        o.LabelCost,
        o.ProposalId
    );

    private static ShippingAddressDto? ShipToOf(Order o) =>
        o.FulfillmentType != ShippingFulfillment || string.IsNullOrEmpty(o.ShipToLine1)
            ? null
            : new ShippingAddressDto(o.ShipToName, o.ShipToLine1, o.ShipToLine2, o.ShipToCity ?? "", o.ShipToState ?? "", o.ShipToZip ?? "");
}
