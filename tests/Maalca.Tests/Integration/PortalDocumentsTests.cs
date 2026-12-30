using Maalca.Application.Common.DTOs;
using Maalca.Application.Common.Interfaces;
using Maalca.Application.Services;
using Maalca.Domain.Entities;
using Maalca.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Tests.Integration;

/// <summary>Portal del cliente: documentos de lo comprado o instalado, por llave. Contrato sin préstamo para quien no presta envases.</summary>
public class PortalDocumentsTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    private async Task<Affiliate> Store()
    {
        await using var db = database.NewContext();
        var a = new Affiliate { Id = Guid.NewGuid(), Name = "Dist", Slug = $"pd-{Guid.NewGuid():N}", BusinessType = BusinessType.Retail,
            Published = true, IsActive = true, Settings = "{}", Country = "DO" };
        db.Add(a); await db.SaveChangesAsync(); return a;
    }

    [DbFact]
    public async Task The_portal_lists_public_documents_of_what_the_account_bought_or_has_installed()
    {
        var a = await Store();
        await using var db = database.NewContext();
        var customer = new Customer { AffiliateId = a.Id, Name = "Clínica Sur" };
        var gloves = new InventoryItem { AffiliateId = a.Id, Name = "Guantes", UnitPrice = 5, Status = "Active", IsPubliclyVisible = true };
        var monitor = new InventoryItem { AffiliateId = a.Id, Name = "Monitor", UnitPrice = 900, Status = "Active", IsPubliclyVisible = true };
        var notBought = new InventoryItem { AffiliateId = a.Id, Name = "Jeringas", UnitPrice = 1, Status = "Active", IsPubliclyVisible = true };
        db.AddRange(customer, gloves, monitor, notBought);
        await db.SaveChangesAsync();
        var acc = new StoreCustomer { AffiliateId = a.Id, SupabaseUserId = $"u-{Guid.NewGuid():N}", Email = "c@x.do", Name = "C", Status = "approved", CustomerId = customer.Id };
        db.Add(acc);
        db.Orders.Add(new Order { AffiliateId = a.Id, StoreCustomerId = acc.Id, CustomerName = "C", Total = 10, Currency = "USD",
            ItemsJson = $"[{{\"itemId\":\"{gloves.Id}\",\"name\":\"Guantes\",\"price\":5,\"qty\":2}}]" });
        db.Assets.Add(new Asset { AffiliateId = a.Id, InventoryItemId = monitor.Id, SerialNumber = "MN-1", CustomerId = customer.Id });
        db.ProductDocuments.AddRange(
            new ProductDocument { AffiliateId = a.Id, InventoryItemId = gloves.Id, Kind = "datasheet", Name = "Ficha guantes", Url = "https://x.test/g.pdf" },
            new ProductDocument { AffiliateId = a.Id, InventoryItemId = gloves.Id, Kind = "certificate", Name = "Interno", Url = "https://x.test/i.pdf", IsPublic = false },
            new ProductDocument { AffiliateId = a.Id, InventoryItemId = monitor.Id, Kind = "manual", Name = "Manual monitor", Url = "https://x.test/m.pdf" },
            new ProductDocument { AffiliateId = a.Id, InventoryItemId = notBought.Id, Kind = "datasheet", Name = "Ficha jeringas", Url = "https://x.test/j.pdf" });
        await db.SaveChangesAsync();

        var svc = new StoreAccountService(db, Silent<IOwnerNotificationService>.New(), Silent<IStoreAccountNotificationService>.New(), new CustomerService(db));
        var docs = await svc.GetMyDocumentsAsync(a.Slug!, acc.SupabaseUserId);
        Assert.Equal(new[] { "Guantes", "Monitor" }, docs!.Select(d => d.ProductName).ToArray());
        Assert.Equal(new[] { "Ficha guantes" }, docs[0].Documents.Select(d => d.Name).ToArray()); // el privado no sale
        Assert.Equal("Manual monitor", docs[1].Documents.Single().Name); // por el equipo a su nombre
    }

    [DbFact]
    public async Task A_business_that_lends_nothing_gets_a_contract_template_without_racks_or_bottles()
    {
        var a = await Store();
        await using var db = database.NewContext();
        var svc = new ContractService(db);
        var plain = await svc.GetTemplateAsync(a.Id);
        Assert.False(plain.UsesLoans);
        Assert.DoesNotContain("{{botellones}}", plain.Body);
        Assert.DoesNotContain(plain.Tags, t => t.Key is "anaqueles" or "botellones");

        db.ContainerTypes.Add(new ContainerType { AffiliateId = a.Id, Name = "Botellón 5 gal" });
        await db.SaveChangesAsync();
        var lender = await svc.GetTemplateAsync(a.Id);
        Assert.True(lender.UsesLoans);
        Assert.Contains("{{botellones}}", lender.Body);
    }
}
