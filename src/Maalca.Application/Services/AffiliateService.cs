using System.Text.Json;
using System.Text.RegularExpressions;
using Maalca.Application.Common;
using Maalca.Application.Common.DTOs;
using Maalca.Application.Common.Interfaces;
using Maalca.Domain.Entities;
using Maalca.Domain.Enums;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Application.Services;

public class AffiliateService : IAffiliateService
{
    private static readonly Regex TimeFormat = new(@"^([01]\d|2[0-3]):[0-5]\d$", RegexOptions.Compiled);
    private static readonly Regex HexColor = new(@"^#[0-9a-fA-F]{6}$", RegexOptions.Compiled);

    // Escribe (o borra, con value null) una sola clave de Affiliate.Settings sin pisar las demás
    // (defaultTheme, spanishFlag, dealer...). Un JSON guardado roto se reemplaza por un objeto nuevo.
    private static string MergeSetting(string? settingsJson, string key, string? value)
    {
        System.Text.Json.Nodes.JsonObject root;
        try
        {
            root = System.Text.Json.Nodes.JsonNode.Parse(string.IsNullOrWhiteSpace(settingsJson) ? "{}" : settingsJson)
                as System.Text.Json.Nodes.JsonObject ?? new System.Text.Json.Nodes.JsonObject();
        }
        catch (JsonException) { root = new System.Text.Json.Nodes.JsonObject(); }

        if (value is null) root.Remove(key);
        else root[key] = value;
        return root.ToJsonString();
    }

    // "" = borrar (vuelve al cálculo automático de la plantilla); null = no tocar; resto = #RRGGBB.
    private static string? NormalizeColor(string value, string field)
    {
        var v = value.Trim();
        if (v.Length == 0) return null;
        if (!HexColor.IsMatch(v)) throw new ArgumentException($"{field} must be a hex color like #RRGGBB.");
        return v.ToUpperInvariant();
    }

    private readonly AppDbContext _context;
    private readonly IPlanLimitService _planLimit;

    public AffiliateService(AppDbContext context, IPlanLimitService planLimit)
    {
        _context = context;
        _planLimit = planLimit;
    }

    public async Task<AffiliateDto?> GetAffiliateAsync(Guid affiliateId)
    {
        var affiliate = await _context.Affiliates.FindAsync(affiliateId);
        if (affiliate == null) return null;

        return new AffiliateDto
        {
            Id = affiliate.Id.ToString(),
            Name = affiliate.Name,
            Branding = new BrandingDto
            {
                Logo = affiliate.Logo,
                PrimaryColor = affiliate.PrimaryColor,
                SecondaryColor = affiliate.SecondaryColor,
                HeroImage = affiliate.HeroImage
            },
            Modules = string.IsNullOrEmpty(affiliate.Modules)
                ? new List<string>()
                : affiliate.Modules.Split(',').ToList(),
            Features = JsonSerializer.Deserialize<Dictionary<string, bool>>(affiliate.Features) ?? new(),
            Settings = JsonSerializer.Deserialize<Dictionary<string, object>>(affiliate.Settings) ?? new()
        };
    }

    public async Task<AffiliatePublicProfileDto?> UpdateProfileAsync(Guid affiliateId, UpdateAffiliateProfileRequest request)
    {
        var affiliate = await _context.Affiliates.FindAsync(affiliateId);
        if (affiliate == null) return null;

        if (request.Name != null)
        {
            if (request.Name.Length < 2 || request.Name.Length > 100)
                throw new ArgumentException("Name must be between 2 and 100 characters.");
            affiliate.Name = request.Name.Trim();
        }
        // Saneo de fondo al guardar: la descripción llega como HTML del RichTextEditor. El display
        // ya sanea, pero no almacenamos vectores de XSS (cuenta comprometida o POST directo). Ver HtmlScrub.
        if (request.Description != null) affiliate.Description = HtmlScrub.SanitizeRichText(request.Description.Trim());
        if (request.DescriptionEn != null) affiliate.DescriptionEn = HtmlScrub.SanitizeRichText(request.DescriptionEn.Trim());
        if (request.LogoUrl != null) affiliate.LogoUrl = request.LogoUrl.Trim();
        if (request.CoverImageUrl != null) affiliate.CoverImageUrl = request.CoverImageUrl.Trim();
        if (request.ContactEmail != null) affiliate.ContactEmail = request.ContactEmail.Trim();
        if (request.Address != null) affiliate.Address = request.Address.Trim();
        if (request.Website != null) affiliate.Website = request.Website.Trim();
        if (request.ZoomLink != null) affiliate.ZoomLink = request.ZoomLink.Trim();
        if (request.PrimaryColor != null) affiliate.PrimaryColor = request.PrimaryColor.Trim();
        if (request.SecondaryColor != null) affiliate.SecondaryColor = NormalizeColor(request.SecondaryColor, "SecondaryColor");
        if (request.AccentColor != null) affiliate.AccentColor = NormalizeColor(request.AccentColor, "AccentColor");
        // Country solo se setea si todavía no hay una — Stripe no permite cambiar el país
        // de una cuenta conectada ya creada, así que una vez fijado no debería sobreescribirse
        // silenciosamente. Si el afiliado necesita corregirlo, es un caso manual.
        if (request.Country != null && affiliate.Country == null) affiliate.Country = request.Country.Trim().ToUpperInvariant();
        if (request.Currency != null)
        {
            var currency = request.Currency.Trim().ToUpperInvariant();
            if (currency != "USD" && currency != "DOP")
                throw new ArgumentException("Currency must be USD or DOP.");
            affiliate.Currency = currency;
        }
        if (request.AdFrequency.HasValue) affiliate.AdFrequency = request.AdFrequency.Value > 0 ? request.AdFrequency.Value : null;
        if (request.Language != null)
        {
            var lang = request.Language.Trim().ToLowerInvariant();
            if (lang is "es" or "en") affiliate.Language = lang;
        }
        if (request.BoardTheme != null)
        {
            if (!Enum.TryParse<BoardTheme>(request.BoardTheme, ignoreCase: true, out var theme))
                throw new ArgumentException($"Invalid boardTheme '{request.BoardTheme}'.");
            affiliate.BoardTheme = theme;
        }
        if (request.TransitionEffect != null)
        {
            if (!Enum.TryParse<BoardTransitionEffect>(request.TransitionEffect, ignoreCase: true, out var effect))
                throw new ArgumentException($"Invalid transitionEffect '{request.TransitionEffect}'.");
            affiliate.TransitionEffect = effect;
        }
        if (request.BoardLayout != null)
        {
            if (!Enum.TryParse<BoardLayout>(request.BoardLayout, ignoreCase: true, out var layout))
                throw new ArgumentException($"Invalid boardLayout '{request.BoardLayout}'.");
            affiliate.BoardLayout = layout;
        }
        if (request.BoardOrientation != null)
            affiliate.BoardOrientation = BoardPanelRules.ParseOrientation(request.BoardOrientation) ?? BoardOrientation.Landscape;
        if (request.BoardPanels != null)
            affiliate.BoardPanels = BoardPanelRules.SerializePanels(request.BoardPanels);
        if (request.StoreLayout != null)
        {
            var storeLayout = request.StoreLayout.Trim().ToLowerInvariant();
            if (storeLayout is not ("boutique" or "marketplace"))
                throw new ArgumentException("StoreLayout must be boutique or marketplace.");
            affiliate.StoreLayout = storeLayout;
        }
        if (request.StoreSaleMode != null)
        {
            var saleMode = request.StoreSaleMode.Trim().ToLowerInvariant();
            if (!StoreSaleModes.IsValid(saleMode))
                throw new ArgumentException("StoreSaleMode must be buy, quote or both.");
            affiliate.StoreSaleMode = saleMode;
        }
        if (request.StoreQuoteShowPrices != null)
            affiliate.StoreQuoteShowPrices = request.StoreQuoteShowPrices.Value;
        if (request.LanguagePolicy != null)
        {
            var policy = request.LanguagePolicy.Trim().ToLowerInvariant();
            if (policy is not ("visitor" or "business"))
                throw new ArgumentException("LanguagePolicy must be visitor or business.");
            affiliate.LanguagePolicy = policy;
        }
        if (request.CoverDisplay != null)
        {
            var cover = request.CoverDisplay.Trim().ToLowerInvariant();
            if (cover is not ("" or "band" or "overlay"))
                throw new ArgumentException("CoverDisplay must be band, overlay or empty.");
            affiliate.Settings = MergeSetting(affiliate.Settings, "coverDisplay", cover == "" ? null : cover);
        }

        await _context.SaveChangesAsync();

        return new AffiliatePublicProfileDto(
            affiliate.Id, affiliate.Name, affiliate.Slug!,
            affiliate.BusinessType.ToString(), affiliate.Plan.ToString(),
            affiliate.Description, affiliate.DescriptionEn, affiliate.PrimaryColor,
            affiliate.LogoUrl, affiliate.CoverImageUrl,
            affiliate.ContactEmail,
            affiliate.Address, affiliate.Website, affiliate.Country, affiliate.Currency, affiliate.ZoomLink,
            affiliate.SecondaryColor, affiliate.AccentColor,
            PublicCatalogService.ParseCoverDisplay(affiliate.Settings));
    }

    public async Task<AffiliateContentDto?> UpdateContentAsync(Guid affiliateId, UpdateAffiliateContentRequest request)
    {
        var affiliate = await _context.Affiliates.FindAsync(affiliateId);
        if (affiliate == null) return null;

        if (request.ProcessSteps != null)
        {
            foreach (var step in request.ProcessSteps)
            {
                if (string.IsNullOrWhiteSpace(step.Title))
                    throw new ArgumentException("ProcessSteps: title is required.");
                if (step.Title.Length > 200)
                    throw new ArgumentException("ProcessSteps: title must be at most 200 characters.");
                if (step.Description?.Length > 1000)
                    throw new ArgumentException("ProcessSteps: description must be at most 1000 characters.");
            }
            affiliate.ProcessSteps = JsonArrayField.Serialize(request.ProcessSteps);
        }

        if (request.Faq != null)
        {
            foreach (var item in request.Faq)
            {
                if (string.IsNullOrWhiteSpace(item.Question))
                    throw new ArgumentException("Faq: question is required.");
                if (item.Question.Length > 200)
                    throw new ArgumentException("Faq: question must be at most 200 characters.");
                if (item.Answer?.Length > 1000)
                    throw new ArgumentException("Faq: answer must be at most 1000 characters.");
            }
            affiliate.Faq = JsonArrayField.Serialize(request.Faq);
        }

        if (request.Horario != null)
        {
            foreach (var entry in request.Horario)
            {
                if (string.IsNullOrWhiteSpace(entry.Dia) || !DiaSemanaTokens.Whitelist.Contains(entry.Dia))
                    throw new ArgumentException($"Horario: '{entry.Dia}' is not a valid day.");
                if (!entry.Cerrado && (!TimeFormat.IsMatch(entry.Abre ?? "") || !TimeFormat.IsMatch(entry.Cierra ?? "")))
                    throw new ArgumentException($"Horario: Abre/Cierra must be in HH:mm format for '{entry.Dia}' when Cerrado is false.");
            }
            affiliate.Horario = JsonArrayField.Serialize(request.Horario);
        }

        if (request.SectionVisibility != null)
        {
            // Merge, no reemplazo — el front manda solo la clave que cambió, así una request
            // vieja/desactualizada nunca revive una sección que se había apagado por separado.
            var current = JsonDictField.Parse(affiliate.SectionVisibility);
            foreach (var (key, value) in request.SectionVisibility)
                current[key] = value;
            affiliate.SectionVisibility = JsonDictField.Serialize(current);
        }

        if (request.GalleryImages != null)
        {
            if (request.GalleryImages.Count > 12)
                throw new ArgumentException("GalleryImages: máximo 12 fotos.");
            foreach (var url in request.GalleryImages)
            {
                if (string.IsNullOrWhiteSpace(url))
                    throw new ArgumentException("GalleryImages: url is required.");
                if (url.Length > 2000)
                    throw new ArgumentException("GalleryImages: url must be at most 2000 characters.");
            }
            affiliate.GalleryImages = JsonArrayField.Serialize(request.GalleryImages);
        }

        if (request.MealPeriodHours != null)
        {
            var clean = new Dictionary<string, MealPeriodRangeDto>(StringComparer.OrdinalIgnoreCase);
            foreach (var (key, range) in request.MealPeriodHours)
            {
                var k = (key ?? "").Trim().ToLowerInvariant();
                if (k == "all_day" || !MealPeriodTokens.Whitelist.Contains(k))
                    throw new ArgumentException($"MealPeriodHours: '{key}' is not a valid meal period.");
                if (range is null || !TimeFormat.IsMatch(range.Start ?? "") || !TimeFormat.IsMatch(range.End ?? ""))
                    throw new ArgumentException($"MealPeriodHours: Start/End must be in HH:mm format for '{k}'.");
                if (range.Start == range.End)
                    throw new ArgumentException($"MealPeriodHours: '{k}' no puede empezar y terminar a la misma hora.");
                clean[k] = new MealPeriodRangeDto(range.Start, range.End);
            }
            affiliate.MealPeriodHours = clean.Count == 0 ? null : JsonObjectField.Serialize(clean);
        }

        if (request.CategoryTranslations != null)
        {
            if (request.CategoryTranslations.Count > 60)
                throw new ArgumentException("CategoryTranslations: máximo 60 categorías.");
            var cleanCats = new Dictionary<string, CategoryTranslationDto>();
            foreach (var (key, tr) in request.CategoryTranslations)
            {
                var k = (key ?? "").Trim();
                if (k.Length == 0) continue;
                if (k.Length > 80) throw new ArgumentException("CategoryTranslations: el nombre de la categoría es demasiado largo.");
                var es = string.IsNullOrWhiteSpace(tr?.Es) ? null : tr!.Es!.Trim();
                var en = string.IsNullOrWhiteSpace(tr?.En) ? null : tr!.En!.Trim();
                if ((es?.Length ?? 0) > 80 || (en?.Length ?? 0) > 80)
                    throw new ArgumentException("CategoryTranslations: la traducción es demasiado larga.");
                if (es is null && en is null) continue; // sin traducción = no se guarda
                cleanCats[k] = new CategoryTranslationDto(es, en);
            }
            affiliate.CategoryTranslations = cleanCats.Count == 0 ? null : JsonObjectField.Serialize(cleanCats);
        }

        if (request.DailyMenu != null)
        {
            // Cualquier ítem del catálogo del negocio, sea cual sea su tipo (platos, servicios o
            // productos de tienda): el diseño está disponible para todos los negocios, no solo restaurantes.
            var productIds = (await _context.Products.Where(p => p.AffiliateId == affiliateId).Select(p => p.Id).ToListAsync())
                .Concat(await _context.Services.Where(s => s.AffiliateId == affiliateId).Select(s => s.Id).ToListAsync())
                .Concat(await _context.InventoryItems.Where(i => i.AffiliateId == affiliateId).Select(i => i.Id).ToListAsync())
                .ToHashSet();
            var clean = BoardPanelRules.Normalize(request.DailyMenu, productIds);
            affiliate.DailyMenu = clean is null ? null : JsonObjectField.Serialize(clean);
        }

        // Causas ya no se valida/guarda acá -- ver CausaService (backlog 2026-09-25).

        if (request.CommunityImpact != null)
        {
            var impact = request.CommunityImpact;
            if (impact.FundraisingGoalAmount is < 0 || impact.FundraisingCurrentAmount is < 0)
                throw new ArgumentException("CommunityImpact: los montos no pueden ser negativos.");
            if (impact.DeliverySchedule?.Length > 200)
                throw new ArgumentException("CommunityImpact: deliverySchedule máx. 200 caracteres.");
            if (impact.DeliveryAcceptedItems?.Length > 300)
                throw new ArgumentException("CommunityImpact: deliveryAcceptedItems máx. 300 caracteres.");
            affiliate.CommunityImpact = JsonObjectField.Serialize(impact);
        }

        await _context.SaveChangesAsync();

        return new AffiliateContentDto(
            JsonArrayField.Parse<ProcessStepDto>(affiliate.ProcessSteps),
            JsonArrayField.Parse<FaqItemDto>(affiliate.Faq),
            JsonArrayField.Parse<HorarioEntryDto>(affiliate.Horario),
            JsonDictField.Parse(affiliate.SectionVisibility),
            JsonArrayField.Parse<string>(affiliate.GalleryImages),
            JsonObjectField.Parse<CommunityImpactDto>(affiliate.CommunityImpact),
            JsonObjectField.Parse<Dictionary<string, MealPeriodRangeDto>>(affiliate.MealPeriodHours),
            JsonObjectField.Parse<Dictionary<string, CategoryTranslationDto>>(affiliate.CategoryTranslations),
            JsonObjectField.Parse<DailyMenuDto>(affiliate.DailyMenu));
    }
}
