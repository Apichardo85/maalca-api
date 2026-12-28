using Maalca.Application.Common;
using Maalca.Domain.Entities;
using Maalca.Domain.Enums;

namespace Maalca.Tests;

/// <summary>Embarques es un complemento: nace apagado en cualquier plan y se abre con el complemento o con cortesía.</summary>
public class ModuleAccessTests
{
    private static readonly IReadOnlyDictionary<string, PlanTier> Rules =
        ModuleCatalog.Modules.ToDictionary(m => m.Token, m => m.DefaultMinTier, StringComparer.OrdinalIgnoreCase);

    private static bool HasEmbarques(Affiliate a, params string[] addOns) =>
        ModuleAccess.ComputeActive(a, Rules, addOns).Contains("embarques");

    private static Affiliate Business(Plan plan, bool trialExpired = false) => new()
    {
        BusinessType = BusinessType.Embarque, Plan = plan,
        CreatedAt = DateTime.UtcNow.AddDays(trialExpired ? -90 : -1),
    };

    public static TheoryData<Plan, bool> Plans => new()
    {
        { Plan.Free, false }, { Plan.Free, true }, { Plan.Entrepreneur, false }, { Plan.Enterprise, false },
    };

    [Theory, MemberData(nameof(Plans))]
    public void Nace_apagado_en_cualquier_plan(Plan plan, bool expired) => Assert.False(HasEmbarques(Business(plan, expired)));

    [Theory, MemberData(nameof(Plans))]
    public void El_complemento_lo_abre_en_cualquier_plan(Plan plan, bool expired) =>
        Assert.True(HasEmbarques(Business(plan, expired), "embarques"));

    [Theory, MemberData(nameof(Plans))]
    public void La_cortesia_lo_abre_en_cualquier_plan(Plan plan, bool expired)
    {
        var a = Business(plan, expired);
        a.ModulosCortesia = "embarques";
        Assert.True(HasEmbarques(a));
        a.ModulosCortesia = "*";
        Assert.True(HasEmbarques(a));
    }

    [Fact]
    public void Otro_complemento_no_lo_abre() => Assert.False(HasEmbarques(Business(Plan.Enterprise), "support"));

    [Fact]
    public void Apagado_a_mano_no_lo_abre_el_complemento()
    {
        var a = Business(Plan.Enterprise);
        a.ModulosActivos = "page";
        Assert.False(HasEmbarques(a, "embarques"));
    }

    [Theory]
    [InlineData(BusinessType.Restaurant)]
    [InlineData(BusinessType.Barber)]
    [InlineData(BusinessType.Retail)]
    [InlineData(BusinessType.Dealer)]
    [InlineData(BusinessType.Community)]
    public void Los_demas_rubros_no_lo_ven_ni_con_cortesia_total(BusinessType type) =>
        Assert.False(HasEmbarques(new Affiliate { BusinessType = type, Plan = Plan.Enterprise, ModulosCortesia = "*" }));

    /// <summary>La regla del complemento no puede mover lo que ya veía un negocio por su plan.</summary>
    [Theory]
    [InlineData(Plan.Free, "catalog,page,metrics,board")]
    [InlineData(Plan.Enterprise, "catalog,page,metrics,board,orders,kitchen,station,pos,modifiers,inventory,reservations,staff,workforce,invoices,fiscal,proposals")]
    public void Restaurante_conserva_sus_modulos(Plan plan, string expected)
    {
        var a = new Affiliate { BusinessType = BusinessType.Restaurant, Plan = plan, CreatedAt = DateTime.UtcNow.AddDays(-90) };
        Assert.Equal(expected.Split(','), ModuleAccess.ComputeActive(a, Rules, []));
    }
}
