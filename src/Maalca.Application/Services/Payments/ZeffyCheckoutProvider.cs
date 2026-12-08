using System.Text.RegularExpressions;
using Maalca.Application.Common.Payments;
using Maalca.Domain.Enums;

namespace Maalca.Application.Services.Payments;

/// <summary>
/// Zeffy (plataforma de donaciones sin comisión para nonprofits). Links que acepta, con o sin prefijo de idioma:
///   https://www.zeffy.com/en-US/donation-form/{slug}
///   https://www.zeffy.com/donation-form/{slug}
///   https://www.zeffy.com/embed/donation-form/{slug}   (el src del código de embed)
/// El iframe usa la ruta /embed/ que entrega Zeffy en su código de "embed on your website"; el idioma, si el link
/// lo traía, va antes de /embed/ (así lo documenta Zeffy para forzar el idioma del formulario).
/// </summary>
public partial class ZeffyCheckoutProvider : IExternalCheckoutProvider
{
    private const string Base = "https://www.zeffy.com";

    // Tipos de campaña de Zeffy que se pueden incrustar como formulario.
    private static readonly HashSet<string> FormTypes = new(StringComparer.Ordinal)
    {
        "donation-form", "ticketing", "peer-to-peer", "membership",
    };

    public ExternalCheckoutProvider Provider => ExternalCheckoutProvider.Zeffy;

    public bool OwnsHost(string host) => host is "zeffy.com" or "www.zeffy.com";

    public ExternalCheckoutLink? TryParsePath(string[] segments)
    {
        var i = 0;
        string? locale = null;
        if (i < segments.Length && LocaleRx().IsMatch(segments[i]))
        {
            locale = segments[i];
            i++;
        }
        if (i < segments.Length && segments[i].Equals("embed", StringComparison.OrdinalIgnoreCase))
            i++;

        if (segments.Length - i != 2) return null;

        var formType = segments[i].ToLowerInvariant();
        var slug = segments[i + 1];
        if (!FormTypes.Contains(formType) || !SlugRx().IsMatch(slug)) return null;

        return new ExternalCheckoutLink(ExternalCheckoutProvider.Zeffy, formType, slug, locale);
    }

    public string EmbedUrl(ExternalCheckoutLink link) =>
        link.Locale is null
            ? $"{Base}/embed/{link.FormType}/{link.CampaignSlug}"
            : $"{Base}/{link.Locale}/embed/{link.FormType}/{link.CampaignSlug}";

    public string PageUrl(ExternalCheckoutLink link) =>
        $"{Base}/{link.Locale ?? "en-US"}/{link.FormType}/{link.CampaignSlug}";

    [GeneratedRegex("^[a-z]{2}(-[A-Za-z]{2})?$")]
    private static partial Regex LocaleRx();

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9-]{0,199}$")]
    private static partial Regex SlugRx();
}
