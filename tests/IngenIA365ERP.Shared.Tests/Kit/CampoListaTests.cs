using Bunit;
using FluentAssertions;
using IngenIA365ERP.Shared.Components.Kit;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Kit;

/// <summary>
/// Feature 036 (etapa 3, T319 y T322): la lista corta y el catálogo con búsqueda en el servidor (lo que decide la búsqueda está en
/// BusquedaDeCatalogoTests).
/// </summary>
public class CampoListaTests : PruebaDelKit
{
    private static readonly OpcionDeLista<int>[] Bancos = [new(1, "Banco Uno"), new(2, "Banco Dos")];

    [Fact]
    public void La_lista_muestra_la_opcion_elegida_y_sin_nada_pide_elegir()
    {
        Render<CampoLista<OpcionDeLista<int>, int?>>(p => p.Add(c => c.Opciones, Bancos).Add(c => c.Valor, 2))
            .Find("input").GetAttribute("value").Should().Be("Banco Dos");
        Render<CampoLista<OpcionDeLista<int>, int?>>(p => p.Add(c => c.Opciones, Bancos))
            .Find("input").GetAttribute("placeholder").Should().Be("Elija…");
    }

    [Fact]
    public void Mientras_llegan_las_opciones_la_lista_dice_que_carga_y_no_se_abre()
    {
        var cut = Render<CampoLista<OpcionDeLista<int>, int?>>(p => p.Add(c => c.Cargando, true));

        cut.Find("input").GetAttribute("placeholder").Should().Be("Cargando…");
        cut.Find(".e-input-group").ClassList.Should().Contain("e-disabled");
    }

    [Fact]
    public void El_catalogo_muestra_lo_elegido_antes_de_buscar()
    {
        var cut = Render<SelectorDeCatalogo<OpcionDeLista<string>, string?>>(p => p
            .Add(c => c.Buscar, (_, _) => Task.FromResult(Enumerable.Empty<OpcionDeLista<string>>()))
            .Add(c => c.Elegido, new OpcionDeLista<string>("76001", "Cali"))
            .Add(c => c.Valor, "76001"));

        cut.Find("input").GetAttribute("value").Should().Be("Cali");
    }
}
