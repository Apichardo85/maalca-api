using Maalca.Application.Inventory;
using System.Text.Json;
using Maalca.Application.Common;
using Maalca.Application.Common.DTOs;
using Maalca.Application.Common.Interfaces;
using Maalca.Domain.Enums;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Application.Services;

public class PublicCatalogService : IPublicCatalogService
{
    private readonly AppDbContext _db;
    private readonly IModifierService _modifiers;

    public PublicCatalogService(AppDbContext db, IModifierService modifiers)
    {
        _db = db;
        _modifiers = modifiers;
    }

    public async Task<AffiliatePublicDto?> GetAffiliateBySlugAsync(string slug)
    {
        // IsActive=false = suspendido desde /ops (Fase 60) — se comporta igual que "no publicado"
        // de cara al público, sin tocar la preferencia real del dueño en Published.
        var affiliate = await _db.Affiliates
            .Where(a => a.Slug == slug && a.Published && a.IsActive)
            .FirstOrDefaultAsync();

        if (affiliate == null) return null;

        return await MapToAffiliatePublicDtoAsync(affiliate);
    }

    public async Task<AffiliatePublicDto?> GetAffiliateProfileForOwnerAsync(Guid affiliateId)
    {
        // El editor de Diseño necesita lo guardado (FAQ, pasos, horario, galería...) aunque la
        // página esté despublicada o suspendida. Leerlo de GetAffiliateBySlugAsync lo dejaba en
        // blanco en esos casos, y guardar Contenido desde ahí borraba lo que el dueño tenía.
        var affiliate = await _db.Affiliates.FirstOrDefaultAsync(a => a.Id == affiliateId);
        if (affiliate == null) return null;
        return await MapToAffiliatePublicDtoAsync(affiliate);
    }

    public async Task<PublicCatalogResponse?> GetCatalogAsync(string slug, Guid? screenId = null)
    {
        // Este catálogo sirve a dos públicos distintos: la página pública /{slug} (y el kiosko y
        // el detalle de item), y superficies que NO son la página — el board de las TVs, el
        // preview del dashboard, el ponche del personal. Por eso la consulta ya no filtra por
        // Published: lo reporta como PagePublished en la respuesta y que cada consumidor decida.
        // Los que son la página pública ya hacen notFound() cuando viene en false.
        //
        // Antes el filtro era (Published || ScreensOnly), un caso especial para que las TVs de un
        // negocio "Solo pantallas" vieran su menú con la página apagada. Esa excepción era la
        // primera señal de que Published mezclaba dos cosas; ahora la regla general la cubre y el
        // caso especial desaparece. Ver GetBookableAffiliateAsync en PublicBookingService, que
        // separa lo mismo del lado de las citas.
        //
        // IsActive sí sigue cortando acá: es la suspensión desde /ops, y apaga todo.
        var affiliate = await _db.Affiliates
            .Where(a => a.Slug == slug && a.IsActive)
            .FirstOrDefaultAsync();

        if (affiliate == null) return null;

        // Fase 9 Etapa B — pantalla adicional (no la base /{slug}/board, que sigue siendo pura
        // preferencia de Affiliate). Si mandan un screenId que no existe o es de otro afiliado,
        // es un link roto/copiado mal — se trata igual que "afiliado no encontrado" (null → 404).
        Domain.Entities.Screen? screen = null;
        if (screenId.HasValue)
        {
            screen = await _db.Screens.FirstOrDefaultAsync(s => s.Id == screenId.Value && s.AffiliateId == affiliate.Id);
            if (screen == null) return null;
        }

        // Muro sincronizado: esta TV recibe el modo del muro y SU posición. Los comerciales (y su
        // frecuencia) salen SIEMPRE de la pantalla líder (posición 0,0): cruzan el muro todas juntas.
        // El menú depende de cómo lo configuró el dueño:
        //  - Espejo, o Muro sin categorías distintas por TV → todas usan el menú de la líder (el
        //    board reparte las slides entre TVs).
        //  - Muro con categorías/modo distintos por TV (PerTvContent) → cada TV muestra SU menú; el
        //    board alinea los cambios de slide y los comerciales con un timeline común por slots.
        PublicWallDto? wallDto = null;
        var adsScreen = screen;
        if (screen != null && screen.WallId is Guid wallId && screen.WallCol.HasValue && screen.WallRow.HasValue)
        {
            var wall = await _db.ScreenWalls.FirstOrDefaultAsync(w => w.Id == wallId);
            if (wall != null)
            {
                var members = await _db.Screens
                    .Where(s => s.WallId == wallId && s.WallCol != null && s.WallRow != null)
                    .OrderBy(s => s.WallRow).ThenBy(s => s.WallCol)
                    .ToListAsync();
                var lead = members.FirstOrDefault();
                var perTv = wall.Mode == ScreenWallMode.Span && lead != null
                    && members.Any(m => !SameMenuContent(m, lead));
                wallDto = new PublicWallDto(wall.Mode.ToString(), wall.Cols, wall.Rows,
                    screen.WallCol.Value, screen.WallRow.Value, wall.BezelPx, wall.Calibrate, perTv);
                if (lead != null)
                {
                    adsScreen = lead;
                    if (!perTv) screen = lead;
                }
            }
        }

        List<CatalogItemDto> items;
        // Status == "Active" además de IsPubliclyVisible — un item "Inactivo" (ej. un plato que
        // hoy no se puede servir) desaparece tanto de la página pública como del Menu Board a la
        // vez, desde el mismo punto: antes solo MenuBoard.tsx filtraba esto en el cliente, la
        // página pública no lo hacía en ningún lado, así que un item inactivo se seguía viendo ahí.
        if (affiliate.BusinessType is BusinessType.Restaurant or BusinessType.Creator or BusinessType.Publisher)
        {
            var products = await _db.Products
                .Where(p => p.AffiliateId == affiliate.Id && p.IsPubliclyVisible && p.Status == "Active")
                .OrderBy(p => p.SortOrder).ThenBy(p => p.Name)
                .ToListAsync();
            items = products.Select(CatalogItemMapper.FromProduct).ToList();

            // Receta pública (solo lectura, solo nombres) — para que el kiosko/página pública
            // pueda mostrar "contiene: X, Y" y dejar al cliente destildar lo que no quiera.
            // Un solo query en batch para todos los platos de esta carga, no N+1 por item.
            var productIds = products.Select(p => p.Id).ToList();
            if (productIds.Count > 0)
            {
                var ingredientsByProduct = (await _db.ProductIngredients
                    .Where(pi => productIds.Contains(pi.ProductId) && pi.InventoryItem != null)
                    .Include(pi => pi.InventoryItem)
                    .Select(pi => new { pi.ProductId, pi.InventoryItemId, Name = pi.InventoryItem!.Name })
                    .ToListAsync())
                    .GroupBy(x => x.ProductId)
                    .ToDictionary(g => g.Key, g => (IReadOnlyList<PublicIngredientDto>)g
                        .Select(x => new PublicIngredientDto(x.InventoryItemId, x.Name))
                        .ToList());

                items = items.Select(i => ingredientsByProduct.TryGetValue(i.Id, out var ings)
                    ? i with { Ingredients = ings }
                    : i).ToList();
            }

            // Grupos de modificadores reutilizables (ej. "Guarnición") — mismo patrón en batch que
            // la receta pública de arriba, un solo query para todos los platos de esta carga.
            var modifiersByProduct = await _modifiers.GetModifierGroupsForProductsAsync(affiliate.Id, productIds);
            if (modifiersByProduct.Count > 0)
            {
                items = items.Select(i => modifiersByProduct.TryGetValue(i.Id, out var groups)
                    ? i with { ModifierGroups = groups }
                    : i).ToList();
            }
        }
        else
        {
            items = affiliate.BusinessType switch
            {
                BusinessType.Barber or BusinessType.Service or BusinessType.Professional =>
                    (await _db.Services
                        .Where(s => s.AffiliateId == affiliate.Id && s.IsPubliclyVisible && s.Status == "Active")
                        .OrderBy(s => s.SortOrder).ThenBy(s => s.Name)
                        .ToListAsync())
                        .Select(CatalogItemMapper.FromService).ToList(),

                BusinessType.Retail => await RetailItemsAsync(affiliate.Id, affiliate.StoreSaleMode),

                _ => new List<CatalogItemDto>()
            };
        }

        // Fase 9 Etapa B — CategoryFilter de la pantalla (si la hay): recorta el catálogo a solo
        // esas categorías. Comparación case-insensitive porque el filtro se escribe a mano en el
        // dashboard y no hay validación contra las categorías reales del catálogo todavía.
        if (screen?.CategoryFilter is { Length: > 0 } categoryFilter)
        {
            var allowed = categoryFilter.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Select(c => c.ToLowerInvariant())
                .ToHashSet();
            if (allowed.Count > 0)
                items = items.Where(i => i.Category != null && allowed.Contains(i.Category.ToLowerInvariant())).ToList();
        }

        // Fase 9 Etapa C — ContentMode de la pantalla: AdsOnly vacía el menú por completo
        // (la pantalla rota solo comerciales); FeaturedOnly lo recorta a items destacados
        // (Featured solo existe en Product/Restaurant — en otros tipos de negocio queda vacío,
        // caso esperado, no un bug). Menu (default) no toca items.
        if (screen?.ContentMode == ScreenContentMode.AdsOnly)
        {
            items = new List<CatalogItemDto>();
        }
        else if (screen?.ContentMode == ScreenContentMode.FeaturedOnly)
        {
            items = items.Where(i => i.Featured == true).ToList();
        }

        // Comerciales vigentes ahora mismo (activos, dentro de su ventana de fechas si tiene) —
        // el Menu Board no necesita saber de vigencia, solo recibe lo que ya aplica hoy. Pool
        // por afiliado, pero cada pantalla puede filtrarlo con AdIds (Fase 9 Etapa C): null =
        // hereda todos (comportamiento previo); lista = solo esos IDs (puede ser vacía = ninguno).
        var now = DateTime.UtcNow;
        var adIdsFilter = adsScreen?.AdIds is null ? null : JsonArrayField.Parse<Guid>(adsScreen.AdIds).ToHashSet();
        var screenAds = (await _db.ScreenAds
            .Where(a => a.AffiliateId == affiliate.Id && a.Active
                && (a.StartsAt == null || a.StartsAt <= now)
                && (a.EndsAt == null || a.EndsAt >= now))
            .OrderBy(a => a.SortOrder)
            .ToListAsync())
            .Where(a => adIdsFilter == null || adIdsFilter.Contains(a.Id))
            .Select(a => new ScreenAdDto(a.Id, a.MediaUrl, a.MediaType.ToString(), a.DurationSeconds, a.SortOrder, a.Active, a.StartsAt, a.EndsAt, a.Fit.ToString()))
            .ToList();

        // Pantalla en pausa: sin el módulo board activo (apagado en ops) o sin pantalla pagada para
        // ella. La base (/{slug}/board) usa la 1.ª pagada; cada adicional (ordenadas por SortOrder)
        // la siguiente. El board muestra "Esta pantalla está en pausa" en vez del menú.
        var activeModules = await ModuleAccess.GetActiveModulesAsync(_db, affiliate);
        var allowance = ModuleAccess.GetScreenAllowance(affiliate);
        var boardOn = activeModules.Contains("board", StringComparer.OrdinalIgnoreCase) && allowance > 0;
        if (boardOn && screenId.HasValue)
        {
            var order = await _db.Screens
                .Where(s => s.AffiliateId == affiliate.Id)
                .OrderBy(s => s.SortOrder).ThenBy(s => s.CreatedAt)
                .Select(s => s.Id)
                .ToListAsync();
            boardOn = order.IndexOf(screenId.Value) < allowance - 1; // la base ya usa una
        }

        // Envío a domicilio: solo con el módulo "shipping" activo; sin métodos activos la lista va vacía y el
        // checkout no ofrece envío.
        var shippingMethods = activeModules.Contains("shipping", StringComparer.OrdinalIgnoreCase)
            ? (await _db.ShippingMethods.AsNoTracking()
                .Where(m => m.AffiliateId == affiliate.Id && m.IsActive)
                .OrderBy(m => m.SortOrder).ThenBy(m => m.CreatedAt)
                .ToListAsync())
                .Select(m => new PublicShippingMethodDto(m.Id, m.Name, m.NameEn, m.Price, m.FreeOverAmount, m.MinDays, m.MaxDays, m.AllowsHazmat, m.WeightRates, m.States))
                .ToList()
            : new List<PublicShippingMethodDto>();

        var storeAccountsOn = Maalca.Application.Common.StoreAccounts.IsEnabled(activeModules);
        var memberBenefit = "none";
        if (storeAccountsOn)
        {
            // En modo cotización, StoreQuoteShowPrices es lo que deja al miembro ver su precio de lista.
            var quoteOnly = StoreSaleModes.Normalize(affiliate.StoreSaleMode) == StoreSaleModes.Quote;
            var hasActiveList = await _db.PriceLists.AsNoTracking().AnyAsync(l => l.AffiliateId == affiliate.Id && l.IsActive);
            memberBenefit = hasActiveList && (!quoteOnly || affiliate.StoreQuoteShowPrices) ? "prices" : "history";
        }

        return new PublicCatalogResponse(
            await MapToAffiliatePublicDtoAsync(affiliate),
            items,
            BuildCapabilities(ModuleAccess.GetEffectiveTier(affiliate), boardOn) with { StripeReady = affiliate.StripeConnectChargesEnabled && !string.IsNullOrEmpty(affiliate.StripeConnectAccountId), PickupNewCustomerLimit = affiliate.PickupNewCustomerLimit, ShippingMethods = shippingMethods, StoreAccounts = storeAccountsOn, SalesTaxRate = affiliate.SalesTaxRate, SalesTaxOnShipping = affiliate.SalesTaxOnShipping, SalesTaxState = affiliate.SalesTaxState, DeliveryRoutes = activeModules.Contains("routes", StringComparer.OrdinalIgnoreCase), MemberBenefit = memberBenefit },
            screenAds,
            adsScreen?.AdFrequency ?? affiliate.AdFrequency,
            screen?.Language ?? affiliate.Language,
            (screen?.BoardTheme ?? affiliate.BoardTheme).ToString(),
            (screen?.TransitionEffect ?? affiliate.TransitionEffect).ToString(),
            (screen?.Layout ?? affiliate.BoardLayout).ToString(),
            wallDto,
            affiliate.Published,
            (screen?.Orientation ?? affiliate.BoardOrientation).ToString(),
            BoardPanelRules.ParsePanels(screen?.Panels) ?? BoardPanelRules.ParsePanels(affiliate.BoardPanels) ?? BoardPanelRules.DefaultPanels);
    }

    /// <summary>¿Dos TVs de un muro muestran el mismo menú? (categorías sin importar orden ni
    /// mayúsculas + modo de contenido). Lo visual (tema, idioma) no cuenta: no cambia las slides.</summary>
    private static bool SameMenuContent(Domain.Entities.Screen a, Domain.Entities.Screen b)
    {
        static string Norm(string? f) => string.Join("|", (f ?? "")
            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(c => c.ToLowerInvariant()).OrderBy(c => c));
        return a.ContentMode == b.ContentMode && Norm(a.CategoryFilter) == Norm(b.CategoryFilter);
    }

    public async Task<List<FeaturedAffiliateDto>> GetFeaturedAffiliatesAsync()
    {
        // Dos pasos: el .Select de EF no traduce BusinessType.ToString() a SQL, así que traemos
        // las columnas (el enum es traducible) y armamos el DTO en memoria.
        var rows = await _db.Affiliates
            .Where(a => a.IsFeatured && a.Published && a.IsActive)
            .OrderBy(a => a.Name)
            .Select(a => new
            {
                a.Slug, a.Name, a.Description, a.DescriptionEn, a.LogoUrl, a.CoverImageUrl,
                a.BusinessType, a.PrimaryColor, a.SecondaryColor, a.AccentColor,
            })
            .ToListAsync();

        return rows.Select(a => new FeaturedAffiliateDto(
            a.Slug!, a.Name, a.Description, a.DescriptionEn, a.LogoUrl, a.CoverImageUrl,
            a.BusinessType.ToString(), a.PrimaryColor, a.SecondaryColor, a.AccentColor)).ToList();
    }

    private async Task<AffiliatePublicDto> MapToAffiliatePublicDtoAsync(Maalca.Domain.Entities.Affiliate a)
    {
        var canales = (await _db.Canales
            .Where(c => c.AffiliateId == a.Id && c.Activo)
            .OrderBy(c => c.Orden)
            .ToListAsync())
            .Select(c => new CanalDto(c.Id, c.Tipo.ToString(), c.Metodo.ToString(), c.ValorCrudo,
                c.EnlaceGenerado, c.NombreVisible, c.Verificado, c.Orden, c.Activo))
            .ToList();

        // Si el dueño tiene un canal de WhatsApp pero lo apagó, no se cae al campo plano antiguo.
        var whatsAppOff = !canales.Any(c => c.Tipo == "WhatsApp")
            && await _db.Canales.AnyAsync(c => c.AffiliateId == a.Id && c.Tipo == Maalca.Domain.Enums.CanalTipo.WhatsApp);

        return new(a.Id, a.Name, a.Slug!, a.BusinessType.ToString(),
            a.Description, a.DescriptionEn, a.PrimaryColor, a.LogoUrl, a.CoverImageUrl,
            whatsAppOff ? null : a.WhatsApp, a.ContactEmail, a.Address,
            null,   // City — Affiliate entity does not have this field yet
            a.Website,
            a.ZoomLink,
            canales,
            JsonArrayField.Parse<ProcessStepDto>(a.ProcessSteps),
            JsonArrayField.Parse<FaqItemDto>(a.Faq),
            JsonArrayField.Parse<HorarioEntryDto>(a.Horario),
            a.Timezone,
            a.Currency,
            JsonDictField.Parse(a.SectionVisibility),
            JsonArrayField.Parse<string>(a.GalleryImages),
            JsonObjectField.Parse<CommunityImpactDto>(a.CommunityImpact),
            a.SecondaryColor,
            a.AccentColor,
            JsonObjectField.Parse<Dictionary<string, MealPeriodRangeDto>>(a.MealPeriodHours),
            JsonObjectField.Parse<Dictionary<string, CategoryTranslationDto>>(a.CategoryTranslations),
            ParseDefaultTheme(a.Settings),
            ParseSpanishFlag(a.Settings),
            a.Language,
            (await ModuleAccess.GetActiveModulesAsync(_db, a))
                .Contains("orders", StringComparer.OrdinalIgnoreCase),
            JsonObjectField.Parse<DailyMenuDto>(a.DailyMenu),
            a.StoreLayout == "marketplace" ? "marketplace" : "boutique",
            ParseCoverDisplay(a.Settings),
            StoreSaleModes.Normalize(a.StoreSaleMode),
            a.StoreQuoteShowPrices,
            string.IsNullOrWhiteSpace(a.Country) ? null : a.Country.Trim().ToUpperInvariant(),
            a.LanguagePolicy == "business" ? "business" : "visitor");
    }

    // "coverDisplay": "band" | "overlay". Cualquier otra cosa = null (cada plantilla decide su default).
    public static string? ParseCoverDisplay(string? settingsJson)
    {
        if (string.IsNullOrWhiteSpace(settingsJson)) return null;
        try
        {
            using var doc = JsonDocument.Parse(settingsJson);
            if (doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty("coverDisplay", out var v)
                && v.ValueKind == JsonValueKind.String)
            {
                var c = v.GetString()?.Trim().ToLowerInvariant();
                return c is "band" or "overlay" ? c : null;
            }
        }
        catch (JsonException) { }
        return null;
    }

    // Affiliate.Settings es un JSON libre ("{}" por defecto). Solo se lee "defaultTheme": "dark" | "light".
    // Cualquier otra cosa (JSON roto, otro tipo, otro valor) = null, o sea, sin tema forzado.
    private static string? ParseDefaultTheme(string? settingsJson)
    {
        if (string.IsNullOrWhiteSpace(settingsJson)) return null;
        try
        {
            using var doc = JsonDocument.Parse(settingsJson);
            if (doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty("defaultTheme", out var v)
                && v.ValueKind == JsonValueKind.String)
            {
                var t = v.GetString()?.ToLowerInvariant();
                return t is "dark" or "light" ? t : null;
            }
        }
        catch (JsonException) { }
        return null;
    }

    // "spanishFlag": codigo ISO-3166 alpha-2 (ej. "MX") de la bandera que el toggle de idioma muestra
    // junto a "ES" en la pagina publica. Null = default de la plataforma (RD). Solo 2 letras A-Z.
    public static string? ParseSpanishFlag(string? settingsJson)
    {
        if (string.IsNullOrWhiteSpace(settingsJson)) return null;
        try
        {
            using var doc = JsonDocument.Parse(settingsJson);
            if (doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty("spanishFlag", out var v)
                && v.ValueKind == JsonValueKind.String)
            {
                var c = v.GetString()?.Trim().ToUpperInvariant();
                return c is { Length: 2 } && c.All(ch => ch is >= 'A' and <= 'Z') ? c : null;
            }
        }
        catch (JsonException) { }
        return null;
    }

    // Single source of truth for what each plan unlocks — flip a value here to change it
    // everywhere it's checked (dashboard teasers, the public /board route gate, etc.),
    // instead of hardcoding a plan check at each call site.
    // Capacidades por NIVEL EFECTIVO (ModuleAccess): un Starter con trial vigente cuenta como
    // Professional, así el trial se siente como el plan completo. MenuBoard sale del módulo board
    // y de la cuota de pantallas, no del plan a secas.
    private static PlanCapabilitiesDto BuildCapabilities(PlanTier tier, bool menuBoard) =>
        tier >= PlanTier.Growth
            ? new PlanCapabilitiesDto(true, true, true, true, true, true, true, MenuBoard: menuBoard)
            : new PlanCapabilitiesDto(false, false, false, false, false, false, false, MenuBoard: menuBoard);

    /// <summary>
    /// Catálogo Retail (InventoryItem). En items con control de stock, Stock ya descuenta las unidades
    /// reservadas por pedidos "pagar al recoger" abiertos y checkouts de Stripe vigentes (OrderService.ReservedUnitsAsync), para que
    /// "Quedan N" / "Agotado" en la tienda coincidan con lo que el API aceptará al pedir.
    /// </summary>
    private async Task<List<CatalogItemDto>> RetailItemsAsync(Guid affiliateId, string? saleMode)
    {
        var inventory = await _db.InventoryItems
            .Where(i => i.AffiliateId == affiliateId && i.IsPubliclyVisible && i.Status == "Active")
            .OrderBy(i => i.SortOrder).ThenBy(i => i.Name)
            .ToListAsync();
        // Modo cotización: el precio público no sale del servidor (ni el tachado ni los escalones). Lo mismo para
        // un producto con "precio bajo consulta" en cualquier modo. Los miembros con lista ven lo suyo por /prices.
        var quoteOnly = StoreSaleModes.Normalize(saleMode) == StoreSaleModes.Quote;
        var dtos = inventory.Select(CatalogItemMapper.FromInventoryItem).Select(d => HidePriceIfQuoted(d, quoteOnly)).ToList();

        // Documentos públicos (fichas, registros sanitarios) en una sola consulta para todo el catálogo.
        var docs = await _db.ProductDocuments
            .Where(d => d.AffiliateId == affiliateId && d.IsPublic)
            .OrderBy(d => d.SortOrder).ThenBy(d => d.Name)
            .ToListAsync();
        if (docs.Count > 0)
        {
            var byItem = docs.GroupBy(d => d.InventoryItemId)
                .ToDictionary(g => g.Key, g => (IReadOnlyList<ProductDocumentDto>)g.Select(ProductDocumentMapper.ToDto).ToList());
            dtos = dtos.Select(d => byItem.TryGetValue(d.Id, out var list) ? d with { Documents = list } : d).ToList();
        }
        if (!inventory.Any(i => i.TrackStock)) return dtos;

        var reserved = await OrderService.ReservedUnitsAsync(_db, affiliateId);
        // Por lote: lo que está en cuarentena, retirado, vencido o pasado de su fecha de retiro no se ofrece.
        var unsellable = await StockLedger.UnsellableAsync(_db, affiliateId, inventory.Where(i => i.TrackStock).Select(i => i.Id).ToList());

        return dtos
            .Select(d => d.TrackStock == true && d.Stock.HasValue
                ? d with { Stock = Math.Max(0, d.Stock.Value - (int)Math.Ceiling(reserved.GetValueOrDefault(d.Id)) - (int)Math.Ceiling(unsellable.GetValueOrDefault(d.Id))) }
                : d)
            .ToList();
    }

    public static CatalogItemDto HidePriceIfQuoted(CatalogItemDto d, bool quoteOnly)
    {
        if (!quoteOnly && d.Retail?.PriceOnRequest != true) return d;
        return d with
        {
            Price = 0,
            CompareAtPrice = null,
            Retail = (d.Retail ?? new RetailAttributesDto()) with { VolumeTiers = null, PriceOnRequest = true },
        };
    }
}
