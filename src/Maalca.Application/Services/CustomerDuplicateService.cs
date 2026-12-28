using Maalca.Application.Common.Interfaces;
using Maalca.Domain.Entities;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Application.Services;

/// <summary>
/// Fichas nuevas sin fundir por texto (decisión del 28 dic, plan de Brechen, C8): cuando llega alguien que no está
/// enlazado por llave (un invitado que cotiza, una cuenta de tienda sin CustomerId), se crea SU ficha. Si su teléfono o
/// correo coincide con otra ficha del negocio, la nueva queda marcada como posible duplicado de esa (llave
/// PossibleDuplicateOfId) y el dueño decide en Clientes: unirlas o dejarlas separadas. Así dos negocios que comparten
/// un correo ya no se funden solos en una ficha.
/// </summary>
public static class CustomerDuplicates
{
    public static async Task<Customer> CreateAsync(
        AppDbContext db, ICustomerService customers, Guid affiliateId, string name, string? phone, string? email, string? rnc = null)
    {
        var phoneClean = string.IsNullOrWhiteSpace(phone) ? null : phone.Trim();
        var emailClean = string.IsNullOrWhiteSpace(email) ? null : email.Trim().ToLowerInvariant();
        var existing = phoneClean is null && emailClean is null ? null : await customers.FindCustomerAsync(affiliateId, phoneClean, emailClean);
        var customer = new Customer
        {
            AffiliateId = affiliateId,
            Name = string.IsNullOrWhiteSpace(name) ? (phoneClean ?? emailClean ?? "—") : name.Trim(),
            Phone = phoneClean,
            Email = emailClean,
            Rnc = string.IsNullOrWhiteSpace(rnc) ? null : rnc.Trim(),
            Status = "Active",
            PossibleDuplicateOfId = existing?.Id,
        };
        db.Customers.Add(customer);
        await db.SaveChangesAsync();
        return customer;
    }
}

public record MergeCustomersRequest(Guid TargetId);

public interface ICustomerDuplicateService
{
    /// <summary>Une la ficha <paramref name="duplicateId"/> dentro de <paramref name="targetId"/>: todo lo que apuntaba a la
    /// duplicada pasa a la otra y la duplicada se borra. Null = alguna de las dos no es de este negocio. Lanza
    /// InvalidOperationException con el motivo si no se puede.</summary>
    Task<Customer?> MergeAsync(Guid affiliateId, Guid duplicateId, Guid targetId);
    /// <summary>"No es la misma": quita el aviso de posible duplicado.</summary>
    Task<bool> DismissAsync(Guid affiliateId, Guid customerId);
}

public class CustomerDuplicateService : ICustomerDuplicateService
{
    private readonly AppDbContext _db;

    public CustomerDuplicateService(AppDbContext db) => _db = db;

    public async Task<Customer?> MergeAsync(Guid affiliateId, Guid duplicateId, Guid targetId)
    {
        if (duplicateId == targetId) throw new InvalidOperationException("Elige otra ficha para unir.");
        var dup = await _db.Customers.FirstOrDefaultAsync(c => c.Id == duplicateId && c.AffiliateId == affiliateId);
        var target = await _db.Customers.FirstOrDefaultAsync(c => c.Id == targetId && c.AffiliateId == affiliateId);
        if (dup is null || target is null) return null;

        // Todo lo que apunta a Customers se mueve en una sola transacción, leído del modelo de EF: las llaves foráneas
        // configuradas (cuentas de tienda, contratos, la propia marca de duplicado…) y toda columna Guid "CustomerId"
        // (pedidos, citas, facturas, propuestas, pagos, paradas…; en este dominio CustomerId siempre es la ficha de
        // Clientes, aunque no todas tengan la FK declarada). Una tabla nueva con CustomerId queda cubierta sola.
        var byFk = _db.Model.GetEntityTypes()
            .SelectMany(et => et.GetForeignKeys()
                .Where(fk => fk.PrincipalEntityType.ClrType == typeof(Customer) && fk.Properties.Count == 1)
                .Select(fk => (Table: et.GetTableName(), Schema: et.GetSchema(), Column: fk.Properties[0].GetColumnName())));
        var byName = _db.Model.GetEntityTypes()
            .Where(et => et.ClrType != typeof(Customer))
            .SelectMany(et => et.GetProperties()
                .Where(pr => pr.Name == "CustomerId" && (pr.ClrType == typeof(Guid) || pr.ClrType == typeof(Guid?)))
                .Select(pr => (Table: et.GetTableName(), Schema: et.GetSchema(), Column: pr.GetColumnName())));
        var refs = byFk.Concat(byName)
            .Where(r => !string.IsNullOrEmpty(r.Table))
            .Distinct()
            .ToList();

        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            foreach (var (table, schema, column) in refs)
            {
                var qualified = schema is null ? $"\"{table}\"" : $"\"{schema}\".\"{table}\"";
                // Nombres de tabla y columna salen del modelo, no de la petición; los valores van como parámetros.
#pragma warning disable EF1002
                await _db.Database.ExecuteSqlRawAsync(
                    $"UPDATE {qualified} SET \"{column}\" = {{0}} WHERE \"{column}\" = {{1}}", targetId, duplicateId);
#pragma warning restore EF1002
            }

            // Se completan los huecos de la ficha que queda, sin pisar lo que el dueño ya escribió.
            target.Phone ??= dup.Phone;
            target.Email ??= dup.Email;
            target.Rnc ??= dup.Rnc;
            target.Address ??= dup.Address;
            if (target.GpsLat is null || target.GpsLng is null) { target.GpsLat = dup.GpsLat; target.GpsLng = dup.GpsLng; }
            // Condiciones comerciales: la duplicada se borra, así que lo que solo ella tenía se perdería.
            target.PriceListId ??= dup.PriceListId;
            target.CreditDays ??= dup.CreditDays;
            target.BillingCycle ??= dup.BillingCycle;
            target.DeliveryFrequency ??= dup.DeliveryFrequency;
            target.RouteId ??= dup.RouteId;
            target.TotalVisits += dup.TotalVisits;
            target.NoShows += dup.NoShows;
            if (dup.LastVisit is { } lv && (target.LastVisit is null || lv > target.LastVisit)) target.LastVisit = lv;
            if (!string.IsNullOrWhiteSpace(dup.Notes))
                target.Notes = string.IsNullOrWhiteSpace(target.Notes) ? dup.Notes : $"{target.Notes}\n{dup.Notes}";
            if (target.PossibleDuplicateOfId == duplicateId || target.PossibleDuplicateOfId == targetId) target.PossibleDuplicateOfId = null;
            target.UpdatedAt = DateTime.UtcNow;

            await _db.SaveChangesAsync();
            await _db.Customers.Where(c => c.Id == duplicateId && c.AffiliateId == affiliateId).ExecuteDeleteAsync();
            await tx.CommitAsync();
        }
        catch (Exception ex) when (ex is DbUpdateException or System.Data.Common.DbException)
        {
            await tx.RollbackAsync();
            throw new InvalidOperationException(
                "No se pudieron unir: las dos fichas tienen algo que solo puede ser de una (por ejemplo, dos cuentas de tienda). "
                + ex.GetBaseException().Message);
        }
        return target;
    }

    public async Task<bool> DismissAsync(Guid affiliateId, Guid customerId)
    {
        var n = await _db.Customers.Where(c => c.Id == customerId && c.AffiliateId == affiliateId)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.PossibleDuplicateOfId, (Guid?)null));
        return n > 0;
    }
}
