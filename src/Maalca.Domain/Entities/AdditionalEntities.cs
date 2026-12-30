using Maalca.Domain.Common;
using Maalca.Domain.Enums;

namespace Maalca.Domain.Entities;

[Versioned("Miembro del equipo", "Team member")]
public class TeamMember : AuditableEntity
{
    public Guid AffiliateId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string Role { get; set; } = "Staff";
    public string Department { get; set; } = "General";
    public DateTime JoinDate { get; set; }
    public bool IsActive { get; set; } = true;
    /// <summary>Foto subida por el dueño desde Equipo. Su sola presencia autoriza mostrarla en
    /// canales públicos (página de reserva, MenuBoard) — sin foto, esos canales caen a un
    /// avatar con iniciales en vez de exponer una imagen no aprobada.</summary>
    public string? PhotoUrl { get; set; }

    // ── Gestión de equipo (ponche + nómina) ──────────────────────────
    // Tarifa por hora, opcional — sin esto no se puede calcular nómina (ver
    // TimeClockService.GetPayrollAsync, que salta a los miembros sin tarifa configurada).
    public decimal? HourlyRate { get; set; }
    // PIN de 4-6 dígitos para poncharse desde el kiosko público (/{slug}/ponche) sin necesitar
    // login propio — mismo nivel de fricción que el resto de los flujos públicos del proyecto.
    // No es una contraseña real (no protege dinero ni datos sensibles del cliente), así que se
    // guarda en texto plano a propósito, igual de simple que el resto de este modelo.
    [NotVersioned] public string? PinCode { get; set; }

    public Affiliate? Affiliate { get; set; }
}

/// <summary>
/// Ponche de entrada/salida (gestión de equipo — ponche/nómina). Se crea al ponchar entrada
/// (ClockOut null = turno abierto) y se cierra al ponchar salida. El dueño puede corregir a
/// mano un ponche olvidado (Source="Manual") sin necesitar que el empleado vuelva a poncharse.
/// </summary>
public class TimeEntry : AuditableEntity
{
    public Guid AffiliateId { get; set; }
    public Guid TeamMemberId { get; set; }
    public DateTime ClockIn { get; set; }
    public DateTime? ClockOut { get; set; }
    // "Kiosk" (poncheo real desde /{slug}/ponche) | "Manual" (corrección del dueño/gerente)
    public string Source { get; set; } = "Kiosk";
    public string? Notes { get; set; }

    public Affiliate? Affiliate { get; set; }
    public TeamMember? TeamMember { get; set; }
}

/// <summary>
/// Tarea asignada a un miembro del equipo (gestión de equipo — tareas). Tablero simple de tres
/// estados, mismo nivel de simplicidad que el resto del proyecto (sin subtareas, checklists
/// anidados ni dependencias entre tareas).
/// </summary>
public class StaffTask : AuditableEntity
{
    public Guid AffiliateId { get; set; }
    // Nullable: una tarea puede crearse sin asignar todavía a nadie específico.
    public Guid? TeamMemberId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    // Pending / InProgress / Done
    public string Status { get; set; } = "Pending";
    public DateTime? DueDate { get; set; }
    public DateTime? CompletedAt { get; set; }

    public Affiliate? Affiliate { get; set; }
    public TeamMember? TeamMember { get; set; }
}

public class InventoryItem : AuditableEntity
{
    public Guid AffiliateId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? NameEn { get; set; }
    public string? Description { get; set; }
    public string? DescriptionEn { get; set; }
    public string? Category { get; set; }
    // decimal (antes int) para que kg/litros descuenten exacto — Comunidad y las recetas de
    // Restaurante consumen fracciones (0.25 kg por plato) que un int obligaba a redondear.
    public decimal Quantity { get; set; } = 0;
    public decimal MinStock { get; set; } = 0;
    public decimal UnitPrice { get; set; }
    /// <summary>Precio "antes" (tachado) para mostrar una oferta en la tienda pública. Null = sin oferta;
    /// solo tiene efecto visual si es mayor que UnitPrice (el cobro siempre usa UnitPrice).</summary>
    public decimal? CompareAtPrice { get; set; }
    /// <summary>Si es true, la tienda pública muestra "Agotado"/"Quedan N" y el API rechaza pedidos que
    /// superen Quantity. Default false: Quantity vale 0 por defecto y sin este interruptor todos los
    /// productos que nunca llevaron inventario aparecerían agotados.</summary>
    public bool TrackStock { get; set; } = false;
    /// <summary>Retail: el dueño lo marca para que salga primero y con insignia en la tienda pública.</summary>
    public bool Featured { get; set; } = false;
    /// <summary>Retail: insignia "Popular" (más vendido) en la tienda pública.</summary>
    public bool Popular { get; set; } = false;
    /// <summary>Unidad de medida ("unidad", "kg", "lb", "litro", "caja", ...) — solo informativa,
    /// no convierte cantidades entre unidades.</summary>
    public string Unit { get; set; } = "unidad";
    public string Status { get; set; } = "Active";
    public string? ImageUrl { get; set; }
    public string? Images { get; set; }
    public bool IsPubliclyVisible { get; set; } = false;
    public int SortOrder { get; set; } = 0;
    public bool IsDemo { get; set; } = false;

    /// <summary>Código de barra real del producto (UPC/EAN escaneado o tecleado a mano) —
    /// opcional, no todos los productos de fábrica traen uno.</summary>
    public string? Barcode { get; set; }
    /// <summary>Código interno propio, siempre generado automáticamente al crear el item (nunca
    /// queda vacío) para poder identificarlo aunque no tenga Barcode de fábrica.</summary>
    public string? InternalCode { get; set; }

    // ── MaalCa Comunidad (Fase 1) ────────────────────────────────────────
    /// <summary>Costo por unidad (distinto de UnitPrice, que es precio de VENTA en Retail). Base
    /// del costo real por porción/plato de Recipe/Combo. 0 para donaciones en especie si el
    /// afiliado no les asigna un valor.</summary>
    public decimal UnitCost { get; set; } = 0;
    public DateOnly? ExpirationDate { get; set; }
    /// <summary>Origen del insumo — null en verticales que no lo usan (Retail/Restaurante).</summary>
    public InventorySource? Source { get; set; }

    // ── Tienda (Retail): atributos de producto para vender y enviar ─────────────
    // Todos opcionales: un producto sin ellos se comporta exactamente como antes.
    public string? Brand { get; set; }
    /// <summary>Peso del producto empacado, en onzas (oz) — lo que cotiza cualquier paquetería de EE.UU.</summary>
    public decimal? WeightOz { get; set; }
    /// <summary>Medidas del paquete en pulgadas (in).</summary>
    public decimal? LengthIn { get; set; }
    public decimal? WidthIn { get; set; }
    public decimal? HeightIn { get; set; }
    /// <summary>Material peligroso para envío: null = no; "limited_quantity" = inflamable en cantidad limitada
    /// (perfumes, colonias, esmaltes). Con esto el checkout solo ofrece métodos de envío terrestres.</summary>
    public string? Hazmat { get; set; }
    /// <summary>Advertencia de riesgo de asfixia que debe verse en la venta online (juguetes):
    /// null | "small_parts" | "small_ball" | "marble" | "balloon".</summary>
    public string? ChokingWarning { get; set; }
    /// <summary>Variantes: productos con el mismo VariantGroup se muestran como una sola ficha con selector
    /// (VariantLabel = "50 ml", "100 ml"). Cada variante sigue siendo su propio item con precio, stock y SKU.</summary>
    public string? VariantGroup { get; set; }
    public string? VariantLabel { get; set; }
    /// <summary>Reglas de cantidad por pedido (todas opcionales): mínimo, múltiplo (cajas de N) y máximo.</summary>
    public int? MinOrderQty { get; set; }
    public int? OrderQtyMultiple { get; set; }
    public int? MaxPerOrder { get; set; }
    /// <summary>Precio por cantidad (mayoreo por volumen), JSON [{"minQty":6,"price":24.99}, …] ordenado por minQty.
    /// Aplica sobre la cantidad TOTAL pedida del producto; el pedido cobra el menor entre este y el de la lista
    /// del cliente. null = sin escalones. Ver RetailAttributes.TierPrice.</summary>
    public string? VolumeTiers { get; set; }
    /// <summary>"Precio a consultar": el producto no se vende con carrito ni muestra precio; solo se cotiza
    /// (ver Affiliate.StoreSaleMode). Default false = comportamiento de siempre.</summary>
    public bool PriceOnRequest { get; set; } = false;
    /// <summary>Especificaciones técnicas, JSON [{"label":"Voltaje","labelEn":"Voltage","value":"110 V","valueEn":null}, …].
    /// null = sin especificaciones. Ver RetailAttributes.</summary>
    public string? Specs { get; set; }

    // ── Inventario por unidad (2026-12-29) ─────────────────────────────────────
    /// <summary>none (solo cantidad, como siempre) | lot | serial. Ver InventoryTrackingModes y StockLedger.</summary>
    public string TrackingMode { get; set; } = InventoryTrackingModes.None;
    /// <summary>Días antes del vencimiento para avisar. Null = el del negocio (Affiliate.InventoryExpiryAlertDays).</summary>
    public int? ExpiryAlertDays { get; set; }
    /// <summary>Días antes del vencimiento en que el lote deja de venderse. Null = el del negocio.</summary>
    public int? RemovalDays { get; set; }
    /// <summary>Meses de garantía al venderse una unidad con serie. Null = sin garantía.</summary>
    public int? WarrantyMonths { get; set; }
    /// <summary>La unidad vendida o rentada necesita instalación (crea la orden de instalación en la fase de órdenes).</summary>
    public bool RequiresInstallation { get; set; }
    /// <summary>Plan de Calidad que reciben sus equipos (mantenimiento preventivo); cada equipo puede tener otro.</summary>
    public Guid? DefaultQualityPlanId { get; set; }

    public Affiliate? Affiliate { get; set; }
    public ICollection<InventoryMovement> Movements { get; set; } = new List<InventoryMovement>();
    public ICollection<ProductDocument> Documents { get; set; } = new List<ProductDocument>();
}

public class InventoryMovement : BaseEntity
{
    public Guid InventoryItemId { get; set; }
    public string Type { get; set; } = "in"; // in, out
    public decimal Quantity { get; set; }
    public string? Notes { get; set; }

    // ── Inventario por unidad (2026-12-29) ─────────────────────────────────────
    // Todo movimiento nuevo sale de StockLedger con su negocio, su motivo y, como mucho, UNA llave de origen
    // (check ck_inventory_movements_one_source). Los anteriores quedan con estas columnas nulas, salvo AffiliateId,
    // que la migración llena desde el producto.
    public Guid? AffiliateId { get; set; }
    /// <summary>Ver InventoryMovementReasons.</summary>
    public string? Reason { get; set; }
    public Guid? InventoryLotId { get; set; }
    public Guid? AssetId { get; set; }
    public Guid? OrderId { get; set; }
    public Guid? InvoiceId { get; set; }
    public Guid? DeliveryId { get; set; }
    public Guid? ComboServingId { get; set; }
    public Guid? ReceiptLineId { get; set; }
    public Guid? WorkOrderId { get; set; }
    public Guid? AssetRentalId { get; set; }
    /// <summary>Movimiento que este deshace (devolución al cancelar).</summary>
    public Guid? ReversesMovementId { get; set; }

    public InventoryItem? InventoryItem { get; set; }
    public InventoryLot? InventoryLot { get; set; }
    public Asset? Asset { get; set; }
}

/// <summary>
/// Receta: cuanto de un InventoryItem (ingrediente crudo, ej. "Arroz") consume UNA unidad
/// vendida de un Product (plato de Restaurante, ej. "Arroz con Pollo"). Sin esto, Product y
/// InventoryItem viven en universos separados -- vender un plato nunca tocaba el stock de
/// ningun ingrediente (a diferencia de Retail, donde Catalogo=InventoryItem son la misma fila).
/// OrderService.DecrementStockAsync la usa para resolver el descuento real al vender un plato.
/// </summary>
public class ProductIngredient : BaseEntity
{
    public Guid ProductId { get; set; }
    public Guid InventoryItemId { get; set; }
    public decimal Quantity { get; set; } = 1;

    public Product? Product { get; set; }
    public InventoryItem? InventoryItem { get; set; }
}

public class QueueEntry : BaseEntity
{
    public Guid AffiliateId { get; set; }
    public string DisplayName { get; set; } = string.Empty;
    public string? Phone { get; set; }
    public Guid? ServiceId { get; set; }
    public Guid? PreferredBarberId { get; set; }
    public string? Notes { get; set; }
    public string Channel { get; set; } = "in-person"; // in-person, phone, web
    public int Position { get; set; }
    public string Status { get; set; } = "waiting"; // waiting, in_service, completed, no_show
    public Guid? AssignedToId { get; set; }
    public DateTime? CalledAt { get; set; }
    // CRM (tarea #244) — resuelto/creado automáticamente por teléfono al entrar a la fila, igual
    // que Appointment. Nullable porque Phone es opcional acá (a diferencia de Appointment) — sin
    // teléfono no hay forma de deduplicar contra un Customer existente.
    public Guid? CustomerId { get; set; }

    public Affiliate? Affiliate { get; set; }
    public Service? Service { get; set; }
    public TeamMember? AssignedTo { get; set; }
    public Customer? Customer { get; set; }
}

[Versioned("Producto", "Product")]
public class Product : AuditableEntity
{
    public Guid AffiliateId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? NameEn { get; set; }
    public string? Description { get; set; }
    public string? Category { get; set; }
    public decimal Price { get; set; }
    // Precio "antes" (tachado) opcional para ofertas en el menú público. Null = sin oferta.
    public decimal? CompareAtPrice { get; set; }
    public int Stock { get; set; } = 0;
    public string? ImageUrl { get; set; }
    // Galería — JSON array de URLs, orden = orden de visualización. ImageUrl se mantiene
    // sincronizado con Images[0] (o null si Images queda vacío) para que nada que ya lea
    // ImageUrl directamente (templates públicos, MenuBoard, etc.) se entere de este cambio.
    public string? Images { get; set; }
    public string Status { get; set; } = "Active";
    public bool IsPubliclyVisible { get; set; } = false;
    public int SortOrder { get; set; } = 0;
    public bool IsDemo { get; set; } = false;

    // ── Menu-style fields (migrated from the legacy Supabase `dishes` table) ──
    // Periods/WeekDays/Flags are comma-separated token lists, same convention as
    // Affiliate.ModulosActivos — not a persisted enum, so the wire tokens stay
    // snake_case-compatible with the legacy data (breakfast, late_night, ...).
    public string? DescriptionEn { get; set; }
    public string? Periods { get; set; }
    public string? WeekDays { get; set; }
    public string? Flags { get; set; }
    public bool Featured { get; set; } = false;
    public bool Popular { get; set; } = false;

    // Fase 9 Etapa A (Pantallas — Menu Board con video): solo en Product, no en
    // Service/InventoryItem — el caso real es "clip corto de un platillo" para un
    // restaurante, no una foto de servicio o de inventario. Si hace falta ampliar a los
    // otros tipos más adelante, se agrega igual (campo nullable, no rompe nada existente).
    public string? VideoUrl { get; set; }

    public Affiliate? Affiliate { get; set; }
}

public class Invoice : AuditableEntity
{
    public Guid AffiliateId { get; set; }
    public Guid CustomerId { get; set; }
    public string InvoiceNumber { get; set; } = string.Empty;
    public decimal Subtotal { get; set; }
    public decimal Tax { get; set; }
    public decimal Total { get; set; }
    public string Status { get; set; } = "Pending"; // Pending, Paid, Overdue, Cancelled
    public DateTime IssueDate { get; set; }
    public DateTime? DueDate { get; set; }
    public DateTime? PaidDate { get; set; }
    public string? Notes { get; set; }

    // Pago real por Stripe Connect (checkout hospedado, direct charge en la cuenta del afiliado —
    // mismo patrón que Order.StripeCheckoutSessionId/StripePaymentIntentId). Nulos hasta que se
    // genera un link de cobro desde el dashboard; "Marcar pagada" manual (cash/transferencia/Zelle)
    // sigue sin tocarlos, es un camino independiente.
    public string? StripeCheckoutSessionId { get; set; }
    public string? StripePaymentIntentId { get; set; }

    // Anulación — el original nunca se edita ni se borra (es un documento financiero). Para
    // "corregir" algo se anula esta y se crea una nueva factura enlazada en ambos sentidos.
    public DateTime? VoidedAt { get; set; }
    public string? VoidReason { get; set; }
    public Guid? ReplacesInvoiceId { get; set; }
    public Guid? ReplacedByInvoiceId { get; set; }

    // Recordatorio de factura por vencer (backlog documentos/correos, 2026-09-29) — mismo patrón
    // que Appointment.ReminderSentAt/Proposal.ReminderSentAt: nulo hasta que el barrido de
    // /api/internal/invoices/due-reminders manda el correo. Una sola vez por factura.
    public DateTime? ReminderSentAt { get; set; }

    public Affiliate? Affiliate { get; set; }
    public Customer? Customer { get; set; }
    public ICollection<InvoiceItem> Items { get; set; } = new List<InvoiceItem>();
}

public class InvoiceItem : BaseEntity
{
    public Guid InvoiceId { get; set; }
    public string Description { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal Total { get; set; }

    public Invoice? Invoice { get; set; }
}

public class AgentExecution : BaseEntity
{
    public int IssueNumber { get; set; }
    public string IssueTitle { get; set; } = string.Empty;
    public string Repo { get; set; } = string.Empty;
    public string AgentRole { get; set; } = string.Empty; // frontend, backend, architect, qa
    public string ModelUsed { get; set; } = string.Empty; // groq/llama-3.3-70b, openrouter/llama-3.3-70b
    public string Tier { get; set; } = "free"; // free, standard, premium
    public int TokensInput { get; set; }
    public int TokensOutput { get; set; }
    public decimal CostUsd { get; set; }
    public long DurationMs { get; set; }
    public string Status { get; set; } = "running"; // running, success, failed, timeout
    public int RetryCount { get; set; }
    public string? ErrorMessage { get; set; }
    public string? PrUrl { get; set; }
    public string? BranchName { get; set; }
}

public class AffiliateMilestone : BaseEntity
{
    public Guid AffiliateId { get; set; }
    public string Key { get; set; } = null!;       // MilestoneKeys constant
    public string? Metadata { get; set; }           // JSON, optional context

    public Affiliate Affiliate { get; set; } = null!;
}

public class Lead : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string? Phone { get; set; }
    public string? Country { get; set; }
    public string Source { get; set; } = string.Empty; // properties, cirisonic
    public string? PropertyId { get; set; }
    public string? ProjectType { get; set; }
    public string? Message { get; set; }
    public string Status { get; set; } = "New"; // New, Contacted, Qualified, Converted, Lost
}

/// <summary>Log de actividad transversal — quién hizo qué, en qué módulo, cuándo. Arranca
/// instrumentado en Facturación (crear/cobrar/anular una factura); cualquier otro servicio puede
/// sumarse llamando IAuditLogService.LogAsync sin tocar el esquema.</summary>
public class AuditLogEntry : BaseEntity
{
    public Guid? AffiliateId { get; set; }
    public string? ActorId { get; set; }
    public string? ActorName { get; set; }
    public string Action { get; set; } = string.Empty;      // ej. "invoice.created", "invoice.voided"
    public string EntityType { get; set; } = string.Empty;  // ej. "Invoice"
    public Guid? EntityId { get; set; }
    public string Description { get; set; } = string.Empty; // texto legible para mostrar directo
    public string? MetadataJson { get; set; }

    public Affiliate? Affiliate { get; set; }
}

/// <summary>
/// Grupo de modificadores reutilizable (ej. "Guarnición", "Tamaño", "Extras") — afiliado-scoped,
/// se enlaza a muchos Product a la vez vía ProductModifierGroup (mismo patrón POS que
/// Toast/Square: el item base tiene un precio, el grupo se elige al momento de ordenar en vez de
/// duplicar el plato en el catálogo por cada combinación posible).
/// </summary>
[Versioned("Grupo de opciones", "Option group")]
public class ModifierGroup : AuditableEntity
{
    public Guid AffiliateId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? NameEn { get; set; }
    // Cuántas opciones puede/debe elegir el cliente de este grupo al ordenar.
    public int MinSelect { get; set; } = 0;
    public int MaxSelect { get; set; } = 1;
    public bool Required { get; set; } = false;
    public int SortOrder { get; set; } = 0;

    public Affiliate? Affiliate { get; set; }
    public ICollection<ModifierOption> Options { get; set; } = new List<ModifierOption>();
}

/// <summary>
/// Opción dentro de un ModifierGroup (ej. "Ninguna", "Tostones", "Mofongo") con su propio delta
/// de precio sobre el precio base del Product — no un precio absoluto, así una misma opción
/// compartida entre productos con precios base distintos (ej. "Guarnición" en Tiras de Pollo vs.
/// Chicharrón) sigue teniendo sentido.
/// </summary>
public class ModifierOption : BaseEntity
{
    public Guid ModifierGroupId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? NameEn { get; set; }
    public decimal PriceDelta { get; set; } = 0;
    public bool IsDefault { get; set; } = false;
    public int SortOrder { get; set; } = 0;

    public ModifierGroup? ModifierGroup { get; set; }
}

/// <summary>
/// Junction Product &lt;-&gt; ModifierGroup (muchos-a-muchos) — un ModifierGroup reutilizable
/// ("Guarnición") se enlaza a varios Product (ej. los 8 items de Fritura) sin duplicarse por
/// cada uno. Restrict en el FK a ModifierGroup (ver AppDbContext): borrar un grupo enlazado a
/// productos falla explícito en vez de desaparecer el vínculo en silencio.
/// </summary>
public class ProductModifierGroup : BaseEntity
{
    public Guid ProductId { get; set; }
    public Guid ModifierGroupId { get; set; }
    public int SortOrder { get; set; } = 0;

    public Product? Product { get; set; }
    public ModifierGroup? ModifierGroup { get; set; }
}
