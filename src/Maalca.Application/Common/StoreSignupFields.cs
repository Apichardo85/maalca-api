using System.Text.Json;
using Maalca.Domain.Entities;

namespace Maalca.Application.Common;

/// <summary>
/// Qué pide el registro de miembro de una tienda. Cada campo es "required" | "optional" | "off". El nombre siempre es
/// obligatorio y no está aquí. Address cubre dirección o ubicación GPS (cualquiera de las dos lo cumple).
/// </summary>
public record StoreSignupFieldsDto(
    string BusinessName,
    string Phone,
    string TaxId,
    string Address,
    string DeliveryFrequency,
    string Credit,
    string Message);

/// <summary>
/// Separa "qué pide el registro" de "qué módulos están activos". Sin configuración guardada (Affiliate.StoreSignupFields
/// null) devuelve exactamente la regla de siempre, así un espacio que no lo configuró no cambia: con el módulo "routes" el
/// registro exige dirección o GPS y ofrece frecuencia y crédito; sin él, esos tres no se piden.
/// </summary>
public static class StoreSignupFields
{
    public const string Required = "required";
    public const string Optional = "optional";
    public const string Off = "off";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static StoreSignupFieldsDto Legacy(bool routesActive) => new(
        BusinessName: Optional,
        Phone: Optional,
        TaxId: Optional,
        Address: routesActive ? Required : Off,
        DeliveryFrequency: routesActive ? Optional : Off,
        Credit: routesActive ? Optional : Off,
        Message: Optional);

    public static StoreSignupFieldsDto Resolve(Affiliate affiliate, IEnumerable<string> activeModules)
    {
        var routes = activeModules.Contains("routes", StringComparer.OrdinalIgnoreCase);
        return Parse(affiliate.StoreSignupFields) ?? Legacy(routes);
    }

    /// <summary>Lo guardado, normalizado. Null si no hay nada guardado o no se puede leer (cae a la regla de siempre).</summary>
    public static StoreSignupFieldsDto? Parse(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        try
        {
            var dto = JsonSerializer.Deserialize<StoreSignupFieldsDto>(raw, Json);
            return dto is null ? null : Normalize(dto);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Valida y normaliza lo que manda el panel. Lanza ArgumentException con un valor inválido.</summary>
    public static StoreSignupFieldsDto Validate(StoreSignupFieldsDto r)
    {
        foreach (var v in new[] { r.BusinessName, r.Phone, r.TaxId, r.Address, r.DeliveryFrequency, r.Credit, r.Message })
            if (Norm(v) is null) throw new ArgumentException("Cada campo del registro debe ser required, optional u off.");
        return Normalize(r);
    }

    public static string Serialize(StoreSignupFieldsDto dto) => JsonSerializer.Serialize(dto, Json);

    public static bool Asks(string state) => state != Off;

    private static StoreSignupFieldsDto Normalize(StoreSignupFieldsDto r) => new(
        Norm(r.BusinessName) ?? Optional,
        Norm(r.Phone) ?? Optional,
        Norm(r.TaxId) ?? Optional,
        Norm(r.Address) ?? Off,
        Norm(r.DeliveryFrequency) ?? Off,
        Norm(r.Credit) ?? Off,
        Norm(r.Message) ?? Optional);

    private static string? Norm(string? v) => v?.Trim().ToLowerInvariant() switch
    {
        Required => Required,
        Optional => Optional,
        Off => Off,
        _ => null,
    };
}

/// <summary>
/// Validaciones de contacto que comparten el registro de miembro, "Mi cuenta" y la solicitud de cotización. Se guarda lo
/// que escribió el cliente; solo se rechaza lo que no puede ser un teléfono o un RNC.
/// </summary>
public static class ContactValidation
{
    /// <summary>Un teléfono tiene de 7 a 15 dígitos (E.164 como máximo). Null o vacío pasa: la obligatoriedad va aparte.</summary>
    public static void Phone(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return;
        var digits = raw.Count(char.IsDigit);
        if (digits < 7 || digits > 15)
            throw new ArgumentException("Escribe un teléfono válido, con su código de área. / Enter a valid phone number, with area code.");
    }

    /// <summary>En un negocio de RD (Country = DO), el RNC tiene 9 dígitos y la cédula 11. En otro país no se valida el Tax ID.</summary>
    public static void TaxId(string? raw, string? country)
    {
        if (string.IsNullOrWhiteSpace(raw) || !string.Equals(country, "DO", StringComparison.OrdinalIgnoreCase)) return;
        var digits = raw.Count(char.IsDigit);
        if (digits != 9 && digits != 11)
            throw new ArgumentException("El RNC tiene 9 dígitos y la cédula 11. / RNC has 9 digits and cédula 11.");
    }
}
