using Maalca.Application.Services;
using Maalca.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Tests.Integration;

/// <summary>Espacios demo por tipo: uno por tipo, marcados demo, con movimiento, enlazados a su pestaña, sin duplicar.</summary>
public class PlatformDemoSpaceTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    [DbFact]
    public async Task Crea_uno_por_tipo_con_movimiento_y_no_duplica()
    {
        await using (var db = database.NewContext())
        {
            await PlatformSiteStarterContent.SeedIfEmptyAsync(db);
            var svc = new PlatformDemoSpaceService(db, new OnboardingService(db, null!, null!, null!));
            var first = await svc.EnsureAsync();
            Assert.Equal(5, first.Count);
            Assert.All(first, r => Assert.True(r.Created));
            Assert.All(first, r => Assert.True(r.Linked));
        }

        await using (var db = database.NewContext())
        {
            var svc = new PlatformDemoSpaceService(db, new OnboardingService(db, null!, null!, null!));
            var second = await svc.EnsureAsync();
            Assert.All(second, r => Assert.False(r.Created));
            Assert.All(second, r => Assert.False(r.Linked));
        }

        await using (var check = database.NewContext())
        {
            var demos = await check.Affiliates.AsNoTracking().Where(a => a.IsPlatformDemo).ToListAsync();
            Assert.Equal(5, demos.Count);
            Assert.All(demos, a => Assert.True(a.Published));
            Assert.Contains(demos, a => a.Slug == "fogon-criollo-demo");
            Assert.Contains(demos, a => a.Slug == "barberia-el-filo-demo");

            var showcases = await check.BusinessTypeShowcases.AsNoTracking().ToListAsync();
            foreach (var s in showcases.Where(s => PlatformDemoSpaceService.Specs.Any(x => x.Type == s.BusinessType)))
                Assert.Equal(demos.Single(a => a.BusinessType == s.BusinessType).Id, s.DemoAffiliateId);

            var rest = demos.Single(a => a.BusinessType == BusinessType.Restaurant).Id;
            var barber = demos.Single(a => a.BusinessType == BusinessType.Barber).Id;
            var service = demos.Single(a => a.BusinessType == BusinessType.Service).Id;
            var retail = demos.Single(a => a.BusinessType == BusinessType.Retail).Id;
            var dealer = demos.Single(a => a.BusinessType == BusinessType.Dealer).Id;
            var demoIds = demos.Select(d => d.Id).ToList();
            Assert.Equal(6, await check.Orders.CountAsync(o => o.AffiliateId == rest));
            Assert.Equal(2, await check.TableReservations.CountAsync(r => r.AffiliateId == rest));
            Assert.Equal(7, await check.Appointments.CountAsync(a => a.AffiliateId == barber));
            Assert.Equal(7, await check.Appointments.CountAsync(a => a.AffiliateId == service));
            Assert.Contains(await check.Services.Where(s => s.AffiliateId == service).Select(s => s.Name).ToListAsync(),
                n => n == "Mantenimiento preventivo");
            Assert.Equal(4, await check.Orders.CountAsync(o => o.AffiliateId == retail));
            Assert.Contains(await check.InventoryItems.Where(i => i.AffiliateId == retail).Select(i => i.Name).ToListAsync(),
                n => n == "Vestido de lino");
            Assert.Equal(3, await check.VehicleLeads.CountAsync(l => l.AffiliateId == dealer));
            Assert.All(await check.Customers.Where(c => demoIds.Contains(c.AffiliateId)).ToListAsync(),
                c => Assert.EndsWith("@example.com", c.Email));
        }
    }
}
