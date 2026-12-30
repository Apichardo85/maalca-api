using Maalca.Application.Common.DTOs;
using Maalca.Application.Services;
using Maalca.Domain.Entities;
using Maalca.Domain.Enums;
using Maalca.Infrastructure.Data;
using Microsoft.Extensions.Caching.Memory;

namespace Maalca.Tests.Integration;

/// <summary>Home nueva de maalca.com: el payload público solo trae lo publicado y nunca datos de clientes.</summary>
public class PlatformSiteTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    private const string Storage = "https://proyecto.supabase.co";
    private const string Video = Storage + "/storage/v1/object/public/platform-media/restaurante-es.mp4";

    private static PlatformSiteService Service(AppDbContext db)
    {
        var cache = new MemoryCache(new MemoryCacheOptions());
        return new PlatformSiteService(db, cache, new PlatformContentService(db, cache), Storage);
    }

    private static async Task<Affiliate> NewAffiliateAsync(AppDbContext db, BusinessType type, bool demo)
    {
        var a = new Affiliate
        {
            Id = Guid.NewGuid(), Name = demo ? "Demo de MaalCa" : "Cliente real", Slug = $"s-{Guid.NewGuid():N}",
            BusinessType = type, Published = true, IsActive = true, Settings = "{}", IsPlatformDemo = demo,
        };
        db.Add(a);
        await db.SaveChangesAsync();
        return a;
    }

    [DbFact]
    public async Task El_payload_publico_solo_trae_lo_publicado_y_visible()
    {
        await using var db = database.NewContext();
        var svc = Service(db);
        var demo = await NewAffiliateAsync(db, BusinessType.Barber, demo: true);
        var video = await svc.CreateMediaAsync(new UpsertPlatformMediaRequest("Video", "es", Video, null, null, 75, "Video demo", null), "ops@maalca.com");

        await svc.CreateBusinessTypeAsync(new UpsertBusinessTypeShowcaseRequest("Barber", true, 1, "Tu silla siempre ocupada", null, "Citas y cola", null, video.Id, null, demo.Id), null);
        await svc.CreateBusinessTypeAsync(new UpsertBusinessTypeShowcaseRequest("Dealer", false, 2, "Borrador", null, null, null, null, null, null), null);
        await svc.CreateFaqAsync(new UpsertPlatformFaqRequest("¿Cuánto cuesta?", null, "Empiezas gratis.", null, 1, true), null);
        await svc.CreateFaqAsync(new UpsertPlatformFaqRequest("Borrador", null, null, null, 2, false), null);
        await svc.CreateFeatureAsync(new UpsertPlatformFeatureRequest("Fiscal", true, 1, "Factura con e-CF", null, null, null, "DO", null), null);
        await svc.UpsertSectionAsync("Faq", new UpsertPlatformSectionRequest(true, 80), null);

        // La base se comparte entre las pruebas de esta clase: se mira solo lo que esta prueba creó.
        var us = await svc.GetSiteAsync("es", "US", preview: false);
        var type = us.BusinessTypes.Single(t => t.BusinessType == "Barber");
        Assert.Equal(demo.Slug, type.Demo?.Slug);
        Assert.Equal(Video, type.Video?.Url);
        Assert.NotEmpty(type.Modules);
        Assert.DoesNotContain(us.BusinessTypes, t => t.BusinessType == "Dealer");
        Assert.Contains(us.Faqs, q => q.Question == "¿Cuánto cuesta?");
        Assert.DoesNotContain(us.Faqs, q => q.Question == "Borrador");
        Assert.DoesNotContain(us.Features, f => f.Title == "Factura con e-CF"); // el bloque fiscal es solo para DO
        Assert.True(us.Sections.Single(s => s.Key == "Faq").Visible);
        Assert.False(us.Sections.Single(s => s.Key == "HomeV2").Visible);

        var dominicana = await Service(db).GetSiteAsync("es", "DO", preview: false);
        Assert.Contains(dominicana.Features, f => f.Title == "Factura con e-CF");

        var preview = await Service(db).GetSiteAsync("es", null, preview: true);
        Assert.Contains(preview.BusinessTypes, t => t.BusinessType == "Dealer");
        Assert.Contains(preview.Faqs, q => q.Question == "Borrador");
        Assert.True(preview.Sections.Single(s => s.Key == "Pains").Visible);
        Assert.False(preview.Sections.Single(s => s.Key == "HomeV2").Visible);
    }

    [DbFact]
    public async Task Un_cliente_no_puede_ser_el_demo_de_un_tipo()
    {
        await using var db = database.NewContext();
        var client = await NewAffiliateAsync(db, BusinessType.Restaurant, demo: false);
        var svc = Service(db);
        await Assert.ThrowsAsync<ArgumentException>(() => svc.CreateBusinessTypeAsync(
            new UpsertBusinessTypeShowcaseRequest("Restaurant", true, 1, "Pedidos", null, null, null, null, null, client.Id), null));
    }

    [DbFact]
    public async Task Un_tipo_tiene_una_sola_pestana()
    {
        await using var db = database.NewContext();
        var svc = Service(db);
        await svc.CreateBusinessTypeAsync(new UpsertBusinessTypeShowcaseRequest("Retail", false, 1, null, null, null, null, null, null, null), null);
        await Assert.ThrowsAsync<InvalidOperationException>(() => svc.CreateBusinessTypeAsync(
            new UpsertBusinessTypeShowcaseRequest("retail", false, 2, null, null, null, null, null, null, null), null));
    }

    [DbFact]
    public async Task Los_medios_se_validan()
    {
        await using var db = database.NewContext();
        var svc = Service(db);
        await Assert.ThrowsAsync<ArgumentException>(() => svc.CreateMediaAsync(new UpsertPlatformMediaRequest("YouTube", "es", null, "corto", null, null, null, null), null));
        await Assert.ThrowsAsync<ArgumentException>(() => svc.CreateMediaAsync(new UpsertPlatformMediaRequest("Video", "es", "https://otro-sitio.com/storage/v1/object/public/platform-media/a.mp4", null, null, null, null, null), null));
        await Assert.ThrowsAsync<ArgumentException>(() => svc.CreateMediaAsync(new UpsertPlatformMediaRequest("Video", "es", Storage + "/storage/v1/object/public/affiliate-media/a.mp4", null, null, null, null, null), null));
        await Assert.ThrowsAsync<ArgumentException>(() => svc.CreateMediaAsync(new UpsertPlatformMediaRequest("Video", "fr", Video, null, null, null, null, null), null));
        var ok = await svc.CreateMediaAsync(new UpsertPlatformMediaRequest("YouTube", "en", null, "dQw4w9WgXcQ", null, null, null, null), null);
        Assert.Equal("YouTube", ok.Kind);

        var image = await svc.CreateMediaAsync(new UpsertPlatformMediaRequest("Image", null, Storage + "/storage/v1/object/public/platform-media/panel.png", null, null, null, "Panel", null), null);
        await Assert.ThrowsAsync<ArgumentException>(() => svc.CreateBusinessTypeAsync(
            new UpsertBusinessTypeShowcaseRequest("Service", false, 1, null, null, null, null, image.Id, null, null), null));
    }

    [DbFact]
    public async Task Borrar_un_video_deja_la_pestana_sin_video()
    {
        await using var db = database.NewContext();
        var svc = Service(db);
        var video = await svc.CreateMediaAsync(new UpsertPlatformMediaRequest("YouTube", "es", null, "abcdefghijk", null, null, null, null), null);
        var tab = await svc.CreateBusinessTypeAsync(new UpsertBusinessTypeShowcaseRequest("Community", true, 1, "Comunidad", null, null, null, video.Id, null, null), null);
        await svc.DeleteMediaAsync(video.Id);

        await using var fresh = database.NewContext();
        var reloaded = (await Service(fresh).ListBusinessTypesAsync()).Single(t => t.Id == tab.Id);
        Assert.Null(reloaded.VideoEsId);
    }
}
