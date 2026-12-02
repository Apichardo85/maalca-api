using System.Net.Mail;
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

public class WorkSalesService : IWorkSalesService
{
    public const int MaxDownloads = 15;
    private const decimal MinPrice = 0.99m;
    private const decimal MaxPrice = 999m;
    private static readonly BusinessType[] AuthorTypes = { BusinessType.Creator, BusinessType.Publisher };

    private readonly AppDbContext _db;
    private readonly IWorkExportService _export;
    private readonly IReaderMailer _mailer;
    private readonly SignedIdTokens _tokens;
    private readonly IPrintSalesService _print;
    private readonly IWorkSplitService _split;
    private readonly ILogger<WorkSalesService> _logger;

    public WorkSalesService(AppDbContext db, IWorkExportService export, IReaderMailer mailer, SignedIdTokens tokens, IPrintSalesService print, IWorkSplitService split, ILogger<WorkSalesService> logger)
    {
        _split = split;
        _print = print;
        _db = db;
        _export = export;
        _mailer = mailer;
        _tokens = tokens;
        _logger = logger;
    }

    private static string? ApiKey() => Environment.GetEnvironmentVariable("STRIPE_SECRET_KEY");

    private static Guid SellerOf(Work w) => w.ImprintId ?? w.AffiliateId;

    // ── Dashboard ──────────────────────────────────────────────────────────────

    public async Task<WorkDirectSaleDto?> GetSettingsAsync(Guid affiliateId, Guid workId, CancellationToken ct = default)
    {
        var work = await _db.Works.AsNoTracking()
            .FirstOrDefaultAsync(w => w.Id == workId && (w.AffiliateId == affiliateId || w.ImprintId == affiliateId), ct);
        if (work is null) return null;

        var sellerId = SellerOf(work);
        var seller = await _db.Affiliates.AsNoTracking().Where(a => a.Id == sellerId)
            .Select(a => new { a.Name, a.StripeConnectChargesEnabled, a.StripeConnectAccountId }).FirstAsync(ct);

        var pre = await _export.PreflightAsync(work.AffiliateId, work.Id, "es", ct);
        var languages = new List<string>();
        if (pre is not null)
        {
            foreach (var l in pre.Languages)
            {
                var p = l == "es" ? pre : await _export.PreflightAsync(work.AffiliateId, work.Id, l, ct);
                if (p?.Ready == true) languages.Add(l);
            }
        }

        var paidQuery = _db.WorkPurchases.AsNoTracking().Where(p => p.WorkId == work.Id && p.Status == "paid");
        var paidCount = await paidQuery.CountAsync(ct);
        var paidTotal = paidCount == 0 ? 0m : await paidQuery.SumAsync(p => p.Amount, ct);

        return new WorkDirectSaleDto(
            work.Id,
            CanSell: sellerId == affiliateId,
            SellerName: seller.Name,
            ChargesEnabled: seller.StripeConnectChargesEnabled && !string.IsNullOrEmpty(seller.StripeConnectAccountId),
            EbookPriceUsd: work.EbookPriceUsd,
            Ready: pre?.Ready == true,
            Issues: pre?.Issues.Where(i => i.Level == "error").Select(i => i.Message).ToList() ?? new List<string> { "La obra no tiene capítulos." },
            Languages: languages,
            PaidCount: paidCount,
            PaidTotal: paidTotal);
    }

    public async Task<WorkDirectSaleDto?> UpdateSettingsAsync(Guid affiliateId, Guid workId, UpdateWorkDirectSaleRequest request, CancellationToken ct = default)
    {
        var work = await _db.Works.FirstOrDefaultAsync(w => w.Id == workId && (w.AffiliateId == affiliateId || w.ImprintId == affiliateId), ct);
        if (work is null) return null;
        if (SellerOf(work) != affiliateId)
            throw new InvalidOperationException("Esta obra sale con un sello: el precio lo pone el sello, que es quien cobra.");
        if (work.IsDemo) throw new ArgumentException("Una obra de ejemplo no se vende.");

        if (request.EbookPriceUsd is decimal price)
        {
            price = Math.Round(price, 2);
            if (price < MinPrice || price > MaxPrice)
                throw new ArgumentException($"El precio va de ${MinPrice} a ${MaxPrice}.");
            var pre = await _export.PreflightAsync(work.AffiliateId, work.Id, "es", ct);
            if (pre?.Ready != true)
                throw new ArgumentException("Antes de venderlo, el EPUB tiene que pasar la revisión: " +
                    string.Join(" ", pre?.Issues.Where(i => i.Level == "error").Select(i => i.Message) ?? new[] { "la obra no tiene capítulos." }));
            work.EbookPriceUsd = price;
        }
        else
        {
            work.EbookPriceUsd = null;
        }
        // No toca Revision: la ficha no cambia y el formulario del autor no debe dar un falso 409.
        await _db.SaveChangesAsync(ct);
        return await GetSettingsAsync(affiliateId, workId, ct);
    }

    public async Task<IReadOnlyList<WorkPurchaseDto>> ListPurchasesAsync(Guid affiliateId, Guid? workId)
    {
        var cutoff = DateTime.UtcNow.AddDays(-1);
        return await _db.WorkPurchases.AsNoTracking()
            .Where(p => (p.SellerAffiliateId == affiliateId || p.AuthorAffiliateId == affiliateId)
                && (workId == null || p.WorkId == workId)
                && (p.Status != "pending" || p.CreatedAt >= cutoff))
            .OrderByDescending(p => p.CreatedAt)
            .Take(200)
            .Select(p => new WorkPurchaseDto(p.Id, p.WorkId, p.Work.Title, p.Status, p.Amount, p.Currency, p.BuyerName, p.BuyerEmail,
                p.Language, p.CreatedAt, p.PaidAt, p.DownloadCount, p.LastDownloadAt,
                p.Format, p.Quantity, p.ShipCity, p.ShipCountry, p.LuluStatus, p.TrackingUrl, p.FulfillmentError,
                p.PaymentMode, p.SplitNetUsd,
                _db.WorkPurchaseSplits.Where(x => x.PurchaseId == p.Id && x.Party == "author").Select(x => (decimal?)x.Amount).FirstOrDefault(),
                _db.WorkPurchaseSplits.Where(x => x.PurchaseId == p.Id && x.Party == "imprint").Select(x => (decimal?)x.Amount).FirstOrDefault(),
                _db.WorkPurchaseSplits.Where(x => x.PurchaseId == p.Id).OrderBy(x => x.Status == "failed" ? 0 : x.Status == "reversed" ? 1 : x.Status == "pending" ? 2 : 3).Select(x => x.Status).FirstOrDefault()))
            .ToListAsync();
    }

    public async Task<bool> ResendAsync(Guid affiliateId, Guid purchaseId)
    {
        var purchase = await _db.WorkPurchases.Include(p => p.Work)
            .FirstOrDefaultAsync(p => p.Id == purchaseId && p.SellerAffiliateId == affiliateId);
        if (purchase is null || purchase.Status != "paid" || purchase.Format != "ebook") return false;
        // El vendedor reenvía cuando el comprador cambió de equipo o lo perdió: se le devuelven las descargas.
        purchase.DownloadCount = 0;
        purchase.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return await SendLinkAsync(purchase);
    }

    // ── Público ────────────────────────────────────────────────────────────────

    public async Task<PublicEbookSaleDto?> GetPublicSaleAsync(Guid workId)
    {
        var row = await _db.Works.AsNoTracking()
            .Where(w => w.Id == workId && w.Status == "published" && !w.IsDemo && w.EbookPriceUsd != null)
            .Select(w => new { w.EbookPriceUsd, SellerId = w.ImprintId ?? w.AffiliateId })
            .FirstOrDefaultAsync();
        if (row is null) return null;
        var charges = await _db.Affiliates.AsNoTracking()
            .AnyAsync(a => a.Id == row.SellerId && a.StripeConnectChargesEnabled && a.StripeConnectAccountId != null);
        return charges ? new PublicEbookSaleDto(row.EbookPriceUsd!.Value, "USD") : null;
    }

    public async Task<CreateWorkCheckoutResponse?> CreateCheckoutAsync(string authorSlug, string workSlug, CreateWorkCheckoutRequest request, CancellationToken ct = default)
    {
        var slug = (workSlug ?? "").Trim().ToLowerInvariant();
        var work = await _db.Works.Include(w => w.Affiliate)
            .FirstOrDefaultAsync(w => w.Affiliate.Slug == authorSlug && w.Affiliate.Published && AuthorTypes.Contains(w.Affiliate.BusinessType)
                && w.Slug == slug && w.Status == "published" && !w.IsDemo, ct);
        if (work is null || work.EbookPriceUsd is null) return null;

        var email = (request.BuyerEmail ?? "").Trim();
        if (email.Length is 0 or > 256 || !MailAddress.TryCreate(email, out _))
            throw new ArgumentException("Escribe un correo válido: ahí llega el enlace de descarga.");
        var name = string.IsNullOrWhiteSpace(request.BuyerName) ? null : request.BuyerName.Trim()[..Math.Min(200, request.BuyerName.Trim().Length)];
        if (!Uri.TryCreate(request.SuccessUrl, UriKind.Absolute, out _) || !Uri.TryCreate(request.CancelUrl, UriKind.Absolute, out _))
            throw new ArgumentException("Faltan las direcciones de regreso.");

        var seller = await _db.Affiliates.FirstAsync(a => a.Id == SellerOf(work), ct);
        if (!seller.StripeConnectChargesEnabled || string.IsNullOrEmpty(seller.StripeConnectAccountId))
            throw new InvalidOperationException("Este libro todavía no se puede comprar aquí.");

        var pre = await _export.PreflightAsync(work.AffiliateId, work.Id, "es", ct);
        if (pre?.Ready != true) throw new InvalidOperationException("Este libro todavía no se puede comprar aquí.");

        var plan = await _split.PlanAsync(work, seller, "ebook", ct);
        var purchase = new WorkPurchase
        {
            PaymentMode = plan is null ? "direct" : "split",
            WorkId = work.Id,
            SellerAffiliateId = seller.Id,
            AuthorAffiliateId = work.AffiliateId,
            Format = "ebook",
            Status = "pending",
            Amount = work.EbookPriceUsd.Value,
            Currency = "USD",
            BuyerName = name,
            BuyerEmail = email,
            Language = request.Language == "en" ? "en" : "es",
        };
        _db.WorkPurchases.Add(purchase);
        await _db.SaveChangesAsync(ct);

        var title = purchase.Language == "en" && !string.IsNullOrWhiteSpace(work.TitleEn) ? work.TitleEn! : work.Title;
        var byline = work.Byline ?? work.Affiliate.Name;
        var session = await new SessionService().CreateAsync(new SessionCreateOptions
        {
            Mode = "payment",
            LineItems = new List<SessionLineItemOptions>
            {
                new()
                {
                    Quantity = 1,
                    PriceData = new SessionLineItemPriceDataOptions
                    {
                        Currency = "usd",
                        UnitAmount = (long)Math.Round(purchase.Amount * 100m),
                        ProductData = new SessionLineItemPriceDataProductDataOptions
                        {
                            Name = $"{title} — EPUB",
                            Description = string.IsNullOrWhiteSpace(byline) ? null : byline,
                            Images = string.IsNullOrWhiteSpace(work.CoverUrl) || !work.CoverUrl.StartsWith("https://") ? null : new List<string> { work.CoverUrl },
                        },
                    },
                },
            },
            SuccessUrl = request.SuccessUrl,
            CancelUrl = request.CancelUrl,
            ClientReferenceId = purchase.Id.ToString(),
            CustomerEmail = email,
            Locale = purchase.Language,
            Metadata = new Dictionary<string, string> { ["maalca_kind"] = "work_purchase", ["work_purchase_id"] = purchase.Id.ToString() },
            // Reparto al momento: el cobro entra a la plataforma a nombre del sello y al pagarse se reparte.
            PaymentIntentData = plan is null ? null : new SessionPaymentIntentDataOptions
            {
                OnBehalfOf = plan.ImprintAccountId,
                TransferGroup = purchase.Id.ToString(),
                Metadata = new Dictionary<string, string> { ["maalca_kind"] = "work_purchase", ["work_purchase_id"] = purchase.Id.ToString() },
            },
        }, plan is null
            ? new RequestOptions { StripeAccount = seller.StripeConnectAccountId, ApiKey = ApiKey() }
            : new RequestOptions { ApiKey = ApiKey() }, ct);

        purchase.StripeCheckoutSessionId = session.Id;
        await _db.SaveChangesAsync(ct);
        return new CreateWorkCheckoutResponse(purchase.Id, session.Url);
    }

    public async Task ConfirmFromWebhookAsync(string checkoutSessionId, string? paymentIntentId, string? buyerName, string? buyerEmail)
    {
        var purchase = await _db.WorkPurchases.Include(p => p.Work)
            .FirstOrDefaultAsync(p => p.StripeCheckoutSessionId == checkoutSessionId);
        if (purchase is null) return; // no es una compra de obra
        await MarkPaidAsync(purchase, paymentIntentId, buyerName);
    }

    public async Task RefundFromWebhookAsync(string paymentIntentId)
    {
        var purchase = await _db.WorkPurchases.FirstOrDefaultAsync(p => p.StripePaymentIntentId == paymentIntentId && p.Status == "paid");
        if (purchase is null) return;
        purchase.Status = "refunded";
        purchase.RefundedAt = DateTime.UtcNow;
        purchase.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        if (purchase.PaymentMode == "split") await _split.ReverseAsync(purchase.Id);
        if (purchase.Format == "print") await _print.CancelAsync(purchase.Id);
    }

    /// <summary>
    /// Reembolso pedido por quien vende desde su panel. Una venta con reparto vive en la cuenta de la plataforma
    /// (el sello no la ve en su Stripe), así que se reembolsa desde aquí; una directa, en la cuenta del sello.
    /// Luego se aplica igual que el aviso de Stripe (revierte el reparto, cancela la impresión si se puede).
    /// </summary>
    public async Task<bool> RefundAsync(Guid affiliateId, Guid purchaseId, CancellationToken ct = default)
    {
        var purchase = await _db.WorkPurchases.Include(p => p.Seller)
            .FirstOrDefaultAsync(p => p.Id == purchaseId && p.SellerAffiliateId == affiliateId, ct);
        if (purchase is null) return false;
        if (purchase.Status != "paid" || string.IsNullOrEmpty(purchase.StripePaymentIntentId))
            throw new InvalidOperationException("Solo se reembolsa una compra pagada.");
        var opts = purchase.PaymentMode == "split"
            ? new RequestOptions { ApiKey = ApiKey(), IdempotencyKey = $"work-refund-{purchase.Id}" }
            : new RequestOptions { ApiKey = ApiKey(), StripeAccount = purchase.Seller.StripeConnectAccountId, IdempotencyKey = $"work-refund-{purchase.Id}" };
        try
        {
            await new RefundService().CreateAsync(new RefundCreateOptions { PaymentIntent = purchase.StripePaymentIntentId }, opts, ct);
        }
        catch (StripeException ex)
        {
            _logger.LogWarning(ex, "[WorkSales] Reembolso de {Purchase} rechazado", purchase.Id);
            throw new InvalidOperationException(ex.StripeError?.Message ?? "Stripe no aceptó el reembolso.");
        }
        await RefundFromWebhookAsync(purchase.StripePaymentIntentId);
        return true;
    }

    /// <summary>
    /// Regreso desde Stripe (?session_id). Si el webhook todavía no llegó, se pregunta a Stripe en la cuenta de
    /// quien vende y se confirma aquí mismo: el comprador no se queda esperando.
    /// </summary>
    public async Task<WorkPurchaseAccessDto?> GetBySessionAsync(string checkoutSessionId)
    {
        if (string.IsNullOrWhiteSpace(checkoutSessionId) || checkoutSessionId.Length > 255) return null;
        var purchase = await _db.WorkPurchases.Include(p => p.Work).Include(p => p.Seller)
            .FirstOrDefaultAsync(p => p.StripeCheckoutSessionId == checkoutSessionId);
        if (purchase is null) return null;

        if (purchase.Status == "pending" && (purchase.PaymentMode == "split" || !string.IsNullOrEmpty(purchase.Seller.StripeConnectAccountId)))
        {
            try
            {
                // Con reparto, la sesión vive en la cuenta de la plataforma.
                var session = await new SessionService().GetAsync(checkoutSessionId, null, purchase.PaymentMode == "split"
                    ? new RequestOptions { ApiKey = ApiKey() }
                    : new RequestOptions { StripeAccount = purchase.Seller.StripeConnectAccountId, ApiKey = ApiKey() });
                if (session.PaymentStatus == "paid")
                    await MarkPaidAsync(purchase, session.PaymentIntentId, session.CustomerDetails?.Name);
            }
            catch (StripeException ex)
            {
                _logger.LogWarning(ex, "[WorkSales] No se pudo consultar la sesión {Session}", checkoutSessionId);
            }
        }
        return await AccessAsync(purchase);
    }

    public async Task<WorkPurchaseAccessDto?> GetByTokenAsync(string token)
    {
        var id = _tokens.Read(SignedIdTokens.EbookDownload, token);
        if (id is null) return null;
        var purchase = await _db.WorkPurchases.Include(p => p.Work).FirstOrDefaultAsync(p => p.Id == id);
        return purchase is null ? null : await AccessAsync(purchase);
    }

    public async Task<WorkExportFileDto?> DownloadAsync(string token, string? language, CancellationToken ct = default)
    {
        var id = _tokens.Read(SignedIdTokens.EbookDownload, token);
        if (id is null) return null;
        var purchase = await _db.WorkPurchases.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (purchase is null || purchase.Status != "paid" || purchase.Format != "ebook") return null;
        if (purchase.DownloadCount >= MaxDownloads)
            throw new InvalidOperationException("Llegaste al tope de descargas de esta compra. Escríbele a quien te lo vendió y te lo reenvía.");

        var lang = language == "en" ? "en" : "es";
        var licensee = string.IsNullOrWhiteSpace(purchase.BuyerName) ? purchase.BuyerEmail : $"{purchase.BuyerName} <{purchase.BuyerEmail}>";
        var file = await _export.BuildEpubForBuyerAsync(purchase.WorkId, lang, licensee, ct);
        if (file is null) return null;

        purchase.DownloadCount++;
        purchase.LastDownloadAt = DateTime.UtcNow;
        purchase.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        return file;
    }

    // ── Internos ───────────────────────────────────────────────────────────────

    private async Task MarkPaidAsync(WorkPurchase purchase, string? paymentIntentId, string? buyerName)
    {
        if (purchase.Status != "pending") return; // ya confirmada (webhook y regreso pueden llegar los dos)
        purchase.Status = "paid";
        purchase.PaidAt = DateTime.UtcNow;
        purchase.StripePaymentIntentId = paymentIntentId;
        if (string.IsNullOrWhiteSpace(purchase.BuyerName) && !string.IsNullOrWhiteSpace(buyerName))
            purchase.BuyerName = buyerName.Trim()[..Math.Min(200, buyerName.Trim().Length)];
        purchase.UpdatedAt = DateTime.UtcNow;
        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            return;
        }
        if (purchase.PaymentMode == "split")
        {
            try { await _split.ExecuteAsync(purchase.Id); }
            catch (Exception ex) { _logger.LogError(ex, "[WorkSales] Reparto de {Purchase} falló", purchase.Id); }
        }
        if (purchase.Format == "print") await _print.FulfillAsync(purchase.Id);
        else await SendLinkAsync(purchase);
    }

    private async Task<bool> SendLinkAsync(WorkPurchase purchase)
    {
        var web = ReaderMailer.WebUrl;
        if (string.IsNullOrWhiteSpace(web)) return false;
        var work = purchase.Work ?? await _db.Works.AsNoTracking().FirstAsync(w => w.Id == purchase.WorkId);
        var seller = await _db.Affiliates.AsNoTracking().FirstAsync(a => a.Id == purchase.SellerAffiliateId);
        var author = await _db.Affiliates.AsNoTracking().FirstAsync(a => a.Id == work.AffiliateId);
        var url = $"{web}/{author.Slug}/obras/{work.Slug}/compra?t={Uri.EscapeDataString(_tokens.Issue(SignedIdTokens.EbookDownload, purchase.Id))}";
        var title = purchase.Language == "en" && !string.IsNullOrWhiteSpace(work.TitleEn) ? work.TitleEn! : work.Title;
        return await _mailer.SendEbookPurchaseAsync(seller, purchase.BuyerEmail, purchase.BuyerName, purchase.Language, title, work.Byline ?? author.Name, url);
    }

    private async Task<WorkPurchaseAccessDto> AccessAsync(WorkPurchase purchase)
    {
        if (purchase.Format == "print" && purchase.Status == "paid")
        {
            await _print.RefreshAsync(purchase.Id);
            await _db.Entry(purchase).ReloadAsync();
        }
        var work = purchase.Work;
        var author = await _db.Affiliates.AsNoTracking().Where(a => a.Id == work.AffiliateId).Select(a => new { a.Name, a.Slug }).FirstAsync();
        var paid = purchase.Status == "paid";
        var languages = new List<string>();
        if (paid && purchase.Format == "ebook")
        {
            var pre = await _export.PreflightAsync(work.AffiliateId, work.Id, "es");
            foreach (var l in pre?.Languages ?? Array.Empty<string>())
            {
                var p = l == "es" ? pre : await _export.PreflightAsync(work.AffiliateId, work.Id, l);
                if (p?.Ready == true) languages.Add(l);
            }
        }
        var title = purchase.Language == "en" && !string.IsNullOrWhiteSpace(work.TitleEn) ? work.TitleEn! : work.Title;
        return new WorkPurchaseAccessDto(
            purchase.Status,
            paid && purchase.Format == "ebook" ? _tokens.Issue(SignedIdTokens.EbookDownload, purchase.Id) : null,
            title,
            work.Byline ?? author.Name,
            author.Slug,
            work.Slug,
            purchase.Language == "en" && !string.IsNullOrWhiteSpace(work.CoverUrlEn) ? work.CoverUrlEn : work.CoverUrl,
            purchase.BuyerName,
            languages,
            Math.Max(0, MaxDownloads - purchase.DownloadCount),
            purchase.Format, purchase.Quantity, purchase.ShipCity, purchase.ShipCountry,
            purchase.LuluStatus, purchase.TrackingUrl, purchase.Carrier);
    }
}
