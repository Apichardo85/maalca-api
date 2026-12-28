using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Maalca.Domain.Entities;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Application.Common;

/// <summary>Piezas comunes de Embarques: código visible, fotos privadas, tokens, candado y teléfono enmascarado.</summary>
public static partial class Pickups
{
    public const string ModuleToken = "embarques";
    public const int MaxPhotoBytes = 5 * 1024 * 1024;
    public const string RequestPhoto = "requests";
    public const string PaymentPhoto = "payments";

    public static string DisplayCode(int code) => $"EMB-{code}";

    /// <summary>Un solo cambio a la vez por negocio en numeración, paradas y cobros. Se suelta al cerrar la transacción.</summary>
    public static Task LockAsync(AppDbContext db, Guid affiliateId)
    {
        var key = $"{ModuleToken}:{affiliateId}";
        return db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))");
    }

    // ── Fotos privadas: el API reparte la ruta, la web sube el archivo y el API solo acepta rutas que él pudo dar ──

    public static string NewPhotoPath(Guid affiliateId, string kind, string? contentType)
    {
        var ext = contentType?.Trim().ToLowerInvariant() switch
        {
            "image/jpeg" or "image/jpg" => "jpg",
            "image/png" => "png",
            "image/webp" => "webp",
            "image/heic" => "heic",
            _ => throw new ArgumentException("La foto debe ser una imagen (JPG, PNG, WebP o HEIC)."),
        };
        return $"{ModuleToken}/{affiliateId}/{kind}/{Guid.NewGuid():N}.{ext}";
    }

    /// <summary>Sin esto, cualquiera podría guardar la ruta de un archivo privado de otro negocio y hacer que se lo firmen.</summary>
    public static string? ValidPhotoPath(Guid affiliateId, string kind, string? path)
    {
        var p = path?.Trim();
        if (string.IsNullOrEmpty(p)) return null;
        var prefix = $"{ModuleToken}/{affiliateId}/{kind}/";
        return p.StartsWith(prefix, StringComparison.Ordinal) && PhotoFile().IsMatch(p[prefix.Length..])
            ? p : throw new ArgumentException("La foto no es válida: súbela de nuevo.");
    }

    // ── Tokens ───────────────────────────────────────────────────────────────

    public static string NewTrackingToken() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));

    /// <summary>
    /// El token de reclamo sale de la clave de idempotencia, que solo conoce quien envió: así un reintento devuelve el
    /// mismo token sin que la base guarde ni el token ni la clave, solo sus hashes.
    /// </summary>
    public static string ClaimToken(Guid affiliateId, string idempotencyKey) => Hash($"claim:{affiliateId}:{idempotencyKey}");

    public static string Hash(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    /// <summary>"607-•••-0142": deja el área y el final, suficiente para reconocerlo sin poder llamar.</summary>
    public static string MaskPhone(string phone)
    {
        var digits = new string(phone.Where(char.IsAsciiDigit).ToArray());
        if (digits.Length < 7) return "•••";
        var area = digits.Length >= 10 ? digits[^10..^7] + "-" : "";
        return $"{area}•••-{digits[^4..]}";
    }

    [GeneratedRegex(@"^[0-9a-f]{32}\.(jpg|png|webp|heic)\z")] private static partial Regex PhotoFile();
}
