using Maalca.Application.Services;
using Maalca.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Maalca.Tests.Integration;

/// <summary>Contenido inicial de la home nueva: una sola vez, home apagada, fiscal oculto, lo no confirmado sin publicar.</summary>
public class PlatformSiteStarterContentTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    [DbFact]
    public async Task Siembra_una_sola_vez_con_la_home_apagada()
    {
        await using var db = database.NewContext();

        Assert.True(await PlatformSiteStarterContent.SeedIfEmptyAsync(db));
        Assert.False(await PlatformSiteStarterContent.SeedIfEmptyAsync(db));

        // Lo que falta confirmar ([Confirmar …]) queda sin publicar; lo demás, publicado.
        Assert.All(await db.PlatformFaqs.AsNoTracking().ToListAsync(),
            f => Assert.Equal(!f.AnswerEs!.Contains("[Confirmar"), f.IsPublished));

        // Aunque borren todas las preguntas, no vuelve a sembrar: las filas de secciones quedan.
        db.PlatformFaqs.RemoveRange(await db.PlatformFaqs.ToListAsync());
        await db.SaveChangesAsync();
        Assert.False(await PlatformSiteStarterContent.SeedIfEmptyAsync(db));
        Assert.Equal(0, await db.PlatformFaqs.CountAsync());

        var sections = await db.PlatformSections.AsNoTracking().ToListAsync();
        Assert.Equal(Enum.GetValues<PlatformSectionKey>().Length, sections.Count);
        Assert.False(sections.Single(s => s.Section == PlatformSectionKey.HomeV2).IsVisible);
        Assert.False(sections.Single(s => s.Section == PlatformSectionKey.Fiscal).IsVisible);
        Assert.True(sections.Single(s => s.Section == PlatformSectionKey.Hero).IsVisible);

        var cache = new MemoryCache(new MemoryCacheOptions());
        var svc = new PlatformSiteService(db, cache, new PlatformContentService(db, cache), "https://proyecto.supabase.co");

        var publico = await svc.GetSiteAsync("en", "US", preview: false);
        Assert.Equal(5, publico.BusinessTypes.Count);
        Assert.Contains(publico.Features, f => f.Group == "Pain" && f.Title == "Every app lives on its own");
        Assert.DoesNotContain(publico.Features, f => f.Group == "Fiscal"); // e-CF solo en RD
        Assert.Contains(publico.Sections, s => s.Key == "HomeV2" && !s.Visible);
        // El dolor de e-CF es solo de RD.
        Assert.DoesNotContain(publico.Features, f => f.Group == "Pain" && f.Title == "Fiscal invoicing is done by hand");
        var rd = await svc.GetSiteAsync("es", "DO", preview: false);
        Assert.Contains(rd.Features, f => f.Group == "Pain" && f.Title == PlatformSiteStarterContent.FiscalPainEs);
        // Módulos destacados, no los 16 del restaurante.
        var restaurante = rd.BusinessTypes.Single(b => b.BusinessType == "Restaurant");
        Assert.Equal(new[] { "orders", "station", "board", "reservations", "pos", "inventory" }, restaurante.Modules.Select(m => m.Token));
        Assert.True(restaurante.ModuleTotal > restaurante.Modules.Count);
        // Registro: los mismos tipos que estaban abiertos antes, con Comunidad y Autor aunque no salgan en la home.
        var registro = (await svc.ListSignupTypesAsync("es")).Select(t => t.BusinessType).ToList();
        Assert.Equal(new[] { "Restaurant", "Barber", "Service", "Retail", "Dealer", "Community", "Creator" }, registro);
    }
}
