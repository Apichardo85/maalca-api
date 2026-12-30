using Maalca.Application.Common;
using Maalca.Application.Common.DTOs;
using Maalca.Application.Common.Interfaces;
using Maalca.Domain.Entities;
using Maalca.Domain.Enums;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Application.Services;

public interface IStoreAccountService
{
    // Cliente (sesión de Supabase; supabaseUserId = claim "sub")
    Task<StoreMeDto?> GetMeAsync(string slug, string supabaseUserId);
    Task<StoreMeDto?> JoinAsync(string slug, string supabaseUserId, string email, JoinStoreRequest request);
    Task<IReadOnlyList<MemberPriceDto>?> GetPricesAsync(string slug, string supabaseUserId);
    Task<IReadOnlyList<StoreOrderSummaryDto>?> GetMyOrdersAsync(string slug, string supabaseUserId);
    Task<IReadOnlyList<StoreProductDocumentsDto>?> GetMyDocumentsAsync(string slug, string supabaseUserId);
    Task<IReadOnlyList<StoreQuoteSummaryDto>?> GetMyQuotesAsync(string slug, string supabaseUserId);
    Task<StoreMeDto?> UpdateMyProfileAsync(string slug, string supabaseUserId, UpdateMyStoreProfileRequest request);

    // Dueño
    Task<IReadOnlyList<StoreCustomerDto>> ListAsync(Guid affiliateId);
    Task<StoreCustomerDto?> UpdateAsync(Guid affiliateId, Guid id, UpdateStoreCustomerRequest request);
    Task<bool> DeleteAsync(Guid affiliateId, Guid id);
    Task<StoreSettingsDto?> GetSettingsAsync(Guid affiliateId);
    Task<StoreSettingsDto?> UpdateSettingsAsync(Guid affiliateId, StoreSettingsDto request);

    // Ficha del cliente, POS y reportes
    Task<CustomerInsightsDto?> GetCustomerInsightsAsync(Guid affiliateId, Guid customerId);
    Task<CustomerPriceListDto?> GetCustomerPriceListAsync(Guid affiliateId, Guid customerId);
    Task<bool> ClearCustomerNoShowsAsync(Guid affiliateId, Guid customerId);
    Task<IReadOnlyList<CustomerSalesRowDto>> GetSalesReportAsync(Guid affiliateId, DateTime? from, DateTime? to);
}

/// <summary>
/// Cuentas de clientes DENTRO de una tienda (miembros/mayoristas). La identidad es la de Supabase (Google o enlace
/// por correo); la membresía, el estado y la lista de precios viven aquí, por tienda. Ver StoreCustomer.
/// </summary>
public class StoreAccountService : IStoreAccountService
{
    private readonly AppDbContext _db;
    private readonly IOwnerNotificationService _owner;
    private readonly IStoreAccountNotificationService _notify;

    private readonly ICustomerService _customers;

    public StoreAccountService(AppDbContext db, IOwnerNotificationService owner, IStoreAccountNotificationService notify, ICustomerService customers)
    {
        _db = db;
        _owner = owner;
        _notify = notify;
        _customers = customers;
    }

    /// <summary>Negocio publicado con cuentas de cliente (ver StoreAccounts.IsEnabled); si no, no hay cuentas.</summary>
    private async Task<(Affiliate? Affiliate, bool Enabled)> StoreAsync(string slug)
    {
        var (affiliate, enabled, _) = await StoreWithModulesAsync(slug);
        return (affiliate, enabled);
    }

    private async Task<(Affiliate? Affiliate, bool Enabled, string[] Modules)> StoreWithModulesAsync(string slug)
    {
        var affiliate = await _db.Affiliates.FirstOrDefaultAsync(a => a.Slug == slug && a.Published);
        if (affiliate is null) return (null, false, Array.Empty<string>());
        var modules = await ModuleAccess.GetActiveModulesAsync(_db, affiliate);
        return (affiliate, StoreAccounts.IsEnabled(modules), modules);
    }

    private Task<bool> IsStaffAsync(Guid affiliateId, string supabaseUserId) =>
        _db.UserAffiliateMaps.AsNoTracking().AnyAsync(m => m.AffiliateId == affiliateId && m.SupabaseUserId == supabaseUserId);

    public async Task<StoreMeDto?> GetMeAsync(string slug, string supabaseUserId)
    {
        var (affiliate, enabled, modules) = await StoreWithModulesAsync(slug);
        if (affiliate is null) return null;
        var mode = NormalizeMode(affiliate.StoreSignupMode);
        if (!enabled) return new StoreMeDto("unavailable", mode, null, null, null, null, null, null);

        var fields = StoreSignupFields.Resolve(affiliate, modules);
        var isStaff = await IsStaffAsync(affiliate.Id, supabaseUserId);
        var account = await _db.StoreCustomers.AsNoTracking().Include(c => c.PriceList)
            .FirstOrDefaultAsync(c => c.AffiliateId == affiliate.Id && c.SupabaseUserId == supabaseUserId);
        if (account is null)
            return new StoreMeDto("none", mode, affiliate.StoreSignupNote, null, null, null, null, null,
                SignupFields: fields, IsStaff: isStaff, Country: affiliate.Country);

        // La lista solo se informa si está activa: una lista pausada = precio público (igual que en el pedido).
        var list = account.Status == StoreAccounts.Approved && account.PriceList is { IsActive: true } pl ? pl : null;
        return new StoreMeDto(account.Status, mode, affiliate.StoreSignupNote, account.Name, account.Email,
            list?.Name, list?.DiscountPercent, list?.MinOrderAmount, list?.TaxExempt ?? false,
            account.Phone, account.BusinessName, account.TaxId,
            SignupFields: fields, IsStaff: isStaff, Country: affiliate.Country);
    }

    public async Task<StoreMeDto?> UpdateMyProfileAsync(string slug, string supabaseUserId, UpdateMyStoreProfileRequest r)
    {
        var (affiliate, _) = await StoreAsync(slug);
        if (affiliate is null) return null;
        var account = await _db.StoreCustomers
            .FirstOrDefaultAsync(c => c.AffiliateId == affiliate.Id && c.SupabaseUserId == supabaseUserId);
        if (account is null) return null;
        if (r.Name is not null)
        {
            var name = Clip(r.Name, 120);
            if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Escribe tu nombre.");
            account.Name = name;
        }
        if (r.Phone is not null) { ContactValidation.Phone(r.Phone); account.Phone = Clip(r.Phone, 30); }
        if (r.BusinessName is not null) account.BusinessName = Clip(r.BusinessName, 160);
        if (r.TaxId is not null) { ContactValidation.TaxId(r.TaxId, affiliate.Country); account.TaxId = Clip(r.TaxId, 40); }
        account.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return await GetMeAsync(slug, supabaseUserId);
    }

    public async Task<StoreMeDto?> JoinAsync(string slug, string supabaseUserId, string email, JoinStoreRequest request)
    {
        var (affiliate, enabled, modules) = await StoreWithModulesAsync(slug);
        if (affiliate is null) return null;
        if (!enabled) throw new ArgumentException("Esta tienda no tiene cuentas de cliente.");

        var name = Clip(request.Name, 120);
        if (name is null || name.Length < 2) throw new ArgumentException("Escribe tu nombre.");
        if (string.IsNullOrWhiteSpace(email)) throw new ArgumentException("Tu cuenta no tiene correo.");
        // El registro pide lo que el dueño configuró (o la regla de siempre): lo "off" se descarta aunque llegue, lo
        // "required" se exige aquí y no solo en la página.
        var r = ApplySignupFields(request, StoreSignupFields.Resolve(affiliate, modules), affiliate.Country);

        var existing = await _db.StoreCustomers
            .FirstOrDefaultAsync(c => c.AffiliateId == affiliate.Id && c.SupabaseUserId == supabaseUserId);
        if (existing is not null)
        {
            // Rechazado puede volver a pedir (queda pendiente otra vez); aprobado/pendiente no cambia nada.
            if (existing.Status == StoreAccounts.Rejected)
            {
                existing.Status = StoreAccounts.Pending;
                existing.Name = name;
                existing.Phone = Clip(r.Phone, 30);
                existing.BusinessName = Clip(r.BusinessName, 160);
                existing.TaxId = Clip(r.TaxId, 40);
                existing.Message = Clip(r.Message, 500);
                ApplyDelivery(existing, r);
                existing.UpdatedAt = DateTime.UtcNow;
                await _db.SaveChangesAsync();
                await NotifyOwnerAsync(affiliate, existing);
            }
            return await GetMeAsync(slug, supabaseUserId);
        }

        var open = NormalizeMode(affiliate.StoreSignupMode) == "open";
        var account = new StoreCustomer
        {
            AffiliateId = affiliate.Id,
            SupabaseUserId = supabaseUserId,
            Email = email.Trim().ToLowerInvariant(),
            Name = name,
            Phone = Clip(r.Phone, 30),
            BusinessName = Clip(r.BusinessName, 160),
            TaxId = Clip(r.TaxId, 40),
            Message = Clip(r.Message, 500),
            Status = open ? StoreAccounts.Approved : StoreAccounts.Pending,
            PriceListId = open ? affiliate.StoreDefaultPriceListId : null,
            ApprovedAt = open ? DateTime.UtcNow : null,
        };
        ApplyDelivery(account, r);
        _db.StoreCustomers.Add(account);
        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // Doble clic / dos pestañas: el índice único ya la creó. Se devuelve lo que hay.
            return await GetMeAsync(slug, supabaseUserId);
        }
        await LinkGuestOrdersAsync(affiliate.Id, account);
        if (open)
        {
            await EnsureCustomerAsync(account);
            await _notify.NotifyApprovedAsync(account, affiliate, await PriceListNameAsync(account.PriceListId));
        }
        if (!open) await NotifyOwnerAsync(affiliate, account);
        return await GetMeAsync(slug, supabaseUserId);
    }

    public async Task<IReadOnlyList<MemberPriceDto>?> GetPricesAsync(string slug, string supabaseUserId)
    {
        var (affiliate, enabled) = await StoreAsync(slug);
        if (affiliate is null) return null;
        if (!enabled) return Array.Empty<MemberPriceDto>();
        var resolved = await StoreAccounts.ResolveAsync(_db, affiliate.Id, supabaseUserId);
        var quoteOnly = StoreSaleModes.Normalize(affiliate.StoreSaleMode) == StoreSaleModes.Quote;
        // Modo cotización con precios ocultos para todos: tampoco los ven los miembros.
        if (quoteOnly && !affiliate.StoreQuoteShowPrices) return Array.Empty<MemberPriceDto>();
        var list = resolved?.PriceList;
        // En modo cotización el precio público no se publica; un miembro aprobado sin lista ve el precio base.
        var approvedWithoutList = quoteOnly && resolved is { Status: StoreAccounts.Approved } && list is null;
        if (list is null && !approvedWithoutList) return Array.Empty<MemberPriceDto>();

        // Mismo universo que el catálogo público: productos publicados y activos.
        var inventory = await _db.InventoryItems.AsNoTracking()
            .Where(i => i.AffiliateId == affiliate.Id && i.IsPubliclyVisible && i.Status == "Active")
            .Select(i => new { i.Id, Price = i.UnitPrice, i.PriceOnRequest }).ToListAsync();
        // Sin lista, el miembro ve el precio base, y un producto "precio bajo consulta" no tiene precio base que mostrar.
        if (list is null)
            return inventory.Where(i => !i.PriceOnRequest).Select(i => new MemberPriceDto(i.Id, i.Price)).ToList();
        var products = await _db.Products.AsNoTracking()
            .Where(p => p.AffiliateId == affiliate.Id && p.IsPubliclyVisible && p.Status == "Active")
            .Select(p => new { p.Id, p.Price }).ToListAsync();
        // Con lista, "precio bajo consulta" es para el público: si la lista le da al miembro un precio (fijo, o un
        // descuento sobre un precio base que exista), lo ve. Un precio de 0 no es un precio y no se publica.
        return inventory
            .Select(i => (i.PriceOnRequest, Dto: new MemberPriceDto(i.Id, PriceListPricing.Resolve(i.Id, i.Price, list))))
            .Where(x => !x.PriceOnRequest || x.Dto.Price > 0)
            .Select(x => x.Dto)
            .Concat(products.Select(p => new MemberPriceDto(p.Id, PriceListPricing.Resolve(p.Id, p.Price, list))))
            .ToList();
    }

    /// <summary>
    /// Mis cotizaciones: las propuestas de este negocio enlazadas a la cuenta por llave (StoreCustomerId). Un borrador
    /// sale como "received" sin monto ni enlace: el dueño todavía no la respondió y no se muestran números a medio armar.
    /// Una enviada con la vigencia vencida sale como "Expired" aunque nadie la haya abierto.
    /// </summary>
    public async Task<IReadOnlyList<StoreQuoteSummaryDto>?> GetMyQuotesAsync(string slug, string supabaseUserId)
    {
        var (affiliate, _) = await StoreAsync(slug);
        if (affiliate is null) return null;
        var accountId = await _db.StoreCustomers.AsNoTracking()
            .Where(c => c.AffiliateId == affiliate.Id && c.SupabaseUserId == supabaseUserId)
            .Select(c => (Guid?)c.Id).FirstOrDefaultAsync();
        if (accountId is null) return Array.Empty<StoreQuoteSummaryDto>();

        var now = DateTime.UtcNow;
        var rows = await _db.Proposals.AsNoTracking()
            .Where(p => p.AffiliateId == affiliate.Id && p.StoreCustomerId == accountId)
            .OrderByDescending(p => p.CreatedAt).Take(50)
            .Select(p => new { p.Id, p.Title, p.Status, p.Amount, p.Currency, p.CreatedAt, p.SentAt, p.ExpiresAt, p.Token, Lines = p.Items.Count })
            .ToListAsync();
        return rows.Select(p =>
        {
            var draft = p.Status == "Draft";
            var status = draft ? "received"
                : p.Status == "Sent" && p.ExpiresAt is { } exp && exp < now ? "Expired"
                : p.Status;
            return new StoreQuoteSummaryDto(p.Id, p.Title, status, draft ? null : p.Amount, p.Currency, p.Lines,
                p.CreatedAt, p.SentAt, p.ExpiresAt, draft ? null : p.Token);
        }).ToList();
    }

    /// <summary>
    /// Documentos públicos de lo que la cuenta compró (líneas de sus pedidos, por la llave StoreCustomerId) y de los
    /// equipos que tiene a su nombre (Asset.CustomerId de la ficha enlazada). Todo por llave; nada por texto.
    /// </summary>
    public async Task<IReadOnlyList<StoreProductDocumentsDto>?> GetMyDocumentsAsync(string slug, string supabaseUserId)
    {
        var (affiliate, _) = await StoreAsync(slug);
        if (affiliate is null) return null;
        var account = await _db.StoreCustomers.AsNoTracking()
            .Where(c => c.AffiliateId == affiliate.Id && c.SupabaseUserId == supabaseUserId)
            .Select(c => new { c.Id, c.CustomerId }).FirstOrDefaultAsync();
        if (account is null) return Array.Empty<StoreProductDocumentsDto>();
        var accountId = (Guid?)account.Id;

        var itemsJson = await _db.Orders.AsNoTracking()
            .Where(o => o.AffiliateId == affiliate.Id && o.StoreCustomerId == accountId && o.Status != OrderStatus.Canceled)
            .Select(o => o.ItemsJson).ToListAsync();
        var ids = itemsJson.SelectMany(j => JsonArrayField.Parse<OrderItemDto>(j))
            .Select(l => Guid.TryParse(l.ItemId, out var g) ? g : Guid.Empty)
            .Where(g => g != Guid.Empty).ToHashSet();
        if (account.CustomerId is { } customerId)
        {
            var owned = await _db.Assets.AsNoTracking()
                .Where(a => a.AffiliateId == affiliate.Id && a.CustomerId == customerId)
                .Select(a => a.InventoryItemId).Distinct().ToListAsync();
            ids.UnionWith(owned);
        }
        if (ids.Count == 0) return Array.Empty<StoreProductDocumentsDto>();

        var idList = ids.ToList();
        var docs = await _db.ProductDocuments.AsNoTracking()
            .Where(d => d.AffiliateId == affiliate.Id && d.IsPublic && idList.Contains(d.InventoryItemId))
            .OrderBy(d => d.SortOrder).ToListAsync();
        if (docs.Count == 0) return Array.Empty<StoreProductDocumentsDto>();
        var withDocs = docs.Select(d => d.InventoryItemId).Distinct().ToList();
        var names = await _db.InventoryItems.AsNoTracking()
            .Where(i => i.AffiliateId == affiliate.Id && withDocs.Contains(i.Id))
            .Select(i => new { i.Id, i.Name, i.NameEn }).ToDictionaryAsync(i => i.Id);

        return docs.GroupBy(d => d.InventoryItemId)
            .Where(g => names.ContainsKey(g.Key))
            .Select(g => new StoreProductDocumentsDto(g.Key, names[g.Key].Name, names[g.Key].NameEn,
                g.Where(d => d.Url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                 .Select(d => new ProductDocumentDto(d.Id, d.InventoryItemId, d.Kind, d.Name, d.NameEn, d.Url, d.ExpiresAt, d.IsPublic, d.SortOrder, d.IsDemo)).ToList()))
            .Where(x => x.Documents.Count > 0)
            .OrderBy(x => x.ProductName).ToList();
    }

    public async Task<IReadOnlyList<StoreOrderSummaryDto>?> GetMyOrdersAsync(string slug, string supabaseUserId)
    {
        var (affiliate, _) = await StoreAsync(slug);
        if (affiliate is null) return null;
        var account = await _db.StoreCustomers.AsNoTracking()
            .Where(c => c.AffiliateId == affiliate.Id && c.SupabaseUserId == supabaseUserId)
            .Select(c => new { c.Id }).FirstOrDefaultAsync();
        if (account is null) return Array.Empty<StoreOrderSummaryDto>();
        // Solo por llave. Los pedidos de invitado se enlazan una vez, al crear la cuenta (LinkGuestOrdersAsync).
        var accountId = (Guid?)account.Id;

        var orders = await _db.Orders.AsNoTracking()
            .Where(o => o.AffiliateId == affiliate.Id && o.StoreCustomerId == accountId)
            .OrderByDescending(o => o.CreatedAt).Take(50)
            .Select(o => new { o.Id, o.CreatedAt, o.Status, o.Total, o.Currency, o.ItemsJson, o.FulfillmentType, o.TrackingToken, o.PriceListName, o.ShippingCarrier, o.TrackingNumber, o.PaymentMethod, o.CollectedAt })
            .ToListAsync();
        var parsed = orders.Select(o => (Order: o, Lines: JsonArrayField.Parse<OrderItemDto>(o.ItemsJson))).ToList();
        // Transportista propio por la llave Shipment → Carrier; el pedido solo guarda el código de la lista fija.
        var carrierNames = await ShipmentService.CarrierNamesAsync(_db, orders.Select(o => o.Id).ToList());

        // Miniaturas: la foto actual de cada producto (inventario o producto), una sola consulta por tabla.
        var ids = parsed.SelectMany(p => p.Lines).Select(l => Guid.TryParse(l.ItemId, out var g) ? g : Guid.Empty)
            .Where(g => g != Guid.Empty).Distinct().ToList();
        var images = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (ids.Count > 0)
        {
            var inv = await _db.InventoryItems.AsNoTracking()
                .Where(i => i.AffiliateId == affiliate.Id && ids.Contains(i.Id) && i.ImageUrl != null)
                .Select(i => new { i.Id, i.ImageUrl }).ToListAsync();
            var prod = await _db.Products.AsNoTracking()
                .Where(p => p.AffiliateId == affiliate.Id && ids.Contains(p.Id) && p.ImageUrl != null)
                .Select(p => new { p.Id, p.ImageUrl }).ToListAsync();
            foreach (var i in inv) images[i.Id.ToString()] = i.ImageUrl!;
            foreach (var p in prod) images.TryAdd(p.Id.ToString(), p.ImageUrl!);
        }

        return parsed.Select(p =>
        {
            var o = p.Order;
            return new StoreOrderSummaryDto(
                o.Id, o.CreatedAt, o.Status.ToString(), o.Total, o.Currency,
                p.Lines.Sum(i => i.Qty),
                o.FulfillmentType, o.TrackingToken, o.PriceListName,
                p.Lines.Select(i => new StoreOrderLineDto(i.ItemId, i.Name, i.Qty, i.Price,
                    images.TryGetValue(i.ItemId ?? string.Empty, out var img) ? img : null)).ToList(),
                carrierNames.TryGetValue(o.Id, out var carrierName) ? carrierName : o.ShippingCarrier, o.TrackingNumber,
                IsPurchase(o.Status, o.PaymentMethod, o.CollectedAt));
        }).ToList();
    }

    /// <summary>Quita al miembro de la tienda. Sus pedidos se conservan (solo pierden el enlace a la cuenta); si vuelve, pide acceso de nuevo.</summary>
    public async Task<bool> DeleteAsync(Guid affiliateId, Guid id)
    {
        var account = await _db.StoreCustomers.FirstOrDefaultAsync(c => c.AffiliateId == affiliateId && c.Id == id);
        if (account is null) return false;
        await _db.Orders
            .Where(o => o.AffiliateId == affiliateId && o.StoreCustomerId == id)
            .ExecuteUpdateAsync(set => set.SetProperty(o => o.StoreCustomerId, (Guid?)null));
        _db.StoreCustomers.Remove(account);
        await _db.SaveChangesAsync();
        return true;
    }

    public async Task<IReadOnlyList<StoreCustomerDto>> ListAsync(Guid affiliateId)
    {
        var accounts = await _db.StoreCustomers.AsNoTracking().Include(c => c.PriceList)
            .Where(c => c.AffiliateId == affiliateId)
            .OrderBy(c => c.Status == StoreAccounts.Pending ? 0 : c.Status == StoreAccounts.Approved ? 1 : 2)
            .ThenByDescending(c => c.CreatedAt)
            .ToListAsync();
        var ids = accounts.Select(a => (Guid?)a.Id).ToList();
        var counts = await _db.Orders.AsNoTracking()
            .Where(o => o.AffiliateId == affiliateId && ids.Contains(o.StoreCustomerId))
            .GroupBy(o => o.StoreCustomerId)
            .Select(g => new { Id = g.Key, Count = g.Count() })
            .ToListAsync();
        var byId = counts.Where(c => c.Id != null).ToDictionary(c => c.Id!.Value, c => c.Count);
        return accounts.Select(a => ToDto(a, byId.GetValueOrDefault(a.Id))).ToList();
    }

    public async Task<StoreCustomerDto?> UpdateAsync(Guid affiliateId, Guid id, UpdateStoreCustomerRequest r)
    {
        var account = await _db.StoreCustomers.Include(c => c.PriceList)
            .FirstOrDefaultAsync(c => c.Id == id && c.AffiliateId == affiliateId);
        if (account is null) return null;

        var justApproved = false;
        if (r.Status is not null)
        {
            var status = r.Status.Trim().ToLowerInvariant();
            if (status is not (StoreAccounts.Pending or StoreAccounts.Approved or StoreAccounts.Rejected))
                throw new ArgumentException("Estado inválido.");
            justApproved = status == StoreAccounts.Approved && account.Status != StoreAccounts.Approved;
            if (justApproved) account.ApprovedAt = DateTime.UtcNow;
            account.Status = status;
            if (justApproved)
            {
                if (r.LinkCustomerId is { } want && !await _db.Customers.AnyAsync(c => c.Id == want && c.AffiliateId == affiliateId))
                    throw new ArgumentException("Ese cliente no es de este negocio.");
                await EnsureCustomerAsync(account, r.LinkCustomerId);
            }
        }
        // Miembro ya aprobado que quedó sin ficha (el relleno de llaves lo dejó ambiguo): el dueño lo enlaza a mano.
        if (!justApproved && r.LinkCustomerId is { } link && account.Status == StoreAccounts.Approved && account.CustomerId is null)
        {
            if (!await _db.Customers.AnyAsync(c => c.Id == link && c.AffiliateId == affiliateId))
                throw new ArgumentException("Ese cliente no es de este negocio.");
            await EnsureCustomerAsync(account, link);
        }
        if (r.ClearPriceList) account.PriceListId = null;
        else if (r.PriceListId is { } listId)
        {
            var owned = await _db.PriceLists.AnyAsync(l => l.Id == listId && l.AffiliateId == affiliateId);
            if (!owned) throw new ArgumentException("Esa lista no es de este negocio.");
            account.PriceListId = listId;
        }
        if (r.Notes is not null) account.Notes = Clip(r.Notes, 1000);
        account.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        await _db.Entry(account).Reference(c => c.PriceList).LoadAsync();

        // Después de guardar (y con la lista ya cargada), se le avisa al cliente: la tienda le
        // prometió "te avisamos cuando te aprueben".
        if (justApproved)
        {
            var affiliate = await _db.Affiliates.FirstOrDefaultAsync(a => a.Id == affiliateId);
            if (affiliate is not null) await _notify.NotifyApprovedAsync(account, affiliate, account.PriceList?.Name);
        }

        var orders = await _db.Orders.CountAsync(o => o.AffiliateId == affiliateId && o.StoreCustomerId == account.Id);
        return ToDto(account, orders);
    }

    private async Task<string?> PriceListNameAsync(Guid? priceListId) =>
        priceListId is null ? null : await _db.PriceLists.Where(l => l.Id == priceListId).Select(l => l.Name).FirstOrDefaultAsync();

    // Un mayorista aprobado es un cliente del negocio: hasta ahora vivía solo en "Miembros de
    // tienda" y la pantalla de Clientes salía vacía, así que no se le podía facturar ni cobrarle
    // en el punto de venta sin volver a escribirlo a mano. Se da de alta (o se actualiza) al
    // aprobarlo. Falla abierto: si esto revienta, la aprobación ya está guardada.
    private async Task EnsureCustomerAsync(StoreCustomer account, Guid? linkToCustomerId = null)
    {
        try
        {
            var email = account.Email.Trim().ToLowerInvariant();
            var name = string.IsNullOrWhiteSpace(account.BusinessName) ? account.Name : account.BusinessName!;
            // Solo por llave: la que ya tiene la cuenta, o la ficha que el dueño eligió al aprobar ("Enlazar con
            // cliente existente"). Sin ninguna, se crea su ficha; si el contacto coincide con otra, queda marcada como
            // posible duplicado para que el dueño decida en Clientes (nunca se funde sola por correo).
            // La elección del dueño manda: una cuenta pendiente que ya cotizó tiene una ficha creada sola.
            var previousId = account.CustomerId;
            var linkId = linkToCustomerId ?? previousId;
            Customer? existing = linkId is { } lid
                ? await _db.Customers.FirstOrDefaultAsync(c => c.Id == lid && c.AffiliateId == account.AffiliateId)
                : null;
            var duplicateOf = existing is null
                ? (await _customers.FindCustomerAsync(account.AffiliateId, account.Phone, email))?.Id
                : null;

            if (existing is null)
            {
                var created = new Customer
                {
                    AffiliateId = account.AffiliateId,
                    Name = Clip(name, 160) ?? account.Name,
                    Email = email,
                    Phone = account.Phone,
                    Rnc = Clip(account.TaxId, 40),
                    Address = account.Address,
                    GpsLat = account.GpsLat,
                    GpsLng = account.GpsLng,
                    DeliveryFrequency = account.DeliveryFrequency,
                    Status = "Active",
                    PossibleDuplicateOfId = duplicateOf,
                };
                _db.Customers.Add(created);
                account.CustomerId = created.Id;
            }
            else
            {
                account.CustomerId = existing.Id;
                // No se pisa lo que el dueño haya escrito a mano: solo se rellenan los huecos.
                if (string.IsNullOrWhiteSpace(existing.Phone)) existing.Phone = account.Phone;
                if (string.IsNullOrWhiteSpace(existing.Address)) existing.Address = account.Address;
                if (existing.GpsLat is null || existing.GpsLng is null) { existing.GpsLat = account.GpsLat; existing.GpsLng = account.GpsLng; }
                if (string.IsNullOrWhiteSpace(existing.Rnc)) existing.Rnc = Clip(account.TaxId, 40);
                if (string.IsNullOrWhiteSpace(existing.DeliveryFrequency)) existing.DeliveryFrequency = account.DeliveryFrequency;
                existing.Status = "Active";
                existing.UpdatedAt = DateTime.UtcNow;
            }
            await _db.SaveChangesAsync();
            if (linkToCustomerId is { } chosen && previousId is { } old && old != chosen)
                await MoveAccountRecordsAsync(account, old, chosen);
        }
        catch (DbUpdateException)
        {
            // Carrera entre dos aprobaciones: el cliente ya existe y no hay nada que hacer.
        }
    }

    /// <summary>
    /// El dueño enlazó la cuenta con otra ficha: lo que hizo esta cuenta (por su llave StoreCustomerId) pasa a la elegida.
    /// La ficha anterior no se borra; queda como posible duplicado para que el dueño la una o la separe en Clientes.
    /// </summary>
    private async Task MoveAccountRecordsAsync(StoreCustomer account, Guid oldId, Guid newId)
    {
        await _db.Proposals.Where(p => p.AffiliateId == account.AffiliateId && p.StoreCustomerId == account.Id && p.CustomerId == oldId)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.CustomerId, (Guid?)newId));
        await _db.Orders.Where(o => o.AffiliateId == account.AffiliateId && o.StoreCustomerId == account.Id && o.CustomerId == oldId)
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.CustomerId, (Guid?)newId));
        await _db.Customers.Where(c => c.Id == oldId && c.AffiliateId == account.AffiliateId)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.PossibleDuplicateOfId, (Guid?)newId));
    }

    public async Task<StoreSettingsDto?> GetSettingsAsync(Guid affiliateId)
    {
        var a = await _db.Affiliates.AsNoTracking().FirstOrDefaultAsync(x => x.Id == affiliateId);
        if (a is null) return null;
        var modules = await ModuleAccess.GetActiveModulesAsync(_db, a);
        return new StoreSettingsDto(NormalizeMode(a.StoreSignupMode), a.StoreDefaultPriceListId, a.StoreSignupNote,
            StoreSignupFields.Resolve(a, modules), StoreSignupFields.Parse(a.StoreSignupFields) is not null);
    }

    public async Task<StoreSettingsDto?> UpdateSettingsAsync(Guid affiliateId, StoreSettingsDto r)
    {
        var a = await _db.Affiliates.FirstOrDefaultAsync(x => x.Id == affiliateId);
        if (a is null) return null;
        var mode = r.SignupMode?.Trim().ToLowerInvariant();
        if (mode is not ("approval" or "open")) throw new ArgumentException("Modo de registro inválido.");
        if (r.DefaultPriceListId is { } listId && !await _db.PriceLists.AnyAsync(l => l.Id == listId && l.AffiliateId == affiliateId))
            throw new ArgumentException("Esa lista no es de este negocio.");
        a.StoreSignupMode = mode;
        a.StoreDefaultPriceListId = r.DefaultPriceListId;
        a.StoreSignupNote = Clip(r.SignupNote, 500);
        // Fields null = no se toca lo guardado (un panel viejo que no lo manda no borra la configuración).
        if (r.Fields is not null) a.StoreSignupFields = StoreSignupFields.Serialize(StoreSignupFields.Validate(r.Fields));
        a.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return await GetSettingsAsync(affiliateId);
    }

    private async Task NotifyOwnerAsync(Affiliate affiliate, StoreCustomer c)
    {
        var who = string.IsNullOrWhiteSpace(c.BusinessName) ? c.Name : $"{c.Name} · {c.BusinessName}";
        await _owner.NotifyAsync(affiliate.Id, "member_request",
            "Nueva solicitud de membresía", who,
            "New membership request", who,
            "price-lists", c.Id);
    }

    private static readonly string[] DeliveryFrequencies = { "daily", "weekly", "on_demand" };

    /// <summary>Aplica la configuración del registro a lo que mandó el cliente: descarta lo "off", exige lo "required" y
    /// valida teléfono y RNC. Devuelve la solicitud que se guarda.</summary>
    private static JoinStoreRequest ApplySignupFields(JoinStoreRequest r, StoreSignupFieldsDto f, string? country)
    {
        static string? Keep(string state, string? v) => state == StoreSignupFields.Off ? null : v;
        var clean = r with
        {
            Phone = Keep(f.Phone, r.Phone),
            BusinessName = Keep(f.BusinessName, r.BusinessName),
            TaxId = Keep(f.TaxId, r.TaxId),
            Message = Keep(f.Message, r.Message),
            Address = Keep(f.Address, r.Address),
            GpsLat = f.Address == StoreSignupFields.Off ? null : r.GpsLat,
            GpsLng = f.Address == StoreSignupFields.Off ? null : r.GpsLng,
            DeliveryFrequency = Keep(f.DeliveryFrequency, r.DeliveryFrequency),
            WantsCredit = f.Credit != StoreSignupFields.Off && r.WantsCredit,
        };
        static bool Missing(string? v) => string.IsNullOrWhiteSpace(v);
        if (f.BusinessName == StoreSignupFields.Required && Missing(clean.BusinessName))
            throw new ArgumentException("Escribe el nombre de tu negocio. / Enter your business name.");
        if (f.Phone == StoreSignupFields.Required && Missing(clean.Phone))
            throw new ArgumentException("Escribe tu teléfono. / Enter your phone.");
        if (f.TaxId == StoreSignupFields.Required && Missing(clean.TaxId))
            throw new ArgumentException("Escribe tu RNC o Tax ID. / Enter your tax ID.");
        if (f.Address == StoreSignupFields.Required && Missing(clean.Address) && (clean.GpsLat is null || clean.GpsLng is null))
            throw new ArgumentException("Escribe tu dirección de entrega o comparte tu ubicación. / Enter a delivery address or share your location.");
        if (f.DeliveryFrequency == StoreSignupFields.Required && Missing(clean.DeliveryFrequency))
            throw new ArgumentException("Elige cada cuánto necesitas entrega. / Choose a delivery frequency.");
        if (f.Message == StoreSignupFields.Required && Missing(clean.Message))
            throw new ArgumentException("Escribe un mensaje para el negocio. / Write a message to the business.");
        ContactValidation.Phone(clean.Phone);
        ContactValidation.TaxId(clean.TaxId, country);
        return clean;
    }

    /// <summary>Datos de entrega que pide el registro de un negocio con reparto. Todo opcional; lo inválido se descarta en vez de
    /// rechazar la solicitud (el cliente no debe quedarse sin registrarse por un GPS raro).</summary>
    private static void ApplyDelivery(StoreCustomer account, JoinStoreRequest r)
    {
        account.Address = Clip(r.Address, 250);
        var coordsOk = r.GpsLat is >= -90 and <= 90 && r.GpsLng is >= -180 and <= 180;
        account.GpsLat = coordsOk ? Math.Round(r.GpsLat!.Value, 6) : null;
        account.GpsLng = coordsOk ? Math.Round(r.GpsLng!.Value, 6) : null;
        account.DeliveryFrequency = r.DeliveryFrequency is not null && DeliveryFrequencies.Contains(r.DeliveryFrequency) ? r.DeliveryFrequency : null;
        account.WantsCredit = r.WantsCredit;
    }

    private static StoreCustomerDto ToDto(StoreCustomer c, int orders) => new(
        c.Id, c.Name, c.Email, c.Phone, c.BusinessName, c.TaxId, c.Message, c.Status,
        c.PriceListId, c.PriceList?.Name, c.Notes, c.CreatedAt, c.ApprovedAt, orders,
        c.Address, c.GpsLat, c.GpsLng, c.DeliveryFrequency, c.WantsCredit, c.CustomerId);

    private static string NormalizeMode(string? mode) => mode == "open" ? "open" : "approval";

    private static string? Clip(string? v, int max)
    {
        var t = v?.Trim();
        if (string.IsNullOrEmpty(t)) return null;
        return t.Length > max ? t[..max] : t;
    }

    // ── Ficha del cliente / POS / reportes ─────────────────────────────────────────────────────

    /// <summary>Un pedido cuenta como compra si no está cancelado ni pendiente y, si se paga en el local, ya se cobró
    /// (mismo criterio que "Gastado" en la ficha).</summary>
    private static bool IsPurchase(OrderStatus status, string? paymentMethod, DateTime? collectedAt) =>
        (status is OrderStatus.Paid or OrderStatus.Preparing or OrderStatus.Ready or OrderStatus.Fulfilled)
        && !((paymentMethod == "PayAtPickup" || paymentMethod == "PayAtTable") && collectedAt is null);

    /// <summary>Cuenta de tienda de un cliente del CRM, solo por llave (StoreCustomer.CustomerId). Las cuentas viejas
    /// sin la llave se rellenan una vez con el SQL de la fase 3 (scripts/sql/2026-12-28-llaves-tienda.sql).</summary>
    private Task<StoreCustomer?> AccountForCustomerAsync(Guid affiliateId, Guid customerId, string? _ = null) =>
        _db.StoreCustomers.AsNoTracking().Include(c => c.PriceList)
            .FirstOrDefaultAsync(c => c.AffiliateId == affiliateId && c.CustomerId == customerId);

    /// <summary>
    /// Pedidos que hizo como invitado antes de tener cuenta: se enlazan una sola vez, al crear la cuenta, con el correo
    /// que Supabase ya verificó, y la llave queda guardada en Order.StoreCustomerId. Desde ahí "Mis pedidos" lee solo por
    /// llave. Falla abierto: si esto revienta, la cuenta ya está creada.
    /// </summary>
    private async Task LinkGuestOrdersAsync(Guid affiliateId, StoreCustomer account)
    {
        var email = account.Email?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(email)) return;
        try
        {
            var accountId = (Guid?)account.Id;
            await _db.Orders
                .Where(o => o.AffiliateId == affiliateId && o.StoreCustomerId == null
                            && o.CustomerEmail != null && o.CustomerEmail.ToLower() == email)
                .ExecuteUpdateAsync(set => set.SetProperty(o => o.StoreCustomerId, accountId));
        }
        catch (Exception) { /* sin pedidos enlazados; no tumba el registro */ }
    }

    public async Task<CustomerInsightsDto?> GetCustomerInsightsAsync(Guid affiliateId, Guid customerId)
    {
        var customer = await _db.Customers.AsNoTracking()
            .Where(c => c.Id == customerId && c.AffiliateId == affiliateId)
            .Select(c => new { c.Email, c.NoShows }).FirstOrDefaultAsync();
        if (customer is null) return null;

        var account = await AccountForCustomerAsync(affiliateId, customerId, customer.Email);
        var accountDto = account is null ? null : new CustomerStoreAccountDto(
            account.Id, account.Status, account.BusinessName, account.TaxId, account.PriceListId, account.PriceList?.Name);

        var raw = await _db.Orders.AsNoTracking()
            .Where(o => o.AffiliateId == affiliateId && o.CustomerId == customerId)
            .OrderByDescending(o => o.CreatedAt)
            .Select(o => new { o.Id, o.CreatedAt, o.Status, o.Total, o.PaymentMethod, o.CollectedAt, o.ItemsJson })
            .ToListAsync();

        var orders = raw.Select(o => new
        {
            o.Id, o.CreatedAt, o.Status, o.Total,
            Counted = IsPurchase(o.Status, o.PaymentMethod, o.CollectedAt),
            Lines = JsonArrayField.Parse<OrderItemDto>(o.ItemsJson),
        }).ToList();
        var bought = orders.Where(o => o.Counted).OrderBy(o => o.CreatedAt).ToList();
        var spent = bought.Sum(o => o.Total);
        double? avgDays = bought.Count > 1
            ? (bought[^1].CreatedAt - bought[0].CreatedAt).TotalDays / (bought.Count - 1)
            : null;
        var stats = new CustomerStatsDto(
            orders.Count(o => o.Status != OrderStatus.Canceled), bought.Count, spent,
            bought.Count > 0 ? Math.Round(spent / bought.Count, 2) : 0,
            bought.FirstOrDefault()?.CreatedAt, bought.LastOrDefault()?.CreatedAt,
            avgDays is null or < 1 ? null : Math.Round(avgDays.Value, 1));

        // Últimos 12 meses (incluye meses en cero para que la gráfica no salte).
        var now = DateTime.UtcNow;
        var monthly = Enumerable.Range(0, 12).Select(i => new DateTime(now.Year, now.Month, 1).AddMonths(i - 11))
            .Select(m => new CustomerMonthDto(
                m.ToString("yyyy-MM"),
                bought.Where(o => o.CreatedAt.Year == m.Year && o.CreatedAt.Month == m.Month).Sum(o => o.Total),
                bought.Count(o => o.CreatedAt.Year == m.Year && o.CreatedAt.Month == m.Month)))
            .ToList();

        var top = bought.SelectMany(o => o.Lines.Select(l => new { l.Name, l.Qty, Amount = l.Price * l.Qty, o.CreatedAt }))
            .GroupBy(l => l.Name)
            .Select(g => new CustomerTopProductDto(g.Key, g.Sum(x => x.Qty), g.Sum(x => x.Amount), g.Max(x => x.CreatedAt)))
            .OrderByDescending(p => p.Qty).ThenByDescending(p => p.Amount)
            .Take(10).ToList();

        var detail = orders.Take(100).Select(o => new CustomerOrderDetailDto(
            o.Id, o.CreatedAt, o.Status.ToString(), o.Total, o.Counted,
            o.Lines.Select(l => new CustomerOrderLineDto(l.Name, l.Qty, l.Price)).ToList())).ToList();

        return new CustomerInsightsDto(accountDto, stats, monthly, top, detail, customer.NoShows);
    }

    /// <summary>Quita las marcas "No vino" del cliente para que pueda volver a pedir pagando al recoger.</summary>
    public async Task<bool> ClearCustomerNoShowsAsync(Guid affiliateId, Guid customerId)
    {
        var customer = await _db.Customers.FirstOrDefaultAsync(c => c.Id == customerId && c.AffiliateId == affiliateId);
        if (customer is null) return false;
        customer.NoShows = 0;
        customer.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return true;
    }

    public async Task<CustomerPriceListDto?> GetCustomerPriceListAsync(Guid affiliateId, Guid customerId)
    {
        var email = await _db.Customers.AsNoTracking()
            .Where(c => c.Id == customerId && c.AffiliateId == affiliateId)
            .Select(c => c.Email).FirstOrDefaultAsync();
        var account = await AccountForCustomerAsync(affiliateId, customerId, email);
        if (account is null || account.Status != StoreAccounts.Approved || account.PriceListId is not { } listId) return null;
        var list = await PriceListPricing.LoadAsync(_db, affiliateId, listId);
        if (list is null) return null;

        // Todo el catálogo (el POS vende también lo no publicado).
        var inventory = await _db.InventoryItems.AsNoTracking()
            .Where(i => i.AffiliateId == affiliateId && i.Status == "Active")
            .Select(i => new { i.Id, Price = i.UnitPrice }).ToListAsync();
        var products = await _db.Products.AsNoTracking()
            .Where(p => p.AffiliateId == affiliateId && p.Status == "Active")
            .Select(p => new { p.Id, p.Price }).ToListAsync();
        var prices = inventory.Select(i => new MemberPriceDto(i.Id, PriceListPricing.Resolve(i.Id, i.Price, list)))
            .Concat(products.Select(p => new MemberPriceDto(p.Id, PriceListPricing.Resolve(p.Id, p.Price, list))))
            .ToList();
        return new CustomerPriceListDto(list.Name, list.MinOrderAmount, list.TaxExempt, prices);
    }

    public async Task<IReadOnlyList<CustomerSalesRowDto>> GetSalesReportAsync(Guid affiliateId, DateTime? from, DateTime? to)
    {
        var q = _db.Orders.AsNoTracking().Where(o => o.AffiliateId == affiliateId && o.CustomerId != null);
        if (from is { } f) q = q.Where(o => o.CreatedAt >= f);
        if (to is { } t) q = q.Where(o => o.CreatedAt < t.Date.AddDays(1));
        var raw = await q.Select(o => new { CustomerId = o.CustomerId!.Value, o.Status, o.Total, o.PaymentMethod, o.CollectedAt, o.CreatedAt })
            .ToListAsync();
        var bought = raw.Where(o => IsPurchase(o.Status, o.PaymentMethod, o.CollectedAt)).ToList();
        var ids = bought.Select(o => o.CustomerId).Distinct().ToList();
        var customers = await _db.Customers.AsNoTracking()
            .Where(c => c.AffiliateId == affiliateId && ids.Contains(c.Id))
            .Select(c => new { c.Id, c.Name, c.Email, c.Phone }).ToListAsync();
        // Empresa de la cuenta de tienda, por llave (StoreCustomer.CustomerId).
        var business = await _db.StoreCustomers.AsNoTracking()
            .Where(s => s.AffiliateId == affiliateId && s.CustomerId != null && ids.Contains(s.CustomerId!.Value))
            .Select(s => new { CustomerId = s.CustomerId!.Value, s.BusinessName }).ToListAsync();

        return bought.GroupBy(o => o.CustomerId).Select(g =>
        {
            var c = customers.FirstOrDefault(x => x.Id == g.Key);
            var biz = business.FirstOrDefault(b => b.CustomerId == g.Key)?.BusinessName;
            var spent = g.Sum(o => o.Total);
            return new CustomerSalesRowDto(g.Key, c?.Name ?? "—", c?.Email, c?.Phone, biz,
                g.Count(), spent, Math.Round(spent / g.Count(), 2), g.Max(o => o.CreatedAt));
        }).OrderByDescending(r => r.Spent).ToList();
    }
}
