using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Maalca.Application.Agents;
using Maalca.Application.Common;
using Maalca.Application.Common.DTOs;
using Maalca.Application.Common.Interfaces;
using Maalca.Domain.Entities;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Maalca.Application.Creator;

/// <summary>
/// Metadatos de tienda de una obra: lo que piden KDP, IngramSpark, Lulu y Draft2Digital para que el libro se
/// encuentre (palabras clave, categorías BISAC, descripción larga, biografía, idioma). La IA propone a partir de la
/// ficha y del comienzo del libro; el autor revisa y guarda. Lo edita el autor o el sello de la obra.
/// </summary>
public class WorkMetadataService : IWorkMetadataService
{
    private const string ModelTier = "standard";
    private static readonly Regex BisacRx = new(@"^[A-Z]{3}\d{6}$", RegexOptions.Compiled);

    /// <summary>
    /// Categorías BISAC más usadas por la editorial (español latino/caribeño, ficción y no ficción). La lista oficial
    /// completa está en bisg.org; un código de fuera de esta lista también se acepta si tiene el formato.
    /// </summary>
    public static readonly IReadOnlyList<BisacOptionDto> Bisac = new BisacOptionDto[]
    {
        new("FIC000000", "Ficción / General", "Fiction / General"),
        new("FIC019000", "Ficción / Literaria", "Fiction / Literary"),
        new("FIC029000", "Ficción / Cuentos (un solo autor)", "Fiction / Short Stories (single author)"),
        new("FIC056000", "Ficción / Hispana y latina", "Fiction / Hispanic & Latino"),
        new("FIC051000", "Ficción / Herencia cultural", "Fiction / Cultural Heritage"),
        new("FIC061000", "Ficción / Realismo mágico", "Fiction / Magical Realism"),
        new("FIC045000", "Ficción / Vida familiar", "Fiction / Family Life / General"),
        new("FIC044000", "Ficción / Mujeres", "Fiction / Women"),
        new("FIC014000", "Ficción / Histórica", "Fiction / Historical / General"),
        new("FIC041000", "Ficción / Biográfica", "Fiction / Biographical"),
        new("FIC037000", "Ficción / Política", "Fiction / Political"),
        new("FIC008000", "Ficción / Sagas", "Fiction / Sagas"),
        new("FIC027000", "Ficción / Romance", "Fiction / Romance / General"),
        new("FIC022000", "Ficción / Misterio y detectives", "Fiction / Mystery & Detective / General"),
        new("FIC031000", "Ficción / Suspenso", "Fiction / Thrillers / General"),
        new("FIC015000", "Ficción / Terror", "Fiction / Horror"),
        new("FIC009000", "Ficción / Fantasía", "Fiction / Fantasy / General"),
        new("FIC028000", "Ficción / Ciencia ficción", "Fiction / Science Fiction / General"),
        new("FIC049000", "Ficción / Afroamericana y negra", "Fiction / African American & Black / General"),
        new("POE000000", "Poesía / General", "Poetry / General"),
        new("POE024000", "Poesía / Autoras", "Poetry / Women Authors"),
        new("POE011000", "Poesía / Antologías (varios autores)", "Poetry / Anthologies (multiple authors)"),
        new("LCO000000", "Colecciones literarias / General", "Literary Collections / General"),
        new("LCO010000", "Colecciones literarias / Ensayos", "Literary Collections / Essays"),
        new("BIO000000", "Biografía y autobiografía / General", "Biography & Autobiography / General"),
        new("BIO026000", "Biografía y autobiografía / Memorias", "Biography & Autobiography / Personal Memoirs"),
        new("BIO002000", "Biografía y autobiografía / Cultural, étnica y regional", "Biography & Autobiography / Cultural, Ethnic & Regional / General"),
        new("BIO007000", "Biografía y autobiografía / Figuras literarias", "Biography & Autobiography / Literary Figures"),
        new("HIS041000", "Historia / Caribe y Antillas", "History / Caribbean & West Indies / General"),
        new("SOC000000", "Ciencias sociales / General", "Social Science / General"),
        new("POL000000", "Ciencia política / General", "Political Science / General"),
        new("PHI000000", "Filosofía / General", "Philosophy / General"),
        new("SEL000000", "Autoayuda / General", "Self-Help / General"),
        new("SEL021000", "Autoayuda / Motivación e inspiración", "Self-Help / Motivational & Inspirational"),
        new("REL000000", "Religión / General", "Religion / General"),
        new("REL012000", "Religión / Vida cristiana", "Religion / Christian Living / General"),
        new("FAM000000", "Familia y relaciones / General", "Family & Relationships / General"),
        new("HEA000000", "Salud / General", "Health & Fitness / General"),
        new("BUS000000", "Negocios y economía / General", "Business & Economics / General"),
        new("CKB000000", "Cocina / General", "Cooking / General"),
        new("CKB016000", "Cocina / Caribe y Antillas", "Cooking / Regional & Ethnic / Caribbean & West Indian"),
        new("FOR026000", "Idiomas / Español", "Foreign Language Study / Spanish"),
        new("LIT000000", "Crítica literaria / General", "Literary Criticism / General"),
        new("JUV000000", "Ficción infantil / General", "Juvenile Fiction / General"),
        new("JNF000000", "No ficción infantil / General", "Juvenile Nonfiction / General"),
        new("YAF000000", "Ficción juvenil / General", "Young Adult Fiction / General"),
    };

    private readonly AppDbContext _db;
    private readonly IEnumerable<IAgentModelClient> _clients;
    private readonly IConfiguration _config;
    private readonly ILogger<WorkMetadataService> _logger;
    private readonly string _secret;

    public WorkMetadataService(AppDbContext db, IEnumerable<IAgentModelClient> clients, IConfiguration config, ILogger<WorkMetadataService> logger)
    {
        _db = db;
        _clients = clients;
        _config = config;
        _logger = logger;
        _secret = config["Jwt:Key"] ?? "MaalcaSecretKey12345678901234567890";
    }

    private Task<Work?> WorkAsync(Guid affiliateId, Guid workId, bool track = false)
    {
        var q = _db.Works.Include(w => w.Affiliate).Where(w => w.Id == workId && (w.AffiliateId == affiliateId || w.ImprintId == affiliateId));
        return (track ? q : q.AsNoTracking()).FirstOrDefaultAsync();
    }

    public async Task<WorkMetadataDto?> GetAsync(Guid affiliateId, Guid workId)
    {
        var w = await WorkAsync(affiliateId, workId);
        return w is null ? null : await ToDtoAsync(w);
    }

    public async Task<WorkMetadataDto?> UpdateAsync(Guid affiliateId, Guid workId, UpdateWorkMetadataRequest r)
    {
        var w = await WorkAsync(affiliateId, workId, track: true);
        if (w is null) return null;

        w.Language = r.Language is "en" ? "en" : r.Language is "es" ? "es" : w.Language;
        if (r.Keywords is not null)
        {
            var kw = r.Keywords.Select(k => Regex.Replace(k ?? "", @"\s+", " ").Trim()).Where(k => k.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (kw.Count > 7) throw new ArgumentException("Máximo 7 palabras clave (es lo que acepta KDP).");
            if (kw.Any(k => k.Length > 50)) throw new ArgumentException("Cada palabra clave va de hasta 50 caracteres.");
            w.Keywords = kw.Count == 0 ? null : string.Join("\n", kw);
        }
        if (r.BisacCodes is not null)
        {
            var codes = r.BisacCodes.Select(c => (c ?? "").Trim().ToUpperInvariant()).Where(c => c.Length > 0).Distinct().ToList();
            if (codes.Count > 3) throw new ArgumentException("Máximo 3 categorías BISAC.");
            if (codes.Any(c => !BisacRx.IsMatch(c))) throw new ArgumentException("Un código BISAC son 3 letras y 6 números (ej. FIC019000).");
            w.BisacCodes = codes.Count == 0 ? null : string.Join(",", codes);
        }
        w.StoreDescription = Clip(r.StoreDescription, 4000);
        w.StoreDescriptionEn = Clip(r.StoreDescriptionEn, 4000);
        w.AuthorBio = Clip(r.AuthorBio, 2000);
        w.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return await ToDtoAsync(w);
    }

    private async Task<WorkMetadataDto> ToDtoAsync(Work w)
    {
        var printPrice = await _db.WorkPrintEditions.AsNoTracking().Where(e => e.WorkId == w.Id).Select(e => e.PriceUsd).FirstOrDefaultAsync();
        string? imprint = w.Imprint;
        if (w.ImprintId is Guid iid) imprint = await _db.Affiliates.AsNoTracking().Where(a => a.Id == iid).Select(a => a.Name).FirstOrDefaultAsync() ?? imprint;
        return new WorkMetadataDto(
            w.Id, w.Title, w.Subtitle, w.Byline ?? w.Affiliate?.Name ?? "", imprint, w.Isbn, w.PrintIsbn, w.Language ?? "es",
            Split(w.Keywords, '\n'), Split(w.BisacCodes, ','), w.StoreDescription, w.StoreDescriptionEn, w.AuthorBio,
            w.EbookPriceUsd, printPrice, await EngineAsync(CancellationToken.None) is not null, Bisac);
    }

    // ── IA ─────────────────────────────────────────────────────────────────────

    private sealed record Engine(IAgentModelClient Client, string BaseUrl, string ApiKey, string ModelId, decimal InPrice, decimal OutPrice);

    private async Task<Engine?> EngineAsync(CancellationToken ct)
    {
        var model = await _db.AgentModels.AsNoTracking().FirstOrDefaultAsync(m => m.Tier == ModelTier && m.IsActive, ct)
            ?? await _db.AgentModels.AsNoTracking().FirstOrDefaultAsync(m => m.IsActive, ct);
        if (model is null) return null;
        var provider = await _db.AgentProviders.AsNoTracking().FirstOrDefaultAsync(p => p.Key == model.ProviderKey && p.IsActive, ct);
        if (provider is null) return null;
        var client = _clients.FirstOrDefault(c => c.Kind == provider.Kind);
        if (client is null) return null;
        var key = SecretBox.Unprotect(provider.ApiKeyEnc, _secret);
        if (string.IsNullOrWhiteSpace(key) && provider.Kind == "anthropic")
            key = _config["Anthropic:ApiKey"] ?? Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY");
        if (string.IsNullOrWhiteSpace(key)) return null;
        return new Engine(client, provider.BaseUrl, key, model.ModelId, model.InputPricePerMTok, model.OutputPricePerMTok);
    }

    public async Task<WorkMetadataSuggestionDto?> SuggestAsync(Guid affiliateId, Guid workId, CancellationToken ct = default)
    {
        var w = await WorkAsync(affiliateId, workId);
        if (w is null) return null;
        var engine = await EngineAsync(ct) ?? throw new ArgumentException("La IA no está configurada en MaalCa.");

        // Lo que el modelo lee: ficha + comienzo del libro (hasta ~3500 palabras, sin HTML).
        var chapters = await _db.WorkChapters.AsNoTracking().Where(c => c.WorkId == w.Id).OrderBy(c => c.Number)
            .Select(c => new { c.Title, c.ContentHtml }).Take(6).ToListAsync(ct);
        var excerpt = new StringBuilder();
        foreach (var c in chapters)
        {
            var text = WebUtilityDecode(Regex.Replace(c.ContentHtml ?? "", "<[^>]+>", " "));
            text = Regex.Replace(text, @"\s+", " ").Trim();
            excerpt.Append("## ").AppendLine(c.Title).AppendLine(text);
            if (excerpt.Length > 22000) break;
        }
        var bookText = excerpt.Length > 22000 ? excerpt.ToString(0, 22000) : excerpt.ToString();
        var lang = w.Language ?? "es";
        var system = SystemPrompt();
        var user = $"""
            Título: {w.Title}
            Subtítulo: {w.Subtitle ?? "(sin subtítulo)"}
            Autor: {w.Byline ?? w.Affiliate?.Name}
            Tipo: {w.Kind}
            Idioma original: {(lang == "en" ? "inglés" : "español")}
            Sinopsis del autor: {w.Synopsis ?? "(sin sinopsis)"}
            Biografía actual: {w.AuthorBio ?? "(sin biografía)"}

            Comienzo del libro:
            {bookText}
            """;

        ModelResponse response;
        try
        {
            response = await engine.Client.CompleteAsync(new ModelRequest(
                engine.BaseUrl, engine.ApiKey, engine.ModelId, system,
                new[] { new ModelMessage { Role = "user", Text = user } },
                Array.Empty<ModelToolSpec>(), 3000, CacheSystemPrompt: true), ct);
        }
        catch (AgentModelException ex)
        {
            _logger.LogWarning("[WorkMetadata] {Work}: {Message}", w.Id, ex.Message);
            throw new ArgumentException("La IA no respondió. Intenta de nuevo en un momento.");
        }
        var cost = Math.Round(response.TokensInput / 1_000_000m * engine.InPrice + response.TokensOutput / 1_000_000m * engine.OutPrice, 4);

        var json = ExtractJson(response.Text);
        if (json is null) throw new ArgumentException("La IA devolvió algo que no se pudo leer. Intenta de nuevo.");
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var kw = Strings(root, "keywords").Select(k => k.Trim()).Where(k => k.Length is > 0 and <= 50).Distinct(StringComparer.OrdinalIgnoreCase).Take(7).ToList();
            var codes = Strings(root, "bisac").Select(c => c.Trim().ToUpperInvariant()).Where(c => BisacRx.IsMatch(c)).Distinct().Take(3).ToList();
            return new WorkMetadataSuggestionDto(kw, codes,
                Clip(Str(root, "description"), 4000), Clip(Str(root, "description_en"), 4000), Clip(Str(root, "author_bio"), 2000), cost);
        }
        catch (JsonException)
        {
            throw new ArgumentException("La IA devolvió algo que no se pudo leer. Intenta de nuevo.");
        }
    }

    private static string SystemPrompt()
    {
        var sb = new StringBuilder();
        sb.AppendLine("Eres editor de metadatos de una editorial independiente (MaalCa). Preparas lo que piden Amazon KDP, IngramSpark, Apple Books y Kobo para que un libro se encuentre y se venda, sin inventar nada que no esté en el texto o la ficha.");
        sb.AppendLine("Devuelve SOLO un objeto JSON con estas claves:");
        sb.AppendLine("- \"keywords\": 7 frases de búsqueda (2 a 5 palabras cada una) que un lector escribiría en Amazon para encontrar este libro: género, tema, ambiente, tipo de personaje, tono. En el idioma del libro. Sin repetir palabras del título ni del autor, sin nombres de otros autores, sin \"libro\" ni \"novela gratis\", sin comillas.");
        sb.AppendLine("- \"bisac\": hasta 3 códigos BISAC, elegidos SOLO de esta lista (el más específico primero):");
        foreach (var b in Bisac) sb.Append("  ").Append(b.Code).Append(" = ").AppendLine(b.En);
        sb.AppendLine("- \"description\": descripción para la tienda en el idioma del libro, 150 a 300 palabras: un gancho en la primera línea, de qué trata sin revelar el final, para quién es. Puedes usar <p>, <b> e <i> (KDP los admite). Nada de reseñas inventadas ni premios.");
        sb.AppendLine("- \"description_en\": la misma descripción en inglés natural de EE. UU. (si el libro está en inglés, una versión en español).");
        sb.AppendLine("- \"author_bio\": 50 a 90 palabras en tercera persona, solo con lo que dicen la biografía actual o la ficha; si no hay datos, una sola frase neutral con el nombre del autor.");
        return sb.ToString();
    }

    // ── Utilidades ─────────────────────────────────────────────────────────────

    private static string? ExtractJson(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var start = text.IndexOf('{');
        var end = text.LastIndexOf('}');
        return start >= 0 && end > start ? text[start..(end + 1)] : null;
    }

    private static IEnumerable<string> Strings(JsonElement root, string name) =>
        root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array
            ? v.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!)
            : Enumerable.Empty<string>();

    private static string? Str(JsonElement root, string name) =>
        root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static IReadOnlyList<string> Split(string? v, char sep) =>
        string.IsNullOrWhiteSpace(v) ? Array.Empty<string>() : v.Split(sep, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static string WebUtilityDecode(string s) => System.Net.WebUtility.HtmlDecode(s);

    private static string? Clip(string? v, int max)
    {
        var s = v?.Trim();
        return string.IsNullOrEmpty(s) ? null : s.Length > max ? s[..max] : s;
    }
}
