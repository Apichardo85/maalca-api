using Maalca.Application.Services;
using Maalca.Domain.Entities;
using Maalca.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Tests.Integration;

/// <summary>Fichas que no se funden solas por correo (plan de Brechen, C8): posible duplicado, unir y separar.</summary>
public class CustomerDuplicateTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    private async Task<Guid> NewStoreAsync()
    {
        await using var db = database.NewContext();
        var a = new Affiliate
        {
            Id = Guid.NewGuid(), Name = "Distribuidora Ejemplo", Slug = $"d-{Guid.NewGuid():N}", BusinessType = BusinessType.Retail,
            Published = true, IsActive = true, Settings = "{}", Country = "DO",
        };
        db.Add(a);
        await db.SaveChangesAsync();
        return a.Id;
    }

    [DbFact]
    public async Task Same_email_creates_a_new_customer_flagged_as_possible_duplicate()
    {
        var aid = await NewStoreAsync();
        await using var db = database.NewContext();
        var service = new CustomerService(db);
        var first = await CustomerDuplicates.CreateAsync(db, service, aid, "Clínica Norte", null, "compras@grupo.do");
        var second = await CustomerDuplicates.CreateAsync(db, service, aid, "Clínica Sur", null, "Compras@Grupo.do ");

        Assert.NotEqual(first.Id, second.Id);
        Assert.Null(first.PossibleDuplicateOfId);
        Assert.Equal(first.Id, second.PossibleDuplicateOfId);
        Assert.Equal(2, await db.Customers.CountAsync(c => c.AffiliateId == aid));
    }

    [DbFact]
    public async Task Merge_moves_every_reference_by_key_and_deletes_the_duplicate()
    {
        var aid = await NewStoreAsync();
        Guid keepId, dupId, orderId, proposalId;
        await using (var db = database.NewContext())
        {
            var service = new CustomerService(db);
            var keep = await CustomerDuplicates.CreateAsync(db, service, aid, "Clínica Norte", "809-555-0101", null);
            var dup = await CustomerDuplicates.CreateAsync(db, service, aid, "Clínica Norte (web)", "8095550101", "norte@clinica.do", "131000001");
            var order = new Order { AffiliateId = aid, CustomerId = dup.Id, ItemsJson = "[]", Currency = "USD", TrackingToken = Guid.NewGuid().ToString("N") };
            var proposal = new Proposal { AffiliateId = aid, CustomerId = dup.Id, CustomerName = "Clínica Norte", Title = "Cotización" };
            db.AddRange(order, proposal);
            await db.SaveChangesAsync();
            (keepId, dupId, orderId, proposalId) = (keep.Id, dup.Id, order.Id, proposal.Id);
        }

        await using (var db = database.NewContext())
        {
            var merged = await new CustomerDuplicateService(db).MergeAsync(aid, dupId, keepId);
            Assert.NotNull(merged);
        }

        await using (var db = database.NewContext())
        {
            Assert.False(await db.Customers.AnyAsync(c => c.Id == dupId));
            Assert.Equal(keepId, (await db.Orders.SingleAsync(o => o.Id == orderId)).CustomerId);
            Assert.Equal(keepId, (await db.Proposals.SingleAsync(p => p.Id == proposalId)).CustomerId);
            var keep = await db.Customers.SingleAsync(c => c.Id == keepId);
            // Los huecos se completan con lo de la duplicada; lo que ya tenía no se pisa.
            Assert.Equal(("809-555-0101", "norte@clinica.do", "131000001", (Guid?)null), (keep.Phone, keep.Email, keep.Rnc, keep.PossibleDuplicateOfId));
        }
    }

    [DbFact]
    public async Task Dismiss_clears_the_flag_and_merge_refuses_another_business()
    {
        var aid = await NewStoreAsync();
        var other = await NewStoreAsync();
        await using var db = database.NewContext();
        var service = new CustomerService(db);
        var a = await CustomerDuplicates.CreateAsync(db, service, aid, "Uno", "809-555-0199", null);
        var b = await CustomerDuplicates.CreateAsync(db, service, aid, "Dos", "809-555-0199", null);
        var foreign = await CustomerDuplicates.CreateAsync(db, service, other, "Ajena", "809-555-0199", null);
        Assert.Null(foreign.PossibleDuplicateOfId); // el aviso nunca cruza negocios

        Assert.True(await new CustomerDuplicateService(db).DismissAsync(aid, b.Id));
        Assert.Null((await db.Customers.AsNoTracking().SingleAsync(c => c.Id == b.Id)).PossibleDuplicateOfId);
        Assert.Null(await new CustomerDuplicateService(db).MergeAsync(aid, b.Id, foreign.Id));
        Assert.True(await db.Customers.AnyAsync(c => c.Id == a.Id));
    }
}
