using Bunit;
using FluentAssertions;
using IngenIA365ERP.Shared.Components.Kit;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Kit;

/// <summary>
/// Feature 036 (etapa 3, T315 y T322): las pestañas del kit. Cada una con su título; la abierta muestra su contenido; una pestaña con
/// algo por corregir lo avisa en el título; la que espera datos lleva el indicador.
/// </summary>
public class PestanasTests : PruebaDelKit
{
    private IRenderedComponent<Pestanas> Dos(int elegida = 0, bool aviso = false, bool cargando = false) =>
        Render<Pestanas>(p => p
            .Add(t => t.Elegida, elegida)
            .AddChildContent<Pestana>(x => x.Add(y => y.Titulo, "Datos").AddChildContent("<p class='datos'>Nombre</p>"))
            .AddChildContent<Pestana>(x => x.Add(y => y.Titulo, "Cuentas").Add(y => y.Aviso, aviso).Add(y => y.Cargando, cargando)
                .AddChildContent("<p class='cuentas'>Cuentas</p>")));

    [Fact]
    public void Cada_pestana_muestra_su_titulo_y_la_abierta_su_contenido()
    {
        var cut = Dos();

        // Syncfusion pinta los títulos después del primer render: se espera a que estén.
        cut.WaitForAssertion(() => cut.FindAll(".e-tab-text").Select(t => t.TextContent.Trim()).Should().Equal("Datos", "Cuentas"));
        cut.Find(".e-tab").ClassList.Should().Contain("kit-pestanas");
        cut.WaitForAssertion(() => cut.Find(".datos").TextContent.Should().Be("Nombre"));
    }

    [Fact]
    public void La_pestana_con_algo_por_corregir_lo_avisa_en_su_titulo()
    {
        var cut = Dos(aviso: true);

        cut.WaitForAssertion(() => cut.FindAll(".e-toolbar-item.kit-pestana-con-aviso").Should().ContainSingle()
            .Which.TextContent.Trim().Should().Be("Cuentas"));
    }

    [Fact]
    public void La_pestana_que_espera_datos_lleva_el_indicador()
    {
        var cut = Dos(elegida: 1, cargando: true);

        cut.WaitForAssertion(() => cut.Find(".cuentas").Closest(".zona-cargable")!.ClassList.Should().Contain("esta-cargando"));
    }
}
