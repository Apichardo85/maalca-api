using Maalca.Application.Common.Interfaces;
using Maalca.Domain.Entities;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Application.Common;

/// <summary>
/// Resuelve la lista de precios de un cliente con sesión en una tienda — lo usan el pedido (OrderService) y los
/// precios de miembro (StoreAccountService), así lo que el cliente ve es lo que se cobra. Solo cuenta una cuenta
/// APROBADA, con lista ACTIVA, en una tienda con el módulo "pricelists" activo; cualquier otra cosa = precio público.
/// </summary>
public static class StoreAccounts
{
    public const string ModuleToken = "pricelists";

    /// <summary>
    /// ¿El negocio tiene cuentas de cliente? Con listas de precio (tienda) o con Embarques, donde quien envía se registra
    /// para reclamar su solicitud y tener el precio de registrado; "pricelists" no existe para ese tipo de negocio.
    /// </summary>
    public static bool IsEnabled(IEnumerable<string> activeModules) =>
        activeModules.Any(m => m.Equals(ModuleToken, StringComparison.OrdinalIgnoreCase)
            || m.Equals(Pickups.ModuleToken, StringComparison.OrdinalIgnoreCase));

    public const string Pending = "pending";
    public const string Approved = "approved";
    public const string Rejected = "rejected";

    public sealed record ResolvedAccount(Guid StoreCustomerId, string Status, PriceListContext? PriceList);

    public static async Task<ResolvedAccount?> ResolveAsync(AppDbContext db, Guid affiliateId, string supabaseUserId)
    {
        if (string.IsNullOrWhiteSpace(supabaseUserId)) return null;
        var account = await db.StoreCustomers.AsNoTracking()
            .Where(c => c.AffiliateId == affiliateId && c.SupabaseUserId == supabaseUserId)
            .Select(c => new { c.Id, c.Status, c.PriceListId })
            .FirstOrDefaultAsync();
        if (account is null) return null;
        var list = account.Status == Approved && account.PriceListId is { } listId
            ? await PriceListPricing.LoadAsync(db, affiliateId, listId)
            : null;
        return new ResolvedAccount(account.Id, account.Status, list);
    }

    /// <summary>
    /// Cliente del CRM de una cuenta de tienda, por llave. Si la cuenta ya tiene CustomerId se usa ese; si no, se le crea
    /// su ficha (marcada como posible duplicado si el contacto coincide con otra) y se guarda la llave en la cuenta.
    /// Lo usan el pedido y la solicitud de cotización.
    /// </summary>
    public static async Task<Customer?> LinkCustomerAsync(AppDbContext db, ICustomerService customers, Guid affiliateId, Guid storeCustomerId)
    {
        var account = await db.StoreCustomers
            .FirstOrDefaultAsync(c => c.Id == storeCustomerId && c.AffiliateId == affiliateId);
        if (account is null) return null;
        if (account.CustomerId is { } linked)
        {
            var byKey = await db.Customers.FirstOrDefaultAsync(c => c.Id == linked && c.AffiliateId == affiliateId);
            if (byKey is not null) return byKey;
        }
        var email = string.IsNullOrWhiteSpace(account.Email) ? null : account.Email.Trim().ToLowerInvariant();
        if (email is null) return null;
        var name = !string.IsNullOrWhiteSpace(account.BusinessName) ? account.BusinessName!.Trim()
            : !string.IsNullOrWhiteSpace(account.Name) ? account.Name.Trim() : email;
        var phone = string.IsNullOrWhiteSpace(account.Phone) ? null : account.Phone.Trim();
        // Sin llave: ficha propia (no se funde por correo); si coincide con otra, queda como posible duplicado.
        var customer = await Maalca.Application.Services.CustomerDuplicates.CreateAsync(db, customers, affiliateId, name, phone, email, account.TaxId);
        account.CustomerId = customer.Id;
        await db.SaveChangesAsync();
        return customer;
    }
}
