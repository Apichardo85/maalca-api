using Maalca.Application.Common.DTOs;
using Maalca.Domain.Entities;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Stripe;

namespace Maalca.Application.Creator;

/// <summary>Lo que hace falta para cobrar una venta con reparto al momento.</summary>
public sealed record SplitPlan(string ImprintAccountId, decimal Percent);

public interface IWorkSplitService
{
    /// <summary>
    /// Si la venta de esta obra se reparte al momento: obra de un autor con contrato activo en el sello que la
    /// vende, % de regalía mayor que cero, y las dos cuentas conectadas pueden recibir transferencias. Si no, null
    /// y la venta se cobra directo en la cuenta del sello, como siempre.
    /// </summary>
    Task<SplitPlan?> PlanAsync(Work work, Affiliate seller, string format, CancellationToken ct = default);

    /// <summary>Reparte una compra pagada con PaymentMode "split". Idempotente: si ya tiene partes, no hace nada.</summary>
    Task ExecuteAsync(Guid purchaseId, CancellationToken ct = default);

    /// <summary>Revierte las transferencias de una compra reembolsada y borra el pago de regalía automático.</summary>
    Task ReverseAsync(Guid purchaseId, CancellationToken ct = default);

    /// <summary>Lo que el autor ha recibido al momento por ventas directas (su lado).</summary>
    Task<IReadOnlyList<AuthorDirectShareDto>> ListForAuthorAsync(Guid authorId, CancellationToken ct = default);
}

/// <summary>
/// Reparto al momento de las ventas directas de un sello (EPUB y libro impreso).
///
/// Cobro: Checkout en la cuenta de la plataforma con on_behalf_of = la cuenta del sello (el sello es quien vende
/// y sale en el estado de cuenta del lector) y transfer_group = la compra. Al pagarse:
///   neto  = cobrado − comisión de Stripe − costo de Lulu (impreso; la plataforma le paga a Lulu)
///   autor = neto × % del contrato (ebook o impreso)
///   sello = neto − autor
/// Dos transferencias con source_transaction = el cargo (se ejecutan cuando el dinero del cargo está disponible).
/// La parte del autor queda como pago de regalía automático en su estado de cuenta, así el sello no la paga dos
/// veces. Si la transferencia al autor falla, esa parte va al sello y la regalía queda pendiente.
///
/// Solo funciona donde Stripe deja transferir desde EE. UU. (EE. UU., Canadá, Reino Unido, EEE, Suiza): un autor
/// con cuenta en otro país no tiene la capacidad "transfers" y su venta se cobra directo, como antes.
/// </summary>
public class WorkSplitService : IWorkSplitService
{
    public const string RoyaltyMethod = "Stripe al momento";

    private readonly AppDbContext _db;
    private readonly ILogger<WorkSplitService> _logger;

    public WorkSplitService(AppDbContext db, ILogger<WorkSplitService> logger)
    {
        _db = db;
        _logger = logger;
    }

    private static string? ApiKey() => Environment.GetEnvironmentVariable("STRIPE_SECRET_KEY");

    public async Task<SplitPlan?> PlanAsync(Work work, Affiliate seller, string format, CancellationToken ct = default)
    {
        if (work.ImprintId != seller.Id || work.AffiliateId == seller.Id) return null;
        if (!seller.StripeConnectTransfersEnabled || !seller.StripeConnectChargesEnabled || string.IsNullOrEmpty(seller.StripeConnectAccountId)) return null;

        var author = await _db.Affiliates.AsNoTracking()
            .Where(a => a.Id == work.AffiliateId)
            .Select(a => new { a.StripeConnectAccountId, a.StripeConnectTransfersEnabled })
            .FirstOrDefaultAsync(ct);
        if (author is null || !author.StripeConnectTransfersEnabled || string.IsNullOrEmpty(author.StripeConnectAccountId)) return null;

        var contract = await _db.ImprintAuthors.AsNoTracking()
            .Where(c => c.ImprintId == seller.Id && c.AuthorId == work.AffiliateId && c.Status == "active")
            .Select(c => new { c.RoyaltyEbookPercent, c.RoyaltyPrintPercent })
            .FirstOrDefaultAsync(ct);
        if (contract is null) return null;
        var pct = format == "print" ? contract.RoyaltyPrintPercent : contract.RoyaltyEbookPercent;
        return pct is > 0 and <= 100 ? new SplitPlan(seller.StripeConnectAccountId!, pct) : null;
    }

    public async Task ExecuteAsync(Guid purchaseId, CancellationToken ct = default)
    {
        var p = await _db.WorkPurchases.Include(x => x.Work).FirstOrDefaultAsync(x => x.Id == purchaseId, ct);
        if (p is null || p.PaymentMode != "split" || p.Status != "paid" || string.IsNullOrEmpty(p.StripePaymentIntentId)) return;
        if (await _db.WorkPurchaseSplits.AnyAsync(s => s.PurchaseId == p.Id, ct)) return;

        var seller = await _db.Affiliates.FirstAsync(a => a.Id == p.SellerAffiliateId, ct);
        var author = await _db.Affiliates.FirstAsync(a => a.Id == p.AuthorAffiliateId, ct);
        var contract = await _db.ImprintAuthors.AsNoTracking()
            .Where(c => c.ImprintId == seller.Id && c.AuthorId == author.Id)
            .OrderBy(c => c.Status == "active" ? 0 : 1).ThenByDescending(c => c.CreatedAt)
            .FirstOrDefaultAsync(ct);
        var pct = contract is null ? 0m : p.Format == "print" ? contract.RoyaltyPrintPercent : contract.RoyaltyEbookPercent;

        var opts = new RequestOptions { ApiKey = ApiKey() };
        PaymentIntent pi;
        try
        {
            pi = await new PaymentIntentService().GetAsync(p.StripePaymentIntentId,
                new PaymentIntentGetOptions { Expand = new List<string> { "latest_charge.balance_transaction" } }, opts, ct);
        }
        catch (StripeException ex)
        {
            _logger.LogError(ex, "[WorkSplits] No se pudo leer el pago de la compra {Purchase}", p.Id);
            return;
        }
        var charge = pi.LatestCharge;
        if (charge is null) return;
        var fee = (charge.BalanceTransaction?.Fee ?? 0) / 100m;
        var lulu = p.Format == "print" ? p.PrintCostUsd ?? 0m : 0m;
        var net = Math.Max(0m, p.Amount - fee - lulu);
        // Mismo redondeo que el estado de cuenta (Math.Round del neto × tasa), para que el saldo cierre en cero.
        var authorAmount = Math.Round(net * pct / 100m, 2);
        var imprintAmount = net - authorAmount;

        p.StripeChargeId = charge.Id;
        p.StripeFeeUsd = fee;
        p.SplitNetUsd = net;
        p.UpdatedAt = DateTime.UtcNow;
        var authorSplit = new WorkPurchaseSplit { PurchaseId = p.Id, Party = "author", AffiliateId = author.Id, Amount = authorAmount, Percent = pct };
        var imprintSplit = new WorkPurchaseSplit { PurchaseId = p.Id, Party = "imprint", AffiliateId = seller.Id, Amount = imprintAmount };
        _db.WorkPurchaseSplits.AddRange(authorSplit, imprintSplit);
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            return; // otro proceso (webhook y regreso del comprador) ya lo está repartiendo
        }

        // Autor primero: si falla, su parte se le suma al sello y la regalía queda pendiente.
        if (authorAmount > 0)
        {
            var ok = await TransferAsync(authorSplit, author.StripeConnectAccountId, charge.Id, p, ct);
            if (ok)
            {
                _db.RoyaltyPayments.Add(new RoyaltyPayment
                {
                    ImprintId = seller.Id,
                    AuthorAffiliateId = author.Id,
                    Amount = authorAmount,
                    Currency = "USD",
                    PaidAt = DateTime.UtcNow,
                    Method = RoyaltyMethod,
                    Reference = authorSplit.StripeTransferId,
                    Note = $"Venta directa: {p.Work.Title} ({(p.Format == "print" ? "impreso" : "EPUB")})",
                });
            }
            else
            {
                imprintSplit.Amount += authorAmount;
            }
        }
        else authorSplit.Status = "sent";

        if (imprintSplit.Amount > 0) await TransferAsync(imprintSplit, seller.StripeConnectAccountId, charge.Id, p, ct);
        else imprintSplit.Status = "sent";
        await _db.SaveChangesAsync(ct);
    }

    private async Task<bool> TransferAsync(WorkPurchaseSplit split, string? destination, string chargeId, WorkPurchase p, CancellationToken ct)
    {
        split.UpdatedAt = DateTime.UtcNow;
        if (string.IsNullOrEmpty(destination))
        {
            split.Status = "failed";
            split.Error = "La cuenta de Stripe no está conectada.";
            return false;
        }
        try
        {
            var transfer = await new TransferService().CreateAsync(new TransferCreateOptions
            {
                Amount = (long)Math.Round(split.Amount * 100m),
                Currency = "usd",
                Destination = destination,
                SourceTransaction = chargeId,
                TransferGroup = p.Id.ToString(),
                Description = $"{(split.Party == "author" ? "Regalía" : "Venta")} · {p.Work.Title}",
                Metadata = new Dictionary<string, string> { ["work_purchase_id"] = p.Id.ToString(), ["party"] = split.Party },
            }, new RequestOptions { ApiKey = ApiKey(), IdempotencyKey = $"work-split-{split.Id}" }, ct);
            split.StripeTransferId = transfer.Id;
            split.Status = "sent";
            split.SentAt = DateTime.UtcNow;
            return true;
        }
        catch (StripeException ex)
        {
            _logger.LogWarning(ex, "[WorkSplits] Transferencia {Party} de la compra {Purchase} falló", split.Party, p.Id);
            split.Status = "failed";
            split.Error = ex.StripeError?.Message is { Length: > 0 } m ? (m.Length > 500 ? m[..500] : m) : "Stripe rechazó la transferencia.";
            return false;
        }
    }

    public async Task ReverseAsync(Guid purchaseId, CancellationToken ct = default)
    {
        var splits = await _db.WorkPurchaseSplits.Where(s => s.PurchaseId == purchaseId && s.Status == "sent" && s.StripeTransferId != null).ToListAsync(ct);
        foreach (var s in splits)
        {
            try
            {
                await new TransferReversalService().CreateAsync(s.StripeTransferId!, new TransferReversalCreateOptions(),
                    new RequestOptions { ApiKey = ApiKey(), IdempotencyKey = $"work-split-reverse-{s.Id}" }, ct);
                s.Status = "reversed";
                s.ReversedAt = DateTime.UtcNow;
                s.UpdatedAt = DateTime.UtcNow;
                if (s.Party == "author")
                {
                    var pay = await _db.RoyaltyPayments.Where(x => x.Reference == s.StripeTransferId && x.Method == RoyaltyMethod).ToListAsync(ct);
                    _db.RoyaltyPayments.RemoveRange(pay);
                }
            }
            catch (StripeException ex)
            {
                _logger.LogError(ex, "[WorkSplits] No se pudo revertir la transferencia {Transfer}", s.StripeTransferId);
                s.Error = "Reembolso: no se pudo revertir la transferencia; revísala en Stripe.";
                s.UpdatedAt = DateTime.UtcNow;
            }
        }
        await _db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<AuthorDirectShareDto>> ListForAuthorAsync(Guid authorId, CancellationToken ct = default)
    {
        return await _db.WorkPurchaseSplits.AsNoTracking()
            .Where(s => s.AffiliateId == authorId && s.Party == "author")
            .OrderByDescending(s => s.CreatedAt)
            .Take(200)
            .Select(s => new AuthorDirectShareDto(
                s.PurchaseId, s.Purchase.WorkId, s.Purchase.Work.Title, s.Purchase.Format, s.Purchase.PaidAt,
                s.Purchase.Amount, s.Purchase.SplitNetUsd, s.Percent, s.Amount, s.Status, s.Error,
                s.Purchase.Seller.Name))
            .ToListAsync(ct);
    }
}
