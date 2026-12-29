using System.Reflection;
using Maalca.Domain.Common;

namespace Maalca.Domain.Impact;

/// <summary>Verde: lo resuelve soporte. Amarillo: lo confirma el cliente. Rojo: lo escala al admin (Owner de MaalCa).</summary>
public enum ImpactLevel { Green = 0, Yellow = 1, Red = 2 }

/// <summary>Dónde se nota un dato y qué tan delicado es cambiarlo.</summary>
public sealed record ImpactRule(ImpactLevel Level, string[] SurfacesEs, string[] SurfacesEn, string? NoteEs = null, string? NoteEn = null);

/// <summary>Regla de una entidad: la general (Default) y las de campos concretos que pesan distinto.</summary>
public sealed record EntityImpact(ImpactRule Default, IReadOnlyDictionary<string, ImpactRule> Fields);

/// <summary>
/// MAPA DE IMPACTO: qué implica cambiar cada dato de configuración, para que soporte decida sin tener que
/// conocer todo el ecosistema de memoria. Es OBLIGATORIO: toda entidad [Versioned] debe tener entrada aquí y
/// cada campo nombrado debe existir; si no, el API no arranca (ver Validate, llamado al iniciar) y el CI de
/// arranque en frío queda rojo. Agregar [Versioned] a algo nuevo = declarar aquí su impacto.
///
/// Reglas de cálculo: un campo sin regla propia usa la de su entidad; borrar un registro sube a mínimo amarillo.
/// El nivel de un guardado es el más alto de lo que tocó.
/// </summary>
public static class ImpactRegistry
{
    // ── Superficies (dónde se ve) ──
    private static readonly (string Es, string En) Public = ("Página pública", "Public page");
    private static readonly (string Es, string En) Panel = ("Panel del negocio", "Business panel");
    private static readonly (string Es, string En) Pos = ("Caja / POS", "Register / POS");
    private static readonly (string Es, string En) Tv = ("Pantallas de TV", "TV screens");
    private static readonly (string Es, string En) Receipts = ("Recibos, facturas y correos", "Receipts, invoices and emails");
    private static readonly (string Es, string En) Qr = ("QR y material impreso", "QR codes and printed material");
    private static readonly (string Es, string En) Orders = ("Pedidos y checkout", "Orders and checkout");
    private static readonly (string Es, string En) Booking = ("Reservas y citas", "Bookings and appointments");
    private static readonly (string Es, string En) Billing = ("Cobro de MaalCa al negocio", "MaalCa billing");
    private static readonly (string Es, string En) Taxes = ("Impuestos", "Taxes");
    private static readonly (string Es, string En) Ai = ("Agentes de IA y comerciales (regenerar gasta tokens)", "AI agents and commercials (regenerating spends tokens)");
    private static readonly (string Es, string En) Staff = ("Personal, ponche y nómina", "Staff, time clock and payroll");
    private static readonly (string Es, string En) Inventory = ("Costos e inventario", "Costs and inventory");
    private static readonly (string Es, string En) Legal = ("Contratos firmados a partir de ahora", "Contracts signed from now on");
    private static readonly (string Es, string En) Seo = ("Google y enlaces compartidos", "Google and shared links");
    private static readonly (string Es, string En) Modules = ("Módulos y acceso del negocio", "Business modules and access");

    private static ImpactRule R(ImpactLevel level, string? noteEs, string? noteEn, params (string Es, string En)[] surfaces) =>
        new(level, surfaces.Select(s => s.Es).ToArray(), surfaces.Select(s => s.En).ToArray(), noteEs, noteEn);

    private static IReadOnlyDictionary<string, ImpactRule> F(params (string[] Fields, ImpactRule Rule)[] groups) =>
        groups.SelectMany(g => g.Fields.Select(f => (f, g.Rule))).ToDictionary(x => x.f, x => x.Rule);

    private static readonly ImpactLevel G = ImpactLevel.Green, Y = ImpactLevel.Yellow, Rd = ImpactLevel.Red;

    public static readonly IReadOnlyDictionary<string, EntityImpact> Map = new Dictionary<string, EntityImpact>
    {
        ["Affiliate"] = new(
            R(Y, "Datos del negocio: revisa con el cliente.", "Business details: check with the customer.", Public, Panel),
            F(
                (new[] { "Description", "DescriptionEn", "Horario", "Faq", "ProcessSteps", "GalleryImages", "SectionVisibility", "WhatsApp", "ContactEmail", "Address", "Website", "ZoomLink", "CategoryTranslations", "MealPeriodHours", "DailyMenu", "CommunityImpact" },
                    R(G, null, null, Public, Seo)),
                (new[] { "Logo", "LogoUrl", "PrimaryColor", "SecondaryColor", "AccentColor", "HeroImage", "CoverImageUrl" },
                    R(Y, "Es la marca: cambia en todas partes. Confirma con el cliente; los comerciales viejos quedan con la marca anterior.", "It is the brand: it changes everywhere. Confirm with the customer; old commercials keep the previous brand.",
                        Public, Panel, Tv, Receipts, Qr, Ai)),
                (new[] { "Name" },
                    R(Rd, "El nombre del negocio sale en correos, facturas, Google y material impreso.", "The business name appears in emails, invoices, Google and printed material.", Public, Receipts, Seo, Qr, Tv, Ai)),
                (new[] { "Slug" },
                    R(Rd, "Cambia la dirección web: rompe los QR impresos y los enlaces ya compartidos.", "Changes the web address: breaks printed QR codes and links already shared.", Public, Qr, Seo)),
                (new[] { "Plan", "PlanStatus", "IsActive", "Published", "TrialOverrideEndsAt", "PlanStartedAt", "BillingInterval", "SetupFeePaidAt", "ExtraScreens", "IsCorporate", "Locations", "IsFeatured", "ScreensOnly", "OperatorType", "BillingExemptReason", "BillingExemptAt", "BillingExemptNote" },
                    R(Rd, "Toca lo que el negocio paga o si está visible. Solo el admin.", "Touches what the business pays or whether it is live. Admin only.", Billing, Public, Modules)),
                (new[] { "ModulosActivos", "ModulosCortesia", "Modules", "Features", "BusinessType" },
                    R(Rd, "Prende o apaga módulos: cambia lo que el negocio puede usar.", "Turns modules on or off: changes what the business can use.", Modules, Panel, Public)),
                (new[] { "Currency", "Country", "Timezone", "SalesTaxRate", "SalesTaxOnShipping", "SalesTaxState", "Language", "LanguagePolicy" },
                    R(Rd, "Moneda, país, zona horaria o impuestos: afecta cobros, horarios y reportes.", "Currency, country, time zone or taxes: affects charges, schedules and reports.", Orders, Taxes, Receipts, Booking)),
                (new[] { "PickupNewCustomerLimit", "PickupNoShowRequiresCard", "StoreSignupMode", "StoreDefaultPriceListId", "StoreSignupNote", "StoreLayout", "StoreSaleMode", "StoreQuoteShowPrices", "StoreSignupFields", "NotificationEmail", "TestModeUntil", "ProposalDefaultValidityDays", "ProposalDefaultTerms" },
                    R(Y, "Reglas de cobro y de la tienda: confirma con el cliente.", "Payment and store rules: confirm with the customer.", Orders, Public)),
                (new[] { "AdFrequency", "BoardTheme", "BoardLayout", "TransitionEffect", "BoardOrientation", "BoardPanels", "Settings" },
                    R(Y, "Se ve en vivo en las TVs del local.", "Shows live on the store's TVs.", Tv))
            )),
        ["Product"] = new(
            R(G, null, null, Public, Pos, Tv, Orders),
            F(
                (new[] { "Price", "CompareAtPrice" }, R(G, "Aplica a pedidos nuevos; los ya hechos no cambian.", "Applies to new orders; existing ones do not change.", Public, Pos, Tv, Orders)),
                (new[] { "Stock" }, R(Y, "La existencia la lleva el negocio: confirma antes de ajustarla.", "Stock is the business's count: confirm before adjusting.", Orders, Inventory))
            )),
        ["Service"] = new(R(G, null, null, Public, Booking, Pos), F(
            (new[] { "Price", "DurationMinutes" }, R(Y, "Cambia citas futuras y lo que se cobra: confirma con el cliente.", "Changes future appointments and charges: confirm with the customer.", Public, Booking, Pos)))),
        ["ModifierGroup"] = new(R(G, null, null, Public, Pos, Orders), F()),
        ["Combo"] = new(R(Y, "Afecta el costo por plato.", "Affects cost per plate.", Inventory), F()),
        ["Recipe"] = new(R(Y, "Afecta costos e inventario.", "Affects costs and inventory.", Inventory), F()),
        ["PriceList"] = new(R(Y, "Precios de clientes mayoristas o miembros: confirma con el cliente.", "Wholesale or member prices: confirm with the customer.", Orders, Public), F()),
        ["ShippingMethod"] = new(R(Y, "Cambia lo que se cobra de envío en el checkout.", "Changes shipping charged at checkout.", Orders, Public), F()),
        ["ContractTemplate"] = new(R(Y, "Texto legal: el cliente debe aprobarlo.", "Legal text: the customer must approve it.", Legal), F()),
        ["ReceivablesSettings"] = new(R(Rd, "Cuentas por cobrar e impuestos: solo el admin.", "Receivables and taxes: admin only.", Taxes, Receipts), F()),
        ["Screen"] = new(R(Y, "Se ve en vivo en la TV del local.", "Shows live on the store's TV.", Tv), F()),
        ["ScreenWall"] = new(R(Y, "Cambia cómo se reparten varias TVs; puede descuadrar la pared.", "Changes how several TVs are split; can misalign the wall.", Tv), F()),
        ["ScreenAd"] = new(R(G, null, null, Tv), F()),
        ["Canal"] = new(R(G, null, null, Public), F()),
        ["BrandProfile"] = new(R(Y, "Los agentes de IA escriben con esto: cambia el tono de todo lo nuevo.", "AI agents write with this: changes the tone of everything new.", Ai), F()),
        ["TeamMember"] = new(R(Y, "Personal del negocio: confirma con el cliente.", "Business staff: confirm with the customer.", Staff, Booking), F(
            (new[] { "HourlyRate", "Role", "IsActive" }, R(Rd, "Pago por hora, rol o acceso de una persona: solo el admin.", "A person's pay rate, role or access: admin only.", Staff)))),
        ["VehicleListing"] = new(R(G, null, null, Public, Seo), F()),
        ["Activity"] = new(R(G, null, null, Public, Booking), F()),
        ["Causa"] = new(R(G, null, null, Public), F(
            (new[] { "CurrentAmount", "GoalAmount" }, R(Y, "Montos que el negocio reporta públicamente: confirma con el cliente.", "Amounts the business reports publicly: confirm with the customer.", Public)))),
        ["CommunityProgram"] = new(R(G, null, null, Public, Booking), F()),
        // Registro de servicios: la configuración decide qué se cuenta y cómo sale en reportes a financiadores.
        // Cambiar o apagar una categoría o un servicio parte el historial en dos: confirma con el cliente.
        ["ServiceCategoryGroup"] = new(R(Y, "Categorías con las que el negocio reporta a sus financiadores: confirma con el cliente.", "Categories the business reports to its funders with: confirm with the customer.", Panel), F()),
        ["ServiceCategory"] = new(R(Y, "Cambiarla afecta conteos y reportes desde hoy; los viejos quedan con el nombre nuevo.", "Changing it affects counts and reports from today; old ones show the new name.", Panel), F()),
        ["ServiceType"] = new(R(Y, "Qué cuenta el personal en la tablet y qué cifra sale en la página: confirma con el cliente.", "What staff count on the tablet and which number shows on the page: confirm with the customer.", Panel, Public), F()),
        // Cobro externo (Zeffy, etc.): decide a dónde va el dinero de las donaciones. El destino lo cambia solo
        // el admin; cómo se muestra es cosmético.
        ["ExternalCheckout"] = new(
            R(Rd, "Cambia a dónde va el dinero de las donaciones: solo el admin, con el link confirmado por el cliente.", "Changes where donation money goes: admin only, with the link confirmed by the customer.", Public, Orders),
            F((new[] { "DisplayMode", "ProgressSource" }, R(G, null, null, Public)))),
        // Integraciones: quién manda en cada entidad (catálogo, inventario...) entre MaalCa y el sistema del negocio.
        // Cambiarlo puede hacer que un lado sobrescriba al otro en la próxima sincronización.
        ["SyncPolicy"] = new(R(Y, "Decide si MaalCa o el sistema del negocio (POS, contabilidad) manda en esa entidad: la próxima sincronización puede sobrescribir datos. Confirma con el cliente.", "Decides whether MaalCa or the business system (POS, accounting) wins for that entity: the next sync may overwrite data. Confirm with the customer.", Panel, Pos, Inventory), F()),
        // Embarques: el tarifario es lo que se cobra en la puerta; las zonas deciden desde dónde se aceptan solicitudes.
        ["CargoRate"] = new(R(G, null, null, Public, Panel), F(
            (new[] { "Price", "RegisteredPrice", "Unit", "DestinationZoneId", "IsActive" },
                R(Y, "Cambia lo que se cotiza y se cobra por bulto desde ahora; lo ya recogido no cambia. Confirma con el cliente.", "Changes what is quoted and charged per piece from now on; what was already picked up does not change. Confirm with the customer.", Public, Panel, Receipts)))),
        ["ServiceZone"] = new(R(Y, "Decide dónde recoge y entrega el negocio: apagar una zona deja de aceptar solicitudes ahí. Confirma con el cliente.", "Decides where the business picks up and delivers: turning a zone off stops accepting requests there. Confirm with the customer.", Public, Panel), F()),
    };

    /// <summary>Regla que aplica a un campo (o la general de la entidad si field es null o no tiene propia).</summary>
    public static ImpactRule? RuleFor(string entityType, string? field)
    {
        if (!Map.TryGetValue(entityType, out var e)) return null;
        return field != null && e.Fields.TryGetValue(field, out var r) ? r : e.Default;
    }

    /// <summary>Nivel de un registro tocado: el más alto de sus campos; borrar es mínimo amarillo.</summary>
    public static ImpactLevel LevelOf(string entityType, string operation, IEnumerable<string> fields)
    {
        if (!Map.TryGetValue(entityType, out var e)) return ImpactLevel.Yellow;
        var level = operation == "modified"
            ? fields.Select(f => e.Fields.TryGetValue(f, out var r) ? r.Level : e.Default.Level).DefaultIfEmpty(e.Default.Level).Max()
            : e.Default.Level;
        if (operation == "deleted" && level < ImpactLevel.Yellow) level = ImpactLevel.Yellow;
        return level;
    }

    /// <summary>
    /// Falla si alguna entidad [Versioned] no tiene impacto declarado o si se nombra un campo que no existe.
    /// Se llama al arrancar el API.
    /// </summary>
    public static void Validate(IEnumerable<Type> entityTypes)
    {
        var errors = new List<string>();
        foreach (var t in entityTypes.Where(t => t.GetCustomAttribute<VersionedAttribute>(inherit: false) != null))
        {
            if (!Map.TryGetValue(t.Name, out var e))
            {
                errors.Add($"{t.Name} es [Versioned] pero no tiene entrada en ImpactRegistry.");
                continue;
            }
            foreach (var field in e.Fields.Keys)
                if (t.GetProperty(field) == null)
                    errors.Add($"ImpactRegistry nombra {t.Name}.{field}, que no existe.");
        }
        if (errors.Count > 0)
            throw new InvalidOperationException("Mapa de impacto incompleto:\n" + string.Join("\n", errors));
    }
}
