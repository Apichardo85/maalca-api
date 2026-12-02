using System.Net.Mail;
using System.Text.Json.Nodes;
using Maalca.Application.Common.DTOs;
using Maalca.Application.Common.Interfaces;
using Maalca.Domain.Entities;
using Maalca.Domain.Enums;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Stripe;
using Stripe.Checkout;

namespace Maalca.Application.Creator;

/// <summary>
/// Venta impresa directa con Lulu (ver IPrintSalesService). Dinero: el lector paga libros + envío a quien vende
/// (cargo directo en su Connect); la comisión del cargo (application_fee) es exactamente lo que Lulu le cobra a
/// MaalCa por ese trabajo (impresión + envío + impuestos), así MaalCa queda en cero y quien vende se queda con
/// precio − costo de impresión. Archivos: PDF en el almacenamiento privado; Lulu los baja con enlaces firmados.
/// </summary>
public class PrintSalesService : IPrintSalesService
{
    private static readonly HashSet<string> Trims = new() { "0500X0800", "0525X0800", "0550X0850", "0600X0900" };
    private static readonly string[] LevelOrder = { "MAIL", "PRIORITY_MAIL", "GROUND_HD", "GROUND", "EXPEDITED", "EXPRESS" };
    private static readonly HashSet<string> FinalStatuses = new() { "SHIPPED", "REJECTED", "CANCELED" };
    private static readonly BusinessType[] AuthorTypes = { BusinessType.Creator, BusinessType.Publisher };
    private const int SignSeconds = 7 * 24 * 3600;

    private readonly AppDbContext _db;
    private readonly LuluClient _lulu;
    private readonly IReaderMailer _mailer;
    private readonly SignedIdTokens _tokens;
    private readonly ILogger<PrintSalesService> _logger;

    private readonly IWorkSplitService _split;

    public PrintSalesService(AppDbContext db, LuluClient lulu, IReaderMailer mailer, SignedIdTokens tokens, IWorkSplitService split, ILogger<PrintSalesService> logger)
    {
        _split = split;
        _db = db;
        _lulu = lulu;
        _mailer = mailer;
        _tokens = tokens;
        _logger = logger;
    }

    private static string? ApiKey() => Environment.GetEnvironmentVariable("STRIPE_SECRET_KEY");

    // ── Panel ──────────────────────────────────────────────────────────────────

    public async Task<PrintEditionDto?> GetEditionAsync(Guid affiliateId, Guid workId, CancellationToken ct = default)
    {
        var work = await _db.Works.AsNoTracking().FirstOrDefaultAsync(w => w.Id == workId && (w.AffiliateId == affiliateId || w.ImprintId == affiliateId), ct);
        if (work is null) return null;
        var edition = await _db.WorkPrintEditions.FirstOrDefaultAsync(e => e.WorkId == workId, ct);
        if (edition is not null) await RefreshValidationAsync(edition, ct);
        return await ToDtoAsync(work, edition, affiliateId, ct);
    }

    public async Task<PrintEditionDto?> UpdateEditionAsync(Guid affiliateId, Guid workId, UpdatePrintEditionRequest r, CancellationToken ct = default)
    {
        var work = await _db.Works.FirstOrDefaultAsync(w => w.Id == workId && (w.AffiliateId == affiliateId || w.ImprintId == affiliateId), ct);
        if (work is null) return null;
        if ((work.ImprintId ?? work.AffiliateId) != affiliateId)
            throw new InvalidOperationException("Esta obra sale con un sello: la edición impresa la vende el sello.");
        if (work.IsDemo) throw new ArgumentException("Una obra de ejemplo no se vende.");

        var e = await _db.WorkPrintEditions.FirstOrDefaultAsync(x => x.WorkId == workId, ct);
        if (e is null)
        {
            e = new WorkPrintEdition { WorkId = workId };
            _db.WorkPrintEditions.Add(e);
        }

        var trim = string.IsNullOrWhiteSpace(r.Trim) ? e.Trim : r.Trim.Trim().ToUpperInvariant();
        if (!Trims.Contains(trim)) throw new ArgumentException("Tamaño de libro no válido.");
        var paper = r.Paper is "white" or "cream" ? r.Paper : e.Paper;
        var finish = r.Finish is "matte" or "gloss" ? r.Finish : e.Finish;
        var packageChanged = trim != e.Trim || paper != e.Paper || finish != e.Finish;
        e.Trim = trim;
        e.Paper = paper;
        e.Finish = finish;

        var prefix = FilePrefix(affiliateId, workId);
        if (!string.IsNullOrWhiteSpace(r.InteriorPath) && r.InteriorPath != e.InteriorPath)
        {
            if (!r.InteriorPath.StartsWith(prefix, StringComparison.Ordinal)) throw new ArgumentException("Archivo del interior no válido.");
            e.InteriorPath = r.InteriorPath;
            e.InteriorValidationId = null; e.InteriorStatus = null; e.PageCount = null;
            e.CoverValidationId = null; e.CoverStatus = null;
        }
        if (!string.IsNullOrWhiteSpace(r.CoverPath) && r.CoverPath != e.CoverPath)
        {
            if (!r.CoverPath.StartsWith(prefix, StringComparison.Ordinal)) throw new ArgumentException("Archivo de la portada no válido.");
            e.CoverPath = r.CoverPath;
            e.CoverValidationId = null; e.CoverStatus = null;
        }
        if (packageChanged)
        {
            // Otro paquete: Lulu vuelve a revisar el interior (tamaño) y la portada (lomo).
            e.InteriorValidationId = null; e.InteriorStatus = null;
            e.CoverValidationId = null; e.CoverStatus = null;
        }

        if (r.PriceUsd is decimal price)
        {
            if (price < 1m || price > 999m) throw new ArgumentException("El precio va de $1 a $999.");
            e.PriceUsd = Math.Round(price, 2);
        }
        e.Enabled = r.Enabled;
        e.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        await StartValidationAsync(e, ct);
        await RefreshValidationAsync(e, ct);

        if (e.Enabled)
        {
            var ready = e.InteriorStatus == "VALIDATED" && e.CoverStatus == "NORMALIZED" && e.PageCount > 0;
            // Se puede dejar encendida mientras Lulu revisa: el público solo la ve lista.
            if (e.PriceUsd is null) throw new ArgumentException("Pon el precio del ejemplar antes de vender.");
            if (ready)
            {
                var unit = await UnitCostAsync(e, ct);
                if (unit is decimal u && e.PriceUsd < u + 1m)
                    throw new ArgumentException($"El precio tiene que cubrir la impresión (${u:0.00} por ejemplar) y dejar margen.");
            }
        }
        return await ToDtoAsync(work, e, affiliateId, ct);
    }

    public async Task<string?> FilePathForAsync(Guid affiliateId, Guid workId, string kind)
    {
        if (kind is not ("interior" or "cover")) return null;
        var work = await _db.Works.AsNoTracking().FirstOrDefaultAsync(w => w.Id == workId && (w.AffiliateId == affiliateId || w.ImprintId == affiliateId));
        if (work is null || (work.ImprintId ?? work.AffiliateId) != affiliateId) return null;
        return $"{FilePrefix(affiliateId, workId)}{kind}-{DateTime.UtcNow:yyyyMMddHHmmss}.pdf";
    }

    private static string FilePrefix(Guid sellerId, Guid workId) => $"{sellerId}/{workId}/";

    private async Task<PrintEditionDto> ToDtoAsync(Work work, WorkPrintEdition? e, Guid viewer, CancellationToken ct)
    {
        var sellerId = work.ImprintId ?? work.AffiliateId;
        var seller = await _db.Affiliates.AsNoTracking().Where(a => a.Id == sellerId)
            .Select(a => new { a.Name, a.StripeConnectChargesEnabled, a.StripeConnectAccountId }).FirstAsync(ct);
        var trim = e?.Trim ?? "0550X0850";
        var paper = e?.Paper ?? "cream";
        var finish = e?.Finish ?? "matte";
        var pod = LuluClient.PodPackageId(trim, paper, finish);
        var ready = e is not null && e.InteriorStatus == "VALIDATED" && e.CoverStatus == "NORMALIZED" && e.PageCount > 0;

        decimal? unit = null, w = null, h = null;
        if (e?.PageCount > 0 && LuluClient.Configured)
        {
            unit = await UnitCostAsync(e, ct);
            try
            {
                var dims = await _lulu.CoverDimensionsAsync(pod, e.PageCount!.Value, ct);
                w = LuluClient.Money(dims?["width"]);
                h = LuluClient.Money(dims?["height"]);
            }
            catch (LuluException) { }
        }

        return new PrintEditionDto(
            work.Id, sellerId == viewer, seller.Name,
            seller.StripeConnectChargesEnabled && !string.IsNullOrEmpty(seller.StripeConnectAccountId),
            LuluClient.Configured, !LuluClient.IsProduction,
            trim, paper, finish, pod, e?.PageCount, e?.PriceUsd, e?.Enabled ?? false,
            !string.IsNullOrEmpty(e?.InteriorPath), !string.IsNullOrEmpty(e?.CoverPath),
            e?.InteriorStatus, e?.CoverStatus,
            (e?.Errors ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
            ready, unit, w is null ? null : Math.Round(w.Value, 3), h is null ? null : Math.Round(h.Value, 3));
    }

    /// <summary>Costo de imprimir un ejemplar (sin envío), cotizado a una dirección de EE. UU.</summary>
    private async Task<decimal?> UnitCostAsync(WorkPrintEdition e, CancellationToken ct)
    {
        if (e.PageCount is not int pages || pages <= 0) return null;
        try
        {
            var cost = await _lulu.CostAsync(LuluClient.PodPackageId(e.Trim, e.Paper, e.Finish), pages, 1,
                new { street1 = "101 E Water St", city = "Elmira", state_code = "NY", postcode = "14901", country_code = "US", phone_number = "6075550100" }, "MAIL", ct);
            var line = cost?["line_item_costs"]?.AsArray().FirstOrDefault();
            return LuluClient.Money(line?["total_cost_excl_tax"]);
        }
        catch (LuluException)
        {
            return null;
        }
    }

    private async Task StartValidationAsync(WorkPrintEdition e, CancellationToken ct)
    {
        if (!LuluClient.Configured) return;
        var pod = LuluClient.PodPackageId(e.Trim, e.Paper, e.Finish);
        try
        {
            if (!string.IsNullOrEmpty(e.InteriorPath) && e.InteriorValidationId is null)
            {
                var url = (await _mailer.SignPrintFilesAsync(new[] { e.InteriorPath }, SignSeconds)).GetValueOrDefault(e.InteriorPath);
                if (url is null) { e.Errors = "No se pudo leer el PDF del interior (almacenamiento)."; await _db.SaveChangesAsync(ct); return; }
                var v = await _lulu.ValidateInteriorAsync(url, pod, ct);
                e.InteriorValidationId = v?["id"]?.GetValue<long>();
                e.InteriorStatus = LuluClient.Text(v?["status"]) ?? "VALIDATING";
                e.Errors = null;
            }
            if (!string.IsNullOrEmpty(e.CoverPath) && e.CoverValidationId is null && e.InteriorStatus == "VALIDATED" && e.PageCount > 0)
            {
                var url = (await _mailer.SignPrintFilesAsync(new[] { e.CoverPath }, SignSeconds)).GetValueOrDefault(e.CoverPath);
                if (url is null) { e.Errors = "No se pudo leer el PDF de la portada (almacenamiento)."; await _db.SaveChangesAsync(ct); return; }
                var v = await _lulu.ValidateCoverAsync(url, pod, e.PageCount!.Value, ct);
                e.CoverValidationId = v?["id"]?.GetValue<long>();
                e.CoverStatus = LuluClient.Text(v?["status"]) ?? "NORMALIZING";
            }
        }
        catch (LuluException ex)
        {
            e.Errors = ex.Message;
        }
        e.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
    }

    /// <summary>Pregunta a Lulu cómo van las revisiones pendientes; si el interior quedó listo, arranca la portada.</summary>
    private async Task RefreshValidationAsync(WorkPrintEdition e, CancellationToken ct)
    {
        if (!LuluClient.Configured) return;
        var changed = false;
        try
        {
            if (e.InteriorValidationId is long iid && e.InteriorStatus is "VALIDATING" or null)
            {
                var v = await _lulu.GetInteriorValidationAsync(iid, ct);
                var status = LuluClient.Text(v?["status"]);
                if (status != e.InteriorStatus) changed = true;
                e.InteriorStatus = status;
                if (int.TryParse(LuluClient.Text(v?["page_count"]), out var pages) && pages > 0) e.PageCount = pages;
                var errs = v?["errors"]?.AsArray().Select(x => LuluClient.Text(x)).Where(x => !string.IsNullOrWhiteSpace(x)).ToList();
                if (status == "ERROR") e.Errors = "Interior: " + string.Join("\n", errs ?? new List<string?>());
            }
            if (e.CoverValidationId is long cid && e.CoverStatus is "NORMALIZING" or null)
            {
                var v = await _lulu.GetCoverValidationAsync(cid, ct);
                var status = LuluClient.Text(v?["status"]);
                if (status != e.CoverStatus) changed = true;
                e.CoverStatus = status;
                var errs = v?["errors"]?.AsArray().Select(x => LuluClient.Text(x)).Where(x => !string.IsNullOrWhiteSpace(x)).ToList();
                if (status == "ERROR") e.Errors = "Portada: " + string.Join("\n", errs ?? new List<string?>());
            }
        }
        catch (LuluException ex)
        {
            e.Errors = ex.Message;
            changed = true;
        }
        if (changed)
        {
            e.UpdatedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);
        }
        if (e.InteriorStatus == "VALIDATED" && e.CoverValidationId is null && !string.IsNullOrEmpty(e.CoverPath))
            await StartValidationAsync(e, ct);
    }

    // ── Público ────────────────────────────────────────────────────────────────

    private async Task<(Work Work, WorkPrintEdition Edition, Affiliate Seller)?> SellableAsync(string authorSlug, string workSlug, CancellationToken ct)
    {
        var slug = (workSlug ?? "").Trim().ToLowerInvariant();
        var work = await _db.Works.Include(w => w.Affiliate)
            .FirstOrDefaultAsync(w => w.Affiliate.Slug == authorSlug && w.Affiliate.Published && AuthorTypes.Contains(w.Affiliate.BusinessType)
                && w.Slug == slug && w.Status == "published" && !w.IsDemo, ct);
        if (work is null) return null;
        var e = await _db.WorkPrintEditions.FirstOrDefaultAsync(x => x.WorkId == work.Id, ct);
        if (e is null || !IsSellable(e)) return null;
        var seller = await _db.Affiliates.FirstAsync(a => a.Id == (work.ImprintId ?? work.AffiliateId), ct);
        if (!seller.StripeConnectChargesEnabled || string.IsNullOrEmpty(seller.StripeConnectAccountId)) return null;
        return (work, e, seller);
    }

    private static bool IsSellable(WorkPrintEdition e) =>
        e.Enabled && e.PriceUsd > 0 && e.PageCount > 0 && e.InteriorStatus == "VALIDATED" && e.CoverStatus == "NORMALIZED"
        && LuluClient.Configured;

    public async Task<PublicPrintSaleDto?> GetPublicSaleAsync(Guid workId)
    {
        var w = await _db.Works.AsNoTracking().Where(x => x.Id == workId && x.Status == "published" && !x.IsDemo)
            .Select(x => new { SellerId = x.ImprintId ?? x.AffiliateId }).FirstOrDefaultAsync();
        if (w is null) return null;
        var e = await _db.WorkPrintEditions.AsNoTracking().FirstOrDefaultAsync(x => x.WorkId == workId);
        if (e is null || !IsSellable(e)) return null;
        var charges = await _db.Affiliates.AsNoTracking().AnyAsync(a => a.Id == w.SellerId && a.StripeConnectChargesEnabled && a.StripeConnectAccountId != null);
        return charges ? new PublicPrintSaleDto(e.PriceUsd!.Value, "USD") : null;
    }

    private static object LuluAddress(PrintShippingAddressDto a, string? fallbackName) => new
    {
        name = string.IsNullOrWhiteSpace(a.Name) ? fallbackName ?? "Reader" : a.Name.Trim(),
        street1 = a.Street1.Trim(),
        street2 = string.IsNullOrWhiteSpace(a.Street2) ? null : a.Street2.Trim(),
        city = a.City.Trim(),
        state_code = string.IsNullOrWhiteSpace(a.State) ? null : a.State.Trim().ToUpperInvariant(),
        postcode = a.Postcode.Trim(),
        country_code = a.Country.Trim().ToUpperInvariant(),
        phone_number = string.IsNullOrWhiteSpace(a.Phone) ? "0000000000" : a.Phone.Trim(),
    };

    private static void ValidateAddress(PrintShippingAddressDto? a)
    {
        if (a is null || string.IsNullOrWhiteSpace(a.Street1) || string.IsNullOrWhiteSpace(a.City) || string.IsNullOrWhiteSpace(a.Postcode))
            throw new ArgumentException("Completa la dirección de envío (calle, ciudad y código postal).");
        var c = (a.Country ?? "").Trim();
        if (c.Length != 2 || !c.All(char.IsLetter)) throw new ArgumentException("País no válido.");
        if (c.ToUpperInvariant() is "US" or "CA" or "AU" && string.IsNullOrWhiteSpace(a.State))
            throw new ArgumentException("Falta el estado o provincia.");
    }

    public async Task<IReadOnlyList<PrintQuoteOptionDto>?> QuoteAsync(string authorSlug, string workSlug, PrintQuoteRequest r, CancellationToken ct = default)
    {
        var found = await SellableAsync(authorSlug, workSlug, ct);
        if (found is null) return null;
        var (_, e, _) = found.Value;
        ValidateAddress(r.Address);
        var qty = Math.Clamp(r.Quantity, 1, 20);
        var pod = LuluClient.PodPackageId(e.Trim, e.Paper, e.Finish);
        var address = LuluAddress(r.Address, null);

        JsonNode? options;
        try
        {
            options = await _lulu.ShippingOptionsAsync(pod, e.PageCount!.Value, qty, address, ct);
        }
        catch (LuluException ex)
        {
            throw new ArgumentException("No se pudo cotizar el envío a esa dirección. " + ex.Message);
        }
        var levels = (options as JsonArray ?? new JsonArray())
            .Select(o => new { Level = LuluClient.Text(o?["level"]), Min = LuluClient.Text(o?["min_delivery_date"]), Max = LuluClient.Text(o?["max_delivery_date"]) })
            .Where(o => o.Level is not null && LevelOrder.Contains(o.Level))
            .GroupBy(o => o.Level).Select(g => g.First())
            .OrderBy(o => Array.IndexOf(LevelOrder, o.Level))
            .Take(3)
            .ToList();
        if (levels.Count == 0) throw new ArgumentException("Lulu no envía a esa dirección.");

        var tasks = levels.Select(async l =>
        {
            try
            {
                var (shipping, _) = await CostAsync(e, qty, address, l.Level!, ct);
                var books = e.PriceUsd!.Value * qty;
                return new PrintQuoteOptionDto(l.Level!, books, shipping, books + shipping, l.Min, l.Max);
            }
            catch (LuluException)
            {
                return null;
            }
        });
        var quotes = (await Task.WhenAll(tasks)).Where(q => q is not null).Select(q => q!).ToList();
        if (quotes.Count == 0) throw new ArgumentException("No se pudo cotizar el envío a esa dirección.");
        return quotes;
    }

    /// <summary>(envío que paga el lector, costo total de Lulu) — ambos con impuesto.</summary>
    private async Task<(decimal Shipping, decimal LuluTotal)> CostAsync(WorkPrintEdition e, int qty, object address, string level, CancellationToken ct)
    {
        var cost = await _lulu.CostAsync(LuluClient.PodPackageId(e.Trim, e.Paper, e.Finish), e.PageCount!.Value, qty, address, level, ct);
        var shipping = LuluClient.Money(cost?["shipping_cost"]?["total_cost_incl_tax"]) ?? 0m;
        var total = LuluClient.Money(cost?["total_cost_incl_tax"]) ?? throw new LuluException(502, "Lulu no devolvió el costo.");
        return (Math.Round(shipping, 2), Math.Round(total, 2));
    }

    public async Task<CreateWorkCheckoutResponse?> CreateCheckoutAsync(string authorSlug, string workSlug, PrintCheckoutRequest r, CancellationToken ct = default)
    {
        var found = await SellableAsync(authorSlug, workSlug, ct);
        if (found is null) return null;
        var (work, e, seller) = found.Value;

        var email = (r.BuyerEmail ?? "").Trim();
        if (email.Length is 0 or > 256 || !MailAddress.TryCreate(email, out _)) throw new ArgumentException("Escribe un correo válido.");
        ValidateAddress(r.Address);
        if (string.IsNullOrWhiteSpace(r.Address.Name)) throw new ArgumentException("Falta el nombre de quien recibe.");
        if (string.IsNullOrWhiteSpace(r.Address.Phone)) throw new ArgumentException("Falta un teléfono (lo pide la transportista).");
        var level = (r.Level ?? "").Trim().ToUpperInvariant();
        if (!LevelOrder.Contains(level)) throw new ArgumentException("Elige el tipo de envío.");
        if (!Uri.TryCreate(r.SuccessUrl, UriKind.Absolute, out _) || !Uri.TryCreate(r.CancelUrl, UriKind.Absolute, out _))
            throw new ArgumentException("Faltan las direcciones de regreso.");
        var qty = Math.Clamp(r.Quantity, 1, 20);

        decimal shipping, luluTotal;
        try
        {
            (shipping, luluTotal) = await CostAsync(e, qty, LuluAddress(r.Address, r.BuyerName), level, ct);
        }
        catch (LuluException ex)
        {
            throw new ArgumentException("No se pudo cotizar el envío. " + ex.Message);
        }
        var books = e.PriceUsd!.Value * qty;
        var total = books + shipping;
        // Lo que queda para quien vende tiene que cubrir al menos la comisión de Stripe.
        if (total - luluTotal < 0.50m + total * 0.04m)
            throw new InvalidOperationException("Este libro no se puede vender a esa dirección por ahora (el precio no cubre la impresión).");

        var a = r.Address;
        var plan = await _split.PlanAsync(work, seller, "print", ct);
        var purchase = new WorkPurchase
        {
            PaymentMode = plan is null ? "direct" : "split",
            WorkId = work.Id,
            SellerAffiliateId = seller.Id,
            AuthorAffiliateId = work.AffiliateId,
            Format = "print",
            Status = "pending",
            Amount = Math.Round(total, 2),
            Currency = "USD",
            BuyerName = string.IsNullOrWhiteSpace(r.BuyerName) ? a.Name!.Trim() : r.BuyerName.Trim(),
            BuyerEmail = email,
            Language = r.Language == "en" ? "en" : "es",
            Quantity = qty,
            ShipName = Clip(a.Name, 200), ShipStreet1 = Clip(a.Street1, 200), ShipStreet2 = Clip(a.Street2, 200),
            ShipCity = Clip(a.City, 120), ShipState = Clip(a.State?.ToUpperInvariant(), 60), ShipPostcode = Clip(a.Postcode, 30),
            ShipCountry = a.Country.Trim().ToUpperInvariant(), ShipPhone = Clip(a.Phone, 40),
            ShippingLevel = level, ShippingUsd = shipping, PrintCostUsd = luluTotal,
        };
        _db.WorkPurchases.Add(purchase);
        await _db.SaveChangesAsync(ct);

        var title = purchase.Language == "en" && !string.IsNullOrWhiteSpace(work.TitleEn) ? work.TitleEn! : work.Title;
        var lines = new List<SessionLineItemOptions>
        {
            new()
            {
                Quantity = qty,
                PriceData = new SessionLineItemPriceDataOptions
                {
                    Currency = "usd",
                    UnitAmount = (long)Math.Round(e.PriceUsd!.Value * 100m),
                    ProductData = new SessionLineItemPriceDataProductDataOptions
                    {
                        Name = purchase.Language == "en" ? $"{title} — paperback" : $"{title} — tapa blanda",
                        Description = string.IsNullOrWhiteSpace(work.Byline ?? work.Affiliate.Name) ? null : work.Byline ?? work.Affiliate.Name,
                        Images = string.IsNullOrWhiteSpace(work.CoverUrl) || !work.CoverUrl.StartsWith("https://") ? null : new List<string> { work.CoverUrl },
                    },
                },
            },
        };
        if (shipping > 0)
        {
            lines.Add(new SessionLineItemOptions
            {
                Quantity = 1,
                PriceData = new SessionLineItemPriceDataOptions
                {
                    Currency = "usd",
                    UnitAmount = (long)Math.Round(shipping * 100m),
                    ProductData = new SessionLineItemPriceDataProductDataOptions { Name = purchase.Language == "en" ? "Shipping" : "Envío" },
                },
            });
        }

        var session = await new SessionService().CreateAsync(new SessionCreateOptions
        {
            Mode = "payment",
            LineItems = lines,
            PaymentIntentData = plan is null
                ? new SessionPaymentIntentDataOptions
                {
                    // Lo que Lulu le cobra a MaalCa por este trabajo (impresión + envío + impuestos).
                    ApplicationFeeAmount = (long)Math.Ceiling(luluTotal * 100m),
                    Description = $"{title} × {qty} (impreso)",
                }
                // Reparto al momento: cobro en la plataforma a nombre del sello; el costo de Lulu se queda en la
                // plataforma (no se transfiere) y el resto se reparte entre autor y sello al pagarse.
                : new SessionPaymentIntentDataOptions
                {
                    OnBehalfOf = plan.ImprintAccountId,
                    TransferGroup = purchase.Id.ToString(),
                    Description = $"{title} × {qty} (impreso)",
                    Metadata = new Dictionary<string, string> { ["maalca_kind"] = "work_purchase", ["work_purchase_id"] = purchase.Id.ToString() },
                },
            SuccessUrl = r.SuccessUrl,
            CancelUrl = r.CancelUrl,
            ClientReferenceId = purchase.Id.ToString(),
            CustomerEmail = email,
            Locale = purchase.Language,
            Metadata = new Dictionary<string, string> { ["maalca_kind"] = "work_purchase", ["work_purchase_id"] = purchase.Id.ToString() },
        }, plan is null
            ? new RequestOptions { StripeAccount = seller.StripeConnectAccountId, ApiKey = ApiKey() }
            : new RequestOptions { ApiKey = ApiKey() }, ct);

        purchase.StripeCheckoutSessionId = session.Id;
        await _db.SaveChangesAsync(ct);
        return new CreateWorkCheckoutResponse(purchase.Id, session.Url);
    }

    // ── Imprimir y enviar ──────────────────────────────────────────────────────

    public async Task FulfillAsync(Guid purchaseId, CancellationToken ct = default)
    {
        var p = await _db.WorkPurchases.Include(x => x.Work).FirstOrDefaultAsync(x => x.Id == purchaseId, ct);
        if (p is null || p.Format != "print" || p.Status != "paid" || !string.IsNullOrEmpty(p.LuluPrintJobId)) return;
        try
        {
            var e = await _db.WorkPrintEditions.AsNoTracking().FirstOrDefaultAsync(x => x.WorkId == p.WorkId, ct)
                ?? throw new LuluException(409, "La obra ya no tiene edición impresa.");
            if (string.IsNullOrEmpty(e.InteriorPath) || string.IsNullOrEmpty(e.CoverPath))
                throw new LuluException(409, "Faltan los PDF de la edición impresa.");
            var urls = await _mailer.SignPrintFilesAsync(new[] { e.InteriorPath!, e.CoverPath! }, SignSeconds);
            if (!urls.TryGetValue(e.InteriorPath!, out var interior) || !urls.TryGetValue(e.CoverPath!, out var cover))
                throw new LuluException(503, "No se pudieron firmar los PDF (almacenamiento).");

            var seller = await _db.Affiliates.AsNoTracking().FirstAsync(a => a.Id == p.SellerAffiliateId, ct);
            var job = await _lulu.CreatePrintJobAsync(new
            {
                contact_email = string.IsNullOrWhiteSpace(seller.ContactEmail) ? p.BuyerEmail : seller.ContactEmail,
                external_id = p.Id.ToString(),
                shipping_level = p.ShippingLevel ?? "MAIL",
                shipping_address = new
                {
                    name = p.ShipName ?? p.BuyerName ?? "Reader",
                    street1 = p.ShipStreet1,
                    street2 = p.ShipStreet2,
                    city = p.ShipCity,
                    state_code = p.ShipState,
                    postcode = p.ShipPostcode,
                    country_code = p.ShipCountry,
                    phone_number = p.ShipPhone ?? "0000000000",
                    email = p.BuyerEmail,
                },
                line_items = new[]
                {
                    new
                    {
                        external_id = p.Id.ToString(),
                        title = p.Work.Title,
                        quantity = p.Quantity,
                        printable_normalization = new
                        {
                            cover = new { source_url = cover },
                            interior = new { source_url = interior },
                            pod_package_id = LuluClient.PodPackageId(e.Trim, e.Paper, e.Finish),
                        },
                    },
                },
            }, ct);
            p.LuluPrintJobId = LuluClient.Text(job?["id"]);
            p.LuluStatus = LuluClient.Text(job?["status"]?["name"]) ?? "CREATED";
            p.FulfillmentError = null;
            p.UpdatedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);
            await NotifyAsync(p, "received", ct);
        }
        catch (Exception ex) when (ex is LuluException or HttpRequestException or TaskCanceledException)
        {
            _logger.LogWarning(ex, "[PrintSales] No se pudo mandar a imprimir {Purchase}", p.Id);
            p.FulfillmentError = ex.Message.Length > 1000 ? ex.Message[..1000] : ex.Message;
            p.UpdatedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);
        }
    }

    public async Task<bool> RetryFulfillAsync(Guid affiliateId, Guid purchaseId)
    {
        var p = await _db.WorkPurchases.AsNoTracking().FirstOrDefaultAsync(x => x.Id == purchaseId && x.SellerAffiliateId == affiliateId);
        if (p is null || p.Format != "print" || p.Status != "paid" || !string.IsNullOrEmpty(p.LuluPrintJobId)) return false;
        await FulfillAsync(purchaseId);
        return await _db.WorkPurchases.AsNoTracking().AnyAsync(x => x.Id == purchaseId && x.LuluPrintJobId != null);
    }

    public async Task ApplyLuluUpdateAsync(string rawJson)
    {
        JsonNode? root;
        try { root = JsonNode.Parse(rawJson); } catch (System.Text.Json.JsonException) { return; }
        var data = root?["data"] ?? root;
        var jobId = LuluClient.Text(data?["id"]);
        if (string.IsNullOrEmpty(jobId)) return;
        var p = await _db.WorkPurchases.Include(x => x.Work).FirstOrDefaultAsync(x => x.LuluPrintJobId == jobId);
        if (p is null) return;
        await ApplyJobAsync(p, data!);
    }

    public async Task RefreshAsync(Guid purchaseId, CancellationToken ct = default)
    {
        var p = await _db.WorkPurchases.Include(x => x.Work).FirstOrDefaultAsync(x => x.Id == purchaseId, ct);
        if (p is null || p.Format != "print" || string.IsNullOrEmpty(p.LuluPrintJobId) || FinalStatuses.Contains(p.LuluStatus ?? "")) return;
        if (p.UpdatedAt is DateTime u && DateTime.UtcNow - u < TimeSpan.FromMinutes(10)) return; // no golpear a Lulu en cada visita
        try
        {
            var job = await _lulu.GetPrintJobAsync(p.LuluPrintJobId!, ct);
            if (job is not null) await ApplyJobAsync(p, job);
            else { p.UpdatedAt = DateTime.UtcNow; await _db.SaveChangesAsync(ct); }
        }
        catch (LuluException)
        {
            p.UpdatedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);
        }
    }

    private async Task ApplyJobAsync(WorkPurchase p, JsonNode job)
    {
        var before = p.LuluStatus;
        p.LuluStatus = LuluClient.Text(job["status"]?["name"]) ?? p.LuluStatus;
        var line = job["line_items"]?.AsArray().FirstOrDefault();
        var tracking = line?["tracking_urls"]?.AsArray().Select(x => LuluClient.Text(x)).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x));
        if (!string.IsNullOrWhiteSpace(tracking)) p.TrackingUrl = tracking!.Length > 500 ? tracking[..500] : tracking;
        var carrier = LuluClient.Text(line?["carrier_name"]);
        if (!string.IsNullOrWhiteSpace(carrier)) p.Carrier = carrier!.Length > 80 ? carrier[..80] : carrier;
        if (p.LuluStatus is "REJECTED" or "ERROR")
        {
            var msgs = job["status"]?["messages"];
            p.FulfillmentError = "Lulu: " + (msgs is null ? p.LuluStatus : msgs.ToJsonString());
            if (p.FulfillmentError.Length > 1000) p.FulfillmentError = p.FulfillmentError[..1000];
        }
        var shippedNow = p.LuluStatus == "SHIPPED" && before != "SHIPPED";
        if (shippedNow) p.ShippedAt = DateTime.UtcNow;
        p.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        if (shippedNow) await NotifyAsync(p, "shipped", default);
    }

    public async Task CancelAsync(Guid purchaseId)
    {
        var p = await _db.WorkPurchases.FirstOrDefaultAsync(x => x.Id == purchaseId);
        if (p is null || p.Format != "print" || string.IsNullOrEmpty(p.LuluPrintJobId)) return;
        if (p.LuluStatus is "IN_PRODUCTION" or "SHIPPED" or "CANCELED") return;
        try
        {
            await _lulu.CancelPrintJobAsync(p.LuluPrintJobId!);
            p.LuluStatus = "CANCELED";
        }
        catch (LuluException ex)
        {
            p.FulfillmentError = "No se pudo cancelar en Lulu: " + ex.Message;
        }
        p.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
    }

    private async Task NotifyAsync(WorkPurchase p, string stage, CancellationToken ct)
    {
        var web = ReaderMailer.WebUrl;
        if (string.IsNullOrWhiteSpace(web)) return;
        var work = p.Work ?? await _db.Works.AsNoTracking().FirstAsync(w => w.Id == p.WorkId, ct);
        var seller = await _db.Affiliates.AsNoTracking().FirstAsync(a => a.Id == p.SellerAffiliateId, ct);
        var authorSlug = await _db.Affiliates.AsNoTracking().Where(a => a.Id == work.AffiliateId).Select(a => a.Slug).FirstAsync(ct);
        var url = $"{web}/{authorSlug}/obras/{work.Slug}/compra?t={Uri.EscapeDataString(_tokens.Issue(SignedIdTokens.EbookDownload, p.Id))}";
        var title = p.Language == "en" && !string.IsNullOrWhiteSpace(work.TitleEn) ? work.TitleEn! : work.Title;
        await _mailer.SendPrintOrderAsync(seller, p.BuyerEmail, p.BuyerName, p.Language, title, stage, url, p.TrackingUrl);
    }

    // ── /ops ───────────────────────────────────────────────────────────────────

    public async Task<object> GetLuluStatusAsync(CancellationToken ct = default)
    {
        if (!LuluClient.Configured) return new { configured = false, sandbox = !LuluClient.IsProduction, webhooks = Array.Empty<object>(), error = (string?)null };
        try
        {
            var list = await _lulu.ListWebhooksAsync(ct);
            var items = (list?["results"] as JsonArray ?? list as JsonArray ?? new JsonArray())
                .Select(w => new { id = LuluClient.Text(w?["id"]), url = LuluClient.Text(w?["url"]), active = w?["is_active"]?.GetValue<bool>() ?? false })
                .ToList();
            return new { configured = true, sandbox = !LuluClient.IsProduction, webhooks = items, error = (string?)null };
        }
        catch (LuluException ex)
        {
            return new { configured = true, sandbox = !LuluClient.IsProduction, webhooks = Array.Empty<object>(), error = ex.Message };
        }
    }

    public async Task<object> RegisterWebhookAsync(string url, CancellationToken ct = default)
    {
        await _lulu.CreateWebhookAsync(url, ct);
        return await GetLuluStatusAsync(ct);
    }

    private static string? Clip(string? v, int max)
    {
        var s = v?.Trim();
        return string.IsNullOrEmpty(s) ? null : s.Length > max ? s[..max] : s;
    }
}
