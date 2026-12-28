using System.Text.Json.Nodes;
using Maalca.Application.Common;
using Maalca.Application.Common.DTOs;

namespace Maalca.Tests;

public class EmbarquesSettingsTests
{
    private static EmbarquesSettingsDto Apply(UpdateEmbarquesSettingsRequest r) => EmbarquesSettings.Apply(EmbarquesSettings.Defaults, r);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("{roto")]
    [InlineData("[]")]
    [InlineData("""{"embarques":7}""")]
    [InlineData("""{"embarques":{"payAtDestinationSurcharge":"x","recipientIdPolicy":9,"paymentMethods":[1,"bitcoin"],"hidePhoneOnClose":"no"}}""")]
    public void Lo_roto_cae_al_valor_por_defecto(string? json) =>
        Assert.Equivalent(EmbarquesSettings.Defaults, EmbarquesSettings.Parse(json), strict: true);

    [Fact]
    public void Cash_App_sin_cashtag_no_se_activa()
    {
        Assert.Throws<ArgumentException>(() => Apply(new(PaymentMethods: ["cash", "cashapp"])));
        Assert.Throws<ArgumentException>(() => Apply(new(PaymentMethods: ["cashapp"], CashAppTag: "$123")));
        Assert.Equal("$EnviosAna", Apply(new(PaymentMethods: ["cashapp"], CashAppTag: "EnviosAna")).CashAppTag);
    }

    [Fact]
    public void Zelle_sin_contacto_no_se_activa()
    {
        Assert.Throws<ArgumentException>(() => Apply(new(PaymentMethods: ["zelle"])));
        Assert.Throws<ArgumentException>(() => Apply(new(PaymentMethods: ["zelle"], ZelleContact: "llámame")));
        Assert.Contains("zelle", Apply(new(PaymentMethods: ["zelle"], ZelleContact: "607-555-0142")).PaymentMethods);
    }

    [Fact]
    public void No_se_puede_borrar_el_contacto_de_un_metodo_activo()
    {
        var on = Apply(new(PaymentMethods: ["cash", "zelle"], ZelleContact: "pagos@ejemplo.com"));
        Assert.Throws<ArgumentException>(() => EmbarquesSettings.Apply(on, new(ZelleContact: "")));
        Assert.Null(EmbarquesSettings.Apply(on, new(PaymentMethods: ["cash"], ZelleContact: "")).ZelleContact);
    }

    [Fact]
    public void Valores_fuera_de_rango_se_rechazan()
    {
        Assert.Throws<ArgumentException>(() => Apply(new(PayAtDestinationSurcharge: -1)));
        Assert.Throws<ArgumentException>(() => Apply(new(PayAtDestinationSurcharge: 1.005m)));
        Assert.Throws<ArgumentException>(() => Apply(new(RecipientIdPolicy: "nunca")));
        Assert.Throws<ArgumentException>(() => Apply(new(PaymentMethods: [])));
        Assert.Throws<ArgumentException>(() => Apply(new(PaymentMethods: ["bitcoin"])));
        Assert.Throws<ArgumentException>(() => Apply(new(WhatsAppEnabled: true)));
    }

    [Fact]
    public void Lo_que_no_se_manda_queda_igual()
    {
        var before = Apply(new(PayAtDestinationSurcharge: 5, RecipientIdPolicy: "at_request", AutoNotifyNextStop: true));
        var after = EmbarquesSettings.Apply(before, new(PayAtDestinationSurcharge: 6));
        Assert.Equivalent(before with { PayAtDestinationSurcharge = 6 }, after, strict: true);
    }

    [Fact]
    public void Guardar_y_leer_da_lo_mismo_sin_pisar_otras_claves()
    {
        var s = Apply(new(5, "at_request", ["cash", "zelle", "cashapp"], "pagos@ejemplo.com", "$Envios", false, true));
        var json = EmbarquesSettings.Write("""{"defaultTheme":"dark","dealer":{"mileageUnit":"mi"}}""", s);

        Assert.Equivalent(s, EmbarquesSettings.Parse(json), strict: true);
        var root = JsonNode.Parse(json)!;
        Assert.Equal("dark", (string?)root["defaultTheme"]);
        Assert.Equal("mi", (string?)root["dealer"]!["mileageUnit"]);
    }
}
