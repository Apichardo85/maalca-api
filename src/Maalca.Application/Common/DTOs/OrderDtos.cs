namespace Maalca.Application.Common.DTOs;

/// <param name="Notes">
/// Personalización de esta línea (ej. "sin cebolla, extra queso") — distinto de Order.Notes,
/// que son instrucciones generales del pedido completo.
/// </param>
public record OrderItemDto(string ItemId, string Name, decimal Price, int Qty, string? Notes = null);

/// <param name="SuccessUrl">A dónde vuelve el cliente si el pago se completó (Checkout mode=payment).</param>
/// <param name="CancelUrl">A dónde vuelve el cliente si canceló el pago.</param>
/// <param name="Tip">Propina — Restaurante. 0 si el negocio no la ofrece o el cliente no dejó.</param>
/// <param name="TableNumber">Mesa (QR por mesa). Solo Restaurante; null = pedido normal.</param>
/// <param name="ScheduledFor">"yyyy-MM-dd": pedido programado para la próxima apertura. Obligatorio cuando el negocio está cerrado (y tiene Horario + zona horaria); se ignora si está abierto.</param>
/// <param name="PayAtPickup">true = pedido para recoger pagando en el local (sin Stripe, sin mesa): exige nombre y teléfono o correo; queda Pending hasta que el personal lo acepta.</param>
/// <param name="PayAtTable">true = el cliente paga al mesero (requiere TableNumber): sin Stripe, queda Pending hasta que el personal lo acepta.</param>
public record CreateOrderRequest(
    IReadOnlyList<OrderItemDto> Items,
    decimal Subtotal,
    decimal Tax,
    decimal Total,
    string? CustomerName,
    string? CustomerPhone,
    string? CustomerEmail,
    string? Notes,
    string? Currency,
    string? SuccessUrl,
    string? CancelUrl,
    decimal Tip = 0,
    string? TableNumber = null,
    bool PayAtTable = false,
    string? ScheduledFor = null,
    bool PayAtPickup = false,
    // Envío a domicilio: FulfillmentType = "shipping" + método elegido + dirección. Null = recoger/mesa como siempre.
    string? FulfillmentType = null,
    Guid? ShippingMethodId = null,
    ShippingAddressDto? ShipTo = null,
    // Idioma de la tienda ("es"/"en") para los mensajes de rechazo; null = español.
    string? Language = null
);

/// <param name="CheckoutUrl">
/// Null si el afiliado todavía no tiene Stripe Connect activo (ChargesEnabled=false) — en ese
/// caso el pedido se guarda igual como Pending, y el storefront debe caer al flujo de
/// WhatsApp existente en vez de intentar cobrar.
/// </param>
public record CreateOrderResponseDto(Guid OrderId, string? CheckoutUrl, string? TrackingToken = null);

public record OrderDto(
    Guid Id,
    string? CustomerName,
    string? CustomerPhone,
    string? CustomerEmail,
    string? Notes,
    IReadOnlyList<OrderItemDto> Items,
    decimal Subtotal,
    decimal Tax,
    decimal Total,
    string Currency,
    string Status,
    DateTime CreatedAt,
    string Channel = "Online",
    string? PaymentMethod = null,
    decimal Tip = 0,
    string? TableNumber = null,
    string? ScheduledFor = null,
    DateTime? CollectedAt = null,
    string? CollectedMethod = null,
    DateTime? EstimatedReadyAt = null,
    DateTime? AcknowledgedAt = null,
    string? CollectedReference = null,
    // "No vino" (ver Order.NoShowAt).
    DateTime? NoShowAt = null,
    // Historial del cliente para la Estación/Pedidos (null = sin cliente enlazado o no calculado
    // en esta respuesta — p. ej. eventos en tiempo real; el front conserva el valor que ya tenía).
    int? CustomerVisits = null,
    int? CustomerNoShows = null,
    // Lista de precios aplicada (null = precio público) y envío (null = recoger/mesa).
    string? PriceListName = null,
    string? FulfillmentType = null,
    string? ShippingMethodName = null,
    decimal ShippingCost = 0,
    ShippingAddressDto? ShipTo = null,
    string? ShippingCarrier = null,
    string? TrackingNumber = null,
    string? TrackingUrl = null,
    DateTime? ShippedAt = null,
    decimal? TaxRate = null,
    string? LabelUrl = null,
    decimal? LabelCost = null,
    // Pedido que salió de una cotización aceptada (Channel = "Quote"): la llave a la propuesta y su título, para que
    // el panel diga "Desde la propuesta · {título}" y no muestre tiempos de cocina ni mesa.
    Guid? ProposalId = null,
    string? ProposalTitle = null,
    // Estado del último envío por transportista (shipped, delivered o returned), por la llave Shipment.OrderId. Despachar
    // deja el pedido Fulfilled (lo que ya leen ventas, visitas y avisos); esto dice si el paquete llegó. Null = sin envío
    // por transportista o no calculado en esta respuesta (eventos en tiempo real): el front conserva el que ya tenía.
    string? ShipmentStatus = null
);

/// <summary>Reglas de confianza para pagar al recoger (dashboard → Pedidos).</summary>
public record PickupRulesDto(decimal? NewCustomerLimit, bool NoShowRequiresCard);

public record UpdateOrderStatusRequest(string Status, int? EstimatedMinutes = null);

/// <param name="Minutes">Minutos desde ahora hasta que el pedido estará listo (1–240).</param>
public record SetOrderEtaRequest(int Minutes);

/// <summary>Vista pública (sin login) para /t/{token}: solo lo que el cliente necesita ver de su pedido.</summary>
public record OrderTrackingDto(
    string BusinessName,
    string Slug,
    string? LogoUrl,
    string? BrandColor,
    string? Address,
    string? WhatsApp,
    string Status,
    bool PayAtVenue,
    bool Collected,
    string? TableNumber,
    string? ScheduledFor,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    DateTime? EstimatedReadyAt,
    IReadOnlyList<OrderItemDto> Items,
    decimal Subtotal,
    decimal Tax,
    decimal Tip,
    decimal Total,
    string Currency,
    bool Expired,
    bool CanPayOnline = false,
    string Language = "es",
    string? FulfillmentType = null,
    string? ShippingMethodName = null,
    decimal ShippingCost = 0,
    ShippingAddressDto? ShipTo = null,
    string? ShippingCarrier = null,
    string? TrackingNumber = null,
    string? TrackingUrl = null,
    DateTime? ShippedAt = null,
    string? OrderCode = null,
    // Entrega con flota propia o por transportista: "scheduled" (en una ruta que no ha salido), "en_route",
    // "shipped" o "delivered"; con quién recibió cuando lo entregó la ruta.
    string? DeliveryStatus = null,
    DateTime? DeliveredAt = null,
    string? ReceivedBy = null);

public record TrackingPayRequest(string SuccessUrl, string CancelUrl);

public record TrackingPayResponseDto(string CheckoutUrl);

public record TrackingConfirmRequest(string SessionId);

/// <param name="Method">"Cash" | "Card" | "Other" — cómo se cobró en el local.</param>
/// <param name="Reference">Opcional — número de ticket/orden del POS real (ej. Toast) para conciliar luego. MaalCa no procesa el cobro, solo lo anota.</param>
public record CollectOrderPaymentRequest(string Method, string? Reference = null);

public record ConfirmOrderRequest(string CheckoutSessionId);

/// <summary>
/// POS (Etapa D, fase 1) — venta presencial registrada desde el dashboard. A diferencia de
/// CreateOrderRequest (storefront público, pasa por Stripe Checkout), esto entra directo como
/// Paid: el cobro real (efectivo, tarjeta externa, etc.) ya ocurrió en el mostrador, el POS
/// solo lo deja constando. PaymentMethod: "Cash" | "Card" | "Other".
/// </summary>
public record CreatePosOrderRequest(
    IReadOnlyList<OrderItemDto> Items,
    decimal Subtotal,
    decimal Tax,
    decimal Total,
    string? CustomerName,
    string? Notes,
    string? Currency,
    string PaymentMethod,
    decimal Tip = 0,
    // Cliente elegido en el POS (Customers) y la lista de precios que el POS aplicó; opcionales.
    Guid? CustomerId = null,
    string? PriceListName = null
);

/// <summary>
/// POS con cobro real de Stripe (Etapa D, fase 2) — a diferencia de CreatePosOrderRequest
/// (Cash/Other, entra directo Paid porque el cobro ya pasó por fuera), esto genera una Checkout
/// Session con la cuenta Connect del negocio (mismo direct charge que el storefront público) y
/// el pedido queda Pending hasta que el cliente paga desde su propio teléfono (QR/link) — el
/// webhook de Connect confirma el pago igual que en CreateOrderAsync. SuccessUrl/CancelUrl
/// apuntan a una página pública genérica de "gracias" (no requiere volver al POS: el POS se
/// entera del pago vía SignalR, no por la redirección).
/// </summary>
public record CreatePosCheckoutRequest(
    IReadOnlyList<OrderItemDto> Items,
    decimal Subtotal,
    decimal Tax,
    decimal Total,
    string? CustomerName,
    string? Notes,
    string? Currency,
    string SuccessUrl,
    string CancelUrl,
    decimal Tip = 0,
    Guid? CustomerId = null,
    string? PriceListName = null
);
