using Maalca.Application.Common;
using Maalca.Application.Services;
using Maalca.Domain.Enums;

namespace Maalca.Tests;

/// <summary>Reglas puras del contenido de la home nueva (plan del rebrand): países, texto plano y módulos por tipo.</summary>
public class PlatformSiteRulesTests
{
    [Theory]
    [InlineData(null, null)]
    [InlineData("  ", null)]
    [InlineData("do", "DO")]
    [InlineData(" us , do, US ", "US,DO")]
    public void Countries_normaliza_codigos(string? input, string? expected) =>
        Assert.Equal(expected, PlatformSiteService.Countries(input));

    [Theory]
    [InlineData("DOM")]
    [InlineData("US;DO")]
    [InlineData("1A")]
    public void Countries_rechaza_lo_que_no_es_codigo_de_dos_letras(string input) =>
        Assert.Throws<ArgumentException>(() => PlatformSiteService.Countries(input));

    [Theory]
    [InlineData(null, null, true)]
    [InlineData(null, "US", true)]
    [InlineData("DO", "DO", true)]
    [InlineData("DO", "US", false)]
    [InlineData("DO", null, false)]
    [InlineData("US,DO", "do", true)]
    public void VisibleIn_filtra_por_pais(string? visible, string? country, bool expected) =>
        Assert.Equal(expected, PlatformSiteService.VisibleIn(visible, country));

    [Theory]
    [InlineData("<b>hola</b>")]
    [InlineData("texto <script>")]
    [InlineData("< a href")]
    public void Text_no_admite_html(string input) =>
        Assert.Throws<ArgumentException>(() => PlatformSiteService.Text(input, 100, "Campo"));

    [Fact]
    public void Text_admite_signos_que_no_son_html() =>
        Assert.Equal("Precio < 5 y > 2", PlatformSiteService.Text("  Precio < 5 y > 2 ", 100, "Campo"));

    [Fact]
    public void Text_respeta_el_maximo() =>
        Assert.Throws<ArgumentException>(() => PlatformSiteService.Text(new string('a', 11), 10, "Campo"));

    [Theory]
    [InlineData(BusinessType.Restaurant)]
    [InlineData(BusinessType.Dealer)]
    [InlineData(BusinessType.Embarque)]
    public void Los_modulos_de_un_tipo_salen_del_catalogo(BusinessType type)
    {
        var expected = ModuleCatalog.FilterActive(null, type.ToString());
        var modules = PlatformSiteService.ModulesFor(type, "es");
        Assert.Equal(expected, modules.Select(m => m.Token).ToArray());
        Assert.All(modules, m => Assert.Equal(ModuleCatalog.Get(m.Token)!.Es, m.Name));
    }
}
