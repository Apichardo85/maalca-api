using Maalca.Domain.Common;
using Maalca.Domain.Enums;

namespace Maalca.Domain.Entities;

public class User : AuditableEntity
{
    public string Email { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public Guid? AffiliateId { get; set; }
    public string Role { get; set; } = "User"; // Admin, Manager, User
    public string? FullName { get; set; }
    public bool IsActive { get; set; } = true;
    public string? RefreshToken { get; set; }
    public DateTime? RefreshTokenExpiry { get; set; }

    public Affiliate? Affiliate { get; set; }
}

[Versioned("Datos del negocio", "Business details")]
public class Affiliate : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string? DescriptionEn { get; set; }
    public string? Logo { get; set; }
    public string? PrimaryColor { get; set; }
    // Paleta de 3 colores del negocio (las plantillas públicas derivan el resto de neutros de
    // acá). Roles: Primary = acciones (botones, badges); Secondary = superficies oscuras/hero/texto
    // fuerte; Accent = detalles (franja, resaltes). #RRGGBB o null = la plantilla lo calcula a
    // partir del primario. SecondaryColor ya existía (legacy, sin uso en el sitio público).
    public string? SecondaryColor { get; set; }
    public string? AccentColor { get; set; }
    public string? HeroImage { get; set; }
    public string Modules { get; set; } = ""; // Legacy comma-separated list — still read by GET /api/affiliates/{id} for the pre-Espacio-v2 dashboard. Do not repurpose or overwrite.
    public string Features { get; set; } = "{}"; // JSON string
    public string Settings { get; set; } = "{}"; // JSON string
    public bool IsActive { get; set; } = true;

    // ── Fase B/Paso 2: canonical whitelist tokens for the Espacio v2 dashboard (catalog/page/metrics).
    // Coexists with the legacy Modules field above instead of replacing it, since Modules still
    // drives the old /dashboard/[affiliateId] UI. New code (onboarding, future admin panel) must
    // write canonical tokens directly here — no legacy→canonical translation layer.
    public string? ModulosActivos { get; set; }

    // Módulos que MaalCa regala por encima del plan (tokens separados por coma). "*" = conserva
    // todo lo prendido sin mirar el plan. Ver ModuleAccess. Se edita desde /ops/negocios/{id}.
    public string? ModulosCortesia { get; set; }

    // ── Espacio v2: contenido editorial de la página pública ──────
    // JSON string, sin shape forzado a nivel de DB. ProcessSteps: array de
    // {title, description}. Faq: array de {question, answer}. Horario: array de
    // {dia, abre, cierra, cerrado}, uno por día de la semana. Parseados a DTOs
    // tipados en el borde (ver JsonArrayField) — nunca expuestos como string crudo.
    public string? ProcessSteps { get; set; }
    public string? Faq { get; set; }
    public string? Horario { get; set; }

    // Horarios de los momentos de comida del negocio (restaurantes). JSON objeto:
    // { "breakfast": {"start":"10:00","end":"12:00"}, "lunch": {...}, ... } con claves de
    // MealPeriodTokens (sin all_day). null o clave ausente = la web usa el corte por defecto.
    // Es la fuente de verdad de "qué momento de comida es ahora" en la página pública.
    public string? MealPeriodHours { get; set; }

    // Traducciones de los nombres de categoría del catálogo (las categorías son texto libre en
    // Product.Category). JSON objeto: { "Combo del día": {"es":"Combo del día","en":"Daily combo"} }.
    // Clave = el nombre tal como está guardado en los productos; es/en son opcionales. Si falta
    // el idioma pedido, la web muestra el nombre guardado.
    public string? CategoryTranslations { get; set; }

    // Menú del día (restaurantes con rotación semanal: arroz/habichuelas/guarniciones/proteínas
    // que cambian por día). JSON DailyMenuDto: { note, noteEn, days: { monday: [secciones] } }.
    // Cada sección puede enlazar un Product (precio y tamaños salen de ahí, nunca se escriben a
    // mano). null = sin menú del día. Lo usa el flyer "Menú del día" del board (BoardLayout.Panels).
    public string? DailyMenu { get; set; }

    // Galería de fotos de la página pública — solo fotos, sin texto/caption por diseño.
    // JSON string: array de URLs (string), máximo 12. Parseado con JsonArrayField<string>.
    public string? GalleryImages { get; set; }

    // Visibilidad explícita por sección opcional de la página pública — independiente de si
    // tiene contenido, para que el dueño pueda ocultar una sección sin borrar lo que escribió.
    // JSON string: { "processSteps": true, "gallery": true, ... }. Clave ausente = visible
    // (default true), así secciones nuevas no requieren backfill. Ver SectionVisibilityDto.
    public string? SectionVisibility { get; set; }


    // Comunidad — punto de entrega en persona y meta/recaudado del mes. Recaudado es lo que el
    // afiliado REPORTA manualmente (no hay integración de donaciones vía Stripe Connect todavía
    // — Fase 3 del backlog), por eso el dashboard lo pide como campo editable en vez de calcularlo
    // de un pago real; la vitrina pública lo debe presentar como lo que es (reportado por el
    // negocio), nunca como un contador automático en vivo. JSON string de UN objeto (no array),
    // ver CommunityImpactDto.
    public string? CommunityImpact { get; set; }

    // Comunidad — cobro externo del botón de donar (Zeffy, etc.). Null = la cadena de siempre
    // (Stripe Connect → WhatsApp → "próximamente"). Ver ExternalCheckout.cs.
    public Guid? DonationExternalCheckoutId { get; set; }
    public ExternalCheckout? DonationExternalCheckout { get; set; }

    // IANA timezone id (e.g. "America/New_York"), set explicitly per affiliate — never inferred.
    public string? Timezone { get; set; }

    // ── Fase B: SaaS public fields ──────────────────────────────
    public string? Slug { get; set; }
    public BusinessType BusinessType { get; set; } = BusinessType.Service;
    public Plan Plan { get; set; } = Plan.Free;
    public PlanStatus PlanStatus { get; set; } = PlanStatus.Active;
    public bool Published { get; set; } = false;

    // Curación manual (por SQL) de qué afiliados aparecen en la home de MaalCa.
    public bool IsFeatured { get; set; } = false;

    // Espacio demo de MaalCa (no un cliente): lo único de un afiliado que la home nueva enlaza, desde la
    // pestaña de su tipo de negocio ("Ver demo en vivo"). Se marca desde /ops/negocios; solo Owner.
    public bool IsPlatformDemo { get; set; } = false;
    [NotVersioned] public string? StripeCustomerId { get; set; }
    [NotVersioned] public string? StripeSubscriptionId { get; set; }
    public DateTime? PlanStartedAt { get; set; }

    // Override manual de vencimiento de trial desde /ops (Free plan) — independiente del cálculo
    // normal CreatedAt+30 días, para casos piloto (ej. Pegote, The Little Dominican) donde hay que
    // extender, resetear o forzar el vencimiento a mano. Null = usa el cálculo normal basado en
    // CreatedAt. Ver PlanLimitService.IsTrialExpired.
    public DateTime? TrialOverrideEndsAt { get; set; }

    // ── Facturación de la suscripción (StripeBillingService) ─────────────
    // ExtraScreens: pantallas pagadas aparte (quantity del item "maalca_extra_screen_*" en la
    // suscripción). El webhook la sincroniza desde Stripe, que es la fuente de verdad.
    // BillingInterval: "month" | "year" (null = sin suscripción).
    // SetupFeePaidAt: el setup ($150) se cobra solo en la primera suscripción del negocio.
    public int ExtraScreens { get; set; } = 0;
    public string? BillingInterval { get; set; }
    public DateTime? SetupFeePaidAt { get; set; }

    // Modo "Solo pantallas": el negocio usa MaalCa solo para sus TVs (menú, anuncios o
    // contenido). Se activa en el onboarding o desde /ops. Efectos: no se le cobra el setup de
    // $150 (el Kit de pantalla ya cubre ese trabajo), no se siembra catálogo demo y arranca con
    // la página pública apagada.
    public bool ScreensOnly { get; set; } = false;

    // ── MaalCa Comunidad: quién opera el afiliado ────────────────────────
    // NO decide si puede tener voluntarios (eso es independiente, Fase 3+). Solo decide el staff
    // administrativo del dashboard: en un afiliado Community con OperatorType=Individual,
    // AffiliateMapService.InviteAsync no deja agregar un segundo UserAffiliateMap. Default
    // Organization para que ningún afiliado existente (de cualquier vertical) pierda su equipo.
    public OperatorType OperatorType { get; set; } = OperatorType.Organization;

    // ── Stripe Connect: destino de pago del afiliado (distinto de StripeCustomerId,
    // que es al afiliado como CLIENTE de MaalCa). Esta cuenta conectada es donde
    // el afiliado recibe el dinero de SUS PROPIOS clientes. Cuenta tipo Standard,
    // charges directos — ver StripeConnectService. Los tres booleanos son un cache
    // local de las capabilities de la cuenta en Stripe; se refrescan por webhook
    // (account.updated) y por consulta explícita, nunca se infieren localmente.
    [NotVersioned] public string? StripeConnectAccountId { get; set; }
    [NotVersioned] public bool StripeConnectChargesEnabled { get; set; } = false;
    [NotVersioned] public bool StripeConnectPayoutsEnabled { get; set; } = false;
    [NotVersioned] public bool StripeConnectDetailsSubmitted { get; set; } = false;
    // Puede recibir transferencias de la plataforma (capacidad "transfers"): reparto al momento de ventas de un sello.
    [NotVersioned] public bool StripeConnectTransfersEnabled { get; set; } = false;
    [NotVersioned] public DateTime? StripeConnectUpdatedAt { get; set; }

    // ── Fase B: Branding (Description, PrimaryColor, Logo, HeroImage preexisten) ──
    public string? LogoUrl { get; set; }
    public string? CoverImageUrl { get; set; }

    // ── Fase B: Contact ──────────────────────────────────────
    public string? WhatsApp { get; set; }
    public string? ContactEmail { get; set; }
    public string? Address { get; set; }
    public string? Website { get; set; }

    // Link fijo de la sala de Zoom (o Meet/similar) del negocio — un solo link para todo el
    // negocio, no uno distinto por cita. Se muestra al cliente cuando reserva un servicio con
    // Modality Virtual/Both y elige la modalidad virtual. Decisión deliberada: no hay
    // integración real con la cuenta de Zoom (OAuth, crear reunión por API) — el dueño pega su
    // propio link de sala personal una vez en Configuración.
    public string? ZoomLink { get; set; }

    // ISO 3166-1 alpha-2 (e.g. "US", "DO"). Usado por StripeConnectService al crear la cuenta
    // conectada del afiliado — Stripe la exige y no se puede cambiar después de creada. Null
    // hasta que el afiliado la configure; StripeConnectService cae a "US" solo como último
    // recurso si sigue sin setearse.
    public string? Country { get; set; }

    // ISO 4217 — "USD" | "DOP". Cómo el negocio le muestra sus precios a sus clientes (catálogo
    // público, tarjetas de servicio, POS del dashboard). Independiente de Country (que es para
    // Stripe Connect) — un negocio en RD puede facturar en USD y viceversa, así que no se infiere.
    public string Currency { get; set; } = "USD";

    // Cotizador de /ops: cliente corporativo (soporte + mínimo) y número de locales (el 1.º va en la base).
    public bool IsCorporate { get; set; } = false;

    // Exoneración de cobro (ver BillingExemptReason). Con motivo: no se cobra el plan ni el setup, la prueba
    // no aplica y 1 pantalla va incluida. El plan que tenga asignado es el que usa. Solo lo cambia el admin.
    public BillingExemptReason? BillingExemptReason { get; set; }
    public DateTime? BillingExemptAt { get; set; }
    public string? BillingExemptNote { get; set; }

    public bool IsBillingExempt => BillingExemptReason.HasValue;
    public int Locations { get; set; } = 1;

    // Fase 9 Etapa A — cada cuántos slides de menú se inserta un comercial en el Menu Board
    // público. Null/0 = sin comerciales intercalados (comportamiento actual, sin cambios para
    // quien no configure esto). Simple a propósito — nada de listas de orden explícito todavía.
    public int? AdFrequency { get; set; }

    // Reglas de confianza para "pagar al recoger" (configurables desde el dashboard → Pedidos):
    // - PickupNewCustomerLimit: un cliente sin visitas previas solo puede pagar al recoger hasta
    //   este total; más que eso, con tarjeta. Null = sin límite (default, comportamiento previo).
    // - PickupNoShowRequiresCard: un cliente con algún "No vino" ya no puede pagar al recoger.
    public decimal? PickupNewCustomerLimit { get; set; }
    public bool PickupNoShowRequiresCard { get; set; } = true;

    // Cuentas de clientes de la tienda (miembros/mayoristas), módulo "pricelists":
    // - StoreSignupMode: "approval" (el dueño aprueba cada solicitud) | "open" (entra directo con StoreDefaultPriceListId).
    // - StoreSignupNote: texto que ve el cliente en el formulario (ej. "Mayoristas: incluye tu Tax ID").
    public string StoreSignupMode { get; set; } = "approval";
    // Estilo de la vitrina de tienda (BusinessType Retail): "boutique" (foto primero, pocas referencias) |
    // "marketplace" (distribuidor tipo Amazon: buscador, filtros, precio por volumen, comprar de nuevo).
    // Mismo motor de comercio; solo cambia la plantilla pública. Se elige en Diseño > Configuración.
    public string StoreLayout { get; set; } = "boutique";
    // Cómo vende la tienda (cualquier plantilla): "buy" (carrito y pago, default) | "quote" (el carrito pide una
    // cotización que el dueño responde con una Propuesta) | "both" (compra y cotiza). Un producto puede además
    // marcarse "precio a consultar" (InventoryItem.PriceOnRequest): ese solo se cotiza, en cualquier modo.
    public string StoreSaleMode { get; set; } = "buy";
    // En modo "quote": true = un miembro aprobado ve los precios de su lista mientras arma la cotización;
    // false = nadie ve precios hasta recibir la propuesta. El público nunca los ve en modo "quote".
    public bool StoreQuoteShowPrices { get; set; } = true;
    public Guid? StoreDefaultPriceListId { get; set; }
    public string? StoreSignupNote { get; set; }
    // Qué pide el registro de miembro (JSON StoreSignupFieldsDto: cada campo "required" | "optional" | "off"). Null = la regla
    // de siempre (con el módulo "routes" pide dirección y entrega; sin él, solo nombre, teléfono, negocio, RNC y mensaje).
    // Ver StoreSignupFields.Resolve. Se edita en Listas de precio > Miembros.
    public string? StoreSignupFields { get; set; }

    // Avisos al dueño (propuesta aceptada, reservas, inscripciones). Null = ContactEmail, el correo que se publica.
    // Ver OwnerEmail.Resolve.
    public string? NotificationEmail { get; set; }
    // Modo prueba: hasta esta hora (UTC), todo correo dirigido a un cliente o tercero se redirige al correo de avisos
    // con "[Prueba]" en el asunto. Expira solo (24 h desde que se enciende). Ver TestModeHeader.
    public DateTime? TestModeUntil { get; set; }

    // Documento comercial (fase 2 del plan de Brechen): toda propuesta nueva, manual o pedida desde la tienda, nace con
    // ExpiresAt = hoy + estos días y con estas condiciones, editables en la propuesta. Null = como hoy (sin vigencia ni
    // condiciones por defecto).
    public int? ProposalDefaultValidityDays { get; set; }
    public string? ProposalDefaultTerms { get; set; }

    // Impuesto de venta: tasa en PORCENTAJE (ej. 8.00 = 8%). Null = sin configurar → comportamiento de siempre
    // (el impuesto que manda la página, acotado). Con valor, el API calcula el impuesto de cada pedido online.
    // SalesTaxOnShipping: el envío también paga impuesto (en NY sí, cuando lo que se envía es gravable).
    public decimal? SalesTaxRate { get; set; }
    public bool SalesTaxOnShipping { get; set; } = true;
    // Estado donde el negocio cobra impuesto (ej. "NJ"). Un envío a OTRO estado no lleva impuesto (un vendedor pequeño
    // sin presencia allá no lo recauda). Null = se cobra a todo pedido (comportamiento sin estado configurado).
    public string? SalesTaxState { get; set; }

    // Fase 9 — preferencia del NEGOCIO, no del visitante. El Menu Board no tiene usuario que le
    // dé click a un toggle de idioma (nadie interactúa con una TV) — a diferencia del resto del
    // sitio público, que usa la preferencia de cada visitante (useSimpleLanguage). "es" es el
    // default porque es el idioma con el que se creó todo el catálogo existente hasta ahora.
    public string Language { get; set; } = "es";
    // Idioma de la página pública: "visitor" (hoy: el del navegador o lo que el visitante eligió) | "business" (la
    // primera visita abre en Language; el botón ES/EN sigue disponible). Se elige en Diseño > Configuración.
    public string LanguagePolicy { get; set; } = "visitor";
    public BoardTheme BoardTheme { get; set; } = BoardTheme.Dark;
    public BoardLayout BoardLayout { get; set; } = BoardLayout.Classic;
    public BoardTransitionEffect TransitionEffect { get; set; } = BoardTransitionEffect.Fade;
    // Solo aplica con BoardLayout.Panels: cómo está montada la TV base y qué flyer va en cada
    // espacio (JSON array de BoardPanelDto, 1-3). null = default (Menú del día + Comerciales).
    public BoardOrientation BoardOrientation { get; set; } = BoardOrientation.Landscape;
    public string? BoardPanels { get; set; }

    public ICollection<User> Users { get; set; } = new List<User>();
    public ICollection<Customer> Customers { get; set; } = new List<Customer>();
    public ICollection<Appointment> Appointments { get; set; } = new List<Appointment>();
    public ICollection<Service> Services { get; set; } = new List<Service>();
    public ICollection<InventoryItem> InventoryItems { get; set; } = new List<InventoryItem>();

    // ── Inventario por unidad (2026-12-29): valores del negocio; cada producto puede cambiarlos ──
    /// <summary>Días antes del vencimiento de un lote para avisar al dueño.</summary>
    public int InventoryExpiryAlertDays { get; set; } = 60;
    /// <summary>Días antes del vencimiento en que un lote deja de venderse.</summary>
    public int InventoryRemovalDays { get; set; } = 0;
    /// <summary>Equipos: con cuántos días de anticipación nace la orden preventiva (aviso diario).</summary>
    public int EquipmentPreventiveLeadDays { get; set; } = 14;

    public ICollection<QueueEntry> QueueEntries { get; set; } = new List<QueueEntry>();
    public ICollection<TeamMember> TeamMembers { get; set; } = new List<TeamMember>();
    public ICollection<Product> Products { get; set; } = new List<Product>();
    public ICollection<Invoice> Invoices { get; set; } = new List<Invoice>();
    public ICollection<TableReservation> TableReservations { get; set; } = new List<TableReservation>();
    public ICollection<Activity> Activities { get; set; } = new List<Activity>();
    // Causas -- ver comentario junto a Causa.cs (movido de columna JSON, backlog 2026-09-25).
    public ICollection<Causa> Causas { get; set; } = new List<Causa>();
}
