using Maalca.Domain.Entities;

namespace Maalca.Application.Common;

/// <summary>Un bulto por cotizar. CargoRateId null = "otra cosa", se cotiza viendo la foto.</summary>
public record CargoQuoteItem(Guid? CargoRateId, decimal Quantity);

/// <summary>
/// Una línea ya cotizada. Status: "priced" suma al total; "needs_quote" se acepta pero el negocio le pone precio
/// después; el resto (ver <see cref="CargoQuoteLineStatuses"/>) no se puede aceptar y no suma nada.
/// </summary>
public record CargoQuoteLine(Guid? CargoRateId, decimal Quantity, string Status, decimal? UnitPrice, decimal LineTotal);

/// <summary>
/// NeedsQuote = falta cotizar algún bulto, así que Total es un mínimo. IsValid = false cuando alguna línea se rechaza.
/// </summary>
public record CargoQuote(
    IReadOnlyList<CargoQuoteLine> Lines, decimal Subtotal, decimal Surcharge, decimal Total, bool NeedsQuote, bool IsValid);

public static class CargoQuoteLineStatuses
{
    public const string Priced = "priced";
    public const string NeedsQuote = "needs_quote";
    public const string UnknownRate = "unknown_rate";
    public const string InactiveRate = "inactive_rate";
    public const string OtherZone = "other_zone";
    public const string InvalidQuantity = "invalid_quantity";
}

/// <summary>
/// El precio de una recogida, calculado igual en el formulario público, en la carga del operador y en la puerta. Función
/// pura: el que llama trae las tarifas DEL NEGOCIO y sus ajustes; aquí no hay base de datos ni reloj. El navegador nunca
/// calcula precios.
/// </summary>
public static class CargoQuoteCalculator
{
    /// <summary>Tope por línea: evita desbordar el total (18,2) con una cantidad absurda.</summary>
    public const decimal MaxQuantity = 10_000m;

    /// <param name="destinationZoneId">Null = todavía no se sabe a dónde va; las tarifas de una zona no aplican.</param>
    /// <param name="surchargePerPackage">Recargo por bulto; solo se cobra si paga en destino.</param>
    public static CargoQuote Calculate(
        IEnumerable<CargoQuoteItem> items,
        IEnumerable<CargoRate> rates,
        Guid? destinationZoneId = null,
        bool isRegistered = false,
        bool payAtDestination = false,
        decimal surchargePerPackage = 0m)
    {
        var byId = rates.ToDictionary(r => r.Id);
        var lines = new List<CargoQuoteLine>();
        var packages = 0m;

        foreach (var item in items)
        {
            var rate = item.CargoRateId is { } id ? byId.GetValueOrDefault(id) : null;
            var status = StatusOf(item, rate, destinationZoneId);

            decimal? unitPrice = null;
            var lineTotal = 0m;
            if (status == CargoQuoteLineStatuses.Priced)
            {
                unitPrice = isRegistered ? rate!.RegisteredPrice ?? rate.Price : rate!.Price;
                lineTotal = Math.Round(unitPrice.Value * item.Quantity, 2, MidpointRounding.AwayFromZero);
            }
            if (status is CargoQuoteLineStatuses.Priced or CargoQuoteLineStatuses.NeedsQuote)
                packages += PackagesOf(rate?.Unit, item.Quantity);

            lines.Add(new CargoQuoteLine(item.CargoRateId, item.Quantity, status, unitPrice, lineTotal));
        }

        var subtotal = lines.Sum(l => l.LineTotal);
        var surcharge = payAtDestination
            ? Math.Round(packages * Math.Max(0m, surchargePerPackage), 2, MidpointRounding.AwayFromZero)
            : 0m;

        return new CargoQuote(lines, subtotal, surcharge, subtotal + surcharge,
            NeedsQuote: lines.Any(l => l.Status == CargoQuoteLineStatuses.NeedsQuote),
            IsValid: lines.All(l => l.Status is CargoQuoteLineStatuses.Priced or CargoQuoteLineStatuses.NeedsQuote));
    }

    /// <summary>Bultos físicos de una línea. Los pies cúbicos miden UN bulto (una bicicleta de 4 pies), no cuatro.</summary>
    public static int PackagesOf(string? unit, decimal quantity) =>
        unit == CargoRateUnits.CubicFoot ? 1 : (int)quantity;

    /// <summary>Por qué no se acepta una línea, para mostrarlo tal cual a quien llena el formulario.</summary>
    public static string ErrorMessage(string status) => status switch
    {
        CargoQuoteLineStatuses.OtherZone => "Esa tarifa no aplica para la zona de destino elegida.",
        CargoQuoteLineStatuses.InactiveRate => "Esa tarifa ya no está disponible.",
        CargoQuoteLineStatuses.InvalidQuantity => "La cantidad debe ser mayor que 0, y sin decimales si no son pies cúbicos.",
        _ => "Esa tarifa no existe en este negocio.",
    };

    private static string StatusOf(CargoQuoteItem item, CargoRate? rate, Guid? destinationZoneId)
    {
        if (item.CargoRateId is not null)
        {
            if (rate is null) return CargoQuoteLineStatuses.UnknownRate;
            if (!rate.IsActive) return CargoQuoteLineStatuses.InactiveRate;
            if (rate.DestinationZoneId is { } zone && zone != destinationZoneId) return CargoQuoteLineStatuses.OtherZone;
        }

        // Solo los pies cúbicos admiten fracción: no existe media caja.
        if (item.Quantity <= 0 || item.Quantity > MaxQuantity
            || (rate?.Unit != CargoRateUnits.CubicFoot && item.Quantity != decimal.Truncate(item.Quantity)))
            return CargoQuoteLineStatuses.InvalidQuantity;

        return rate is null || rate.Unit == CargoRateUnits.Photo
            ? CargoQuoteLineStatuses.NeedsQuote
            : CargoQuoteLineStatuses.Priced;
    }
}
