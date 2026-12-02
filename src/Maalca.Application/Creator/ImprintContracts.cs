using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Maalca.Application.Common.DTOs;
using Maalca.Application.Common.Interfaces;
using Maalca.Domain.Entities;
using Maalca.Domain.Enums;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Application.Creator;

/// <summary>
/// Contrato de edición entre un sello y un autor (ImprintAuthor), firmado en línea.
///
/// - El sello edita su plantilla (ES y EN) con etiquetas {{Clave}}; sin plantilla propia se usa la base de MaalCa.
/// - El autor lee el contrato ya llenado con sus términos y firma escribiendo su nombre. Se guarda una copia exacta
///   del texto (ImprintContractSignature) con su huella SHA-256, el correo, la IP y la fecha. La firma es la única
///   forma de aceptar: sin ella el contrato no pasa a activo y el sello no puede publicar sus obras.
/// - Si el sello cambia los términos el contrato vuelve a invitación y hace falta otra firma. Las firmas no se
///   borran ni se editan.
///
/// La plantilla base es un punto de partida; cada sello debe revisarla con su abogado.
/// </summary>
public class ImprintContractService : IImprintContractService
{
    private static readonly (string Key, string Es, string En)[] Tags =
    {
        ("Sello", "Nombre del sello", "Imprint name"),
        ("FirmanteSello", "Quién firma por el sello", "Imprint signatory"),
        ("Autor", "Nombre del autor (su espacio)", "Author name (their space)"),
        ("Derechos", "Derechos que cede", "Rights granted"),
        ("RegaliasEbook", "Regalías ebook (%)", "Ebook royalties (%)"),
        ("RegaliasImpreso", "Regalías impreso (%)", "Print royalties (%)"),
        ("Inicio", "Fecha de inicio", "Start date"),
        ("Fin", "Fecha de término", "End date"),
        ("Notas", "Condiciones adicionales", "Additional terms"),
        ("FechaPropuesta", "Fecha de la propuesta", "Offer date"),
    };

    private readonly AppDbContext _db;
    private readonly IOwnerNotificationService _owner;

    public ImprintContractService(AppDbContext db, IOwnerNotificationService owner)
    {
        _db = db;
        _owner = owner;
    }

    // ── Plantilla ────────────────────────────────────────────────────────────────

    public async Task<ImprintContractTemplateDto> GetTemplateAsync(Guid imprintId)
    {
        await RequirePublisherAsync(imprintId);
        var t = await _db.ImprintContractTemplates.AsNoTracking().FirstOrDefaultAsync(x => x.ImprintId == imprintId);
        return ToTemplateDto(t);
    }

    public async Task<ImprintContractTemplateDto> SaveTemplateAsync(Guid imprintId, SaveImprintContractTemplateRequest r)
    {
        await RequirePublisherAsync(imprintId);
        var title = r.Title?.Trim() ?? "";
        var body = r.Body?.Trim() ?? "";
        if (title.Length is 0 or > 200) throw new ArgumentException("El título del contrato va de 1 a 200 caracteres.");
        if (body.Length is < 50 or > 30000) throw new ArgumentException("El texto del contrato va de 50 a 30,000 caracteres.");
        var titleEn = Clean(r.TitleEn, 200);
        var bodyEn = Clean(r.BodyEn, 30000);
        CheckTags(body);
        if (bodyEn is not null) CheckTags(bodyEn);

        var t = await _db.ImprintContractTemplates.FirstOrDefaultAsync(x => x.ImprintId == imprintId);
        if (t is null)
        {
            t = new ImprintContractTemplate { ImprintId = imprintId };
            _db.ImprintContractTemplates.Add(t);
        }
        else t.UpdatedAt = DateTime.UtcNow;
        t.Title = title;
        t.Body = body;
        t.TitleEn = titleEn;
        t.BodyEn = bodyEn;
        t.SignerName = Clean(r.SignerName, 200);
        await _db.SaveChangesAsync();
        return ToTemplateDto(t);
    }

    public async Task<ImprintContractTemplateDto> ResetTemplateAsync(Guid imprintId)
    {
        await RequirePublisherAsync(imprintId);
        var t = await _db.ImprintContractTemplates.FirstOrDefaultAsync(x => x.ImprintId == imprintId);
        if (t is not null)
        {
            // Se conserva quién firma por el sello; solo vuelve el texto base.
            var signer = t.SignerName;
            _db.ImprintContractTemplates.Remove(t);
            await _db.SaveChangesAsync();
            if (signer is not null)
            {
                _db.ImprintContractTemplates.Add(new ImprintContractTemplate
                {
                    ImprintId = imprintId, Title = DefaultTitleEs, Body = DefaultBodyEs, TitleEn = DefaultTitleEn, BodyEn = DefaultBodyEn, SignerName = signer,
                });
                await _db.SaveChangesAsync();
            }
        }
        return await GetTemplateAsync(imprintId);
    }

    // ── Documento ────────────────────────────────────────────────────────────────

    public async Task<ImprintContractDocumentDto?> GetForImprintAsync(Guid imprintId, Guid contractId, string? language)
    {
        var c = await ContractAsync(x => x.Id == contractId && x.ImprintId == imprintId);
        return c is null ? null : await DocumentAsync(c, language);
    }

    public async Task<ImprintContractDocumentDto?> GetForAuthorAsync(Guid authorId, Guid contractId, string? language)
    {
        var c = await ContractAsync(x => x.Id == contractId && x.AuthorId == authorId);
        return c is null ? null : await DocumentAsync(c, language);
    }

    public async Task<ImprintContractDocumentDto?> SignAsync(Guid authorId, Guid contractId, SignImprintContractRequest r,
        string? email, string? userId, string? ip, string? userAgent)
    {
        var contract = await _db.ImprintAuthors.Include(x => x.Imprint).Include(x => x.Author)
            .FirstOrDefaultAsync(x => x.Id == contractId && x.AuthorId == authorId);
        if (contract is null) return null;
        if (contract.Status != "invited") throw new ArgumentException("Este contrato ya no está pendiente de firma.");

        var name = r.Name?.Trim() ?? "";
        if (name.Length < 3) throw new ArgumentException("Escribe tu nombre legal completo para firmar.");
        if (name.Length > 160) name = name[..160];
        if (!r.Agree) throw new ArgumentException("Marca que leíste y aceptas el contrato.");

        var lang = Lang(r.Language);
        var (title, body, signer) = await RenderAsync(contract, lang);
        var hash = Hash(lang, title, body);
        if (!string.Equals(r.DocumentHash, hash, StringComparison.Ordinal))
            throw new ArgumentException("El contrato cambió mientras lo leías. Recarga la página y revísalo otra vez.");

        var now = DateTime.UtcNow;
        _db.ImprintContractSignatures.Add(new ImprintContractSignature
        {
            ContractId = contract.Id, Language = lang, Title = title, Body = body, DocumentHash = hash,
            SignedByName = name, SignedByEmail = Clean(email, 256), SignedByUserId = Clean(userId, 100),
            ImprintSignerName = signer, Ip = Clean(ip, 64), UserAgent = Clean(userAgent, 400), SignedAt = now, CreatedAt = now,
        });
        contract.Status = "active";
        contract.RespondedAt = now;
        contract.UpdatedAt = now;
        contract.StartsOn ??= now.Date;
        await _db.SaveChangesAsync();

        await _owner.NotifyAsync(contract.ImprintId, "imprint_contract_signed",
            "Contrato de edición firmado", $"{contract.Author?.Name} firmó como {name}",
            "Publishing agreement signed", $"{contract.Author?.Name} signed as {name}",
            "imprint", contract.Id);

        return await DocumentAsync(contract, lang);
    }

    private async Task<ImprintContractDocumentDto> DocumentAsync(ImprintAuthor c, string? language)
    {
        var signatures = await _db.ImprintContractSignatures.AsNoTracking().Where(s => s.ContractId == c.Id)
            .OrderByDescending(s => s.SignedAt).ToListAsync();
        var history = signatures.Select(ToSignatureDto).ToList();
        // Firmado y vigente (o terminado después de firmar): se muestra la copia firmada, no la plantilla de hoy.
        var current = c.Status is "active" or "ended" ? signatures.FirstOrDefault() : null;
        if (current is not null)
        {
            return new ImprintContractDocumentDto(c.Id, c.Status, current.Language, current.Title, current.Body, current.DocumentHash,
                c.Imprint?.Name ?? "", c.Imprint?.LogoUrl, c.Author?.Name ?? "", current.ImprintSignerName, ToSignatureDto(current), history);
        }
        var lang = Lang(language);
        var (title, body, signer) = await RenderAsync(c, lang);
        return new ImprintContractDocumentDto(c.Id, c.Status, lang, title, body, Hash(lang, title, body),
            c.Imprint?.Name ?? "", c.Imprint?.LogoUrl, c.Author?.Name ?? "", signer, null, history);
    }

    private async Task<(string Title, string Body, string? Signer)> RenderAsync(ImprintAuthor c, string lang)
    {
        var t = await _db.ImprintContractTemplates.AsNoTracking().FirstOrDefaultAsync(x => x.ImprintId == c.ImprintId);
        var en = lang == "en";
        string title, body;
        if (t is null) (title, body) = en ? (DefaultTitleEn, DefaultBodyEn) : (DefaultTitleEs, DefaultBodyEs);
        else if (en && !string.IsNullOrWhiteSpace(t.BodyEn)) (title, body) = (t.TitleEn ?? t.Title, t.BodyEn!);
        else (title, body) = (t.Title, t.Body);

        var culture = CultureInfo.GetCultureInfo(en ? "en-US" : "es-DO");
        string Date(DateTime? d) => d is null ? "" : d.Value.ToString(en ? "MMMM d, yyyy" : "d 'de' MMMM 'de' yyyy", culture);
        var rights = (c.Rights ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(r => RightLabel(r, en));
        var signer = t?.SignerName;
        var values = new Dictionary<string, string>
        {
            ["Sello"] = c.Imprint?.Name ?? "",
            ["FirmanteSello"] = signer ?? (en ? "its authorized representative" : "su representante autorizado"),
            ["Autor"] = c.Author?.Name ?? "",
            ["Derechos"] = string.Join(", ", rights),
            ["RegaliasEbook"] = c.RoyaltyEbookPercent.ToString("0.##", CultureInfo.InvariantCulture),
            ["RegaliasImpreso"] = c.RoyaltyPrintPercent.ToString("0.##", CultureInfo.InvariantCulture),
            ["Inicio"] = c.StartsOn is null ? (en ? "the date of signature" : "la fecha de la firma") : Date(c.StartsOn),
            ["Fin"] = c.EndsOn is null ? (en ? "no fixed end date (see clause on termination)" : "sin fecha fija de término (ver la cláusula de terminación)") : Date(c.EndsOn),
            ["Notas"] = string.IsNullOrWhiteSpace(c.Notes) ? (en ? "None." : "Ninguna.") : c.Notes!.Trim(),
            ["FechaPropuesta"] = Date(c.UpdatedAt ?? c.CreatedAt),
        };
        foreach (var (k, v) in values)
        {
            title = title.Replace("{{" + k + "}}", v);
            body = body.Replace("{{" + k + "}}", v);
        }
        return (title, body.Replace("\r\n", "\n"), signer);
    }

    // ── Apoyo ────────────────────────────────────────────────────────────────────

    private Task<ImprintAuthor?> ContractAsync(System.Linq.Expressions.Expression<Func<ImprintAuthor, bool>> where)
        => _db.ImprintAuthors.AsNoTracking().Include(x => x.Imprint).Include(x => x.Author).FirstOrDefaultAsync(where);

    private async Task RequirePublisherAsync(Guid imprintId)
    {
        var ok = await _db.Affiliates.AnyAsync(a => a.Id == imprintId && a.BusinessType == BusinessType.Publisher);
        if (!ok) throw new InvalidOperationException("Este espacio no es un sello editorial.");
    }

    private static void CheckTags(string body)
    {
        var known = Tags.Select(t => t.Key).ToHashSet();
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(body, @"\{\{(\w+)\}\}"))
            if (!known.Contains(m.Groups[1].Value)) throw new ArgumentException($"Etiqueta desconocida: {{{{{m.Groups[1].Value}}}}}.");
    }

    private static string RightLabel(string r, bool en) => r switch
    {
        "ebook" => en ? "ebook" : "libro electrónico",
        "print" => en ? "print" : "impreso",
        "audio" => en ? "audiobook" : "audiolibro",
        "translation" => en ? "translation" : "traducción",
        _ => r,
    };

    private static string Lang(string? l) => l?.Trim().ToLowerInvariant() == "en" ? "en" : "es";

    public static string Hash(string lang, string title, string body)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(lang + "\n" + title + "\n" + body))).ToLowerInvariant();

    private static string? Clean(string? v, int max)
    {
        var s = v?.Trim();
        return string.IsNullOrEmpty(s) ? null : s.Length > max ? s[..max] : s;
    }

    private static ImprintContractSignatureDto ToSignatureDto(ImprintContractSignature s)
        => new(s.Id, s.Language, s.Title, s.Body, s.DocumentHash, s.SignedByName, s.SignedByEmail, s.ImprintSignerName, s.Ip, s.SignedAt);

    private static ImprintContractTemplateDto ToTemplateDto(ImprintContractTemplate? t)
        => new(t?.Title ?? DefaultTitleEs, t?.Body ?? DefaultBodyEs,
            t?.TitleEn ?? DefaultTitleEn, t?.BodyEn ?? DefaultBodyEn, t?.SignerName, t is not null,
            Tags.Select(x => new TemplateTagDto(x.Key, x.Es, x.En)).ToList());

    // ── Plantilla base (revisar con un abogado antes de usarla) ──────────────────

    private const string DefaultTitleEs = "Contrato de edición — {{Sello}} y {{Autor}}";
    private const string DefaultTitleEn = "Publishing Agreement — {{Sello}} and {{Autor}}";

    private const string DefaultBodyEs = """
        Entre {{Sello}} (en adelante, "el Sello"), representado por {{FirmanteSello}}, y quien firma al pie como autor o titular de los derechos de las obras de {{Autor}} (en adelante, "el Autor"), se acuerda lo siguiente. Propuesta del {{FechaPropuesta}}.

        1. Objeto. El Autor concede al Sello una licencia para editar, publicar, distribuir y vender las obras que el Autor decida publicar bajo el Sello desde su espacio en MaalCa (las "Obras"), en los formatos siguientes: {{Derechos}}. Cada Obra queda incluida desde que el Autor la asigna al Sello en su panel.

        2. Propiedad intelectual. El Autor conserva en todo momento los derechos de autor de las Obras. Este contrato no es una cesión de propiedad: es una licencia de uso limitada a los formatos, el territorio y el plazo aquí indicados.

        3. Exclusividad y territorio. Durante la vigencia, la licencia es exclusiva para los formatos indicados y vale en todo el mundo. El Autor puede seguir mostrando fragmentos de las Obras en su propio espacio, en redes y en lecturas públicas.

        4. Regalías. El Sello paga al Autor el {{RegaliasEbook}} % del ingreso neto de cada venta de libro electrónico y el {{RegaliasImpreso}} % del ingreso neto de cada venta de libro impreso. "Ingreso neto" es lo que el Sello recibe efectivamente por la venta, después de comisiones de tiendas y pasarelas de pago, impuestos retenidos y, en el impreso, el costo de impresión y envío.

        5. Liquidación y pago. El Sello registra las ventas en MaalCa, donde el Autor puede ver en todo momento sus ventas, regalías y pagos. El Sello paga las regalías acumuladas al menos una vez por trimestre, dentro de los 30 días siguientes al cierre, siempre que el saldo sea de 25 USD o más; un saldo menor se acumula al siguiente período.

        6. Obligaciones del Sello. Preparar la edición (maquetación, metadatos y, según lo acordado, corrección y portada), solicitar el ISBN de cada formato a nombre del Sello, distribuir las Obras en las tiendas acordadas, y mostrar el nombre del Autor tal como el Autor lo indique.

        7. Garantías del Autor. El Autor declara que es el autor o titular de los derechos de las Obras, que puede conceder esta licencia, que las Obras no infringen derechos de terceros ni contienen difamación, y que, si una Obra fue publicada antes por otra editorial, esos derechos volvieron al Autor. El Autor responde frente al Sello por cualquier reclamación que nazca del incumplimiento de esta garantía.

        8. Aprobación. El Sello no publica una edición sin la aprobación del Autor del texto final, el título y la portada.

        9. Vigencia. Este contrato empieza el {{Inicio}}. Término: {{Fin}}.

        10. Terminación. Cualquiera de las partes puede terminar este contrato con 90 días de aviso por escrito (el aviso dado desde MaalCa cuenta como escrito). También puede terminarse de inmediato si la otra parte incumple y no lo corrige en 30 días tras ser avisada. Al terminar, el Sello retira las Obras de la venta en un plazo razonable, los derechos vuelven por completo al Autor, el Sello paga las regalías pendientes y los compradores conservan las copias que ya adquirieron.

        11. Condiciones adicionales. {{Notas}}

        12. Firma electrónica. Las partes aceptan firmar este contrato por medios electrónicos. La firma del Autor en MaalCa (nombre escrito, fecha, hora y huella del documento) tiene el mismo valor que una firma manuscrita, conforme a la ley federal E-SIGN de los Estados Unidos y a la Ley 126-02 de Comercio Electrónico de la República Dominicana.

        13. Ley aplicable. Este contrato se rige por las leyes del Estado de Nueva York, Estados Unidos. Las partes intentarán resolver cualquier diferencia de buena fe antes de acudir a los tribunales.
        """;

    private const string DefaultBodyEn = """
        This agreement is made between {{Sello}} (the "Imprint"), represented by {{FirmanteSello}}, and the person who signs below as author or rights holder of the works of {{Autor}} (the "Author"). Offer dated {{FechaPropuesta}}.

        1. Grant. The Author grants the Imprint a license to edit, publish, distribute and sell the works the Author chooses to publish under the Imprint from their MaalCa space (the "Works"), in the following formats: {{Derechos}}. Each Work is included once the Author assigns it to the Imprint in their dashboard.

        2. Copyright. The Author keeps the copyright in the Works at all times. This agreement is not a transfer of ownership; it is a license limited to the formats, territory and term set out here.

        3. Exclusivity and territory. During the term, the license is exclusive for the formats listed and applies worldwide. The Author may keep sharing excerpts of the Works on their own space, on social media and at public readings.

        4. Royalties. The Imprint pays the Author {{RegaliasEbook}}% of net receipts from each ebook sale and {{RegaliasImpreso}}% of net receipts from each print sale. "Net receipts" means the amount the Imprint actually receives from the sale, after store and payment-processor fees, withheld taxes and, for print, printing and shipping costs.

        5. Statements and payment. The Imprint records sales in MaalCa, where the Author can see their sales, royalties and payments at any time. The Imprint pays accrued royalties at least quarterly, within 30 days after the end of each quarter, provided the balance is USD 25 or more; a smaller balance carries over to the next period.

        6. Imprint obligations. Prepare the edition (layout, metadata and, as agreed, copyediting and cover), obtain an ISBN for each format in the Imprint's name, distribute the Works in the agreed stores, and credit the Author by the name the Author chooses.

        7. Author warranties. The Author represents that they are the author or rights holder of the Works, that they may grant this license, that the Works do not infringe third-party rights or contain defamatory material, and that, where a Work was previously published by another publisher, those rights have reverted to the Author. The Author is responsible to the Imprint for any claim arising from a breach of this warranty.

        8. Approval. The Imprint will not publish an edition without the Author's approval of the final text, title and cover.

        9. Term. This agreement begins on {{Inicio}}. End: {{Fin}}.

        10. Termination. Either party may terminate this agreement with 90 days' written notice (notice given through MaalCa counts as written). Either party may also terminate immediately if the other party breaches and does not cure within 30 days of notice. On termination, the Imprint removes the Works from sale within a reasonable time, all rights revert to the Author, the Imprint pays any outstanding royalties, and buyers keep the copies they already purchased.

        11. Additional terms. {{Notas}}

        12. Electronic signature. The parties agree to sign this agreement electronically. The Author's signature in MaalCa (typed name, date, time and document fingerprint) has the same effect as a handwritten signature under the U.S. federal E-SIGN Act and Dominican Republic Law 126-02 on Electronic Commerce.

        13. Governing law. This agreement is governed by the laws of the State of New York, United States. The parties will try to resolve any dispute in good faith before going to court.
        """;
}
