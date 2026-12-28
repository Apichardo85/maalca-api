using System.Reflection;
using Maalca.Application.Common.Interfaces;
using Maalca.Application.Common.DTOs;
using Maalca.Application.Services;
using Maalca.Domain.Entities;
using Maalca.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Tests.Integration;

/// <summary>Doble que no hace nada: las pruebas miran la base, no los avisos.</summary>
public class Silent<T> : DispatchProxy
{
    protected override object? Invoke(MethodInfo? m, object?[]? a) => Task.CompletedTask;
    public static T New() => Create<T, Silent<T>>()!;
}

/// <summary>Cotización de la tienda de punta a punta: vigencia al enviar, enlace elegido por el dueño, unir y exentos.</summary>
public class QuoteFlowTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    private async Task<Affiliate> Store(Action<Affiliate>? f = null)
    {
        await using var db = database.NewContext();
        var a = new Affiliate { Id = Guid.NewGuid(), Name = "Dist", Slug = $"p-{Guid.NewGuid():N}", BusinessType = BusinessType.Retail,
            Published = true, IsActive = true, Settings = "{}", Country = "DO", StoreSaleMode = "quote", ModulosCortesia = "pricelists" };
        f?.Invoke(a); db.Add(a); await db.SaveChangesAsync(); return a;
    }

    // vigencia por defecto cuenta desde la solicitud; el dueño responde tarde.
    [DbFact] public async Task Late_answer_renews_the_default_validity()
    {
        var a = await Store(x => x.ProposalDefaultValidityDays = 15);
        await using var db = database.NewContext();
        var p = new Proposal { AffiliateId = a.Id, Source = "store_request", Status = "Draft", CustomerName = "C", Title = "T", Amount = 10,
            CreatedAt = DateTime.UtcNow.AddDays(-16), ExpiresAt = DateTime.UtcNow.AddDays(-1) };
        db.Add(p); await db.SaveChangesAsync();
        var svc = new ProposalService(db, new CustomerService(db), Silent<IProposalNotificationService>.New());
        await svc.SendProposalAsync(a.Id, p.Id);
        var r = await svc.AcceptPublicProposalAsync(p.Token, "Pepe", null, null);
        Assert.Equal("Accepted", r.Status);
    }

    // cotiza con la cuenta aún pendiente; luego el dueño aprueba eligiendo una ficha existente.
    [DbFact] public async Task Link_to_existing_customer_is_honoured()
    {
        var a = await Store();
        await using var db = database.NewContext();
        var real = new Customer { AffiliateId = a.Id, Name = "Clinica Norte" };
        var item = new InventoryItem { AffiliateId = a.Id, Name = "Jeringas", UnitPrice = 5, Status = "Active", IsPubliclyVisible = true };
        var acc = new StoreCustomer { AffiliateId = a.Id, SupabaseUserId = "u1", Email = "p@x.do", Name = "Pepe", Status = "pending" };
        db.AddRange(real, item, acc); await db.SaveChangesAsync();
        var cs = new CustomerService(db);
        var q = new QuoteRequestService(db, cs, Silent<IOwnerNotificationService>.New());
        await q.CreateAsync(a.Slug!, new CreateQuoteRequestDto(new[] { new QuoteRequestLineDto(item.Id, 1) }), "u1");
        var svc = new StoreAccountService(db, Silent<IOwnerNotificationService>.New(), Silent<IStoreAccountNotificationService>.New(), cs);
        var dto = await svc.UpdateAsync(a.Id, acc.Id, new UpdateStoreCustomerRequest("approved", null, LinkCustomerId: real.Id));
        Assert.Equal(real.Id, dto!.CustomerId);
        // Su cotización se va con la cuenta; la ficha creada sola queda marcada, no borrada.
        Assert.Equal(real.Id, (await db.Proposals.AsNoTracking().SingleAsync(p => p.StoreCustomerId == acc.Id)).CustomerId);
        Assert.True(await db.Customers.AnyAsync(c => c.AffiliateId == a.Id && c.Id != real.Id && c.PossibleDuplicateOfId == real.Id));
    }

    // unir no debe perder condiciones comerciales de la ficha que se borra.
    [DbFact] public async Task Merge_keeps_commercial_terms()
    {
        var a = await Store();
        await using var db = database.NewContext();
        var list = new PriceList { AffiliateId = a.Id, Name = "Mayorista" };
        var keep = new Customer { AffiliateId = a.Id, Name = "K" };
        var dup = new Customer { AffiliateId = a.Id, Name = "D", CreditDays = 30, PriceListId = list.Id, BillingCycle = "monthly", DeliveryFrequency = "weekly" };
        db.AddRange(list, keep, dup); await db.SaveChangesAsync();
        await new CustomerDuplicateService(db).MergeAsync(a.Id, dup.Id, keep.Id);
        await using var d2 = database.NewContext();
        var k = await d2.Customers.SingleAsync(c => c.Id == keep.Id);
        Assert.Equal((30, (Guid?)list.Id, "monthly", "weekly"), (k.CreditDays ?? -1, k.PriceListId, k.BillingCycle ?? "PERDIDO", k.DeliveryFrequency ?? "PERDIDO"));
    }

    // cliente exento en negocio con ITBIS incluido: el documento no debe decir "ITBIS incluido".
    [DbFact] public async Task Exempt_customer_never_sees_tax_included()
    {
        var a = await Store();
        await using var db = database.NewContext();
        var list = new PriceList { AffiliateId = a.Id, Name = "Exenta", TaxExempt = true, IsActive = true };
        var item = new InventoryItem { AffiliateId = a.Id, Name = "Jeringas", UnitPrice = 5, Status = "Active", IsPubliclyVisible = true };
        var acc = new StoreCustomer { AffiliateId = a.Id, SupabaseUserId = "u2", Email = "z@x.do", Name = "Z", Status = "approved", PriceListId = list.Id };
        db.AddRange(new ReceivablesSettings { AffiliateId = a.Id, TaxMode = "included", TaxRate = 18 }, list, item, acc); await db.SaveChangesAsync();
        var q = new QuoteRequestService(db, new CustomerService(db), Silent<IOwnerNotificationService>.New());
        await q.CreateAsync(a.Slug!, new CreateQuoteRequestDto(new[] { new QuoteRequestLineDto(item.Id, 1) }), "u2");
        var p = await db.Proposals.SingleAsync(x => x.AffiliateId == a.Id);
        Assert.DoesNotContain("incluido", p.TaxLabel ?? "");
    }

    [DbFact] public async Task Send_without_default_validity_asks_for_a_new_date_and_keeps_a_future_one()
    {
        var a = await Store();
        await using var db = database.NewContext();
        var future = DateTime.SpecifyKind(DateTime.UtcNow.Date.AddDays(3), DateTimeKind.Utc);
        var late = new Proposal { AffiliateId = a.Id, CustomerName = "C", Title = "T", ExpiresAt = DateTime.UtcNow.AddDays(-1) };
        var ok = new Proposal { AffiliateId = a.Id, CustomerName = "C", Title = "T", ExpiresAt = future };
        db.AddRange(late, ok); await db.SaveChangesAsync();
        var svc = new ProposalService(db, new CustomerService(db), Silent<IProposalNotificationService>.New());
        await Assert.ThrowsAsync<InvalidOperationException>(() => svc.SendProposalAsync(a.Id, late.Id));
        Assert.Equal("Draft", (await db.Proposals.AsNoTracking().SingleAsync(p => p.Id == late.Id)).Status);
        Assert.Equal(future, (await svc.SendProposalAsync(a.Id, ok.Id))!.ExpiresAt);
    }

    // Producto "precio bajo consulta": la solicitud nace en 0 y no se puede enviar hasta ponerle precio.
    [DbFact] public async Task Store_request_without_price_cannot_be_sent()
    {
        var a = await Store();
        await using var db = database.NewContext();
        var item = new InventoryItem { AffiliateId = a.Id, Name = "Autoclave", UnitPrice = 0, Status = "Active", IsPubliclyVisible = true };
        db.Add(item); await db.SaveChangesAsync();
        var q = new QuoteRequestService(db, new CustomerService(db), Silent<IOwnerNotificationService>.New());
        await q.CreateAsync(a.Slug!, new CreateQuoteRequestDto(new[] { new QuoteRequestLineDto(item.Id, 1) }, ContactName: "Ana", Phone: "8095550100"), null);
        var svc = new ProposalService(db, new CustomerService(db), Silent<IProposalNotificationService>.New());
        var p = await db.Proposals.Include(x => x.Items).SingleAsync(x => x.AffiliateId == a.Id);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => svc.SendProposalAsync(a.Id, p.Id));
        Assert.Contains("Autoclave", ex.Message);
        Assert.Equal("Draft", (await db.Proposals.AsNoTracking().SingleAsync(x => x.Id == p.Id)).Status);
        // Regalada a propósito (precio y 100 % de descuento) sí sale.
        var line = p.Items.Single(); line.UnitPrice = 1000; line.DiscountPercent = 100; await db.SaveChangesAsync();
        Assert.Equal("Sent", (await svc.SendProposalAsync(a.Id, p.Id))!.Status);
    }

    // Ponerle precio a la solicitud (el editor no manda las notas) no debe borrar el mensaje del cliente.
    [DbFact] public async Task Editing_a_request_keeps_the_customer_message()
    {
        var a = await Store();
        await using var db = database.NewContext();
        var p = new Proposal { AffiliateId = a.Id, Source = "store_request", Status = "Draft", CustomerName = "C", Title = "T", Notes = "Mensaje del cliente: hola" };
        db.Add(p); await db.SaveChangesAsync();
        var svc = new ProposalService(db, new CustomerService(db), Silent<IProposalNotificationService>.New());
        await svc.UpdateProposalAsync(a.Id, p.Id, new Proposal { CustomerName = "C", Title = "T", Amount = 5 });
        Assert.Equal("Mensaje del cliente: hola", (await db.Proposals.AsNoTracking().SingleAsync(x => x.Id == p.Id)).Notes);
        await svc.UpdateProposalAsync(a.Id, p.Id, new Proposal { CustomerName = "C", Title = "T", Amount = 5, Notes = "" });
        Assert.True(string.IsNullOrEmpty((await db.Proposals.AsNoTracking().SingleAsync(x => x.Id == p.Id)).Notes));
    }
}
