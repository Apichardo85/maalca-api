using Maalca.Application.Services;
using Maalca.Domain.Entities;
using Maalca.Domain.Enums;

namespace Maalca.Tests;

/// <summary>"Abierto al registro": la fila de /ops/sitio manda; sin fila, la lista de siempre; el sello nunca.</summary>
public class PlatformSignupRulesTests
{
    [Theory]
    [InlineData(BusinessType.Restaurant, true)]
    [InlineData(BusinessType.Community, true)]
    [InlineData(BusinessType.Creator, true)]
    [InlineData(BusinessType.Professional, false)]
    [InlineData(BusinessType.Embarque, false)]
    [InlineData(BusinessType.Publisher, false)]
    public void Sin_fila_queda_la_lista_de_siempre(BusinessType type, bool open) =>
        Assert.Equal(open, PlatformSiteService.IsOpenForSignup(type, null));

    [Fact]
    public void Con_fila_manda_la_fila()
    {
        Assert.False(PlatformSiteService.IsOpenForSignup(BusinessType.Restaurant, new BusinessTypeShowcase { SignupOpen = false }));
        Assert.True(PlatformSiteService.IsOpenForSignup(BusinessType.Embarque, new BusinessTypeShowcase { SignupOpen = true }));
    }

    [Fact]
    public void El_sello_nunca_se_abre() =>
        Assert.False(PlatformSiteService.IsOpenForSignup(BusinessType.Publisher, new BusinessTypeShowcase { SignupOpen = true }));
}
