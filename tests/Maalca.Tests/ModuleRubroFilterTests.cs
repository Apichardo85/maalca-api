using Maalca.Application.Common;
using Maalca.Domain.Entities;
using Maalca.Domain.Enums;

namespace Maalca.Tests;

/// <summary>Una lista de módulos guardada también se filtra por rubro (caso Brechen: "vehicles" de Dealer en una Tienda).</summary>
public class ModuleRubroFilterTests
{
    private static readonly IReadOnlyDictionary<string, PlanTier> Rules =
        ModuleCatalog.Modules.ToDictionary(m => m.Token, m => m.DefaultMinTier, StringComparer.OrdinalIgnoreCase);

    [Fact]
    public void Un_modulo_de_otro_rubro_guardado_en_la_lista_no_se_activa()
    {
        var active = ModuleCatalog.FilterActive("catalog,vehicles,appointments,routes", "Retail");
        Assert.Contains("catalog", active);
        Assert.Contains("routes", active);
        Assert.DoesNotContain("vehicles", active);
        Assert.DoesNotContain("appointments", active);
    }

    [Fact]
    public void El_mismo_modulo_sigue_activo_en_su_rubro() =>
        Assert.Contains("vehicles", ModuleCatalog.FilterActive("vehicles", "Dealer"));

    [Fact]
    public void Sin_rubro_la_lista_queda_como_esta() =>
        Assert.Contains("vehicles", ModuleCatalog.FilterActive("catalog,vehicles"));

    [Fact]
    public void La_cortesia_se_suma_aunque_sea_de_otro_rubro()
    {
        var a = new Affiliate
        {
            BusinessType = BusinessType.Retail, Plan = Plan.Enterprise, CreatedAt = DateTime.UtcNow.AddDays(-90),
            ModulosActivos = "catalog,vehicles", ModulosCortesia = "appointments",
        };
        var active = ModuleAccess.ComputeActive(a, Rules, Array.Empty<string>());
        Assert.DoesNotContain("vehicles", active);
        Assert.Contains("appointments", active);
    }
}
