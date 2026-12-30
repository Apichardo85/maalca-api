using Maalca.Application.Common;
using Maalca.Application.Common.DTOs;
using Maalca.Application.Common.Interfaces;
using Maalca.Domain.Entities;
using Maalca.Domain.Enums;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Application.Services;

public class PlatformAdminService : IPlatformAdminService
{
    private readonly AppDbContext _context;
    private readonly IPlanLimitService _planLimit;
    private readonly IAuditLogService _audit;
    private readonly IStripeBillingService _billing;
    private readonly IAffiliateAddOnService _addOns;

    // Cuánto dura un grant de impersonation antes de expirar solo — ver UserAffiliateMap.IsImpersonation.
    private static readonly TimeSpan ImpersonationDuration = TimeSpan.FromHours(2);

    private readonly IBillingExemptNotifier _exemptNotifier;

    public PlatformAdminService(AppDbContext context, IPlanLimitService planLimit, IAuditLogService audit,
        IStripeBillingService billing, IAffiliateAddOnService addOns, IBillingExemptNotifier exemptNotifier)
    {
        _context = context;
        _planLimit = planLimit;
        _audit = audit;
        _billing = billing;
        _addOns = addOns;
        _exemptNotifier = exemptNotifier;
    }

    public async Task<bool> IsPlatformAdminAsync(string supabaseUserId, string email)
    {
        var byId = await _context.PlatformAdmins.AnyAsync(a => a.SupabaseUserId == supabaseUserId);
        if (byId) return true;

        if (string.IsNullOrEmpty(email)) return false;

        var pending = await _context.PlatformAdmins
            .FirstOrDefaultAsync(a => a.SupabaseUserId == "" && a.Email.ToLower() == email.ToLower());
        if (pending is null) return false;

        pending.SupabaseUserId = supabaseUserId;
        await _context.SaveChangesAsync();
        return true;
    }

    public async Task<PlatformAdminRole?> GetRoleAsync(string supabaseUserId)
    {
        var admin = await _context.PlatformAdmins.FirstOrDefaultAsync(a => a.SupabaseUserId == supabaseUserId);
        return admin?.Role;
    }

    /// <summary>
    /// MRR = lo que cobra de verdad cada suscripción de Stripe (cada cliente con su precio, viejo o nuevo) + los
    /// extras contratados aparte (AffiliateAddOns activos, a su precio pactado). Antes era plan × un precio fijo
    /// en código, que contaba pilotos sin cobro y se desfasaba en cuanto cambiaba la lista. Si Stripe no responde,
    /// cae a un estimado con la lista vigente (PricingSettings) y lo marca como "estimate".
    /// </summary>
    public async Task<PlatformOpsOverviewDto> GetOverviewAsync()
    {
        var affiliates = await _context.Affiliates
            .Select(a => new { a.Plan, a.Published, a.CreatedAt, a.StripeSubscriptionId, a.BillingExemptReason })
            .ToListAsync();

        var entrepreneur = affiliates.Count(a => a.Plan == Plan.Entrepreneur);
        var enterprise = affiliates.Count(a => a.Plan == Plan.Enterprise);
        var monthStart = new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1, 0, 0, 0, DateTimeKind.Utc);

        var subscriptionIds = affiliates.Where(a => !string.IsNullOrEmpty(a.StripeSubscriptionId))
            .Select(a => a.StripeSubscriptionId!).ToList();
        var stripe = await _billing.GetSubscriptionsMrrAsync(subscriptionIds);

        decimal plansMrr;
        int paying;
        string source;
        if (stripe is not null)
        {
            plansMrr = stripe.MrrUsd;
            paying = stripe.Subscriptions;
            source = "stripe";
        }
        else
        {
            var settings = await _context.PricingSettings.AsNoTracking().FirstOrDefaultAsync(x => x.Id == 1) ?? new PricingSettings();
            // Los exonerados no pagan: fuera del estimado.
            var payingEntrepreneur = affiliates.Count(a => a.Plan == Plan.Entrepreneur && !a.BillingExemptReason.HasValue);
            var payingEnterprise = affiliates.Count(a => a.Plan == Plan.Enterprise && !a.BillingExemptReason.HasValue);
            plansMrr = payingEntrepreneur * settings.GrowthUsd + payingEnterprise * settings.ProfessionalUsd;
            paying = payingEntrepreneur + payingEnterprise;
            source = "estimate";
        }
        var addOnsMrr = await _addOns.ActiveMonthlyTotalAsync();

        // Regalado: el plan de cada exonerado a precio de lista. Es valor que se da, no dinero que entra o sale.
        var exempt = affiliates.Where(a => a.BillingExemptReason.HasValue).ToList();
        var pricing = await _context.PricingSettings.AsNoTracking().FirstOrDefaultAsync(x => x.Id == 1) ?? new PricingSettings();
        var giftedMrr = exempt.Sum(a => a.Plan switch
        {
            Plan.Enterprise => pricing.ProfessionalUsd,
            Plan.Entrepreneur => pricing.GrowthUsd,
            _ => 0m,
        });

        return new PlatformOpsOverviewDto(
            TotalAffiliates: affiliates.Count,
            EntrepreneurCount: entrepreneur,
            FreeCount: affiliates.Count - entrepreneur - enterprise,
            MrrUsd: Math.Round(plansMrr + addOnsMrr, 2),
            NewThisMonth: affiliates.Count(a => a.CreatedAt >= monthStart),
            PublishedCount: affiliates.Count(a => a.Published),
            MrrPlansUsd: plansMrr,
            MrrAddOnsUsd: addOnsMrr,
            GiftedMrrUsd: giftedMrr,
            GiftedCount: exempt.Count,
            MrrSource: source,
            PayingSubscriptions: paying);
    }

    public async Task<List<PlatformAffiliateSummaryDto>> GetAffiliatesAsync()
    {
        var now = DateTime.UtcNow;
        var since30d = now.AddDays(-30);

        var affiliates = await _context.Affiliates
            .OrderByDescending(a => a.CreatedAt)
            .ToListAsync();
        var rules = await ModuleAccess.GetRulesAsync(_context);
        var addOnKeys = await ModuleAccess.GetAddOnKeysByAffiliateAsync(_context);

        var orderCounts = await _context.Orders
            .Where(o => o.CreatedAt >= since30d)
            .GroupBy(o => o.AffiliateId)
            .Select(g => new { AffiliateId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.AffiliateId, x => x.Count);

        // Notas/solicitudes de módulo escritas por el propio afiliado (no por un admin de MaalCa)
        // en los últimos 14 días — hoy la única forma de verlas era entrar al detalle de cada
        // negocio uno por uno. No hay campo IsRead (decisión explícita: la tarjeta de "Necesitan
        // atención" ya es la señal — no se necesita estado leído/no-leído todavía).
        var since14d = now.AddDays(-14);
        var adminEmails = (await _context.PlatformAdmins.Select(p => p.Email).ToListAsync())
            .Select(e => e.ToLowerInvariant())
            .ToHashSet();
        var affiliateNoteCounts = (await _context.AffiliateNotes
            .Where(n => n.CreatedAt >= since14d)
            .Select(n => new { n.AffiliateId, n.AuthorEmail })
            .ToListAsync())
            .Where(n => !adminEmails.Contains(n.AuthorEmail.ToLowerInvariant()))
            .GroupBy(n => n.AffiliateId)
            .ToDictionary(g => g.Key, g => g.Count());

        var result = new List<PlatformAffiliateSummaryDto>();
        foreach (var a in affiliates)
        {
            var orders30d = orderCounts.TryGetValue(a.Id, out var c) ? c : 0;
            var alerts = new List<string>();

            // Primero — es comunicación directa del afiliado, no un problema detectado por el
            // sistema, y hoy no tiene ningún otro lugar donde se note sin entrar al detalle.
            if (affiliateNoteCounts.TryGetValue(a.Id, out var noteCount))
                alerts.Add(noteCount == 1 ? "📝 Nota nueva" : $"📝 {noteCount} notas nuevas");

            if (a.Plan == Plan.Entrepreneur && !a.StripeConnectChargesEnabled)
                alerts.Add("Sin conectar pagos");
            if (a.Plan == Plan.Entrepreneur && orders30d == 0 && a.CreatedAt < now.AddDays(-30))
                alerts.Add("Sin pedidos en 30 días");
            if (!a.Published && a.CreatedAt < now.AddDays(-7))
                alerts.Add("Sin publicar");
            if (!a.IsActive)
                alerts.Add("Suspendido");
            if (a.PlanStatus == PlanStatus.PastDue)
                alerts.Add("Pago atrasado");

            result.Add(new PlatformAffiliateSummaryDto(
                a.Id, a.Name, a.Slug ?? "", a.BusinessType.ToString(), a.Plan.ToString(), a.PlanStatus.ToString(),
                a.Published, a.IsActive, a.CreatedAt, orders30d, a.StripeConnectChargesEnabled, alerts, a.LogoUrl,
                ModuleAccess.ComputeActive(a, rules, addOnKeys[a.Id]).ToList(), a.ScreensOnly,
                ModuleAccess.ParseCourtesy(a.ModulosCortesia).ToList(), ModuleAccess.PublicTierName(ModuleAccess.GetEffectiveTier(a)),
            ModuleCatalog.FilterActive(a.ModulosActivos, a.BusinessType.ToString()).ToList(), a.IsFeatured,
                a.BillingExemptReason?.ToString(), a.BillingExemptNote, a.BillingExemptAt, a.IsPlatformDemo));
        }
        return result;
    }

    public async Task<PlatformAffiliateSummaryDto> SetAffiliateStatusAsync(Guid affiliateId, bool? published, bool? active, bool? isFeatured = null, bool? isPlatformDemo = null)
    {
        var affiliate = await _context.Affiliates.FindAsync(affiliateId)
            ?? throw new InvalidOperationException("Ese negocio no existe.");

        if (published.HasValue) affiliate.Published = published.Value;
        if (active.HasValue) affiliate.IsActive = active.Value;
        if (isFeatured.HasValue) affiliate.IsFeatured = isFeatured.Value;
        if (isPlatformDemo.HasValue) affiliate.IsPlatformDemo = isPlatformDemo.Value;
        affiliate.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();

        var since30d = DateTime.UtcNow.AddDays(-30);
        var orders30d = await _context.Orders.CountAsync(o => o.AffiliateId == affiliateId && o.CreatedAt >= since30d);

        var alerts = new List<string>();
        var now = DateTime.UtcNow;
        if (affiliate.Plan == Plan.Entrepreneur && !affiliate.StripeConnectChargesEnabled)
            alerts.Add("Sin conectar pagos");
        if (affiliate.Plan == Plan.Entrepreneur && orders30d == 0 && affiliate.CreatedAt < now.AddDays(-30))
            alerts.Add("Sin pedidos en 30 días");
        if (!affiliate.Published && affiliate.CreatedAt < now.AddDays(-7))
            alerts.Add("Sin publicar");
        if (!affiliate.IsActive)
            alerts.Add("Suspendido");
        if (affiliate.PlanStatus == PlanStatus.PastDue)
            alerts.Add("Pago atrasado");

        return new PlatformAffiliateSummaryDto(
            affiliate.Id, affiliate.Name, affiliate.Slug ?? "", affiliate.BusinessType.ToString(),
            affiliate.Plan.ToString(), affiliate.PlanStatus.ToString(), affiliate.Published, affiliate.IsActive,
            affiliate.CreatedAt, orders30d, affiliate.StripeConnectChargesEnabled, alerts, affiliate.LogoUrl,
            (await ModuleAccess.GetActiveModulesAsync(_context, affiliate)).ToList(), affiliate.ScreensOnly,
            ModuleAccess.ParseCourtesy(affiliate.ModulosCortesia).ToList(), ModuleAccess.PublicTierName(ModuleAccess.GetEffectiveTier(affiliate)),
            ModuleCatalog.FilterActive(affiliate.ModulosActivos, affiliate.BusinessType.ToString()).ToList(), affiliate.IsFeatured,
            affiliate.BillingExemptReason?.ToString(), affiliate.BillingExemptNote, affiliate.BillingExemptAt, affiliate.IsPlatformDemo);
    }

    /// <summary>
    /// Cambio manual de tier desde /ops (Free/Entrepreneur/Enterprise), al margen de Stripe —
    /// para cortesías, negociación directa, o corregir un caso donde el pago no sincronizó.
    /// </summary>
    public async Task<PlatformAffiliateSummaryDto> SetAffiliatePlanAsync(Guid affiliateId, string plan)
    {
        var affiliate = await _context.Affiliates.FindAsync(affiliateId)
            ?? throw new InvalidOperationException("Ese negocio no existe.");

        if (!Enum.TryParse<Plan>(plan, ignoreCase: true, out var parsedPlan))
            throw new InvalidOperationException($"Tier inválido: '{plan}'.");
        // Exonerado: puede pasar entre Growth y Professional, pero a Starter no; para eso se quita la exoneración.
        if (affiliate.IsBillingExempt && parsedPlan == Plan.Free)
            throw new InvalidOperationException("Este negocio está exonerado. Quita la exoneración para pasarlo a Starter.");

        affiliate.Plan = parsedPlan;
        affiliate.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();

        var since30d = DateTime.UtcNow.AddDays(-30);
        var orders30d = await _context.Orders.CountAsync(o => o.AffiliateId == affiliateId && o.CreatedAt >= since30d);

        var alerts = new List<string>();
        var now = DateTime.UtcNow;
        if (affiliate.Plan == Plan.Entrepreneur && !affiliate.StripeConnectChargesEnabled)
            alerts.Add("Sin conectar pagos");
        if (affiliate.Plan == Plan.Entrepreneur && orders30d == 0 && affiliate.CreatedAt < now.AddDays(-30))
            alerts.Add("Sin pedidos en 30 días");
        if (!affiliate.Published && affiliate.CreatedAt < now.AddDays(-7))
            alerts.Add("Sin publicar");
        if (!affiliate.IsActive)
            alerts.Add("Suspendido");
        if (affiliate.PlanStatus == PlanStatus.PastDue)
            alerts.Add("Pago atrasado");

        return new PlatformAffiliateSummaryDto(
            affiliate.Id, affiliate.Name, affiliate.Slug ?? "", affiliate.BusinessType.ToString(),
            affiliate.Plan.ToString(), affiliate.PlanStatus.ToString(), affiliate.Published, affiliate.IsActive,
            affiliate.CreatedAt, orders30d, affiliate.StripeConnectChargesEnabled, alerts, affiliate.LogoUrl,
            (await ModuleAccess.GetActiveModulesAsync(_context, affiliate)).ToList(), affiliate.ScreensOnly,
            ModuleAccess.ParseCourtesy(affiliate.ModulosCortesia).ToList(), ModuleAccess.PublicTierName(ModuleAccess.GetEffectiveTier(affiliate)),
            ModuleCatalog.FilterActive(affiliate.ModulosActivos, affiliate.BusinessType.ToString()).ToList(), affiliate.IsFeatured,
            affiliate.BillingExemptReason?.ToString(), affiliate.BillingExemptNote, affiliate.BillingExemptAt, affiliate.IsPlatformDemo);
    }

    /// <summary>
    /// Gestión manual del trial de un afiliado desde /ops, al margen de Stripe — para casos
    /// piloto/existentes (ej. Pegote, The Little Dominican) donde hay que extender, resetear o
    /// forzar el vencimiento del trial a mano.
    /// </summary>
    public async Task<AffiliateTrialDto> SetAffiliateTrialAsync(Guid affiliateId, string action, int? days)
    {
        var affiliate = await _context.Affiliates.FindAsync(affiliateId)
            ?? throw new InvalidOperationException("Ese negocio no existe.");

        switch (action)
        {
            case "extend":
                affiliate.TrialOverrideEndsAt = DateTime.UtcNow.AddDays(days ?? 30);
                break;
            case "expireNow":
                affiliate.TrialOverrideEndsAt = DateTime.UtcNow.AddDays(-1);
                break;
            case "clearOverride":
                affiliate.TrialOverrideEndsAt = null;
                break;
            default:
                throw new ArgumentException($"Acción de trial inválida: '{action}'. Debe ser extend, expireNow o clearOverride.");
        }

        affiliate.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();

        return new AffiliateTrialDto(
            affiliate.Id, affiliate.TrialOverrideEndsAt, _planLimit.IsTrialExpired(affiliate));
    }

    // ---- Borrado real (hard delete) desde /ops — solo Owner (gateado en el endpoint, ver
    // Program.cs). Los flujos normales de negocio (Anular factura, Cancelar orden/cita) nunca
    // borran nada, es intencional — documento financiero / rastro de auditoría. Esto es aparte,
    // solo para limpiar datos de prueba reales que nunca debieron llegar a producción (ej. "QA
    // Walk-in Claude", 12 órdenes "Unnamed customer" en Little Dominican). Cada borrado queda
    // en el audit log ANTES del removal de la fila, con lo que hacía falta para reconstruir qué
    // se perdió si algún día hace falta.

    public async Task<CustomerCascadeDeleteResultDto> DeleteCustomerCascadeAsync(Guid affiliateId, Guid customerId, string? actorId, string? actorName)
    {
        var customer = await _context.Customers.FirstOrDefaultAsync(c => c.Id == customerId && c.AffiliateId == affiliateId)
            ?? throw new InvalidOperationException("Ese cliente no existe.");

        var appointments = await _context.Appointments.Where(a => a.CustomerId == customerId && a.AffiliateId == affiliateId).ToListAsync();
        var queueEntries = await _context.QueueEntries.Where(q => q.CustomerId == customerId && q.AffiliateId == affiliateId).ToListAsync();
        var proposals = await _context.Proposals.Where(p => p.CustomerId == customerId && p.AffiliateId == affiliateId).ToListAsync();
        var reservations = await _context.TableReservations.Where(r => r.CustomerId == customerId && r.AffiliateId == affiliateId).ToListAsync();
        var invoices = await _context.Invoices.Include(i => i.Items).Where(i => i.CustomerId == customerId && i.AffiliateId == affiliateId).ToListAsync();
        // Los pedidos son registro de ventas: NO se borran con el cliente, solo se desenlazan (CustomerId sin FK).
        var orders = await _context.Orders.Where(o => o.CustomerId == customerId && o.AffiliateId == affiliateId).ToListAsync();

        var result = new CustomerCascadeDeleteResultDto(
            appointments.Count, queueEntries.Count, proposals.Count, reservations.Count, invoices.Count);

        // Log ANTES de borrar — si algo falla a mitad del SaveChanges, mejor un log de una
        // acción que no terminó de aplicar que una fila borrada sin rastro de qué se intentó.
        await _audit.LogAsync(affiliateId, "ops.customer.hard_deleted", "Customer", customerId,
            $"Cliente '{customer.Name}' ({customer.Phone ?? "sin teléfono"}) borrado permanentemente desde /ops, " +
            $"junto con {appointments.Count} cita(s), {queueEntries.Count} fila(s) de espera, " +
            $"{proposals.Count} propuesta(s), {reservations.Count} reserva(s) y {invoices.Count} factura(s). " +
            $"{orders.Count} pedido(s) se conservaron sin cliente enlazado.",
            actorId, actorName);

        _context.Appointments.RemoveRange(appointments);
        _context.QueueEntries.RemoveRange(queueEntries);
        _context.Proposals.RemoveRange(proposals);
        _context.TableReservations.RemoveRange(reservations);
        foreach (var inv in invoices)
            _context.InvoiceItems.RemoveRange(inv.Items);
        _context.Invoices.RemoveRange(invoices);
        foreach (var o in orders) o.CustomerId = null;
        _context.Customers.Remove(customer);

        await _context.SaveChangesAsync();
        return result;
    }

    // Order no tiene CustomerId (es un pedido del storefront/POS con nombre/teléfono sueltos,
    // nunca ligado por id a un Customer — ver Order.cs), así que no entra en el cascade de
    // arriba. Se borra suelto, por su propio id.
    public async Task<bool> DeleteOrderAsync(Guid affiliateId, Guid orderId, string? actorId, string? actorName)
    {
        var order = await _context.Orders.FirstOrDefaultAsync(o => o.Id == orderId && o.AffiliateId == affiliateId);
        if (order == null) return false;
        await _audit.LogAsync(affiliateId, "ops.order.hard_deleted", "Order", orderId,
            $"Orden de '{order.CustomerName ?? "(sin nombre)"}' por {order.Total:C} ({order.Status}) borrada permanentemente desde /ops.",
            actorId, actorName);
        _context.Orders.Remove(order);
        await _context.SaveChangesAsync();
        return true;
    }

    public async Task<bool> DeleteAppointmentAsync(Guid affiliateId, Guid appointmentId, string? actorId, string? actorName)
    {
        var appt = await _context.Appointments.Include(a => a.Customer).FirstOrDefaultAsync(a => a.Id == appointmentId && a.AffiliateId == affiliateId);
        if (appt == null) return false;
        await _audit.LogAsync(affiliateId, "ops.appointment.hard_deleted", "Appointment", appointmentId,
            $"Cita de '{appt.Customer?.Name ?? "(sin cliente)"}' del {appt.Date:yyyy-MM-dd} {appt.Time} borrada permanentemente desde /ops.",
            actorId, actorName);
        _context.Appointments.Remove(appt);
        await _context.SaveChangesAsync();
        return true;
    }

    public async Task<bool> DeleteInvoiceHardAsync(Guid affiliateId, Guid invoiceId, string? actorId, string? actorName)
    {
        var invoice = await _context.Invoices.Include(i => i.Items).FirstOrDefaultAsync(i => i.Id == invoiceId && i.AffiliateId == affiliateId);
        if (invoice == null) return false;
        await _audit.LogAsync(affiliateId, "ops.invoice.hard_deleted", "Invoice", invoiceId,
            $"Factura {invoice.InvoiceNumber} ({invoice.Total:C}, estado {invoice.Status}) borrada permanentemente desde /ops.",
            actorId, actorName);
        _context.InvoiceItems.RemoveRange(invoice.Items);
        _context.Invoices.Remove(invoice);
        await _context.SaveChangesAsync();
        return true;
    }

    // Solo estos tienen plantilla pública real (src/components/public/templates/ en
    // maalca-web) — Professional existe en el enum de negocio pero todavía
    // no tiene template, así que asignarlos desde acá dejaría la página en blanco/rota. Community
    // sí tiene plantilla (Community.tsx, comunidad/causas/eventos) desde 2026-09-25.
    private static readonly HashSet<BusinessType> BusinessTypesWithTemplate = new()
    {
        BusinessType.Restaurant, BusinessType.Barber, BusinessType.Service, BusinessType.Retail,
        BusinessType.Community, BusinessType.Dealer, BusinessType.Creator,
        // Sello editorial: usa la plantilla de autor con el catálogo de sus autores (2026-11-28).
        BusinessType.Publisher,
    };

    /// <summary>
    /// Corrige el rubro de un negocio elegido mal en el onboarding (ej. alguien de Creador que
    /// solo tenía Restaurant/Barber/Service/Retail para escoger). El catálogo viejo del tipo
    /// anterior (platos demo, etc.) no se borra — simplemente deja de mostrarse porque cada
    /// plantilla lee de su propia tabla (Products/Services/InventoryItems); el dueño puede
    /// limpiarlo desde su Catálogo cuando quiera.
    /// </summary>
    public async Task<PlatformAffiliateSummaryDto> SetAffiliateBusinessTypeAsync(Guid affiliateId, string businessType)
    {
        var affiliate = await _context.Affiliates.FindAsync(affiliateId)
            ?? throw new InvalidOperationException("Ese negocio no existe.");

        if (!Enum.TryParse<BusinessType>(businessType, ignoreCase: true, out var parsedType)
            || !BusinessTypesWithTemplate.Contains(parsedType))
        {
            throw new InvalidOperationException(
                $"Tipo de negocio inválido: '{businessType}'. Debe ser uno con plantilla: {string.Join(", ", BusinessTypesWithTemplate)}.");
        }

        affiliate.BusinessType = parsedType;
        affiliate.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();

        var since30d = DateTime.UtcNow.AddDays(-30);
        var orders30d = await _context.Orders.CountAsync(o => o.AffiliateId == affiliateId && o.CreatedAt >= since30d);

        var alerts = new List<string>();
        var now = DateTime.UtcNow;
        if (affiliate.Plan == Plan.Entrepreneur && !affiliate.StripeConnectChargesEnabled)
            alerts.Add("Sin conectar pagos");
        if (affiliate.Plan == Plan.Entrepreneur && orders30d == 0 && affiliate.CreatedAt < now.AddDays(-30))
            alerts.Add("Sin pedidos en 30 días");
        if (!affiliate.Published && affiliate.CreatedAt < now.AddDays(-7))
            alerts.Add("Sin publicar");
        if (!affiliate.IsActive)
            alerts.Add("Suspendido");
        if (affiliate.PlanStatus == PlanStatus.PastDue)
            alerts.Add("Pago atrasado");

        return new PlatformAffiliateSummaryDto(
            affiliate.Id, affiliate.Name, affiliate.Slug ?? "", affiliate.BusinessType.ToString(),
            affiliate.Plan.ToString(), affiliate.PlanStatus.ToString(), affiliate.Published, affiliate.IsActive,
            affiliate.CreatedAt, orders30d, affiliate.StripeConnectChargesEnabled, alerts, affiliate.LogoUrl,
            (await ModuleAccess.GetActiveModulesAsync(_context, affiliate)).ToList(), affiliate.ScreensOnly,
            ModuleAccess.ParseCourtesy(affiliate.ModulosCortesia).ToList(), ModuleAccess.PublicTierName(ModuleAccess.GetEffectiveTier(affiliate)),
            ModuleCatalog.FilterActive(affiliate.ModulosActivos, affiliate.BusinessType.ToString()).ToList(), affiliate.IsFeatured,
            affiliate.BillingExemptReason?.ToString(), affiliate.BillingExemptNote, affiliate.BillingExemptAt, affiliate.IsPlatformDemo);
    }

    /// <summary>
    /// Control de módulos por afiliado (MaalCa, no el plan, es la autoridad final acá) — guarda
    /// el override explícito de Affiliate.ModulosActivos. Lista vacía se guarda como "" (no
    /// null): eso marca "explícitamente ningún módulo", distinto de nunca haberlo tocado (null),
    /// que ModuleCatalog.FilterActive sigue leyendo como "todos" por compatibilidad con
    /// afiliados creados antes de que este toggle existiera.
    /// </summary>
    public async Task<PlatformAffiliateSummaryDto> SetAffiliateModulesAsync(Guid affiliateId, List<string> modules)
    {
        var affiliate = await _context.Affiliates.FindAsync(affiliateId)
            ?? throw new InvalidOperationException("Ese negocio no existe.");

        var validTokens = modules
            .Where(m => ModuleCatalog.Whitelist.Contains(m))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        affiliate.ModulosActivos = validTokens.Count == 0 ? "" : string.Join(",", validTokens);
        affiliate.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();

        var since30d = DateTime.UtcNow.AddDays(-30);
        var orders30d = await _context.Orders.CountAsync(o => o.AffiliateId == affiliateId && o.CreatedAt >= since30d);

        var alerts = new List<string>();
        var now = DateTime.UtcNow;
        if (affiliate.Plan == Plan.Entrepreneur && !affiliate.StripeConnectChargesEnabled)
            alerts.Add("Sin conectar pagos");
        if (affiliate.Plan == Plan.Entrepreneur && orders30d == 0 && affiliate.CreatedAt < now.AddDays(-30))
            alerts.Add("Sin pedidos en 30 días");
        if (!affiliate.Published && affiliate.CreatedAt < now.AddDays(-7))
            alerts.Add("Sin publicar");
        if (!affiliate.IsActive)
            alerts.Add("Suspendido");
        if (affiliate.PlanStatus == PlanStatus.PastDue)
            alerts.Add("Pago atrasado");

        return new PlatformAffiliateSummaryDto(
            affiliate.Id, affiliate.Name, affiliate.Slug ?? "", affiliate.BusinessType.ToString(),
            affiliate.Plan.ToString(), affiliate.PlanStatus.ToString(), affiliate.Published, affiliate.IsActive,
            affiliate.CreatedAt, orders30d, affiliate.StripeConnectChargesEnabled, alerts, affiliate.LogoUrl,
            (await ModuleAccess.GetActiveModulesAsync(_context, affiliate)).ToList(), affiliate.ScreensOnly,
            ModuleAccess.ParseCourtesy(affiliate.ModulosCortesia).ToList(), ModuleAccess.PublicTierName(ModuleAccess.GetEffectiveTier(affiliate)),
            ModuleCatalog.FilterActive(affiliate.ModulosActivos, affiliate.BusinessType.ToString()).ToList(), affiliate.IsFeatured,
            affiliate.BillingExemptReason?.ToString(), affiliate.BillingExemptNote, affiliate.BillingExemptAt, affiliate.IsPlatformDemo);
    }

    /// <summary>
    /// Cortesías de ops: módulos que el negocio ve aunque su plan no los incluya. ["*"] = conserva
    /// todo lo prendido sin mirar el plan (así quedaron protegidos los clientes existentes).
    /// </summary>
    public async Task<PlatformAffiliateSummaryDto> SetAffiliateCortesiaAsync(Guid affiliateId, List<string> modules)
    {
        var affiliate = await _context.Affiliates.FindAsync(affiliateId)
            ?? throw new InvalidOperationException("Ese negocio no existe.");

        var tokens = modules
            .Where(m => m == ModuleAccess.CourtesyAll || ModuleCatalog.Whitelist.Contains(m))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        affiliate.ModulosCortesia = tokens.Count == 0 ? null : string.Join(",", tokens);
        affiliate.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();

        return await SetAffiliateStatusAsync(affiliateId, null, null);
    }

    /// <summary>Planes mínimos vigentes de todos los módulos (default de ModuleCatalog + lo editado).</summary>
    public async Task<IReadOnlyDictionary<string, PlanTier>> GetModuleRulesAsync()
        => await ModuleAccess.GetRulesAsync(_context);

    public async Task SetModuleRuleAsync(string token, string minTier, string? adminEmail)
    {
        if (ModuleCatalog.Get(token) is null)
            throw new ArgumentException($"Módulo desconocido '{token}'.");
        // Un plan mínimo aquí no abriría nada y además metería el módulo al reparto de precios de QuoteService.
        if (ModuleCatalog.Get(token)!.RequiredAddOnKey is not null)
            throw new ArgumentException("Ese módulo no depende del plan: se activa con su complemento o con cortesía.");
        if (!Enum.TryParse<PlanTier>(minTier, ignoreCase: true, out var tier) || !Enum.IsDefined(tier))
            throw new ArgumentException("El plan mínimo debe ser Starter, Growth o Professional.");

        var rule = await _context.ModulePlanRules.FirstOrDefaultAsync(r => r.Token == token);
        if (rule is null)
        {
            rule = new ModulePlanRule { Token = ModuleCatalog.Get(token)!.Token };
            _context.ModulePlanRules.Add(rule);
        }
        rule.MinTier = tier;
        rule.UpdatedAt = DateTime.UtcNow;
        rule.UpdatedBy = adminEmail;
        await _context.SaveChangesAsync();
        ModuleAccess.InvalidateRules();
    }

    /// <summary>
    /// Activa/desactiva el modo "Solo pantallas". Solo cambia la bandera (setup exento al pagar);
    /// no toca módulos ni la página pública — esos se ajustan aparte si hace falta.
    /// </summary>
    public async Task<PlatformAffiliateSummaryDto> SetAffiliateScreensOnlyAsync(Guid affiliateId, bool screensOnly)
    {
        var affiliate = await _context.Affiliates.FindAsync(affiliateId)
            ?? throw new InvalidOperationException("Ese negocio no existe.");

        affiliate.ScreensOnly = screensOnly;
        affiliate.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();

        // Mismo resumen que devuelven los demás cambios de /ops (alertas, pedidos, módulos).
        return await SetAffiliateStatusAsync(affiliateId, null, null);
    }

    /// <summary>
    /// Exonera el cobro de un negocio (ver BillingExemptReason). Usa el plan que elige el admin (Growth o
    /// Professional), no se le cobra el plan ni el setup, la prueba no aplica y 1 pantalla va incluida. Si ya paga
    /// por Stripe, hay que cancelar esa suscripción primero: exonerar no la cancela.
    /// </summary>
    public async Task<PlatformAffiliateSummaryDto> SetBillingExemptAsync(Guid affiliateId, string reason, string plan, string? note)
    {
        var affiliate = await _context.Affiliates.FindAsync(affiliateId)
            ?? throw new KeyNotFoundException("Ese negocio no existe.");

        if (!Enum.TryParse<BillingExemptReason>(reason, ignoreCase: true, out var parsedReason))
            throw new ArgumentException("Motivo inválido: usa Community o Courtesy.");
        var parsedPlan = plan?.Trim().ToLowerInvariant() switch
        {
            "entrepreneur" or "growth" => Plan.Entrepreneur,
            "enterprise" or "professional" => Plan.Enterprise,
            _ => throw new ArgumentException("Elige el plan que tendrá: Growth o Professional."),
        };
        var wasExempt = affiliate.IsBillingExempt;
        // Si paga un plan por Stripe, exonerar no cancela ese cobro: hay que cancelarlo primero. Una suscripción
        // solo de pantallas (deja Plan = Free) sí puede quedarse: las pantallas extra se siguen cobrando.
        if (!wasExempt && !string.IsNullOrEmpty(affiliate.StripeSubscriptionId)
            && affiliate.Plan != Plan.Free
            && affiliate.PlanStatus is PlanStatus.Active or PlanStatus.PastDue)
            throw new InvalidOperationException("Este negocio paga su plan por Stripe. Cancela primero esa suscripción y luego exonéralo.");

        affiliate.BillingExemptReason = parsedReason;
        affiliate.BillingExemptNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim()[..Math.Min(note.Trim().Length, 300)];
        affiliate.BillingExemptAt ??= DateTime.UtcNow;
        affiliate.Plan = parsedPlan;
        affiliate.PlanStatus = PlanStatus.Active;
        affiliate.TrialOverrideEndsAt = null;
        affiliate.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();

        if (!wasExempt)
            await _exemptNotifier.NotifyExemptedAsync(affiliate);

        return await SetAffiliateStatusAsync(affiliateId, null, null);
    }

    /// <summary>Quita la exoneración: vuelve a Starter con 30 días de prueba desde hoy (no queda vencido de golpe).</summary>
    public async Task<PlatformAffiliateSummaryDto> ClearBillingExemptAsync(Guid affiliateId)
    {
        var affiliate = await _context.Affiliates.FindAsync(affiliateId)
            ?? throw new KeyNotFoundException("Ese negocio no existe.");
        if (!affiliate.IsBillingExempt)
            return await SetAffiliateStatusAsync(affiliateId, null, null);

        affiliate.BillingExemptReason = null;
        affiliate.BillingExemptNote = null;
        affiliate.BillingExemptAt = null;
        // Mientras estuvo exonerado su suscripción, si tiene, es solo de pantallas: el plan vuelve a Starter con
        // 30 días de prueba desde hoy, para que no quede vencido de golpe.
        affiliate.Plan = Plan.Free;
        affiliate.PlanStatus = PlanStatus.Active;
        affiliate.TrialOverrideEndsAt = DateTime.UtcNow.AddDays(ModuleAccess.TrialDays);
        affiliate.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();
        return await SetAffiliateStatusAsync(affiliateId, null, null);
    }

    public async Task<ImpersonationSessionDto> StartImpersonationAsync(string adminSupabaseUserId, string adminEmail, Guid affiliateId, Guid? supportTicketId = null)
    {
        var affiliate = await _context.Affiliates.FindAsync(affiliateId)
            ?? throw new InvalidOperationException("Ese negocio no existe.");

        // Entrar desde una solicitud de soporte: los cambios de esta sesión quedan ligados a ella. Solo si la
        // solicitud es de ESTE negocio (una llave de otro negocio se ignora).
        if (supportTicketId.HasValue && !await _context.SupportTickets.AnyAsync(t => t.Id == supportTicketId.Value && t.AffiliateId == affiliateId))
            supportTicketId = null;

        // Limpia cualquier grant de impersonation previo de este admin antes de abrir uno nuevo —
        // solo puede haber una sesión de soporte activa a la vez.
        var stale = await _context.UserAffiliateMaps
            .Where(m => m.SupabaseUserId == adminSupabaseUserId && m.IsImpersonation)
            .ToListAsync();
        _context.UserAffiliateMaps.RemoveRange(stale);

        var expiresAt = DateTime.UtcNow.Add(ImpersonationDuration);

        // Si el admin ya es dueño/miembro real de este negocio, no hace falta (ni se debe) crear
        // un grant temporal encima — ya tiene acceso legítimo.
        var alreadyHasAccess = await _context.UserAffiliateMaps
            .AnyAsync(m => m.SupabaseUserId == adminSupabaseUserId && m.AffiliateId == affiliateId && !m.IsImpersonation);

        if (!alreadyHasAccess)
        {
            _context.UserAffiliateMaps.Add(new UserAffiliateMap
            {
                SupabaseUserId = adminSupabaseUserId,
                Email = adminEmail,
                AffiliateId = affiliateId,
                Role = AffiliateRole.Owner,
                IsImpersonation = true,
                ImpersonationExpiresAt = expiresAt,
                SupportTicketId = supportTicketId,
                CreatedAt = DateTime.UtcNow,
            });
        }

        // Auditoría permanente — independiente del grant temporal de arriba, nunca se borra.
        _context.AdminImpersonationLogs.Add(new AdminImpersonationLog
        {
            AdminSupabaseUserId = adminSupabaseUserId,
            AdminEmail = adminEmail,
            AffiliateId = affiliateId,
            StartedAt = DateTime.UtcNow,
            SupportTicketId = supportTicketId,
        });

        await _context.SaveChangesAsync();

        return new ImpersonationSessionDto(affiliate.Id, affiliate.Slug ?? "", affiliate.Name, expiresAt);
    }

    public async Task EndImpersonationAsync(string adminSupabaseUserId)
    {
        var active = await _context.UserAffiliateMaps
            .Where(m => m.SupabaseUserId == adminSupabaseUserId && m.IsImpersonation)
            .ToListAsync();
        if (active.Count == 0) return;

        _context.UserAffiliateMaps.RemoveRange(active);

        var openLogs = await _context.AdminImpersonationLogs
            .Where(l => l.AdminSupabaseUserId == adminSupabaseUserId && l.EndedAt == null)
            .ToListAsync();
        foreach (var log in openLogs)
            log.EndedAt = DateTime.UtcNow;

        await _context.SaveChangesAsync();
    }

    public async Task<List<PlatformTeamMemberDto>> GetPlatformTeamAsync()
        => await _context.PlatformAdmins
            .OrderBy(a => a.CreatedAt)
            .Select(a => new PlatformTeamMemberDto(a.Id, a.Email, a.Role.ToString(), a.SupabaseUserId == "", a.CreatedAt))
            .ToListAsync();

    public async Task<PlatformTeamMemberDto> InvitePlatformAdminAsync(string email, PlatformAdminRole role)
    {
        var normalizedEmail = email.Trim().ToLowerInvariant();
        var exists = await _context.PlatformAdmins.AnyAsync(a => a.Email.ToLower() == normalizedEmail);
        if (exists)
            throw new InvalidOperationException("Ese correo ya es parte del equipo interno.");

        // SupabaseUserId vacío = invitación pendiente, igual que UserAffiliateMap — se engancha
        // en el próximo login de esa persona (ver IsPlatformAdminAsync).
        var admin = new PlatformAdmin
        {
            SupabaseUserId = "",
            Email = normalizedEmail,
            Role = role,
            CreatedAt = DateTime.UtcNow,
        };
        _context.PlatformAdmins.Add(admin);
        await _context.SaveChangesAsync();
        return new PlatformTeamMemberDto(admin.Id, admin.Email, admin.Role.ToString(), true, admin.CreatedAt);
    }

    public async Task<PlatformTeamMemberDto> UpdatePlatformAdminRoleAsync(Guid platformAdminId, PlatformAdminRole role)
    {
        var admin = await _context.PlatformAdmins.FindAsync(platformAdminId)
            ?? throw new InvalidOperationException("Ese miembro del equipo no existe.");

        if (admin.Role == PlatformAdminRole.Owner && role != PlatformAdminRole.Owner)
            await EnsureNotLastPlatformOwnerAsync(excludingId: platformAdminId);

        admin.Role = role;
        admin.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();
        return new PlatformTeamMemberDto(admin.Id, admin.Email, admin.Role.ToString(), admin.SupabaseUserId == "", admin.CreatedAt);
    }

    public async Task RemovePlatformAdminAsync(Guid platformAdminId)
    {
        var admin = await _context.PlatformAdmins.FindAsync(platformAdminId)
            ?? throw new InvalidOperationException("Ese miembro del equipo no existe.");

        if (admin.Role == PlatformAdminRole.Owner)
            await EnsureNotLastPlatformOwnerAsync(excludingId: platformAdminId);

        _context.PlatformAdmins.Remove(admin);
        await _context.SaveChangesAsync();
    }

    // El equipo interno siempre necesita al menos un Owner — si no, nadie podría volver a
    // gestionar el equipo ni las acciones destructivas de /ops.
    private async Task EnsureNotLastPlatformOwnerAsync(Guid excludingId)
    {
        var otherOwners = await _context.PlatformAdmins
            .CountAsync(a => a.Role == PlatformAdminRole.Owner && a.Id != excludingId);
        if (otherOwners == 0)
            throw new InvalidOperationException("No puedes quitar al último Owner del equipo interno.");
    }

    public async Task<List<AffiliateNoteDto>> GetAffiliateNotesAsync(Guid affiliateId)
        => await _context.AffiliateNotes
            .Where(n => n.AffiliateId == affiliateId)
            .OrderByDescending(n => n.CreatedAt)
            .Select(n => new AffiliateNoteDto(n.Id, n.AuthorEmail, n.Text, n.CreatedAt))
            .ToListAsync();

    public async Task<AffiliateNoteDto> AddAffiliateNoteAsync(Guid affiliateId, string authorEmail, string text)
    {
        var note = new AffiliateNote
        {
            AffiliateId = affiliateId,
            AuthorEmail = authorEmail,
            Text = text.Trim(),
            CreatedAt = DateTime.UtcNow,
        };
        _context.AffiliateNotes.Add(note);
        await _context.SaveChangesAsync();
        return new AffiliateNoteDto(note.Id, note.AuthorEmail, note.Text, note.CreatedAt);
    }
}
