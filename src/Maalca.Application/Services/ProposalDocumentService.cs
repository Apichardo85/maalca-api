using Maalca.Domain.Entities;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Application.Services;

/// <summary>
/// Impuesto que usan los documentos comerciales (cotizaciones) del negocio.
/// Mode: "added" (ITBIS/IVA se suma al precio) | "included" (el precio ya lo trae; la línea va a 0 %) |
/// "sales_tax" (impuesto de venta por estado de EE. UU., Affiliate.SalesTaxRate) | "none".
/// LineRate es la tasa que se pone en cada línea nueva; Label el nombre que sale en el documento.
/// </summary>
public record DocumentTaxDto(string Mode, decimal Rate, string? Label)
{
    /// <summary>Lo que ve un cliente con lista exenta: el documento no puede decir que el precio lleva el impuesto incluido.</summary>
    public DocumentTaxDto ForExempt(string? language) => Mode != "included" ? this with { Rate = 0m }
        : this with { Rate = 0m, Label = string.Equals(language, "en", StringComparison.OrdinalIgnoreCase) ? "Tax (exempt)" : "Impuesto (exento)" };

    public decimal LineRate => Mode is "added" or "sales_tax" ? Rate : 0m;
}

/// <summary>Ajustes del documento comercial. Tax y Country son de solo lectura: el impuesto se edita en Facturación.</summary>
public record ProposalSettingsDto(int? ValidityDays, string? Terms, DocumentTaxDto Tax, string? Country, string Language);

public record UpdateProposalSettingsDto(int? ValidityDays, string? Terms);

/// <summary>Contadores de la bandeja de solicitudes: cotizaciones pedidas desde la tienda sin responder, cuentas de
/// miembro por aprobar y propuestas enviadas que esperan al cliente.</summary>
public record InboxCountsDto(int QuoteRequests, int MemberRequests, int PendingAcceptance);

public static class BusinessTax
{
    /// <summary>
    /// Un solo resolvedor para los documentos: si el negocio configuró su impuesto en Facturación
    /// (ReceivablesSettings.TaxMode distinto de "none", el ITBIS de RD), la cotización usa esa tasa y esa etiqueta.
    /// Si no, cae al impuesto de venta de la tienda (SalesTaxRate) como hasta hoy. Una tienda de EE. UU. sin
    /// ReceivablesSettings no cambia.
    /// </summary>
    public static async Task<DocumentTaxDto> ForDocumentsAsync(AppDbContext db, Affiliate affiliate)
    {
        var rs = await ReceivablesSettingsService.LoadAsync(db, affiliate.Id);
        var en = string.Equals(affiliate.Language, "en", StringComparison.OrdinalIgnoreCase);
        var label = string.IsNullOrWhiteSpace(rs.TaxLabel) ? "ITBIS" : rs.TaxLabel.Trim();
        switch (rs.TaxMode)
        {
            case "added":
                return new DocumentTaxDto("added", rs.TaxRate, label);
            case "included":
                return new DocumentTaxDto("included", rs.TaxRate, en ? $"{label} included" : $"{label} incluido");
        }
        if (affiliate.SalesTaxRate is > 0m)
            return new DocumentTaxDto("sales_tax", affiliate.SalesTaxRate.Value, en ? "Sales tax" : "Impuesto de venta");
        return new DocumentTaxDto("none", 0m, null);
    }
}

public static class ProposalDefaults
{
    public const int MaxTermsLength = 2000;

    /// <summary>
    /// Lo que una propuesta nueva hereda del negocio cuando no lo trae: vigencia (hoy + días, fin del día UTC),
    /// condiciones y nombre del impuesto. Lo que ya viene escrito se respeta.
    /// </summary>
    public static void Apply(Proposal proposal, Affiliate affiliate, DocumentTaxDto tax)
    {
        if (proposal.ExpiresAt is null && affiliate.ProposalDefaultValidityDays is int days and > 0)
            proposal.ExpiresAt = ValidUntil(days);
        if (string.IsNullOrWhiteSpace(proposal.Terms) && !string.IsNullOrWhiteSpace(affiliate.ProposalDefaultTerms))
            proposal.Terms = affiliate.ProposalDefaultTerms;
        if (string.IsNullOrWhiteSpace(proposal.TaxLabel) && tax.Mode != "none")
            proposal.TaxLabel = tax.Label;
    }

    /// <summary>Hoy + días, fin del día UTC.</summary>
    public static DateTime ValidUntil(int days) =>
        DateTime.SpecifyKind(DateTime.UtcNow.Date.AddDays(days + 1).AddTicks(-1), DateTimeKind.Utc);

    public static string? CleanText(string? value, int max)
    {
        var t = value?.Trim();
        if (string.IsNullOrEmpty(t)) return null;
        return t.Length > max ? t[..max] : t;
    }
}

public interface IProposalDocumentService
{
    Task<ProposalSettingsDto?> GetSettingsAsync(Guid affiliateId);
    /// <summary>Lanza ArgumentException con el motivo.</summary>
    Task<ProposalSettingsDto?> UpdateSettingsAsync(Guid affiliateId, UpdateProposalSettingsDto request);
    Task<InboxCountsDto> GetInboxCountsAsync(Guid affiliateId);
}

public class ProposalDocumentService : IProposalDocumentService
{
    private readonly AppDbContext _db;

    public ProposalDocumentService(AppDbContext db) => _db = db;

    public async Task<ProposalSettingsDto?> GetSettingsAsync(Guid affiliateId)
    {
        var a = await _db.Affiliates.AsNoTracking().FirstOrDefaultAsync(x => x.Id == affiliateId);
        return a is null ? null : await ToDtoAsync(a);
    }

    public async Task<ProposalSettingsDto?> UpdateSettingsAsync(Guid affiliateId, UpdateProposalSettingsDto request)
    {
        var a = await _db.Affiliates.FirstOrDefaultAsync(x => x.Id == affiliateId);
        if (a is null) return null;
        if (request.ValidityDays is int d && (d < 1 || d > 365))
            throw new ArgumentException("La vigencia va de 1 a 365 días.");
        var terms = request.Terms?.Trim();
        if (terms is { Length: > ProposalDefaults.MaxTermsLength })
            throw new ArgumentException($"Las condiciones admiten hasta {ProposalDefaults.MaxTermsLength} caracteres.");

        a.ProposalDefaultValidityDays = request.ValidityDays;
        a.ProposalDefaultTerms = string.IsNullOrEmpty(terms) ? null : terms;
        await _db.SaveChangesAsync();
        return await ToDtoAsync(a);
    }

    public async Task<InboxCountsDto> GetInboxCountsAsync(Guid affiliateId)
    {
        var now = DateTime.UtcNow;
        var quotes = await _db.Proposals.CountAsync(p => p.AffiliateId == affiliateId && p.Source == "store_request" && p.Status == "Draft");
        var members = await _db.StoreCustomers.CountAsync(c => c.AffiliateId == affiliateId && c.Status == "pending");
        var pending = await _db.Proposals.CountAsync(p => p.AffiliateId == affiliateId && p.Status == "Sent"
                                                          && (p.ExpiresAt == null || p.ExpiresAt >= now));
        return new InboxCountsDto(quotes, members, pending);
    }

    private async Task<ProposalSettingsDto> ToDtoAsync(Affiliate a) => new(
        a.ProposalDefaultValidityDays,
        a.ProposalDefaultTerms,
        await BusinessTax.ForDocumentsAsync(_db, a),
        a.Country,
        string.IsNullOrWhiteSpace(a.Language) ? "es" : a.Language);
}
