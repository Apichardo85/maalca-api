using Maalca.Domain.Entities;
using Maalca.Domain.Enums;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Application.Services;

/// <summary>
/// Contenido inicial de la home nueva (textos de la maqueta aprobada, ES/EN). Se siembra UNA sola vez:
/// solo si nunca se configuró nada (sin filas de secciones, tipos, bloques ni preguntas). Después todo se
/// edita desde /ops/sitio y esto no vuelve a correr, aunque se borren tipos, bloques o preguntas, porque
/// las filas de secciones no se borran.
/// La home queda apagada (HomeV2 = false) y la sección fiscal oculta hasta que el proveedor e-CF esté activo.
/// Las respuestas que falta confirmar quedan sin publicar y con la marca [Confirmar …].
/// </summary>
public static class PlatformSiteStarterContent
{
    public const string Actor = "contenido-inicial";

    public static async Task<bool> SeedIfEmptyAsync(AppDbContext db, CancellationToken ct = default)
    {
        if (await db.PlatformSections.AnyAsync(ct)
            || await db.BusinessTypeShowcases.AnyAsync(ct)
            || await db.PlatformFeatures.AnyAsync(ct)
            || await db.PlatformFaqs.AnyAsync(ct))
            return false;

        var order = 0;
        foreach (var key in Enum.GetValues<PlatformSectionKey>())
        {
            db.PlatformSections.Add(new PlatformSection
            {
                Section = key,
                IsVisible = key is not (PlatformSectionKey.HomeV2 or PlatformSectionKey.Fiscal),
                SortOrder = order++ * 10,
                UpdatedBy = Actor,
            });
        }

        var t = 0;
        foreach (var (type, titleEs, titleEn, sumEs, sumEn) in BusinessTypes)
        {
            db.BusinessTypeShowcases.Add(new BusinessTypeShowcase
            {
                BusinessType = type, IsPublished = true, SortOrder = t++ * 10,
                TitleEs = titleEs, TitleEn = titleEn, SummaryEs = sumEs, SummaryEn = sumEn,
                SignupOpen = true, FeaturedModules = FeaturedModules.GetValueOrDefault(type),
                UpdatedBy = Actor,
            });
        }
        // Abiertos al registro pero sin pestaña en la home (no se publican).
        foreach (var type in new[] { BusinessType.Community, BusinessType.Creator })
        {
            db.BusinessTypeShowcases.Add(new BusinessTypeShowcase
            {
                BusinessType = type, IsPublished = false, SortOrder = t++ * 10, SignupOpen = true, UpdatedBy = Actor,
            });
        }

        AddGroup(db, PlatformFeatureGroup.Pain, Pains, null);
        // e-CF es solo de RD: ese dolor no se muestra en EE. UU.
        foreach (var f in db.PlatformFeatures.Local.Where(f => f.Group == PlatformFeatureGroup.Pain && f.TitleEs == FiscalPainEs))
            f.VisibleCountries = "DO";
        AddGroup(db, PlatformFeatureGroup.Product, Product, null);
        AddGroup(db, PlatformFeatureGroup.Fiscal, Fiscal, "DO");

        var q = 0;
        foreach (var (qEs, qEn, aEs, aEn, published) in Faqs)
        {
            db.PlatformFaqs.Add(new PlatformFaq
            {
                QuestionEs = qEs, QuestionEn = qEn, AnswerEs = aEs, AnswerEn = aEn,
                SortOrder = q++ * 10, IsPublished = published, UpdatedBy = Actor,
            });
        }

        await db.SaveChangesAsync(ct);
        return true;
    }

    private static void AddGroup(AppDbContext db, PlatformFeatureGroup group,
        (string TitleEs, string TitleEn, string TextEs, string TextEn)[] items, string? countries)
    {
        var i = 0;
        foreach (var (titleEs, titleEn, textEs, textEn) in items)
        {
            db.PlatformFeatures.Add(new PlatformFeature
            {
                Group = group, IsPublished = true, SortOrder = i++ * 10,
                TitleEs = titleEs, TitleEn = titleEn, TextEs = textEs, TextEn = textEn,
                VisibleCountries = countries, UpdatedBy = Actor,
            });
        }
    }

    public const string FiscalPainEs = "Facturar con comprobante fiscal es manual";

    /// <summary>Los módulos que la home destaca por tipo (tokens de ModuleCatalog).</summary>
    public static readonly IReadOnlyDictionary<BusinessType, string> FeaturedModules = new Dictionary<BusinessType, string>
    {
        [BusinessType.Restaurant] = "orders,station,board,reservations,pos,inventory",
        [BusinessType.Barber] = "appointments,queue,staff,board,invoices",
        [BusinessType.Service] = "appointments,proposals,invoices,catalog,staff",
        [BusinessType.Retail] = "catalog,orders,inventory,pos,shipping",
        [BusinessType.Dealer] = "vehicles,page,proposals,invoices,staff",
    };

    public static readonly (BusinessType, string, string, string, string)[] BusinessTypes =
    {
        (BusinessType.Restaurant, "Pedidos que suenan en la cocina", "Orders that ring in the kitchen",
            "Tu cliente pide desde el teléfono, la orden suena en la Estación hasta que alguien la acepta, y tu menú se ve en las TVs del local.",
            "Customers order from their phone, the ticket rings at the Station until someone accepts it, and your menu shows on the TVs in your place."),
        (BusinessType.Barber, "Tu silla siempre ocupada", "Keep every chair busy",
            "Citas en línea, cola en vivo para los que llegan sin cita y recordatorios para que nadie falte.",
            "Online booking, a live queue for walk-ins and reminders so nobody misses their appointment."),
        (BusinessType.Service, "Del presupuesto al cobro", "From quote to payment",
            "Agenda, propuestas que tu cliente firma en línea y facturas que salen de lo que ya acordaron.",
            "Scheduling, proposals your client signs online and invoices built from what you already agreed on."),
        (BusinessType.Retail, "Tu catálogo vendiendo solo", "A catalog that sells on its own",
            "Catálogo con fotos y precios, carrito o cotización, e inventario que baja con cada venta.",
            "A catalog with photos and prices, cart or quote requests, and stock that goes down with every sale."),
        (BusinessType.Dealer, "Inventario que genera clientes", "Inventory that brings in buyers",
            "Tus vehículos publicados con fotos, filtros y comparador, y cada solicitud de financiamiento o prueba de manejo llega a tu panel.",
            "Your vehicles listed with photos, filters and a comparison tool, and every financing or test drive request lands in your dashboard."),
    };

    public static readonly (string, string, string, string)[] Pains =
    {
        ("Los pedidos llegan por cinco lados y nadie los ve a tiempo", "Orders come in from five places and nobody sees them in time",
            "Pedidos y Estación con alarma", "Orders and a Station that rings"),
        ("El menú en línea no coincide con el del local", "The online menu doesn't match the one in the store",
            "Un catálogo que alimenta página y TVs", "One catalog that feeds your page and your TVs"),
        ("Facturar con comprobante fiscal es manual", "Fiscal invoicing is done by hand",
            "Facturas y e-CF desde el panel", "Invoices and e-CF from the dashboard"),
        ("Las TVs muestran cualquier cosa, o están apagadas", "The TVs show the wrong thing, or they're off",
            "Pantallas que avisan si se caen", "Screens that alert you when they go down"),
        ("Cada app vive por su lado", "Every app lives on its own",
            "Un centro que se conecta a lo que usas", "One hub that connects to what you already use"),
    };

    public static readonly (string, string, string, string)[] Product =
    {
        ("Pedidos y Estación", "Orders and Station",
            "Cada orden suena hasta que alguien la acepta y avanza de preparando a listo en la misma pantalla.",
            "Every order rings until someone accepts it, then moves from preparing to ready on the same screen."),
        ("Pantallas", "Screens",
            "Tu menú y tus promos en las TVs del local, y un aviso si alguna se apaga en horario.",
            "Your menu and promos on the TVs in your place, with an alert if one goes dark during business hours."),
        ("Agenda y reservas", "Scheduling and reservations",
            "Citas, mesas y cola en vivo, con confirmación al cliente.",
            "Appointments, tables and a live queue, with confirmation sent to the customer."),
        ("Facturas y propuestas", "Invoices and proposals",
            "Propuestas que el cliente firma en línea y facturas que salen de ellas.",
            "Proposals your client signs online and invoices built from them."),
        ("Inventario", "Inventory",
            "Existencias que bajan con cada venta y alertas cuando algo se acaba.",
            "Stock that goes down with every sale and alerts when something runs out."),
        ("Equipo y reportes", "Team and reports",
            "Turnos, roles y lo que vendiste hoy, en un vistazo.",
            "Shifts, roles and what you sold today, at a glance."),
    };

    public static readonly (string, string, string, string)[] Fiscal =
    {
        ("Creas la factura", "You create the invoice", "desde un pedido o a mano", "from an order or by hand"),
        ("Se firma y se envía a la DGII", "It's signed and sent to the DGII", "por un proveedor certificado", "through a certified provider"),
        ("Ves si fue aceptada", "You see whether it was accepted", "y la compartes con tu cliente", "and share it with your customer"),
    };

    public static readonly (string, string, string, string, bool)[] Faqs =
    {
        ("¿Cuánto cuesta?", "How much does it cost?",
            "Empiezas gratis. Los planes y el precio para tu país están en la página de precios.",
            "You start for free. Plans and pricing for your country are on the pricing page.", true),
        ("¿Tengo que firmar contrato?", "Do I have to sign a contract?",
            "No. Pagas mes a mes y puedes cancelar cuando quieras. [Confirmar condiciones]",
            "No. You pay month to month and can cancel anytime. [Confirm terms]", false),
        ("¿De quién son mis datos?", "Who owns my data?",
            "Tuyos. Tus clientes, tu catálogo y tus ventas son de tu negocio. [Confirmar redacción con términos]",
            "You do. Your customers, your catalog and your sales belong to your business. [Confirm wording against terms]", false),
        ("¿Funciona en inglés y en español?", "Does it work in English and Spanish?",
            "Sí. Tu página y tu panel se ven en los dos idiomas.",
            "Yes. Your page and your dashboard work in both languages.", true),
        ("¿En qué países funciona?", "Which countries does it work in?",
            "En Estados Unidos y República Dominicana. La facturación fiscal e-CF aplica solo en RD.",
            "The United States and the Dominican Republic. e-CF fiscal invoicing applies only in the DR.", true),
    };
}
