using Maalca.Application.Common;
using Maalca.Application.Common.Interfaces;
using Maalca.Domain.Entities;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Application.Services;

public record QuoteRequestLineDto(Guid ItemId, int Qty);

/// <summary>
/// Carrito enviado como solicitud de cotización. Con sesión de tienda (miembro) los datos salen de su cuenta; como
/// invitado van en el formulario. Website es un campo trampa: un humano no lo ve ni lo llena.
/// </summary>
public record CreateQuoteRequestDto(
    IReadOnlyList<QuoteRequestLineDto> Items,
    string? ContactName = null,
    string? CompanyName = null,
    string? TaxId = null,
    string? Email = null,
    string? Phone = null,
    string? Message = null,
    string? Website = null);

public record QuoteRequestResultDto(bool Received, int Lines);

public interface IQuoteRequestService
{
    /// <summary>Null = tienda no encontrada. Lanza ArgumentException con un mensaje para el visitante.</summary>
    Task<QuoteRequestResultDto?> CreateAsync(string slug, CreateQuoteRequestDto request, string? storeUserId);
}

/// <summary>
/// Solicitud de cotización desde la tienda pública (modo de venta "quote" o "both"). Crea una Proposal en borrador con
/// Source = "store_request", líneas prellenadas con el precio que le toca al cliente (su lista si es miembro, si no el
/// precio base) y el impuesto del negocio. El dueño la revisa, ajusta y envía desde Cotizaciones; nada sale al cliente
/// sin que el dueño la mande. Enlaces por llave: StoreCustomerId (cuenta), CustomerId (CRM), InventoryItemId (línea).
/// </summary>
public class QuoteRequestService : IQuoteRequestService
{
    public const int MaxLines = 100;
    // Freno anti-abuso sin infraestructura extra: por contacto y por tienda, en la última hora.
    private const int MaxPerContactPerHour = 5;
    private const int MaxPerStorePerHour = 60;

    private readonly AppDbContext _db;
    private readonly ICustomerService _customers;
    private readonly IOwnerNotificationService _owner;

    public QuoteRequestService(AppDbContext db, ICustomerService customers, IOwnerNotificationService owner)
    {
        _db = db;
        _customers = customers;
        _owner = owner;
    }

    public async Task<QuoteRequestResultDto?> CreateAsync(string slug, CreateQuoteRequestDto r, string? storeUserId)
    {
        var affiliate = await _db.Affiliates.FirstOrDefaultAsync(a => a.Slug == slug && a.Published && a.IsActive);
        if (affiliate is null) return null;
        if (!StoreSaleModes.AllowsQuote(affiliate.StoreSaleMode))
            throw new ArgumentException("Esta tienda no recibe solicitudes de cotización.");

        // Campo trampa lleno = bot. Se responde como si nada para no enseñarle qué lo delató.
        if (!string.IsNullOrWhiteSpace(r.Website)) return new QuoteRequestResultDto(true, 0);

        var wanted = (r.Items ?? Array.Empty<QuoteRequestLineDto>())
            .Where(l => l.Qty > 0)
            .GroupBy(l => l.ItemId)
            .Select(g => (ItemId: g.Key, Qty: Math.Min(g.Sum(l => l.Qty), 1_000_000)))
            .ToList();
        if (wanted.Count == 0) throw new ArgumentException("Agrega al menos un producto a la cotización.");
        if (wanted.Count > MaxLines) throw new ArgumentException($"Máximo {MaxLines} productos por solicitud.");

        var ids = wanted.Select(w => w.ItemId).ToList();
        var items = await _db.InventoryItems.AsNoTracking()
            .Where(i => i.AffiliateId == affiliate.Id && ids.Contains(i.Id) && i.IsPubliclyVisible && i.Status == "Active")
            .ToDictionaryAsync(i => i.Id);
        if (items.Count == 0) throw new ArgumentException("Los productos de tu lista ya no están disponibles.");

        // Miembro con sesión: su cuenta y su lista de precios (solo si el módulo de listas está activo).
        StoreAccounts.ResolvedAccount? account = null;
        StoreCustomer? accountRow = null;
        if (!string.IsNullOrEmpty(storeUserId))
        {
            var modules = await ModuleAccess.GetActiveModulesAsync(_db, affiliate);
            if (modules.Contains(StoreAccounts.ModuleToken, StringComparer.OrdinalIgnoreCase))
            {
                account = await StoreAccounts.ResolveAsync(_db, affiliate.Id, storeUserId);
                if (account is not null)
                    accountRow = await _db.StoreCustomers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == account.StoreCustomerId);
            }
        }

        var contactName = Clip(r.ContactName, 120) ?? Clip(accountRow?.Name, 120);
        var company = Clip(r.CompanyName, 160) ?? Clip(accountRow?.BusinessName, 160);
        var email = (Clip(r.Email, 200) ?? accountRow?.Email)?.Trim().ToLowerInvariant();
        var phone = Clip(r.Phone, 30) ?? Clip(accountRow?.Phone, 30);
        var taxId = Clip(r.TaxId, 40) ?? Clip(accountRow?.TaxId, 40);
        if (contactName is null && company is null) throw new ArgumentException("Escribe tu nombre o el de tu empresa.");
        if (email is null && phone is null) throw new ArgumentException("Déjanos un correo o un teléfono para enviarte la cotización.");
        // Solo se valida lo que escribió en el formulario: lo que viene de la cuenta ya se validó (o es de antes de validar).
        if (!string.IsNullOrWhiteSpace(r.Phone)) ContactValidation.Phone(r.Phone);
        if (!string.IsNullOrWhiteSpace(r.TaxId)) ContactValidation.TaxId(r.TaxId, affiliate.Country);

        var since = DateTime.UtcNow.AddHours(-1);
        var recent = _db.Proposals.Where(p => p.AffiliateId == affiliate.Id && p.Source == "store_request" && p.CreatedAt >= since);
        if (await recent.CountAsync() >= MaxPerStorePerHour)
            throw new ArgumentException("Estamos recibiendo muchas solicitudes. Intenta de nuevo en un rato.");
        if (await recent.CountAsync(p => (email != null && p.CustomerEmail == email) || (phone != null && p.CustomerPhone == phone)) >= MaxPerContactPerHour)
            throw new ArgumentException("Ya recibimos tus solicitudes recientes. Te contactaremos pronto.");

        var list = account?.PriceList;
        // Impuesto del documento: el ITBIS de Facturación si el negocio lo configuró, si no el de venta de siempre.
        var tax = await BusinessTax.ForDocumentsAsync(_db, affiliate);
        if (list?.TaxExempt == true) tax = tax.ForExempt(affiliate.Language);
        var taxRate = tax.LineRate;
        var proposal = new Proposal
        {
            AffiliateId = affiliate.Id,
            Source = "store_request",
            Status = "Draft",
            // La empresa es el cliente del documento; la persona va aparte para saludarla por su nombre.
            CustomerName = company ?? contactName!,
            ContactName = company is not null ? contactName : null,
            CustomerEmail = email,
            CustomerPhone = phone,
            Title = affiliate.Language == "en" ? $"Quote request · {company ?? contactName}" : $"Solicitud de cotización · {company ?? contactName}",
            // Description es lo que escribe el dueño para el cliente; el mensaje del cliente queda en notas internas.
            Description = null,
            Currency = string.IsNullOrWhiteSpace(affiliate.Currency) ? "USD" : affiliate.Currency.ToUpperInvariant(),
            Notes = BuildNotes(taxId, list?.Name, Clip(r.Message, 2000), affiliate.Language == "en"),
            StoreCustomerId = account?.StoreCustomerId,
        };
        ProposalDefaults.Apply(proposal, affiliate, tax);
        var lines = wanted.Where(w => items.ContainsKey(w.ItemId)).Select(w =>
        {
            var item = items[w.ItemId];
            return new ProposalItem
            {
                InventoryItemId = item.Id,
                Description = item.Name,
                Quantity = w.Qty,
                UnitPrice = PriceListPricing.Resolve(item.Id, item.UnitPrice, list),
                TaxRate = taxRate,
            };
        }).ToList();
        ProposalLines.Replace(proposal, lines, items.Keys.ToHashSet());

        // Cliente del CRM por llave: el de la cuenta (y se guarda el enlace). Un invitado tiene siempre su ficha nueva;
        // si su teléfono o correo coincide con otra, queda marcada como posible duplicado para que el dueño decida.
        var customer = account is not null
            ? await StoreAccounts.LinkCustomerAsync(_db, _customers, affiliate.Id, account.StoreCustomerId)
            : await CustomerDuplicates.CreateAsync(_db, _customers, affiliate.Id, company ?? contactName!, phone, email, taxId);
        proposal.CustomerId = customer?.Id;
        if (customer is not null && taxId is not null && string.IsNullOrWhiteSpace(customer.Rnc))
            customer.Rnc = taxId;

        _db.Proposals.Add(proposal);
        await _db.SaveChangesAsync();

        var who = company ?? contactName!;
        var dupName = customer?.PossibleDuplicateOfId is { } dupId
            ? await _db.Customers.AsNoTracking().Where(c => c.Id == dupId).Select(c => c.Name).FirstOrDefaultAsync()
            : null;
        await _owner.NotifyAsync(affiliate.Id, "quote_request",
            "Nueva solicitud de cotización",
            $"{who} pidió cotización de {proposal.Items.Count} producto(s)." + (dupName is null ? "" : $" Posible duplicado de {dupName} en Clientes."),
            "New quote request",
            $"{who} requested a quote for {proposal.Items.Count} product(s)." + (dupName is null ? "" : $" Possible duplicate of {dupName} in Customers."),
            "proposals", proposal.Id);

        return new QuoteRequestResultDto(true, proposal.Items.Count);
    }

    private static string? BuildNotes(string? taxId, string? priceList, string? message, bool en)
    {
        var parts = new List<string>();
        if (taxId is not null) parts.Add(en ? $"Tax ID: {taxId}" : $"RNC/ID fiscal: {taxId}");
        if (priceList is not null) parts.Add(en ? $"Price list: {priceList}" : $"Lista de precios: {priceList}");
        var head = parts.Count == 0 ? null : string.Join(" · ", parts);
        if (message is null) return head;
        var msg = en ? $"Customer message: {message}" : $"Mensaje del cliente: {message}";
        return head is null ? msg : $"{head}\n{msg}";
    }

    private static string? Clip(string? v, int max)
    {
        var t = v?.Trim();
        if (string.IsNullOrEmpty(t)) return null;
        return t.Length > max ? t[..max] : t;
    }
}
