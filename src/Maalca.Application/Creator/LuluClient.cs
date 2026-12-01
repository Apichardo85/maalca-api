using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;

namespace Maalca.Application.Creator;

/// <summary>Error de la API de Lulu con su mensaje (para mostrarlo en el panel tal cual).</summary>
public sealed class LuluException : Exception
{
    public int Status { get; }
    public LuluException(int status, string message) : base(message) => Status = status;
}

/// <summary>
/// Cliente mínimo de la Lulu Print API (imprime y envía bajo demanda). Cuenta de MaalCa: LULU_CLIENT_KEY y
/// LULU_CLIENT_SECRET; LULU_ENV=production usa api.lulu.com, cualquier otro valor el sandbox (api.sandbox.lulu.com).
/// Lulu cobra cada trabajo a la tarjeta de la cuenta (pagos automáticos); MaalCa lo recupera como comisión del cargo.
/// Token OpenID Connect (client_credentials) en caché hasta un minuto antes de vencer.
/// </summary>
public sealed class LuluClient
{
    private static readonly SemaphoreSlim TokenLock = new(1, 1);
    private static string? _token;
    private static DateTime _tokenUntil;
    private static string? _tokenFor;

    private readonly IHttpClientFactory _http;
    private readonly ILogger<LuluClient> _logger;

    public LuluClient(IHttpClientFactory http, ILogger<LuluClient> logger)
    {
        _http = http;
        _logger = logger;
    }

    private static string? Key => Environment.GetEnvironmentVariable("LULU_CLIENT_KEY");
    private static string? Secret => Environment.GetEnvironmentVariable("LULU_CLIENT_SECRET");
    public static bool IsProduction => string.Equals(Environment.GetEnvironmentVariable("LULU_ENV"), "production", StringComparison.OrdinalIgnoreCase);
    public static bool Configured => !string.IsNullOrWhiteSpace(Key) && !string.IsNullOrWhiteSpace(Secret);
    private static string BaseUrl => IsProduction ? "https://api.lulu.com" : "https://api.sandbox.lulu.com";

    /// <summary>Tamaño + B/N + estándar + tapa blanda + papel 60# (blanco/crema) + acabado (mate/brillo), sin tela ni foil.</summary>
    public static string PodPackageId(string trim, string paper, string finish) =>
        $"{trim}BWSTDPB060{(paper == "white" ? "UW" : "UC")}444{(finish == "gloss" ? "G" : "M")}XX";

    private async Task<string> TokenAsync(CancellationToken ct)
    {
        if (!Configured) throw new LuluException(503, "Lulu no está configurado (faltan LULU_CLIENT_KEY / LULU_CLIENT_SECRET).");
        var who = BaseUrl + "|" + Key;
        if (_token is not null && _tokenFor == who && DateTime.UtcNow < _tokenUntil) return _token;
        await TokenLock.WaitAsync(ct);
        try
        {
            if (_token is not null && _tokenFor == who && DateTime.UtcNow < _tokenUntil) return _token;
            var client = _http.CreateClient();
            using var req = new HttpRequestMessage(HttpMethod.Post, $"{BaseUrl}/auth/realms/glasstree/protocol/openid-connect/token")
            {
                Content = new FormUrlEncodedContent(new Dictionary<string, string> { ["grant_type"] = "client_credentials" }),
            };
            req.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{Key}:{Secret}")));
            using var res = await client.SendAsync(req, ct);
            var body = await res.Content.ReadAsStringAsync(ct);
            if (!res.IsSuccessStatusCode) throw new LuluException((int)res.StatusCode, "Lulu rechazó las credenciales: " + Short(body));
            var json = JsonNode.Parse(body)!;
            _token = json["access_token"]!.GetValue<string>();
            var expires = json["expires_in"]?.GetValue<int>() ?? 300;
            _tokenUntil = DateTime.UtcNow.AddSeconds(Math.Max(30, expires - 60));
            _tokenFor = who;
            return _token;
        }
        finally
        {
            TokenLock.Release();
        }
    }

    private async Task<JsonNode?> SendAsync(HttpMethod method, string path, object? body, CancellationToken ct)
    {
        var token = await TokenAsync(ct);
        var client = _http.CreateClient();
        client.Timeout = TimeSpan.FromSeconds(60);
        using var req = new HttpRequestMessage(method, BaseUrl + path);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (body is not null) req.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        using var res = await client.SendAsync(req, ct);
        var text = await res.Content.ReadAsStringAsync(ct);
        if (!res.IsSuccessStatusCode)
        {
            _logger.LogWarning("[Lulu] {Method} {Path} → {Status}: {Body}", method, path, (int)res.StatusCode, Short(text));
            throw new LuluException((int)res.StatusCode, Describe(text));
        }
        return string.IsNullOrWhiteSpace(text) ? null : JsonNode.Parse(text);
    }

    public Task<JsonNode?> ValidateInteriorAsync(string url, string podPackageId, CancellationToken ct = default) =>
        SendAsync(HttpMethod.Post, "/validate-interior/", new { source_url = url, pod_package_id = podPackageId }, ct);

    public Task<JsonNode?> GetInteriorValidationAsync(long id, CancellationToken ct = default) =>
        SendAsync(HttpMethod.Get, $"/validate-interior/{id}/", null, ct);

    public Task<JsonNode?> ValidateCoverAsync(string url, string podPackageId, int pages, CancellationToken ct = default) =>
        SendAsync(HttpMethod.Post, "/validate-cover/", new { source_url = url, pod_package_id = podPackageId, interior_page_count = pages }, ct);

    public Task<JsonNode?> GetCoverValidationAsync(long id, CancellationToken ct = default) =>
        SendAsync(HttpMethod.Get, $"/validate-cover/{id}/", null, ct);

    public Task<JsonNode?> CoverDimensionsAsync(string podPackageId, int pages, CancellationToken ct = default) =>
        SendAsync(HttpMethod.Post, "/cover-dimensions/", new { pod_package_id = podPackageId, interior_page_count = pages, unit = "inch" }, ct);

    public Task<JsonNode?> ShippingOptionsAsync(string podPackageId, int pages, int quantity, object address, CancellationToken ct = default) =>
        SendAsync(HttpMethod.Post, "/shipping-options/", new
        {
            currency = "USD",
            line_items = new[] { new { page_count = pages, pod_package_id = podPackageId, quantity } },
            shipping_address = address,
        }, ct);

    public Task<JsonNode?> CostAsync(string podPackageId, int pages, int quantity, object address, string level, CancellationToken ct = default) =>
        SendAsync(HttpMethod.Post, "/print-job-cost-calculations/", new
        {
            line_items = new[] { new { page_count = pages, pod_package_id = podPackageId, quantity } },
            shipping_address = address,
            shipping_option = level,
        }, ct);

    public Task<JsonNode?> CreatePrintJobAsync(object body, CancellationToken ct = default) =>
        SendAsync(HttpMethod.Post, "/print-jobs/", body, ct);

    public Task<JsonNode?> GetPrintJobAsync(string id, CancellationToken ct = default) =>
        SendAsync(HttpMethod.Get, $"/print-jobs/{Uri.EscapeDataString(id)}/", null, ct);

    public Task<JsonNode?> CancelPrintJobAsync(string id, CancellationToken ct = default) =>
        SendAsync(HttpMethod.Put, $"/print-jobs/{Uri.EscapeDataString(id)}/status/", new { name = "CANCELED" }, ct);

    public Task<JsonNode?> ListWebhooksAsync(CancellationToken ct = default) =>
        SendAsync(HttpMethod.Get, "/webhooks/", null, ct);

    public Task<JsonNode?> CreateWebhookAsync(string url, CancellationToken ct = default) =>
        SendAsync(HttpMethod.Post, "/webhooks/", new { topics = new[] { "PRINT_JOB_STATUS_CHANGED" }, url }, ct);

    /// <summary>Firma del aviso de Lulu: HMAC-SHA256 del cuerpo crudo con el secreto de la API (Lulu-HMAC-SHA256).</summary>
    public static bool VerifySignature(string rawBody, string? header)
    {
        if (string.IsNullOrWhiteSpace(header) || string.IsNullOrWhiteSpace(Secret)) return false;
        var mac = HMACSHA256.HashData(Encoding.UTF8.GetBytes(Secret!), Encoding.UTF8.GetBytes(rawBody));
        var given = header.Trim();
        var hex = Convert.ToHexString(mac);
        if (string.Equals(given, hex, StringComparison.OrdinalIgnoreCase)) return true;
        return string.Equals(given, Convert.ToBase64String(mac), StringComparison.Ordinal);
    }

    /// <summary>Decimal de un campo de Lulu (vienen como texto: "12.34").</summary>
    public static decimal? Money(JsonNode? node)
    {
        if (node is null) return null;
        try
        {
            var s = node.GetValueKind() == JsonValueKind.String ? node.GetValue<string>() : node.ToJsonString();
            return decimal.TryParse(s, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    public static string? Text(JsonNode? node)
    {
        if (node is null) return null;
        return node.GetValueKind() switch
        {
            JsonValueKind.String => node.GetValue<string>(),
            JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False => node.ToJsonString(),
            _ => null,
        };
    }

    private static string Short(string s) => s.Length > 400 ? s[..400] : s;

    /// <summary>Saca un mensaje legible de los errores de Lulu ({"detail": …} o {campo: [mensajes]}).</summary>
    private static string Describe(string body)
    {
        try
        {
            var node = JsonNode.Parse(body);
            if (node is JsonObject obj)
            {
                if (obj["detail"] is JsonNode d) return "Lulu: " + Text(d);
                var parts = new List<string>();
                foreach (var (key, value) in obj)
                {
                    if (value is JsonArray arr) parts.Add($"{key}: {string.Join(" ", arr.Select(x => x is JsonObject o ? o.ToJsonString() : Text(x)))}");
                    else if (value is JsonObject o) parts.Add($"{key}: {o.ToJsonString()}");
                    else parts.Add($"{key}: {Text(value)}");
                }
                if (parts.Count > 0) return "Lulu: " + Short(string.Join(" · ", parts));
            }
        }
        catch (JsonException) { }
        return "Lulu: " + Short(body);
    }
}
