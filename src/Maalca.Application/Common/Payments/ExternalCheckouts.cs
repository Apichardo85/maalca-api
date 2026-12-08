using System.Globalization;
using System.Text;
using Maalca.Domain.Enums;

namespace Maalca.Application.Common.Payments;

/// <summary>Lo que se guarda de un link externo ya limpio y validado.</summary>
public record ExternalCheckoutLink(ExternalCheckoutProvider Provider, string FormType, string CampaignSlug, string? Locale);

/// <summary>
/// Una plataforma externa de cobro (Zeffy hoy). La lista de proveedores registrados ES la lista blanca de
/// dominios que MaalCa incrusta: agregar uno es un cambio de código revisado, no una configuración abierta.
/// </summary>
public interface IExternalCheckoutProvider
{
    ExternalCheckoutProvider Provider { get; }

    /// <summary>¿El host del link es de este proveedor? (sin validar todavía la ruta)</summary>
    bool OwnsHost(string host);

    /// <summary>Reconoce la ruta ya decodificada y limpia. Null si no es un formulario reconocible.</summary>
    ExternalCheckoutLink? TryParsePath(string[] segments);

    /// <summary>URL para el iframe.</summary>
    string EmbedUrl(ExternalCheckoutLink link);

    /// <summary>URL de la página del proveedor (modo link y respaldo si el iframe no carga).</summary>
    string PageUrl(ExternalCheckoutLink link);
}

/// <summary>Error legible al validar un link. Code va al cliente para que traduzca el mensaje.</summary>
public class ExternalCheckoutLinkException : ArgumentException
{
    public string Code { get; }

    public ExternalCheckoutLinkException(string code, string message) : base(message)
    {
        Code = code;
    }
}

/// <summary>
/// Limpia y reconoce un link pegado por el dueño. Existe porque los links copiados de redes sociales llegan
/// sucios: el post de NTC en Facebook traía "%E2%81%A0%EF%BF%BD" (U+2060 WORD JOINER invisible + U+FFFD) pegado
/// al slug y "?fbclid=..." al final, y Zeffy respondía "Oops". Aquí se quitan los caracteres de formato
/// invisibles, el de reemplazo y los espacios de cada segmento, se descarta la query y el fragmento, y solo se
/// acepta un host de un proveedor registrado.
/// </summary>
public static class ExternalCheckoutNormalizer
{
    public const string CodeEmpty = "EMPTY_LINK";
    public const string CodeInvalid = "INVALID_LINK";
    public const string CodeUnsupported = "UNSUPPORTED_PROVIDER";
    public const string CodeUnrecognized = "UNRECOGNIZED_LINK";

    public static (IExternalCheckoutProvider Provider, ExternalCheckoutLink Link) Normalize(
        string? raw, IEnumerable<IExternalCheckoutProvider> providers)
    {
        var text = Clean(raw ?? string.Empty);
        if (text.Length == 0)
            throw new ExternalCheckoutLinkException(CodeEmpty, "Pega el link de tu campaña.");

        if (!text.Contains("://", StringComparison.Ordinal))
            text = "https://" + text;

        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
            throw new ExternalCheckoutLinkException(CodeInvalid, "Eso no parece un link válido.");

        var host = uri.Host.ToLowerInvariant();
        var provider = providers.FirstOrDefault(p => p.OwnsHost(host));
        if (provider is null)
            throw new ExternalCheckoutLinkException(CodeUnsupported, $"Todavía no se puede incrustar {host}. Por ahora: Zeffy.");

        var segments = uri.AbsolutePath
            .Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Select(s => Clean(Uri.UnescapeDataString(s)))
            .Where(s => s.Length > 0)
            .ToArray();

        var link = provider.TryParsePath(segments)
            ?? throw new ExternalCheckoutLinkException(CodeUnrecognized, "No reconocemos ese link como un formulario de la plataforma. Copia el link de compartir de tu campaña.");

        return (provider, link);
    }

    /// <summary>Quita espacios, caracteres de formato invisibles (categoría Cf: U+200B–U+200F, U+2060, U+FEFF, ...) y U+FFFD.</summary>
    public static string Clean(string value)
    {
        var sb = new StringBuilder(value.Length);
        foreach (var ch in value)
        {
            if (char.IsWhiteSpace(ch) || ch == '�') continue;
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.Format) continue;
            sb.Append(ch);
        }
        return sb.ToString();
    }
}
