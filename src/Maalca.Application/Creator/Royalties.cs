using System.Text.RegularExpressions;
using Maalca.Application.Common.DTOs;
using Maalca.Application.Common.Interfaces;
using Maalca.Domain.Entities;
using Maalca.Domain.Enums;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Application.Creator;

/// <summary>
/// Libro de ventas del sello y regalías (ver Domain/Entities/Royalties.cs).
/// Base de la regalía: lo que le llegó al sello (NetAmount). Ventas directas de MaalCa: el monto cobrado (Stripe
/// descuenta su comisión aparte; no se conoce aquí). Tasa: la del contrato sello–autor (ebook o impreso; el audio
/// usa la de ebook). Sin contrato, la línea se muestra con 0% para que se note.
/// </summary>
public class RoyaltyService : IRoyaltyService
{
    private static readonly HashSet<string> Channels = new() { "kdp", "ingram", "lulu", "local", "other" };
    private static readonly HashSet<string> Formats = new() { "ebook", "print", "audio" };
    private static readonly Regex PeriodRx = new(@"^\d{4}-(0[1-9]|1[0-2])$", RegexOptions.Compiled);
    private const int MaxImportRows = 5000;

    private readonly AppDbContext _db;

    public RoyaltyService(AppDbContext db) => _db = db;

    private async Task RequirePublisherAsync(Guid imprintId)
    {
        var ok = await _db.Affiliates.AnyAsync(a => a.Id == imprintId && a.BusinessType == BusinessType.Publisher);
        if (!ok) throw new ArgumentException("Regalías: este espacio no es un sello.");
    }

    // ── Catálogo ───────────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<RoyaltyWorkOptionDto>> GetWorkOptionsAsync(Guid imprintId)
    {
        await RequirePublisherAsync(imprintId);
        return await _db.Works.AsNoTracking()
            .Where(w => (w.ImprintId == imprintId || w.AffiliateId == imprintId) && !w.IsDemo)
            .OrderBy(w => w.Title)
            .Select(w => new RoyaltyWorkOptionDto(w.Id, w.Title, w.AffiliateId, w.Byline ?? w.Affiliate.Name, w.Isbn, w.PrintIsbn))
            .ToListAsync();
    }

    // ── Ventas ─────────────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<WorkSaleDto>> GetSalesAsync(Guid imprintId, string? from, string? to)
    {
        await RequirePublisherAsync(imprintId);
        var (f, t) = Range(from, to);
        var manual = await _db.WorkSales.AsNoTracking()
            .Where(s => s.ImprintId == imprintId && (f == null || string.Compare(s.Period, f) >= 0) && (t == null || string.Compare(s.Period, t) <= 0))
            .Select(s => new { s.Id, s.WorkId, s.Work.Title, s.AuthorAffiliateId, s.Channel, s.Format, s.Period, s.Quantity, s.GrossAmount, s.NetAmount, s.Currency, s.Source, s.Note })
            .ToListAsync();
        var direct = await DirectLinesAsync(imprintId, f, t);

        var authorIds = manual.Select(m => m.AuthorAffiliateId).Concat(direct.Select(d => d.AuthorId)).Distinct().ToList();
        var names = await AuthorNamesAsync(authorIds);

        var rows = manual.Select(m => new WorkSaleDto(m.Id, m.WorkId, m.Title, m.AuthorAffiliateId, Name(names, m.AuthorAffiliateId),
                m.Channel, m.Format, m.Period, m.Quantity, m.GrossAmount, m.NetAmount, m.Currency, m.Source, m.Note))
            .Concat(direct.Select(d => new WorkSaleDto(Guid.Empty, d.WorkId, d.Title, d.AuthorId, Name(names, d.AuthorId),
                "direct", d.Format, d.Period, d.Quantity, d.Net, d.Net, d.Currency, "direct", null)))
            .OrderByDescending(r => r.Period).ThenBy(r => r.WorkTitle).ThenBy(r => r.Channel)
            .ToList();
        return rows;
    }

    public async Task<WorkSaleDto> AddSaleAsync(Guid imprintId, UpsertWorkSaleRequest r)
    {
        await RequirePublisherAsync(imprintId);
        var work = await CatalogWorkAsync(imprintId, r.WorkId) ?? throw new ArgumentException("Regalías: esa obra no es del catálogo del sello.");
        var sale = new WorkSale { ImprintId = imprintId, WorkId = work.Id, AuthorAffiliateId = work.AffiliateId, Source = "manual" };
        Apply(sale, r.Channel, r.Format, r.Period, r.Quantity, r.GrossAmount, r.NetAmount, r.Currency);
        sale.Note = Clip(r.Note, 500);
        _db.WorkSales.Add(sale);
        await _db.SaveChangesAsync();
        var names = await AuthorNamesAsync(new[] { sale.AuthorAffiliateId });
        return new WorkSaleDto(sale.Id, sale.WorkId, work.Title, sale.AuthorAffiliateId, Name(names, sale.AuthorAffiliateId),
            sale.Channel, sale.Format, sale.Period, sale.Quantity, sale.GrossAmount, sale.NetAmount, sale.Currency, sale.Source, sale.Note);
    }

    public async Task<bool> DeleteSaleAsync(Guid imprintId, Guid saleId)
    {
        var sale = await _db.WorkSales.FirstOrDefaultAsync(s => s.Id == saleId && s.ImprintId == imprintId);
        if (sale is null) return false;
        _db.WorkSales.Remove(sale);
        await _db.SaveChangesAsync();
        return true;
    }

    public async Task<ImportWorkSalesResult> ImportSalesAsync(Guid imprintId, ImportWorkSalesRequest request)
    {
        await RequirePublisherAsync(imprintId);
        var channel = (request.Channel ?? "").Trim().ToLowerInvariant();
        if (!Channels.Contains(channel)) throw new ArgumentException("Regalías: elige el canal del reporte (KDP, IngramSpark, Lulu, local u otro).");
        var rows = request.Rows ?? Array.Empty<ImportWorkSaleRow>();
        if (rows.Count == 0) throw new ArgumentException("Regalías: el archivo no trae filas.");
        if (rows.Count > MaxImportRows) throw new ArgumentException($"Regalías: máximo {MaxImportRows} filas por archivo.");

        var works = await _db.Works.AsNoTracking()
            .Where(w => (w.ImprintId == imprintId || w.AffiliateId == imprintId) && !w.IsDemo)
            .Select(w => new { w.Id, w.AffiliateId, w.Title, w.TitleEn, w.Isbn, w.PrintIsbn })
            .ToListAsync();
        var byIsbn = new Dictionary<string, (Guid WorkId, Guid AuthorId, string Format)>();
        foreach (var w in works)
        {
            if (Digits(w.Isbn) is { } e) byIsbn[e] = (w.Id, w.AffiliateId, "ebook");
            if (Digits(w.PrintIsbn) is { } p) byIsbn[p] = (w.Id, w.AffiliateId, "print");
        }

        var batch = Guid.NewGuid();
        var unmatched = new List<ImportUnmatchedRow>();
        var imported = 0;
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            (Guid WorkId, Guid AuthorId, string Format)? hit = null;
            if (Digits(row.Isbn) is { } digits && byIsbn.TryGetValue(digits, out var byKey)) hit = byKey;
            if (hit is null && !string.IsNullOrWhiteSpace(row.Title))
            {
                var title = row.Title.Trim();
                var matches = works.Where(w => string.Equals(w.Title.Trim(), title, StringComparison.OrdinalIgnoreCase)
                    || (w.TitleEn != null && string.Equals(w.TitleEn.Trim(), title, StringComparison.OrdinalIgnoreCase))).ToList();
                if (matches.Count == 1) hit = (matches[0].Id, matches[0].AffiliateId, "ebook");
                else if (matches.Count > 1) { unmatched.Add(new ImportUnmatchedRow(i + 1, row.Isbn, row.Title, "Hay varias obras con ese título: usa el ISBN.")); continue; }
            }
            if (hit is null) { unmatched.Add(new ImportUnmatchedRow(i + 1, row.Isbn, row.Title, "No está en el catálogo del sello (revisa el ISBN en la ficha de la obra).")); continue; }

            var sale = new WorkSale { ImprintId = imprintId, WorkId = hit.Value.WorkId, AuthorAffiliateId = hit.Value.AuthorId, Source = "import", ImportBatchId = batch };
            try
            {
                Apply(sale, channel, NormalizeFormat(row.Format) ?? hit.Value.Format, row.Period, row.Quantity, row.GrossAmount, row.NetAmount, row.Currency);
            }
            catch (ArgumentException ex)
            {
                unmatched.Add(new ImportUnmatchedRow(i + 1, row.Isbn, row.Title, ex.Message.Replace("Regalías: ", "")));
                continue;
            }
            _db.WorkSales.Add(sale);
            imported++;
        }
        if (imported > 0) await _db.SaveChangesAsync();
        return new ImportWorkSalesResult(batch, imported, unmatched);
    }

    public async Task<int> DeleteImportAsync(Guid imprintId, Guid batchId)
    {
        var rows = await _db.WorkSales.Where(s => s.ImprintId == imprintId && s.ImportBatchId == batchId).ToListAsync();
        _db.WorkSales.RemoveRange(rows);
        await _db.SaveChangesAsync();
        return rows.Count;
    }

    // ── Regalías ───────────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<RoyaltyStatementDto>> GetStatementsAsync(Guid imprintId, string? from, string? to)
    {
        await RequirePublisherAsync(imprintId);
        return await StatementsAsync(imprintId, null, from, to);
    }

    public async Task<IReadOnlyList<RoyaltyStatementDto>> GetAuthorStatementsAsync(Guid authorId, string? from, string? to)
    {
        var imprintIds = await _db.ImprintAuthors.AsNoTracking().Where(c => c.AuthorId == authorId).Select(c => c.ImprintId).Distinct().ToListAsync();
        var result = new List<RoyaltyStatementDto>();
        foreach (var imprintId in imprintIds)
            result.AddRange(await StatementsAsync(imprintId, authorId, from, to));
        return result;
    }

    public async Task<RoyaltyPaymentDto> AddPaymentAsync(Guid imprintId, CreateRoyaltyPaymentRequest r)
    {
        await RequirePublisherAsync(imprintId);
        var isAuthor = await _db.ImprintAuthors.AnyAsync(c => c.ImprintId == imprintId && c.AuthorId == r.AuthorAffiliateId);
        if (!isAuthor) throw new ArgumentException("Regalías: ese autor no tiene contrato con el sello.");
        if (r.Amount <= 0 || r.Amount > 1_000_000m) throw new ArgumentException("Regalías: el monto del pago no es válido.");
        var p = new RoyaltyPayment
        {
            ImprintId = imprintId,
            AuthorAffiliateId = r.AuthorAffiliateId,
            Amount = Math.Round(r.Amount, 2),
            Currency = Currency(r.Currency),
            PaidAt = DateTime.SpecifyKind(r.PaidAt == default ? DateTime.UtcNow : r.PaidAt, DateTimeKind.Utc),
            Method = Clip(r.Method, 60),
            Reference = Clip(r.Reference, 120),
            Note = Clip(r.Note, 500),
        };
        _db.RoyaltyPayments.Add(p);
        await _db.SaveChangesAsync();
        return ToPaymentDto(p);
    }

    public async Task<bool> DeletePaymentAsync(Guid imprintId, Guid paymentId)
    {
        var p = await _db.RoyaltyPayments.FirstOrDefaultAsync(x => x.Id == paymentId && x.ImprintId == imprintId);
        if (p is null) return false;
        _db.RoyaltyPayments.Remove(p);
        await _db.SaveChangesAsync();
        return true;
    }

    private async Task<IReadOnlyList<RoyaltyStatementDto>> StatementsAsync(Guid imprintId, Guid? onlyAuthor, string? from, string? to)
    {
        var (f, t) = Range(from, to);
        var imprintName = await _db.Affiliates.AsNoTracking().Where(a => a.Id == imprintId).Select(a => a.Name).FirstOrDefaultAsync() ?? "";

        // Todas las líneas (para el saldo); el rango solo filtra lo que se muestra como devengado.
        var manual = await _db.WorkSales.AsNoTracking()
            .Where(s => s.ImprintId == imprintId && s.AuthorAffiliateId != imprintId && (onlyAuthor == null || s.AuthorAffiliateId == onlyAuthor))
            .Select(s => new Line(s.WorkId, s.Work.Title, s.AuthorAffiliateId, s.Channel, s.Format, s.Period, s.Quantity, s.NetAmount, s.Currency))
            .ToListAsync();
        var direct = (await DirectLinesAsync(imprintId, null, null))
            .Where(d => d.AuthorId != imprintId && (onlyAuthor == null || d.AuthorId == onlyAuthor))
            .Select(d => new Line(d.WorkId, d.Title, d.AuthorId, "direct", d.Format, d.Period, d.Quantity, d.Net, d.Currency));
        var lines = manual.Concat(direct).ToList();

        var payments = await _db.RoyaltyPayments.AsNoTracking()
            .Where(p => p.ImprintId == imprintId && (onlyAuthor == null || p.AuthorAffiliateId == onlyAuthor))
            .OrderByDescending(p => p.PaidAt)
            .ToListAsync();

        var contracts = await _db.ImprintAuthors.AsNoTracking()
            .Where(c => c.ImprintId == imprintId && (onlyAuthor == null || c.AuthorId == onlyAuthor))
            .OrderBy(c => c.Status == "active" ? 0 : 1).ThenByDescending(c => c.CreatedAt)
            .ToListAsync();

        var authorIds = lines.Select(l => l.AuthorId).Concat(payments.Select(p => p.AuthorAffiliateId)).Distinct().ToList();
        if (onlyAuthor is Guid only && !authorIds.Contains(only) && contracts.Count > 0) authorIds.Add(only);
        var names = await AuthorNamesAsync(authorIds);

        var result = new List<RoyaltyStatementDto>();
        foreach (var authorId in authorIds)
        {
            var contract = contracts.FirstOrDefault(c => c.AuthorId == authorId);
            var ebookRate = contract?.RoyaltyEbookPercent ?? 0m;
            var printRate = contract?.RoyaltyPrintPercent ?? 0m;
            decimal Rate(string format) => format == "print" ? printRate : ebookRate;

            var authorLines = lines.Where(l => l.AuthorId == authorId).ToList();
            var authorPayments = payments.Where(p => p.AuthorAffiliateId == authorId).ToList();
            var currencies = authorLines.Select(l => l.Currency).Concat(authorPayments.Select(p => p.Currency)).Distinct().ToList();
            if (currencies.Count == 0) currencies.Add("USD");

            foreach (var currency in currencies)
            {
                var inCurrency = authorLines.Where(l => l.Currency == currency).ToList();
                var inRange = inCurrency.Where(l => (f == null || string.Compare(l.Period, f) >= 0) && (t == null || string.Compare(l.Period, t) <= 0));
                var grouped = inRange
                    .GroupBy(l => (l.WorkId, l.Title, l.Channel, l.Format))
                    .Select(g =>
                    {
                        var net = g.Sum(x => x.Net);
                        var rate = Rate(g.Key.Format);
                        return new RoyaltyLineDto(g.Key.WorkId, g.Key.Title, g.Key.Channel, g.Key.Format, g.Sum(x => x.Quantity), net, rate, Math.Round(net * rate / 100m, 2));
                    })
                    .OrderBy(l => l.WorkTitle).ThenBy(l => l.Channel).ThenBy(l => l.Format)
                    .ToList();

                var accruedAll = inCurrency.Sum(l => Math.Round(l.Net * Rate(l.Format) / 100m, 2));
                var paysCur = authorPayments.Where(p => p.Currency == currency).ToList();
                var paidInRange = paysCur.Where(p => InRange(p.PaidAt, f, t)).ToList();

                result.Add(new RoyaltyStatementDto(
                    imprintId, imprintName, authorId, Name(names, authorId), currency, ebookRate, printRate, contract is not null,
                    grouped,
                    Accrued: grouped.Sum(l => l.Royalty),
                    Paid: paidInRange.Sum(p => p.Amount),
                    Balance: accruedAll - paysCur.Sum(p => p.Amount),
                    Payments: paidInRange.Select(ToPaymentDto).ToList()));
            }
        }
        return result.OrderBy(s => s.AuthorName).ThenBy(s => s.Currency).ToList();
    }

    // ── Internos ───────────────────────────────────────────────────────────────

    private sealed record Line(Guid WorkId, string Title, Guid AuthorId, string Channel, string Format, string Period, int Quantity, decimal Net, string Currency);

    private sealed record DirectLine(Guid WorkId, string Title, Guid AuthorId, string Format, string Period, int Quantity, decimal Net, string Currency);

    /// <summary>Ventas directas pagadas (no reembolsadas) del sello, agrupadas por obra y mes de pago.</summary>
    private async Task<List<DirectLine>> DirectLinesAsync(Guid imprintId, string? from, string? to)
    {
        var rows = await _db.WorkPurchases.AsNoTracking()
            .Where(p => p.SellerAffiliateId == imprintId && p.Status == "paid" && p.PaidAt != null)
            .Select(p => new { p.WorkId, p.Work.Title, p.AuthorAffiliateId, p.PaidAt, p.Amount, p.Currency, p.Format, p.Quantity, p.PrintCostUsd, p.PaymentMode, p.SplitNetUsd })
            .ToListAsync();
        // Impreso: lo que le queda al sello es lo cobrado menos lo que costó Lulu (impresión + envío + impuestos).
        // Con reparto al momento la base es la del reparto (también sin la comisión de Stripe). Una línea por compra:
        // la regalía se redondea compra por compra, igual que el pago automático del reparto, y el saldo cierra en cero.
        return rows
            .Select(r => new
            {
                r.WorkId, r.Title, r.AuthorAffiliateId, Period = r.PaidAt!.Value.ToString("yyyy-MM"), r.Currency,
                Format = r.Format == "print" ? "print" : "ebook",
                Units = r.Format == "print" ? r.Quantity : 1,
                Net = r.PaymentMode == "split" && r.SplitNetUsd is decimal split ? split : r.Amount - (r.Format == "print" ? r.PrintCostUsd ?? 0m : 0m),
            })
            .Where(r => (from == null || string.Compare(r.Period, from) >= 0) && (to == null || string.Compare(r.Period, to) <= 0))
            .Select(r => new DirectLine(r.WorkId, r.Title, r.AuthorAffiliateId, r.Format, r.Period, r.Units, r.Net, r.Currency))
            .ToList();
    }

    private async Task<Work?> CatalogWorkAsync(Guid imprintId, Guid workId) =>
        await _db.Works.AsNoTracking().FirstOrDefaultAsync(w => w.Id == workId && (w.ImprintId == imprintId || w.AffiliateId == imprintId) && !w.IsDemo);

    private async Task<Dictionary<Guid, string>> AuthorNamesAsync(IEnumerable<Guid> ids)
    {
        var list = ids.Distinct().ToList();
        return await _db.Affiliates.AsNoTracking().Where(a => list.Contains(a.Id)).ToDictionaryAsync(a => a.Id, a => a.Name);
    }

    private static string Name(IReadOnlyDictionary<Guid, string> names, Guid id) => names.TryGetValue(id, out var n) ? n : "—";

    private static void Apply(WorkSale s, string? channel, string? format, string? period, int quantity, decimal? gross, decimal net, string? currency)
    {
        var ch = (channel ?? "").Trim().ToLowerInvariant();
        if (!Channels.Contains(ch)) throw new ArgumentException("Regalías: canal no válido.");
        var fm = NormalizeFormat(format) ?? throw new ArgumentException("Regalías: formato no válido (ebook, impreso o audio).");
        var p = NormalizePeriod(period) ?? throw new ArgumentException("Regalías: el mes va como AAAA-MM (ej. 2026-11).");
        if (quantity is < -100_000 or > 1_000_000) throw new ArgumentException("Regalías: la cantidad no es válida.");
        if (net is < -1_000_000m or > 1_000_000m || gross is < -1_000_000m or > 1_000_000m) throw new ArgumentException("Regalías: el monto no es válido.");
        s.Channel = ch;
        s.Format = fm;
        s.Period = p;
        s.Quantity = quantity;
        s.GrossAmount = gross is null ? null : Math.Round(gross.Value, 2);
        s.NetAmount = Math.Round(net, 2);
        s.Currency = Currency(currency);
    }

    /// <summary>"Kindle eBook", "Paperback", "Hardcover", "impreso", "audiolibro"… → ebook | print | audio.</summary>
    private static string? NormalizeFormat(string? value)
    {
        var v = (value ?? "").Trim().ToLowerInvariant();
        if (v.Length == 0) return null;
        if (Formats.Contains(v)) return v;
        if (v.Contains("audio")) return "audio";
        if (v.Contains("paper") || v.Contains("hard") || v.Contains("print") || v.Contains("impres") || v.Contains("tapa") || v.Contains("rústic") || v.Contains("rustic")) return "print";
        if (v.Contains("ebook") || v.Contains("kindle") || v.Contains("epub") || v.Contains("digital") || v.Contains("electr")) return "ebook";
        return null;
    }

    /// <summary>"2026-11", "2026-11-15", "11/2026", "2026/11" → "2026-11".</summary>
    private static string? NormalizePeriod(string? value)
    {
        var v = (value ?? "").Trim();
        if (v.Length >= 7 && PeriodRx.IsMatch(v[..7].Replace('/', '-'))) return v[..7].Replace('/', '-');
        var m = Regex.Match(v, @"^(\d{1,2})[/-](\d{4})$");
        if (m.Success && int.TryParse(m.Groups[1].Value, out var month) && month is >= 1 and <= 12) return $"{m.Groups[2].Value}-{month:00}";
        if (DateTime.TryParse(v, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AdjustToUniversal, out var d)) return d.ToString("yyyy-MM");
        return null;
    }

    private static (string? From, string? To) Range(string? from, string? to) => (NormalizePeriod(from), NormalizePeriod(to));

    private static bool InRange(DateTime at, string? f, string? t)
    {
        var p = at.ToString("yyyy-MM");
        return (f == null || string.Compare(p, f) >= 0) && (t == null || string.Compare(p, t) <= 0);
    }

    private static string? Digits(string? isbn)
    {
        if (string.IsNullOrWhiteSpace(isbn)) return null;
        var d = new string(isbn.Where(c => char.IsDigit(c) || c is 'X' or 'x').ToArray()).ToUpperInvariant();
        return d.Length is 10 or 13 ? d : null;
    }

    private static string Currency(string? c)
    {
        var v = (c ?? "").Trim().ToUpperInvariant();
        return v.Length == 3 && v.All(char.IsLetter) ? v : "USD";
    }

    private static string? Clip(string? v, int max)
    {
        var s = v?.Trim();
        return string.IsNullOrEmpty(s) ? null : s.Length > max ? s[..max] : s;
    }

    private static RoyaltyPaymentDto ToPaymentDto(RoyaltyPayment p) =>
        new(p.Id, p.AuthorAffiliateId, p.Amount, p.Currency, p.PaidAt, p.Method, p.Reference, p.Note);
}
