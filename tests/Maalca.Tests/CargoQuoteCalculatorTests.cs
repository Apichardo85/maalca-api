using Maalca.Application.Common;
using Maalca.Domain.Entities;

namespace Maalca.Tests;

public class CargoQuoteCalculatorTests
{
    private static readonly Guid Santiago = Guid.NewGuid();
    private static readonly Guid SantoDomingo = Guid.NewGuid();

    private static readonly CargoRate Box = new() { Name = "Caja 18x18x28", Price = 75m };
    private static readonly CargoRate CubicFoot = new() { Name = "Pie cúbico", Unit = CargoRateUnits.CubicFoot, Price = 13m };
    private static readonly CargoRate BoxWithMemberPrice = new() { Name = "Caja registrado", Price = 75m, RegisteredPrice = 70m };
    private static readonly CargoRate SantiagoOnly = new() { Name = "Nevera", Price = 200m, DestinationZoneId = Santiago };
    private static readonly CargoRate Inactive = new() { Name = "Vieja", Price = 50m, IsActive = false };
    private static readonly CargoRate ByPhoto = new() { Name = "Mueble", Unit = CargoRateUnits.Photo };
    private static readonly CargoRate[] Rates = { Box, CubicFoot, BoxWithMemberPrice, SantiagoOnly, Inactive, ByPhoto };

    private static CargoQuoteItem Item(CargoRate rate, decimal qty) => new(rate.Id, qty);

    [Fact]
    public void Tres_cajas_son_225()
    {
        var q = CargoQuoteCalculator.Calculate([Item(Box, 3)], Rates);
        Assert.Equal(225m, q.Total);
        Assert.True(q.IsValid);
        Assert.False(q.NeedsQuote);
    }

    [Fact]
    public void Dos_cajas_y_cuatro_pies_cubicos_son_202()
    {
        var q = CargoQuoteCalculator.Calculate([Item(Box, 2), Item(CubicFoot, 4)], Rates);
        Assert.Equal(202m, q.Total);
        Assert.Equal([150m, 52m], q.Lines.Select(l => l.LineTotal));
    }

    [Fact]
    public void Pagar_en_RD_suma_el_recargo_por_bulto()
    {
        // 2 cajas + 1 bulto medido en pies cúbicos = 3 bultos.
        var q = CargoQuoteCalculator.Calculate([Item(Box, 2), Item(CubicFoot, 4)], Rates, payAtDestination: true, surchargePerPackage: 5m);
        Assert.Equal(202m, q.Subtotal);
        Assert.Equal(15m, q.Surcharge);
        Assert.Equal(217m, q.Total);
    }

    [Fact]
    public void Sin_pagar_en_RD_no_hay_recargo()
    {
        var q = CargoQuoteCalculator.Calculate([Item(Box, 3)], Rates, payAtDestination: false, surchargePerPackage: 5m);
        Assert.Equal(0m, q.Surcharge);
        Assert.Equal(225m, q.Total);
    }

    [Theory]
    [InlineData(true, 210)]
    [InlineData(false, 225)]
    public void El_precio_registrado_es_solo_para_registrados(bool registered, decimal expected) =>
        Assert.Equal(expected, CargoQuoteCalculator.Calculate([Item(BoxWithMemberPrice, 3)], Rates, isRegistered: registered).Total);

    [Fact]
    public void Registrado_sin_precio_propio_paga_el_normal() =>
        Assert.Equal(225m, CargoQuoteCalculator.Calculate([Item(Box, 3)], Rates, isRegistered: true).Total);

    [Fact]
    public void La_tarifa_de_una_zona_aplica_en_su_zona() =>
        Assert.Equal(200m, CargoQuoteCalculator.Calculate([Item(SantiagoOnly, 1)], Rates, Santiago).Total);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void La_tarifa_de_otra_zona_no_aplica(bool zoneUnknown)
    {
        var q = CargoQuoteCalculator.Calculate([Item(Box, 1), Item(SantiagoOnly, 1)], Rates,
            zoneUnknown ? null : SantoDomingo, payAtDestination: true, surchargePerPackage: 5m);
        Assert.False(q.IsValid);
        Assert.Equal(CargoQuoteLineStatuses.OtherZone, q.Lines[1].Status);
        Assert.Null(q.Lines[1].UnitPrice);
        // Ni la línea ni su recargo suman.
        Assert.Equal(80m, q.Total);
    }

    [Fact]
    public void Tarifa_apagada_o_ajena_se_rechaza()
    {
        var q = CargoQuoteCalculator.Calculate([Item(Inactive, 1), new CargoQuoteItem(Guid.NewGuid(), 1)], Rates);
        Assert.False(q.IsValid);
        Assert.Equal([CargoQuoteLineStatuses.InactiveRate, CargoQuoteLineStatuses.UnknownRate], q.Lines.Select(l => l.Status));
        Assert.Equal(0m, q.Total);
    }

    [Fact]
    public void Otra_cosa_y_la_tarifa_por_foto_quedan_por_cotizar()
    {
        var q = CargoQuoteCalculator.Calculate([Item(Box, 1), new CargoQuoteItem(null, 1), Item(ByPhoto, 1)], Rates);
        Assert.True(q.IsValid);
        Assert.True(q.NeedsQuote);
        Assert.Equal(75m, q.Total);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(1.5)]
    [InlineData(10001)]
    public void Cantidad_invalida_de_cajas_se_rechaza(decimal qty)
    {
        var q = CargoQuoteCalculator.Calculate([Item(Box, qty)], Rates);
        Assert.False(q.IsValid);
        Assert.Equal(0m, q.Total);
    }

    [Fact]
    public void Los_pies_cubicos_admiten_fraccion_y_redondean_al_centavo() =>
        Assert.Equal(32.57m, CargoQuoteCalculator.Calculate([Item(CubicFoot, 2.505m)], Rates).Total);
}
