using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Maalca.Application.Common.DTOs;

namespace Maalca.Application.Common;

public static class RecipientIdPolicies
{
    public const string AtRequest = "at_request";
    public const string BeforeContainer = "before_container";
    public static readonly string[] All = { AtRequest, BeforeContainer };
}

public static class EmbarquesPaymentMethods
{
    public const string Cash = "cash";
    public const string Transfer = "transfer";
    public const string Zelle = "zelle";
    public const string CashApp = "cashapp";
    public const string PayAtDestination = "pay_at_destination";
    public static readonly string[] All = { Cash, Transfer, Zelle, CashApp, PayAtDestination };
}

/// <summary>
/// Lectura, validación y guardado de Affiliate.Settings -> "embarques", sin base de datos. Leer nunca falla: lo que
/// venga roto o fuera de lista cae al valor por defecto. Guardar sí valida y explica qué falta.
/// </summary>
public static partial class EmbarquesSettings
{
    public const string Key = "embarques";
    private const decimal MaxSurcharge = 100_000m;
    private const int MaxZelleContact = 120;

    /// <summary>Zelle y Cash App nacen apagados: sin el contacto del negocio el chofer no puede cobrar con ellos.</summary>
    public static readonly EmbarquesSettingsDto Defaults = new(
        0m, RecipientIdPolicies.BeforeContainer,
        new[] { EmbarquesPaymentMethods.Cash, EmbarquesPaymentMethods.Transfer, EmbarquesPaymentMethods.PayAtDestination },
        null, null, HidePhoneOnClose: true, AutoNotifyNextStop: false, WhatsAppEnabled: false);

    public static EmbarquesSettingsDto Parse(string? settingsJson)
    {
        if (Root(settingsJson)[Key] is not JsonObject e) return Defaults;

        var surcharge = Value<decimal>(e, "payAtDestinationSurcharge") is { } s && s is >= 0m and <= MaxSurcharge
            ? s : Defaults.PayAtDestinationSurcharge;
        var policy = Text(e, "recipientIdPolicy") is { } p && RecipientIdPolicies.All.Contains(p)
            ? p : Defaults.RecipientIdPolicy;
        var zelle = CleanZelle(Text(e, "zelleContact"));
        var cashTag = CleanCashtag(Text(e, "cashAppTag"));

        var methods = Defaults.PaymentMethods;
        if (e["paymentMethods"] is JsonArray array)
        {
            var saved = array.OfType<JsonValue>().Select(v => v.TryGetValue<string>(out var t) ? t : null).ToHashSet();
            // Un método sin su contacto dejaría al chofer con un botón que no lleva a ningún lado.
            var usable = EmbarquesPaymentMethods.All.Where(saved.Contains)
                .Where(m => m != EmbarquesPaymentMethods.Zelle || zelle is not null)
                .Where(m => m != EmbarquesPaymentMethods.CashApp || cashTag is not null)
                .ToList();
            if (usable.Count > 0) methods = usable;
        }

        return new EmbarquesSettingsDto(surcharge, policy, methods, zelle, cashTag,
            Value<bool>(e, "hidePhoneOnClose") ?? Defaults.HidePhoneOnClose,
            Value<bool>(e, "autoNotifyNextStop") ?? Defaults.AutoNotifyNextStop,
            WhatsAppEnabled: false);
    }

    /// <summary>Aplica los cambios sobre lo guardado y valida el resultado completo, no solo lo que llegó.</summary>
    public static EmbarquesSettingsDto Apply(EmbarquesSettingsDto current, UpdateEmbarquesSettingsRequest r)
    {
        var surcharge = r.PayAtDestinationSurcharge ?? current.PayAtDestinationSurcharge;
        if (surcharge is < 0m or > MaxSurcharge || decimal.Round(surcharge, 2) != surcharge)
            throw new ArgumentException("Recargo por pago en RD: debe ser un monto de 0 en adelante, con dos decimales máximo.");

        var policy = r.RecipientIdPolicy?.Trim().ToLowerInvariant() ?? current.RecipientIdPolicy;
        if (!RecipientIdPolicies.All.Contains(policy))
            throw new ArgumentException("Cédula del destinatario: debe ser at_request o before_container.");

        var zelle = r.ZelleContact is null ? current.ZelleContact : CleanZelle(r.ZelleContact);
        if (zelle is null && !string.IsNullOrWhiteSpace(r.ZelleContact))
            throw new ArgumentException("Zelle: escribe el correo o el teléfono con el que recibes los pagos.");
        var cashTag = r.CashAppTag is null ? current.CashAppTag : CleanCashtag(r.CashAppTag);
        if (cashTag is null && !string.IsNullOrWhiteSpace(r.CashAppTag))
            throw new ArgumentException("Cash App: el $Cashtag lleva de 1 a 20 letras o números, con al menos una letra.");

        var methods = current.PaymentMethods;
        if (r.PaymentMethods is not null)
        {
            var asked = r.PaymentMethods.Select(m => (m ?? "").Trim().ToLowerInvariant()).ToHashSet();
            if (asked.FirstOrDefault(m => !EmbarquesPaymentMethods.All.Contains(m)) is { } unknown)
                throw new ArgumentException($"Forma de cobro desconocida: '{unknown}'.");
            methods = EmbarquesPaymentMethods.All.Where(asked.Contains).ToList();
        }
        if (methods.Count == 0)
            throw new ArgumentException("Formas de cobro: deja al menos una activa.");
        if (methods.Contains(EmbarquesPaymentMethods.Zelle) && zelle is null)
            throw new ArgumentException("Zelle: para activarlo escribe el correo o el teléfono con el que recibes los pagos.");
        if (methods.Contains(EmbarquesPaymentMethods.CashApp) && cashTag is null)
            throw new ArgumentException("Cash App: para activarlo escribe tu $Cashtag.");

        if (r.WhatsAppEnabled == true)
            throw new ArgumentException("WhatsApp Business todavía no está disponible.");

        return new EmbarquesSettingsDto(surcharge, policy, methods, zelle, cashTag,
            r.HidePhoneOnClose ?? current.HidePhoneOnClose,
            r.AutoNotifyNextStop ?? current.AutoNotifyNextStop,
            WhatsAppEnabled: false);
    }

    /// <summary>Escribe la clave "embarques" sin pisar el resto de Settings (defaultTheme, dealer...).</summary>
    public static string Write(string? settingsJson, EmbarquesSettingsDto s)
    {
        var root = Root(settingsJson);
        root[Key] = new JsonObject
        {
            ["payAtDestinationSurcharge"] = s.PayAtDestinationSurcharge,
            ["recipientIdPolicy"] = s.RecipientIdPolicy,
            ["paymentMethods"] = new JsonArray(s.PaymentMethods.Select(m => (JsonNode?)JsonValue.Create(m)).ToArray()),
            ["zelleContact"] = s.ZelleContact,
            ["cashAppTag"] = s.CashAppTag,
            ["hidePhoneOnClose"] = s.HidePhoneOnClose,
            ["autoNotifyNextStop"] = s.AutoNotifyNextStop,
            ["whatsAppEnabled"] = s.WhatsAppEnabled,
        };
        return root.ToJsonString();
    }

    private static JsonObject Root(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new JsonObject();
        try { return JsonNode.Parse(json) as JsonObject ?? new JsonObject(); }
        catch (JsonException) { return new JsonObject(); }
    }

    private static T? Value<T>(JsonObject o, string name) where T : struct =>
        o[name] is JsonValue v && v.TryGetValue<T>(out var value) ? value : null;

    private static string? Text(JsonObject o, string name) =>
        o[name] is JsonValue v && v.TryGetValue<string>(out var value) ? value : null;

    private static string? CleanZelle(string? value)
    {
        var v = value?.Trim();
        if (string.IsNullOrEmpty(v) || v.Length > MaxZelleContact) return null;
        return EmailPattern().IsMatch(v) || (PhonePattern().IsMatch(v) && v.Count(char.IsAsciiDigit) is >= 10 and <= 15) ? v : null;
    }

    /// <summary>Lo guarda siempre con "$", que es como el cliente lo busca en Cash App.</summary>
    private static string? CleanCashtag(string? value)
    {
        var v = value?.Trim().TrimStart('$');
        return v is not null && CashtagPattern().IsMatch(v) ? "$" + v : null;
    }

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+\z")] private static partial Regex EmailPattern();
    [GeneratedRegex(@"^\+?[0-9 ().-]+\z")] private static partial Regex PhonePattern();
    [GeneratedRegex(@"^(?=.*[A-Za-z])[A-Za-z0-9_-]{1,20}\z")] private static partial Regex CashtagPattern();
}
