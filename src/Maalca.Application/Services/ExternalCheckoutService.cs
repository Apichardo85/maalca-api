using Maalca.Application.Common.Payments;
using Maalca.Domain.Entities;
using Maalca.Domain.Enums;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Application.Services;

// ── DTOs ─────────────────────────────────────────────────────────────────────
// Modos como texto en minúscula ("modal" | "embedded" | "link", "hidden" | "maalca"): el API no serializa
// enums como texto de forma global y estos valores los lee directo la web.

/// <summary>Link pegado por el dueño, para la vista previa del dashboard.</summary>
public record ExternalCheckoutValidateRequest(string? Url);

public record ExternalCheckoutPreviewDto(string Provider, string FormType, string CampaignSlug, string? Locale, string EmbedUrl, string PageUrl);

public record DonationCheckoutRequest(string? Url, string? DisplayMode, string? ProgressSource);

/// <summary>Lo que ve el dueño en su dashboard.</summary>
public record DonationCheckoutDto(
    Guid Id, string Provider, string FormType, string CampaignSlug, string? Locale,
    string DisplayMode, string ProgressSource, string EmbedUrl, string PageUrl);

/// <summary>Lo que recibe la página pública: solo las URLs armadas por MaalCa, nunca lo que pegó el dueño.</summary>
public record PublicDonationCheckoutDto(string Provider, string DisplayMode, string ProgressSource, string EmbedUrl, string PageUrl);

public interface IExternalCheckoutService
{
    ExternalCheckoutPreviewDto Validate(string? url);
    Task<DonationCheckoutDto?> GetDonationCheckoutAsync(Guid affiliateId);
    Task<DonationCheckoutDto> SetDonationCheckoutAsync(Guid affiliateId, DonationCheckoutRequest request);
    Task<bool> ClearDonationCheckoutAsync(Guid affiliateId);
    Task<PublicDonationCheckoutDto?> GetPublicDonationCheckoutAsync(string slug);
}

/// <summary>
/// Cobro externo del botón de donar (Community). El dinero nunca pasa por MaalCa: aquí solo se valida el link,
/// se guarda lo que sale de él ya limpio y se arman las URLs que la página pública incrusta. Ver ExternalCheckout.cs.
/// </summary>
public class ExternalCheckoutService : IExternalCheckoutService
{
    private readonly AppDbContext _db;
    private readonly IReadOnlyList<IExternalCheckoutProvider> _providers;

    public ExternalCheckoutService(AppDbContext db, IEnumerable<IExternalCheckoutProvider> providers)
    {
        _db = db;
        _providers = providers.ToList();
    }

    public ExternalCheckoutPreviewDto Validate(string? url)
    {
        var (provider, link) = ExternalCheckoutNormalizer.Normalize(url, _providers);
        return new ExternalCheckoutPreviewDto(
            link.Provider.ToString().ToLowerInvariant(), link.FormType, link.CampaignSlug, link.Locale,
            provider.EmbedUrl(link), provider.PageUrl(link));
    }

    public async Task<DonationCheckoutDto?> GetDonationCheckoutAsync(Guid affiliateId)
    {
        var checkout = await _db.Affiliates
            .Where(a => a.Id == affiliateId)
            .Select(a => a.DonationExternalCheckout)
            .FirstOrDefaultAsync();
        return checkout is null ? null : ToDto(checkout);
    }

    public async Task<DonationCheckoutDto> SetDonationCheckoutAsync(Guid affiliateId, DonationCheckoutRequest request)
    {
        var affiliate = await _db.Affiliates
            .Include(a => a.DonationExternalCheckout)
            .FirstOrDefaultAsync(a => a.Id == affiliateId)
            ?? throw new KeyNotFoundException("Negocio no encontrado.");
        if (affiliate.BusinessType != BusinessType.Community)
            throw new ArgumentException("El cobro externo de donaciones es solo para espacios de Comunidad por ahora.");

        var (_, link) = ExternalCheckoutNormalizer.Normalize(request.Url, _providers);
        var displayMode = ParseDisplayMode(request.DisplayMode);
        var progress = ParseProgress(request.ProgressSource);

        // Se edita la fila existente en vez de crear otra: un solo cobro externo por botón, y el historial de
        // cambios ([Versioned]) muestra el antes y el después del mismo registro.
        var checkout = affiliate.DonationExternalCheckout;
        if (checkout is null)
        {
            checkout = new ExternalCheckout { AffiliateId = affiliateId };
            _db.ExternalCheckouts.Add(checkout);
            affiliate.DonationExternalCheckout = checkout;
        }
        else
        {
            checkout.UpdatedAt = DateTime.UtcNow;
        }

        checkout.Provider = link.Provider;
        checkout.FormType = link.FormType;
        checkout.CampaignSlug = link.CampaignSlug;
        checkout.Locale = link.Locale;
        checkout.DisplayMode = displayMode;
        checkout.ProgressSource = progress;

        await _db.SaveChangesAsync();
        return ToDto(checkout);
    }

    public async Task<bool> ClearDonationCheckoutAsync(Guid affiliateId)
    {
        var affiliate = await _db.Affiliates
            .Include(a => a.DonationExternalCheckout)
            .FirstOrDefaultAsync(a => a.Id == affiliateId);
        if (affiliate?.DonationExternalCheckout is null) return false;

        var checkout = affiliate.DonationExternalCheckout;
        affiliate.DonationExternalCheckoutId = null;
        affiliate.DonationExternalCheckout = null;
        _db.ExternalCheckouts.Remove(checkout);
        await _db.SaveChangesAsync();
        return true;
    }

    public async Task<PublicDonationCheckoutDto?> GetPublicDonationCheckoutAsync(string slug)
    {
        var checkout = await _db.Affiliates
            .Where(a => a.Slug == slug && a.Published && a.BusinessType == BusinessType.Community)
            .Select(a => a.DonationExternalCheckout)
            .FirstOrDefaultAsync();
        if (checkout is null) return null;

        var dto = ToDto(checkout);
        return new PublicDonationCheckoutDto(dto.Provider, dto.DisplayMode, dto.ProgressSource, dto.EmbedUrl, dto.PageUrl);
    }

    private DonationCheckoutDto ToDto(ExternalCheckout c)
    {
        var provider = _providers.First(p => p.Provider == c.Provider);
        var link = new ExternalCheckoutLink(c.Provider, c.FormType, c.CampaignSlug, c.Locale);
        return new DonationCheckoutDto(
            c.Id, c.Provider.ToString().ToLowerInvariant(), c.FormType, c.CampaignSlug, c.Locale,
            c.DisplayMode.ToString().ToLowerInvariant(), c.ProgressSource.ToString().ToLowerInvariant(),
            provider.EmbedUrl(link), provider.PageUrl(link));
    }

    private static ExternalCheckoutDisplayMode ParseDisplayMode(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        null or "" or "modal" => ExternalCheckoutDisplayMode.Modal,
        "embedded" => ExternalCheckoutDisplayMode.Embedded,
        "link" => ExternalCheckoutDisplayMode.Link,
        _ => throw new ArgumentException("Modo inválido: usa modal, embedded o link."),
    };

    private static ExternalCheckoutProgressSource ParseProgress(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        null or "" or "hidden" => ExternalCheckoutProgressSource.Hidden,
        "maalca" => ExternalCheckoutProgressSource.MaalCa,
        _ => throw new ArgumentException("Progreso inválido: usa hidden o maalca."),
    };
}
