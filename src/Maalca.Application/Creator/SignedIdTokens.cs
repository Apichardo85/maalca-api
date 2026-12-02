using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;

namespace Maalca.Application.Creator;

/// <summary>
/// Enlaces que llevan un id firmado (HMAC-SHA256, llave derivada de Jwt:Key con rótulo propio, igual que
/// ReaderTokens). Sin tabla y sin vencimiento: el registro al que apunta decide si sigue sirviendo (compra pagada,
/// invitación pendiente). El propósito entra en la firma: un enlace de descarga nunca sirve como invitación.
/// </summary>
public sealed class SignedIdTokens
{
    public const string EbookDownload = "ebook-download";
    public const string ImprintInvite = "imprint-invite";
    public const string TranslationReview = "translation-review";

    private readonly byte[] _key;

    public SignedIdTokens(IConfiguration config)
    {
        var secret = config["Jwt:Key"] ?? "MaalcaSecretKey12345678901234567890";
        _key = SHA256.HashData(Encoding.UTF8.GetBytes("maalca-signed-id-v1|" + secret));
    }

    public string Issue(string purpose, Guid id)
    {
        var payload = id.ToByteArray();
        return B64(payload) + "." + B64(Sign(purpose, payload));
    }

    public Guid? Read(string purpose, string? token)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 100) return null;
        var dot = token.IndexOf('.');
        if (dot <= 0 || dot == token.Length - 1) return null;
        try
        {
            var payload = FromB64(token[..dot]);
            var sig = FromB64(token[(dot + 1)..]);
            if (payload.Length != 16 || sig.Length != 16) return null;
            return CryptographicOperations.FixedTimeEquals(Sign(purpose, payload), sig) ? new Guid(payload) : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private byte[] Sign(string purpose, byte[] payload)
    {
        var data = Encoding.UTF8.GetBytes(purpose + "|").Concat(payload).ToArray();
        return HMACSHA256.HashData(_key, data)[..16];
    }

    private static string B64(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] FromB64(string s)
    {
        var t = s.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(t.PadRight(t.Length + (4 - t.Length % 4) % 4, '='));
    }
}
