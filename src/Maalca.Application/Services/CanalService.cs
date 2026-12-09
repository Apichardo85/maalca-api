using System.Text.RegularExpressions;
using Maalca.Application.Common.DTOs;
using Maalca.Application.Common.Interfaces;
using Maalca.Domain.Entities;
using Maalca.Domain.Enums;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Application.Services;

public class CanalService : ICanalService
{
    private static readonly HashSet<CanalTipo> ManualTipos = new()
    {
        CanalTipo.WhatsApp, CanalTipo.Email, CanalTipo.Telefono
    };

    private static readonly HashSet<CanalTipo> EnlaceTipos = new()
    {
        CanalTipo.Facebook, CanalTipo.Instagram, CanalTipo.TikTok, CanalTipo.LinkedIn,
        CanalTipo.DoorDash, CanalTipo.UberEats, CanalTipo.Grubhub
    };

    // Dominios aceptados por proveedor de delivery. El enlace se guarda y se pinta como href en la
    // página pública, así que solo se admite https hacia el dominio real del proveedor (o su
    // acortador oficial) — nunca un esquema arbitrario ni un host ajeno.
    private static readonly Dictionary<CanalTipo, (string Nombre, string[] Hosts)> DeliveryProviders = new()
    {
        [CanalTipo.DoorDash] = ("DoorDash", new[] { "doordash.com", "drd.sh" }),
        [CanalTipo.UberEats] = ("Uber Eats", new[] { "ubereats.com", "ubr.to" }),
        [CanalTipo.Grubhub]  = ("Grubhub", new[] { "grubhub.com" }),
    };

    private static readonly Regex EmailRegex = new(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.Compiled);

    private static readonly Regex FacebookRegex = new(
        @"^(?:https?:\/\/)?(?:www\.)?facebook\.com\/([A-Za-z0-9_.\-]+)\/?(?:\?.*)?$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex InstagramRegex = new(
        @"^(?:https?:\/\/)?(?:www\.)?instagram\.com\/([A-Za-z0-9_.]+)\/?(?:\?.*)?$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex TikTokRegex = new(
        @"^(?:https?:\/\/)?(?:www\.)?tiktok\.com\/@([A-Za-z0-9_.]+)\/?(?:\?.*)?$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    // Perfil (/in/) o página de organización (/company/, /school/, /showcase/): una nonprofit suele tener página.
    private static readonly Regex LinkedInRegex = new(
        @"^(?:https?:\/\/)?(?:[a-z]{2,3}\.)?(?:www\.)?linkedin\.com\/(in|company|school|showcase)\/([A-Za-z0-9_\-%]+)\/?(?:\?.*)?$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private readonly AppDbContext _db;
    private readonly IPlanLimitService _planLimit;

    public CanalService(AppDbContext db, IPlanLimitService planLimit)
    {
        _db = db;
        _planLimit = planLimit;
    }

    public async Task<List<CanalDto>> GetCanalesAsync(Guid affiliateId)
    {
        var canales = await _db.Canales
            .Where(c => c.AffiliateId == affiliateId)
            .OrderBy(c => c.Orden)
            .ToListAsync();

        return canales.Select(Map).ToList();
    }

    public async Task<CanalDto> CreateAsync(Guid affiliateId, CreateCanalRequest request)
    {
        var affiliate = await _db.Affiliates.FindAsync(affiliateId)
            ?? throw new KeyNotFoundException($"Affiliate {affiliateId} not found.");

        if (!Enum.TryParse<CanalTipo>(request.Tipo, ignoreCase: true, out var tipo) ||
            (!ManualTipos.Contains(tipo) && !EnlaceTipos.Contains(tipo)))
            throw new ArgumentException($"Unsupported Tipo: {request.Tipo}. Only WhatsApp, Email, Telefono, Facebook, Instagram, TikTok, DoorDash, UberEats, Grubhub are supported in this phase.");

        if (!Enum.TryParse<CanalMetodo>(request.Metodo, ignoreCase: true, out var metodo))
            throw new ArgumentException($"Unsupported Metodo: {request.Metodo}.");

        if (ManualTipos.Contains(tipo) && metodo != CanalMetodo.Manual)
            throw new ArgumentException($"Unsupported Metodo: {request.Metodo}. Only Manual is supported for {tipo} in this phase.");

        if (EnlaceTipos.Contains(tipo) && metodo != CanalMetodo.Enlace)
            throw new ArgumentException($"Unsupported Metodo: {request.Metodo}. Only Enlace is supported for {tipo} in this phase.");

        if (string.IsNullOrWhiteSpace(request.ValorCrudo))
            throw new ArgumentException("ValorCrudo is required.");

        var canal = new Canal
        {
            AffiliateId = affiliateId,
            Tipo = tipo,
            Metodo = metodo,
            ValorCrudo = request.ValorCrudo,
            EnlaceGenerado = GenerarEnlace(tipo, request.ValorCrudo),
            NombreVisible = request.NombreVisible,
            Orden = request.Orden,
            Activo = true,
            Verificado = false
        };

        _db.Canales.Add(canal);
        await _db.SaveChangesAsync();
        return Map(canal);
    }

    public async Task<CanalDto?> UpdateAsync(Guid affiliateId, Guid canalId, UpdateCanalRequest request)
    {
        var canal = await _db.Canales
            .FirstOrDefaultAsync(c => c.Id == canalId && c.AffiliateId == affiliateId);
        if (canal == null) return null;

        var affiliate = await _db.Affiliates.FindAsync(affiliateId)
            ?? throw new KeyNotFoundException($"Affiliate {affiliateId} not found.");

        if (request.ValorCrudo != null)
        {
            if (string.IsNullOrWhiteSpace(request.ValorCrudo))
                throw new ArgumentException("ValorCrudo is required.");
            canal.ValorCrudo = request.ValorCrudo;
            canal.EnlaceGenerado = GenerarEnlace(canal.Tipo, request.ValorCrudo);
        }
        if (request.NombreVisible != null) canal.NombreVisible = request.NombreVisible;
        if (request.Orden.HasValue) canal.Orden = request.Orden.Value;
        if (request.Activo.HasValue) canal.Activo = request.Activo.Value;

        await _db.SaveChangesAsync();
        if (canal.Tipo == CanalTipo.WhatsApp) await ClearLegacyWhatsAppIfNoActiveCanalAsync(affiliateId);
        return Map(canal);
    }

    // El campo plano Affiliate.WhatsApp es el respaldo para negocios que nunca usaron Canales. Si el
    // dueño apaga o borra su canal de WhatsApp y el respaldo queda, la tienda lo sigue mostrando
    // (botón "Confirmar por WhatsApp" en el carrito). Sin canal activo, el respaldo se limpia.
    private async Task ClearLegacyWhatsAppIfNoActiveCanalAsync(Guid affiliateId)
    {
        var stillActive = await _db.Canales.AnyAsync(c =>
            c.AffiliateId == affiliateId && c.Tipo == CanalTipo.WhatsApp && c.Activo);
        if (stillActive) return;
        var affiliate = await _db.Affiliates.FindAsync(affiliateId);
        if (affiliate == null || string.IsNullOrEmpty(affiliate.WhatsApp)) return;
        affiliate.WhatsApp = null;
        await _db.SaveChangesAsync();
    }

    public async Task<bool> DeleteAsync(Guid affiliateId, Guid canalId)
    {
        var canal = await _db.Canales
            .FirstOrDefaultAsync(c => c.Id == canalId && c.AffiliateId == affiliateId);
        if (canal == null) return false;

        var wasWhatsApp = canal.Tipo == CanalTipo.WhatsApp;
        _db.Canales.Remove(canal);
        await _db.SaveChangesAsync();
        if (wasWhatsApp) await ClearLegacyWhatsAppIfNoActiveCanalAsync(affiliateId);
        return true;
    }

    private static string GenerarEnlace(CanalTipo tipo, string valorCrudo) => tipo switch
    {
        CanalTipo.WhatsApp => BuildWhatsAppLink(valorCrudo),
        CanalTipo.Email => BuildEmailLink(valorCrudo),
        CanalTipo.Telefono => BuildPhoneLink(valorCrudo),
        CanalTipo.Facebook => BuildFacebookLink(valorCrudo),
        CanalTipo.Instagram => BuildInstagramLink(valorCrudo),
        CanalTipo.TikTok => BuildTikTokLink(valorCrudo),
        CanalTipo.LinkedIn => BuildLinkedInLink(valorCrudo),
        CanalTipo.DoorDash or CanalTipo.UberEats or CanalTipo.Grubhub => BuildDeliveryLink(tipo, valorCrudo),
        _ => throw new ArgumentException($"Cannot generate link for Tipo {tipo} in this phase.")
    };

    private static string BuildWhatsAppLink(string raw)
    {
        var digits = new string(raw.Where(char.IsDigit).ToArray());
        if (digits.Length < 11)
            throw new ArgumentException("El número de WhatsApp debe incluir el código de país (ej. 1 para RD/USA): 18095551234");
        return $"https://wa.me/{digits}";
    }

    private static string BuildEmailLink(string raw)
    {
        if (!EmailRegex.IsMatch(raw))
            throw new ArgumentException("Invalid email format.");
        return $"mailto:{raw}";
    }

    private static string BuildPhoneLink(string raw)
    {
        var digits = new string(raw.Where(char.IsDigit).ToArray());
        if (digits.Length < 7)
            throw new ArgumentException("Phone number must have at least 7 digits.");
        var prefix = raw.TrimStart().StartsWith("+") ? "+" : "";
        return $"tel:{prefix}{digits}";
    }

    private static string BuildFacebookLink(string raw)
    {
        var match = FacebookRegex.Match(raw.Trim());
        if (!match.Success)
            throw new ArgumentException("Ese no parece un link de Facebook válido.");
        return $"https://facebook.com/{match.Groups[1].Value}";
    }

    private static string BuildInstagramLink(string raw)
    {
        var match = InstagramRegex.Match(raw.Trim());
        if (!match.Success)
            throw new ArgumentException("Ese no parece un link de Instagram válido.");
        return $"https://instagram.com/{match.Groups[1].Value}";
    }

    private static string BuildTikTokLink(string raw)
    {
        var match = TikTokRegex.Match(raw.Trim());
        if (!match.Success)
            throw new ArgumentException("Ese no parece un link de TikTok válido.");
        return $"https://tiktok.com/@{match.Groups[1].Value}";
    }

    private static string BuildLinkedInLink(string raw)
    {
        var match = LinkedInRegex.Match(raw.Trim());
        if (!match.Success)
            throw new ArgumentException("Ese no parece un link de LinkedIn válido (perfil /in/ o página /company/).");
        return $"https://www.linkedin.com/{match.Groups[1].Value.ToLowerInvariant()}/{match.Groups[2].Value}";
    }

    private static string BuildDeliveryLink(CanalTipo tipo, string raw)
    {
        var (nombre, hosts) = DeliveryProviders[tipo];
        var invalid = new ArgumentException($"Ese no parece un link de {nombre} válido.");

        var trimmed = raw.Trim();
        if (!trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
            !trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            trimmed = "https://" + trimmed;

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri)) throw invalid;
        if (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp) throw invalid;

        var host = uri.Host.ToLowerInvariant();
        if (!hosts.Any(h => host == h || host.EndsWith("." + h))) throw invalid;

        // Siempre se normaliza a https, sin credenciales ni puerto.
        return $"https://{host}{uri.PathAndQuery}";
    }

    private static CanalDto Map(Canal c) => new(
        c.Id, c.Tipo.ToString(), c.Metodo.ToString(), c.ValorCrudo, c.EnlaceGenerado,
        c.NombreVisible, c.Verificado, c.Orden, c.Activo);
}
