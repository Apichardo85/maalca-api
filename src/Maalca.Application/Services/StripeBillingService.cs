using Maalca.Application.Common.DTOs;
using Maalca.Application.Common.Interfaces;
using Maalca.Domain.Entities;
using Maalca.Domain.Enums;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Stripe;
using Stripe.Checkout;
// Alias: Stripe también define Plan e Invoice; estos nombres apuntan a los nuestros / los de Stripe sin ambigüedad.
using Plan = Maalca.Domain.Enums.Plan;
using StripeInvoice = Stripe.Invoice;

namespace Maalca.Application.Services;

/// <summary>
/// Suscripción MaalCa → afiliado. Los precios se resuelven por lookup_key (maalca_*), no por id:
/// así test y live usan exactamente el mismo código y cambiar de modo es cambiar la llave y los
/// webhook secrets — ver maalca-web/docs/billing/stripe.md (Fase B).
///
/// Nombres públicos ↔ internos: Starter = Plan.Free (30 días gratis), Growth = Entrepreneur,
/// Professional = Enterprise.
///
/// Stripe es la fuente de verdad: el webhook sincroniza plan, intervalo, pantallas extra y estado
/// desde la suscripción (customer.subscription.*), así que un cambio hecho en el Billing Portal
/// o directo en el Dashboard de Stripe también llega a MaalCa.
/// </summary>
public class StripeBillingService : IStripeBillingService
{
    public const string GrowthMonthly = "maalca_growth_monthly";
    public const string GrowthYearly = "maalca_growth_yearly";
    public const string ProfessionalMonthly = "maalca_professional_monthly";
    public const string ProfessionalYearly = "maalca_professional_yearly";
    public const string SetupFee = "maalca_setup_fee";
    // Pantallas: se cobran siempre aparte, ningún plan las incluye (2026-11-24). Precio escalonado
    // graduado en Stripe: 1.ª $39 · 2.ª $15 · desde la 3.ª $10 al mes (anual: $390 · $150 · $100).
    public const string ScreenMonthly = "maalca_screen_monthly";
    public const string ScreenYearly = "maalca_screen_yearly";
    // Precios viejos de "pantalla extra" ($15/$10): solo se reconocen en suscripciones existentes;
    // al cambiar la cantidad se pasan al precio nuevo.
    public const string ExtraScreenMonthly = "maalca_extra_screen_monthly";
    public const string ExtraScreenYearly = "maalca_extra_screen_yearly";
    public const string ScreensOnlyPlan = "None";

    // Nivel 2 de precio (RD y Latinoamérica): mismos planes en USD con el factor del nivel aplicado.
    // Si el precio _t2 no existe en Stripe, el checkout cae al precio normal (falla abierto).
    public const string T2Suffix = "_t2";
    public const string GrowthMonthlyT2 = GrowthMonthly + T2Suffix;
    public const string GrowthYearlyT2 = GrowthYearly + T2Suffix;
    public const string ProfessionalMonthlyT2 = ProfessionalMonthly + T2Suffix;
    public const string ProfessionalYearlyT2 = ProfessionalYearly + T2Suffix;
    public const string SetupFeeT2 = SetupFee + T2Suffix;

    public const string AlreadySubscribedMessage = "Este negocio ya tiene una suscripción activa. Cambia el plan desde \"Administrar suscripción\".";
    public const string NoSubscriptionMessage = "Todavía no tienes pantallas contratadas: contrátalas primero.";
    public const int MaxExtraScreens = 20;

    private const int StripeLookupKeysPerRequest = 10;

    private static readonly string[] AllLookupKeys =
    {
        GrowthMonthly, GrowthYearly, ProfessionalMonthly, ProfessionalYearly,
        SetupFee, ScreenMonthly, ScreenYearly, ExtraScreenMonthly, ExtraScreenYearly,
        GrowthMonthlyT2, GrowthYearlyT2, ProfessionalMonthlyT2, ProfessionalYearlyT2, SetupFeeT2,
    };

    // Cache de precios por proceso (10 min): el resumen del plan se pide en cada carga del
    // dashboard y los precios casi nunca cambian. Se invalida solo si cambia la llave (test→live).
    private static readonly SemaphoreSlim PriceLock = new(1, 1);
    private static Dictionary<string, Price>? _prices;
    private static DateTime _pricesAt;
    private static string? _pricesKey;

    private readonly AppDbContext _db;
    private readonly IPlanLimitService _planLimit;

    private readonly IServiceProvider _services;

    public StripeBillingService(AppDbContext db, IPlanLimitService planLimit, IServiceProvider services)
    {
        _db = db;
        _planLimit = planLimit;
        _services = services;
    }

    /// <summary>
    /// Compras de obras con reparto al momento: el Checkout vive en la cuenta de la plataforma, así que sus avisos
    /// (pago y reembolso) llegan a este webhook y no al de Connect. Se resuelve al usarse para no acoplar servicios.
    /// </summary>
    private async Task RouteWorkPurchaseAsync(Event stripeEvent)
    {
        var sales = (IWorkSalesService?)_services.GetService(typeof(IWorkSalesService));
        if (sales is null) return;
        if ((stripeEvent.Type == "checkout.session.completed" || stripeEvent.Type == "checkout.session.async_payment_succeeded")
            && stripeEvent.Data.Object is Session s && s.PaymentStatus == "paid"
            && s.Metadata?.GetValueOrDefault("maalca_kind") == "work_purchase")
        {
            await sales.ConfirmFromWebhookAsync(s.Id, s.PaymentIntentId, s.CustomerDetails?.Name, s.CustomerDetails?.Email);
        }
        if (stripeEvent.Type == "charge.refunded" && stripeEvent.Data.Object is Charge c && c.Refunded && !string.IsNullOrEmpty(c.PaymentIntentId))
            await sales.RefundFromWebhookAsync(c.PaymentIntentId);
    }

    private static string UseApiKey()
    {
        var key = Environment.GetEnvironmentVariable("STRIPE_SECRET_KEY") ?? "";
        StripeConfiguration.ApiKey = key;
        return key;
    }

    public static string PublicPlanName(Plan plan) => plan switch
    {
        Plan.Entrepreneur => "Growth",
        Plan.Enterprise => "Professional",
        _ => "Starter",
    };

    private static Plan ParsePlan(string? plan) =>
        plan?.Trim().ToLowerInvariant() is "enterprise" or "professional" ? Plan.Enterprise : Plan.Entrepreneur;

    private static string ParseInterval(string? interval) =>
        interval?.Trim().ToLowerInvariant() is "year" or "yearly" or "annual" or "anual" ? "year" : "month";

    private static string PlanKey(Plan plan, string interval) => (plan, interval) switch
    {
        (Plan.Enterprise, "year") => ProfessionalYearly,
        (Plan.Enterprise, _) => ProfessionalMonthly,
        (_, "year") => GrowthYearly,
        _ => GrowthMonthly,
    };

    private static string ScreenKey(string interval) => interval == "year" ? ScreenYearly : ScreenMonthly;

    private static Plan? PlanFromLookupKey(string? key) => key switch
    {
        GrowthMonthly or GrowthYearly or GrowthMonthlyT2 or GrowthYearlyT2 => Plan.Entrepreneur,
        ProfessionalMonthly or ProfessionalYearly or ProfessionalMonthlyT2 or ProfessionalYearlyT2 => Plan.Enterprise,
        _ => null,
    };

    private static bool IsScreenKey(string? key) => key is ScreenMonthly or ScreenYearly or ExtraScreenMonthly or ExtraScreenYearly;
    private static bool IsLegacyScreenKey(string? key) => key is ExtraScreenMonthly or ExtraScreenYearly;

    /// <summary>"none" / "screens" = suscripción solo de pantallas (sin plan; el negocio sigue en Starter).</summary>
    private static bool IsScreensOnlyRequest(string? plan) =>
        plan?.Trim().ToLowerInvariant() is "none" or "screens" or "screensonly";

    /// <summary>Precio plano → Amount = UnitAmount. Escalonado → Amount = primer tramo y Tiers con
    /// todos (sin esto el panel mostraría $0 para la pantalla extra).</summary>
    private static BillingPriceDto ToPriceDto(Price p)
    {
        if (p.BillingScheme == "tiered" && p.Tiers is { Count: > 0 })
        {
            var tiers = p.Tiers
                .Select(t => new BillingPriceTierDto(t.UpTo, (t.UnitAmount ?? 0) / 100m))
                .ToList();
            return new BillingPriceDto(p.LookupKey, tiers[0].Amount, p.Recurring?.Interval, tiers);
        }
        return new BillingPriceDto(p.LookupKey, (p.UnitAmount ?? 0) / 100m, p.Recurring?.Interval);
    }

    private static async Task<IReadOnlyDictionary<string, Price>> GetPricesAsync()
    {
        var apiKey = UseApiKey();
        if (_prices is not null && _pricesKey == apiKey && DateTime.UtcNow - _pricesAt < TimeSpan.FromMinutes(10))
            return _prices;

        await PriceLock.WaitAsync();
        try
        {
            if (_prices is not null && _pricesKey == apiKey && DateTime.UtcNow - _pricesAt < TimeSpan.FromMinutes(10))
                return _prices;

            // Stripe acepta como máximo 10 lookup_keys por consulta ("Array lookup_keys exceeded
            // maximum 10 allowed elements"): se piden en lotes para que agregar precios no rompa el cobro.
            var service = new PriceService();
            var data = new List<Price>();
            foreach (var batch in AllLookupKeys.Chunk(StripeLookupKeysPerRequest))
            {
                var list = await service.ListAsync(new PriceListOptions
                {
                    LookupKeys = batch.ToList(),
                    Active = true,
                    Limit = 100,
                    // Los precios escalonados (pantallas) no traen UnitAmount: los montos viven
                    // en Tiers, que Stripe solo devuelve si se piden expandidos.
                    Expand = new List<string> { "data.tiers" },
                });
                data.AddRange(list.Data);
            }
            var found = data.Where(p => !string.IsNullOrEmpty(p.LookupKey))
                .GroupBy(p => p.LookupKey).ToDictionary(g => g.Key, g => g.First());
            // Una lista vacía no se cachea: si los precios se crean después, se ven al instante.
            if (found.Count == 0) return found;
            _prices = found;
            _pricesAt = DateTime.UtcNow;
            _pricesKey = apiKey;
            return _prices;
        }
        finally
        {
            PriceLock.Release();
        }
    }

    // ── MRR (/ops) ──
    private static readonly SemaphoreSlim MrrLock = new(1, 1);
    private static StripeMrrDto? _mrr;
    private static DateTime _mrrAt;
    private static string? _mrrKey;

    public async Task<StripeMrrDto?> GetSubscriptionsMrrAsync(IReadOnlyCollection<string> subscriptionIds)
    {
        var apiKey = UseApiKey();
        if (string.IsNullOrEmpty(apiKey)) return null;
        var ids = subscriptionIds.Where(i => !string.IsNullOrWhiteSpace(i)).ToHashSet();
        if (ids.Count == 0) return new StripeMrrDto(0m, 0, 0);

        // Cache de 10 min por llave + conjunto de suscripciones (si alguien se suscribe, el conjunto cambia y se recalcula).
        var cacheKey = apiKey + "|" + string.Join(",", ids.OrderBy(i => i, StringComparer.Ordinal));
        if (_mrr is not null && _mrrKey == cacheKey && DateTime.UtcNow - _mrrAt < TimeSpan.FromMinutes(10)) return _mrr;

        await MrrLock.WaitAsync();
        try
        {
            if (_mrr is not null && _mrrKey == cacheKey && DateTime.UtcNow - _mrrAt < TimeSpan.FromMinutes(10)) return _mrr;

            // Los precios escalonados (pantallas) no traen monto en el renglón: sus tramos salen del cache de precios
            // por lookup_key o, si es un precio viejo sin lookup_key, se piden una vez con los tramos expandidos.
            var known = (await GetPricesAsync()).Values.GroupBy(p => p.Id).ToDictionary(g => g.Key, g => g.First());
            var priceService = new PriceService();
            var subscriptionService = new SubscriptionService();

            decimal totalCents = 0m;
            int subscriptions = 0, skipped = 0;
            foreach (var status in new[] { "active", "past_due" })
            {
                await foreach (var sub in subscriptionService.ListAutoPagingAsync(new SubscriptionListOptions { Status = status, Limit = 100 }))
                {
                    if (!ids.Contains(sub.Id)) continue;
                    subscriptions++;
                    foreach (var item in sub.Items?.Data ?? new List<SubscriptionItem>())
                    {
                        var price = item.Price;
                        if (price?.Recurring is null) continue; // un cargo único no es recurrente
                        if (!string.Equals(price.Currency, "usd", StringComparison.OrdinalIgnoreCase)) { skipped++; continue; }

                        var quantity = Math.Max(1L, item.Quantity);
                        decimal? periodCents;
                        if (string.Equals(price.BillingScheme, "tiered", StringComparison.OrdinalIgnoreCase))
                        {
                            if (!known.TryGetValue(price.Id, out var full) || full.Tiers is null || full.Tiers.Count == 0)
                            {
                                full = await priceService.GetAsync(price.Id, new PriceGetOptions { Expand = new List<string> { "tiers" } });
                                known[price.Id] = full;
                            }
                            periodCents = TieredCents(full, quantity);
                        }
                        else
                        {
                            periodCents = price.UnitAmountDecimal * quantity;
                        }

                        var months = PeriodMonths(price.Recurring.Interval, price.Recurring.IntervalCount);
                        if (periodCents is null || months <= 0m) { skipped++; continue; }
                        totalCents += periodCents.Value / months;
                    }
                }
            }

            _mrr = new StripeMrrDto(Math.Round(totalCents / 100m, 2), subscriptions, skipped);
            _mrrAt = DateTime.UtcNow;
            _mrrKey = cacheKey;
            return _mrr;
        }
        catch (Exception)
        {
            // Falla abierta: /ops muestra un estimado en vez de romperse.
            return null;
        }
        finally
        {
            MrrLock.Release();
        }
    }

    private static decimal PeriodMonths(string? interval, long count)
    {
        var n = Math.Max(1L, count);
        return interval switch
        {
            "day" => n / 30.4375m,
            "week" => n * 7m / 30.4375m,
            "month" => n,
            "year" => n * 12m,
            _ => 0m,
        };
    }

    /// <summary>Monto del periodo de un precio escalonado (graduated o volume), en centavos.</summary>
    private static decimal? TieredCents(Price price, long quantity)
    {
        var tiers = price.Tiers;
        if (tiers is null || tiers.Count == 0) return null;

        if (string.Equals(price.TiersMode, "volume", StringComparison.OrdinalIgnoreCase))
        {
            var t = tiers.FirstOrDefault(x => x.UpTo is null || quantity <= x.UpTo) ?? tiers[^1];
            return (t.UnitAmountDecimal ?? 0m) * quantity + (t.FlatAmountDecimal ?? 0m);
        }

        decimal sum = 0m;
        long previous = 0;
        foreach (var t in tiers)
        {
            var upTo = t.UpTo ?? long.MaxValue;
            var inTier = Math.Min(quantity, upTo) - previous;
            if (inTier <= 0) break;
            sum += (t.UnitAmountDecimal ?? 0m) * inTier + (t.FlatAmountDecimal ?? 0m);
            previous = upTo;
            if (quantity <= upTo) break;
        }
        return sum;
    }

    /// <summary>Nivel de precio del país del negocio (sin fila = 1).</summary>
    private async Task<int> TierOfAsync(string? country)
    {
        if (string.IsNullOrWhiteSpace(country)) return 1;
        var c = country.Trim().ToUpperInvariant();
        var tier = await _db.CountryTiers.AsNoTracking().Where(x => x.Country == c).Select(x => x.Tier).FirstOrDefaultAsync();
        return tier > 0 ? tier : 1;
    }

    /// <summary>Precio del nivel si existe en Stripe (clave + "_t2"); si no, el precio normal.</summary>
    private static async Task<Price> RequireTierPriceAsync(string lookupKey, int tier)
    {
        if (tier > 1)
        {
            var prices = await GetPricesAsync();
            if (prices.TryGetValue(lookupKey + T2Suffix, out var tiered)) return tiered;
            Console.Error.WriteLine($"[billing] Falta el precio \"{lookupKey}{T2Suffix}\" en Stripe: se cobra el precio normal.");
        }
        return await RequirePriceAsync(lookupKey);
    }

    private static async Task<Price> RequirePriceAsync(string lookupKey)
    {
        var prices = await GetPricesAsync();
        return prices.TryGetValue(lookupKey, out var price)
            ? price
            : throw new KeyNotFoundException($"El cobro de este plan todavía no está configurado en la plataforma (falta el precio \"{lookupKey}\" en Stripe).");
    }

    // Plan o solo pantallas: cualquier suscripción viva cuenta (una de solo pantallas deja Plan = Free).
    private static bool HasLiveSubscription(Affiliate a) =>
        !string.IsNullOrEmpty(a.StripeSubscriptionId)
        && a.PlanStatus is PlanStatus.Active or PlanStatus.PastDue;

    // ─────────────────────────────── Checkout ───────────────────────────────

    public async Task<CheckoutSessionResponseDto> CreateCheckoutSessionAsync(Guid affiliateId, CreateCheckoutSessionRequest request)
    {
        var affiliate = await _db.Affiliates.FindAsync(affiliateId)
            ?? throw new KeyNotFoundException("Affiliate not found");

        // Un segundo Checkout crearía una SEGUNDA suscripción (doble cobro). Cambiar de plan,
        // de intervalo o cancelar va por el Billing Portal.
        if (HasLiveSubscription(affiliate))
            throw new InvalidOperationException(AlreadySubscribedMessage);

        var screensOnly = IsScreensOnlyRequest(request.Plan);
        // Exonerado: su plan no se cobra. Solo puede comprar pantallas extra (la 1.ª ya va incluida).
        if (affiliate.IsBillingExempt && !screensOnly)
            throw new InvalidOperationException("Este negocio está exonerado: su plan no se cobra. Solo puede contratar pantallas adicionales.");
        var plan = ParsePlan(request.Plan);
        var interval = ParseInterval(request.Interval);
        var extras = Math.Clamp(request.ExtraScreens, 0, MaxExtraScreens);
        if (screensOnly && extras < 1)
            throw new ArgumentException("Elige al menos 1 pantalla.");
        // Sin setup al comprar solo pantallas o en modo "Solo pantallas": el Kit de pantalla cubre ese trabajo.
        var chargeSetup = !screensOnly && affiliate.SetupFeePaidAt is null && !affiliate.ScreensOnly && !affiliate.IsBillingExempt;
        var priceTier = await TierOfAsync(affiliate.Country);

        var lineItems = new List<SessionLineItemOptions>();
        if (!screensOnly)
            lineItems.Add(new() { Price = (await RequireTierPriceAsync(PlanKey(plan, interval), priceTier)).Id, Quantity = 1 });
        if (extras > 0)
            lineItems.Add(new() { Price = (await RequirePriceAsync(ScreenKey(interval))).Id, Quantity = extras });
        // Precio one_time dentro de un Checkout de suscripción: Stripe lo agrega solo a la
        // primera factura.
        if (chargeSetup)
            lineItems.Add(new() { Price = (await RequireTierPriceAsync(SetupFee, priceTier)).Id, Quantity = 1 });

        var planMeta = screensOnly ? ScreensOnlyPlan : plan.ToString();
        var metadata = new Dictionary<string, string>
        {
            ["plan"] = planMeta,
            ["interval"] = interval,
            ["affiliateId"] = affiliateId.ToString(),
            ["setup"] = chargeSetup ? "1" : "0",
        };

        var options = new SessionCreateOptions
        {
            Mode = "subscription",
            LineItems = lineItems,
            SuccessUrl = request.SuccessUrl,
            CancelUrl = request.CancelUrl,
            ClientReferenceId = affiliateId.ToString(),
            AllowPromotionCodes = true,
            Metadata = metadata,
            SubscriptionData = new SessionSubscriptionDataOptions
            {
                // affiliateId en la suscripción: los eventos customer.subscription.* pueden llegar
                // ANTES que checkout.session.completed, cuando todavía no conocemos el customer.
                Metadata = new Dictionary<string, string>
                {
                    ["plan"] = planMeta,
                    ["affiliateId"] = affiliateId.ToString(),
                },
            },
        };

        if (!string.IsNullOrEmpty(affiliate.StripeCustomerId))
            options.Customer = affiliate.StripeCustomerId;
        else if (!string.IsNullOrEmpty(affiliate.ContactEmail))
            options.CustomerEmail = affiliate.ContactEmail;

        var session = await new SessionService().CreateAsync(options);
        return new CheckoutSessionResponseDto(session.Url);
    }

    public async Task<PortalSessionResponseDto> CreatePortalSessionAsync(Guid affiliateId, string returnUrl)
    {
        var affiliate = await _db.Affiliates.FindAsync(affiliateId)
            ?? throw new KeyNotFoundException("Affiliate not found");

        if (string.IsNullOrEmpty(affiliate.StripeCustomerId))
            throw new KeyNotFoundException("Este negocio todavía no tiene una suscripción con Stripe.");

        UseApiKey();
        var session = await new Stripe.BillingPortal.SessionService().CreateAsync(
            new Stripe.BillingPortal.SessionCreateOptions
            {
                Customer = affiliate.StripeCustomerId,
                ReturnUrl = returnUrl,
                Configuration = await EnsurePortalConfigurationAsync(),
            });

        return new PortalSessionResponseDto(session.Url);
    }

    /// <summary>
    /// El Billing Portal falla si la cuenta (en ese modo) nunca guardó su configuración en el
    /// Dashboard. Si no hay default, se usa (o se crea una vez) una configuración propia
    /// marcada metadata maalca=1: actualizar tarjeta, datos de facturación, historial de facturas y
    /// cancelar al final del período. Así test y live funcionan sin pasos manuales.
    /// Devuelve null cuando ya existe un default (Stripe lo usa solo).
    /// </summary>
    private static async Task<string?> EnsurePortalConfigurationAsync()
    {
        var service = new Stripe.BillingPortal.ConfigurationService();
        var list = await service.ListAsync(new Stripe.BillingPortal.ConfigurationListOptions { Active = true, Limit = 20 });
        if (list.Data.Any(c => c.IsDefault)) return null;

        var ours = list.Data.FirstOrDefault(c => c.Metadata is not null
            && c.Metadata.TryGetValue("maalca", out var tag) && tag == "1");
        if (ours is not null) return ours.Id;

        var created = await service.CreateAsync(new Stripe.BillingPortal.ConfigurationCreateOptions
        {
            BusinessProfile = new Stripe.BillingPortal.ConfigurationBusinessProfileOptions { Headline = "MaalCa" },
            Features = new Stripe.BillingPortal.ConfigurationFeaturesOptions
            {
                InvoiceHistory = new Stripe.BillingPortal.ConfigurationFeaturesInvoiceHistoryOptions { Enabled = true },
                PaymentMethodUpdate = new Stripe.BillingPortal.ConfigurationFeaturesPaymentMethodUpdateOptions { Enabled = true },
                CustomerUpdate = new Stripe.BillingPortal.ConfigurationFeaturesCustomerUpdateOptions
                {
                    Enabled = true,
                    AllowedUpdates = new List<string> { "email", "address", "name" },
                },
                SubscriptionCancel = new Stripe.BillingPortal.ConfigurationFeaturesSubscriptionCancelOptions
                {
                    Enabled = true,
                    Mode = "at_period_end",
                },
            },
            Metadata = new Dictionary<string, string> { ["maalca"] = "1" },
        });
        return created.Id;
    }

    // ─────────────────────────────── Resumen y pantallas extra ───────────────────────────────

    public async Task<BillingSummaryDto> GetSummaryAsync(Guid affiliateId)
    {
        var affiliate = await _db.Affiliates.FindAsync(affiliateId)
            ?? throw new KeyNotFoundException("Affiliate not found");
        return await BuildSummaryAsync(affiliate);
    }

    private async Task<BillingSummaryDto> BuildSummaryAsync(Affiliate affiliate)
    {
        var used = Maalca.Application.Common.ModuleAccess.CountScreensInUse(affiliate,
            await _db.Screens.CountAsync(s => s.AffiliateId == affiliate.Id));

        IReadOnlyList<BillingPriceDto> prices;
        try
        {
            var all = await GetPricesAsync();
            var byKey = all.Where(kv => !kv.Key.EndsWith(T2Suffix))
                .ToDictionary(kv => kv.Key, kv => ToPriceDto(kv.Value));
            // Un negocio de Nivel 2 ve (y paga) los precios _t2 bajo el nombre normal del plan.
            if (await TierOfAsync(affiliate.Country) > 1)
                foreach (var kv in all.Where(k => k.Key.EndsWith(T2Suffix)))
                {
                    var baseKey = kv.Key[..^T2Suffix.Length];
                    byKey[baseKey] = ToPriceDto(kv.Value) with { LookupKey = baseKey };
                }
            prices = byKey.Values.OrderBy(p => p.LookupKey).ToList();
        }
        catch (StripeException)
        {
            prices = Array.Empty<BillingPriceDto>(); // sin Stripe el dashboard igual muestra el plan
        }

        return new BillingSummaryDto(
            Plan: affiliate.Plan.ToString(),
            PlanName: PublicPlanName(affiliate.Plan),
            PlanStatus: affiliate.PlanStatus.ToString(),
            Interval: affiliate.BillingInterval,
            HasSubscription: HasLiveSubscription(affiliate),
            IncludedScreens: Maalca.Application.Common.ModuleAccess.GetIncludedScreens(affiliate),
            ExtraScreens: affiliate.ExtraScreens,
            ScreenAllowance: _planLimit.GetScreenAllowance(affiliate),
            ScreensUsed: used,
            SetupFeeDue: affiliate.SetupFeePaidAt is null && !affiliate.ScreensOnly && !affiliate.IsBillingExempt,
            Prices: prices,
            ExemptReason: affiliate.BillingExemptReason?.ToString());
    }

    public async Task<BillingSummaryDto> UpdateExtraScreensAsync(Guid affiliateId, int extraScreens)
    {
        var affiliate = await _db.Affiliates.FindAsync(affiliateId)
            ?? throw new KeyNotFoundException("Affiliate not found");
        if (!HasLiveSubscription(affiliate))
            throw new InvalidOperationException(NoSubscriptionMessage);

        var qty = Math.Clamp(extraScreens, 0, MaxExtraScreens);
        var used = Maalca.Application.Common.ModuleAccess.CountScreensInUse(affiliate,
            await _db.Screens.CountAsync(s => s.AffiliateId == affiliateId));
        var included = Maalca.Application.Common.ModuleAccess.GetIncludedScreens(affiliate);
        if (used > included + qty)
            throw new ArgumentException($"Usas {used} pantallas: borra {used - included - qty} antes de bajar a {qty}.");

        UseApiKey();
        var subscription = await new SubscriptionService().GetAsync(affiliate.StripeSubscriptionId);
        var items = subscription.Items?.Data ?? new List<SubscriptionItem>();
        var planItem = items.FirstOrDefault(i => PlanFromLookupKey(i.Price?.LookupKey) is not null);
        var extraItem = items.FirstOrDefault(i => IsScreenKey(i.Price?.LookupKey));
        var interval = planItem?.Price?.Recurring?.Interval
            ?? extraItem?.Price?.Recurring?.Interval ?? affiliate.BillingInterval ?? "month";

        // always_invoice: el prorrateo se cobra ya — la pantalla nueva queda pagada al crearla.
        const string proration = "always_invoice";
        var itemService = new SubscriptionItemService();

        // Suscripción solo de pantallas que baja a 0: Stripe no deja una suscripción sin items,
        // así que se cancela (el webhook customer.subscription.deleted deja todo en Starter).
        if (planItem is null && qty == 0)
        {
            await new SubscriptionService().CancelAsync(subscription.Id, new SubscriptionCancelOptions { Prorate = true });
            affiliate.ExtraScreens = 0;
            await _db.SaveChangesAsync();
            return await BuildSummaryAsync(affiliate);
        }

        // Item con el precio viejo de "pantalla extra": se pasa al precio nuevo por pantalla.
        if (extraItem is not null && IsLegacyScreenKey(extraItem.Price?.LookupKey) && qty > 0)
        {
            await itemService.CreateAsync(new SubscriptionItemCreateOptions
            {
                Subscription = subscription.Id,
                Price = (await RequirePriceAsync(ScreenKey(interval))).Id,
                Quantity = qty,
                ProrationBehavior = proration,
            });
            await itemService.DeleteAsync(extraItem.Id, new SubscriptionItemDeleteOptions { ProrationBehavior = proration });
        }
        else if (extraItem is null && qty > 0)
        {
            await itemService.CreateAsync(new SubscriptionItemCreateOptions
            {
                Subscription = subscription.Id,
                Price = (await RequirePriceAsync(ScreenKey(interval))).Id,
                Quantity = qty,
                ProrationBehavior = proration,
            });
        }
        else if (extraItem is not null && qty == 0)
        {
            await itemService.DeleteAsync(extraItem.Id, new SubscriptionItemDeleteOptions { ProrationBehavior = proration });
        }
        else if (extraItem is not null && extraItem.Quantity != qty)
        {
            await itemService.UpdateAsync(extraItem.Id, new SubscriptionItemUpdateOptions
            {
                Quantity = qty,
                ProrationBehavior = proration,
            });
        }

        // El webhook customer.subscription.updated confirmará lo mismo; actualizar ya evita que el
        // dashboard muestre el límite viejo mientras llega.
        affiliate.ExtraScreens = qty;
        await _db.SaveChangesAsync();
        return await BuildSummaryAsync(affiliate);
    }

    // ─────────────────────────────── Webhook ───────────────────────────────

    public async Task HandleWebhookEventAsync(string json, string signatureHeader)
    {
        var webhookSecret = Environment.GetEnvironmentVariable("STRIPE_WEBHOOK_SECRET") ?? "";
        var stripeEvent = EventUtility.ConstructEvent(json, signatureHeader, webhookSecret);

        // Idempotencia: Stripe reintenta y puede entregar el mismo evento más de una vez.
        if (await _db.StripeProcessedEvents.AnyAsync(e => e.EventId == stripeEvent.Id))
            return;

        await RouteWorkPurchaseAsync(stripeEvent);

        switch (stripeEvent.Type)
        {
            case "checkout.session.completed":
                await HandleCheckoutSessionCompletedAsync(stripeEvent);
                break;

            case "customer.subscription.created":
            case "customer.subscription.updated":
                if (stripeEvent.Data.Object is Subscription sub)
                    await SyncSubscriptionAsync(sub);
                break;

            case "customer.subscription.deleted":
                await HandleSubscriptionDeletedAsync(stripeEvent);
                break;

            case "invoice.payment_failed":
                await HandleInvoiceAsync(stripeEvent, paid: false);
                break;

            case "invoice.paid":
                await HandleInvoiceAsync(stripeEvent, paid: true);
                break;
        }

        _db.StripeProcessedEvents.Add(new StripeProcessedEvent
        {
            EventId = stripeEvent.Id,
            ProcessedAt = DateTime.UtcNow
        });
        await _db.SaveChangesAsync();
    }

    private async Task<Affiliate?> FindAffiliateAsync(IDictionary<string, string>? metadata, string? customerId, string? subscriptionId)
    {
        if (metadata is not null && metadata.TryGetValue("affiliateId", out var raw) && Guid.TryParse(raw, out var id))
        {
            var byId = await _db.Affiliates.FindAsync(id);
            if (byId is not null) return byId;
        }
        if (!string.IsNullOrEmpty(subscriptionId))
        {
            var bySub = await _db.Affiliates.FirstOrDefaultAsync(a => a.StripeSubscriptionId == subscriptionId);
            if (bySub is not null) return bySub;
        }
        if (!string.IsNullOrEmpty(customerId))
            return await _db.Affiliates.FirstOrDefaultAsync(a => a.StripeCustomerId == customerId);
        return null;
    }

    private async Task HandleCheckoutSessionCompletedAsync(Event stripeEvent)
    {
        if (stripeEvent.Data.Object is not Session session || session.Mode != "subscription") return;
        if (!Guid.TryParse(session.ClientReferenceId, out var affiliateId)) return;

        var affiliate = await _db.Affiliates.FindAsync(affiliateId);
        if (affiliate is null) return;

        var meta = session.Metadata ?? new Dictionary<string, string>();
        // Solo pantallas: el negocio sigue en Starter; las pantallas las cuenta el webhook de la suscripción.
        if (meta.GetValueOrDefault("plan") != ScreensOnlyPlan)
            affiliate.Plan = ParsePlan(meta.GetValueOrDefault("plan"));
        affiliate.BillingInterval = ParseInterval(meta.GetValueOrDefault("interval"));
        affiliate.PlanStatus = PlanStatus.Active;
        affiliate.PlanStartedAt ??= DateTime.UtcNow;
        if (meta.GetValueOrDefault("setup") == "1" && session.PaymentStatus == "paid")
            affiliate.SetupFeePaidAt ??= DateTime.UtcNow;
        if (!string.IsNullOrEmpty(session.SubscriptionId))
            affiliate.StripeSubscriptionId = session.SubscriptionId;
        if (!string.IsNullOrEmpty(session.CustomerId))
            affiliate.StripeCustomerId = session.CustomerId;
    }

    private async Task SyncSubscriptionAsync(Subscription subscription)
    {
        var affiliate = await FindAffiliateAsync(subscription.Metadata, subscription.CustomerId, subscription.Id);
        if (affiliate is null) return;

        // Un evento tardío de una suscripción vieja (ya reemplazada) no debe pisar la actual.
        if (!string.IsNullOrEmpty(affiliate.StripeSubscriptionId) && affiliate.StripeSubscriptionId != subscription.Id
            && subscription.Status is "canceled" or "incomplete_expired")
            return;

        affiliate.StripeSubscriptionId = subscription.Id;
        if (string.IsNullOrEmpty(affiliate.StripeCustomerId))
            affiliate.StripeCustomerId = subscription.CustomerId;

        var extras = 0;
        var hasPlanItem = false;
        foreach (var item in subscription.Items?.Data ?? new List<SubscriptionItem>())
        {
            var key = item.Price?.LookupKey;
            if (PlanFromLookupKey(key) is { } plan)
            {
                hasPlanItem = true;
                affiliate.Plan = plan;
                affiliate.BillingInterval = item.Price?.Recurring?.Interval ?? affiliate.BillingInterval;
            }
            else if (IsScreenKey(key))
            {
                extras += (int)item.Quantity;
                affiliate.BillingInterval ??= item.Price?.Recurring?.Interval;
            }
        }
        // Exonerado (ver BillingExemptReason): su suscripción es solo de pantallas extra y su plan no sale de
        // Stripe, así que el plan y su estado no se tocan; solo las pantallas siguen a la suscripción.
        if (affiliate.IsBillingExempt && !hasPlanItem)
        {
            affiliate.ExtraScreens = subscription.Status is "canceled" or "unpaid" or "incomplete_expired" ? 0 : extras;
            return;
        }

        // Suscripción solo de pantallas: sin item de plan el negocio queda en Starter.
        if (!hasPlanItem && extras > 0)
            affiliate.Plan = Plan.Free;
        affiliate.ExtraScreens = extras;

        affiliate.PlanStatus = subscription.Status switch
        {
            "active" or "trialing" => PlanStatus.Active,
            "past_due" => PlanStatus.PastDue,
            "canceled" or "unpaid" or "incomplete_expired" => PlanStatus.Canceled,
            _ => affiliate.PlanStatus // "incomplete": esperando el primer pago, no cambia nada todavía
        };
        if (affiliate.PlanStatus == PlanStatus.Active)
            affiliate.PlanStartedAt ??= DateTime.UtcNow;
    }

    private async Task HandleSubscriptionDeletedAsync(Event stripeEvent)
    {
        if (stripeEvent.Data.Object is not Subscription subscription) return;

        var affiliate = await FindAffiliateAsync(subscription.Metadata, subscription.CustomerId, subscription.Id);
        if (affiliate is null) return;
        if (!string.IsNullOrEmpty(affiliate.StripeSubscriptionId) && affiliate.StripeSubscriptionId != subscription.Id)
            return; // se canceló una vieja; la actual sigue

        // Exonerado: se canceló su suscripción de pantallas extra, no su plan (que no se cobra).
        if (affiliate.IsBillingExempt)
        {
            affiliate.ExtraScreens = 0;
            affiliate.BillingInterval = null;
            affiliate.StripeSubscriptionId = null;
            return;
        }

        affiliate.Plan = Plan.Free;
        affiliate.PlanStatus = PlanStatus.Canceled;
        affiliate.ExtraScreens = 0;
        affiliate.BillingInterval = null;
        affiliate.StripeSubscriptionId = null; // permite volver a suscribirse por Checkout
    }

    /// <summary>
    /// invoice.payment_failed → PastDue (el dashboard muestra el aviso para actualizar la tarjeta;
    /// Stripe sigue reintentando). invoice.paid → vuelve a Active si estaba PastDue.
    /// </summary>
    private async Task HandleInvoiceAsync(Event stripeEvent, bool paid)
    {
        if (stripeEvent.Data.Object is not StripeInvoice invoice || string.IsNullOrEmpty(invoice.CustomerId)) return;

        var affiliate = await _db.Affiliates.FirstOrDefaultAsync(a => a.StripeCustomerId == invoice.CustomerId);
        // Sin suscripción no hay nada que marcar (una de solo pantallas deja Plan = Free y sí cuenta).
        if (affiliate is null || string.IsNullOrEmpty(affiliate.StripeSubscriptionId)) return;

        if (!paid && affiliate.PlanStatus == PlanStatus.Active)
            affiliate.PlanStatus = PlanStatus.PastDue;
        else if (paid && affiliate.PlanStatus == PlanStatus.PastDue)
            affiliate.PlanStatus = PlanStatus.Active;
    }
}
