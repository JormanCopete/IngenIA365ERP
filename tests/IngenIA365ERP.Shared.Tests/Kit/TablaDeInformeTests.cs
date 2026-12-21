using Bunit;
using FluentAssertions;
using IngenIA365ERP.Shared.Components.CatalogoDelKit;
using IngenIA365ERP.Shared.Components.Kit;
using Syncfusion.Blazor.TreeGrid;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Kit;

/// <summary>
/// Feature 037: la tabla de un informe agrupado sobre SfTreeGrid. Las filas se cuelgan por las columnas ocultas _id y _padre, las ocultas no
/// se pintan, no ordena ni filtra (las cifras son las del servidor), cada clase de fila lleva su estilo y el total va al final.
/// </summary>
public class TablaDeInformeTests : PruebaDelKit
{
    [Fact]
    public void Las_filas_se_cuelgan_por_sus_columnas_ocultas_y_el_total_va_al_final()
    {
        var filas = TablaDeInforme.Filas(DatosDelCatalogo.Informe);

        filas.Select(f => f.Id).Should().Equal("/0", "/0/0", "/0/1", "/0/2", "/0/3", TablaDeInforme.IdDelTotal);
        filas[0].Padre.Should().BeNull("la raíz no tiene padre");
        filas.Skip(1).Take(4).Should().OnlyContain(f => f.Padre == "/0");
        filas[^1].Clase.Should().Be("Total");
    }

    [Fact]
    public void Cada_clase_de_fila_lleva_su_estilo()
    {
        var filas = TablaDeInforme.Filas(DatosDelCatalogo.Informe);

        filas.Select(TablaDeInforme.ClaseCss).Should().Equal("kit-informe-grupo", "kit-informe-grupo-interior", "kit-informe-grupo-interior",
            "kit-informe-grupo-interior", "kit-informe-grupo-interior", "kit-informe-total");
    }

    [Fact]
    public void Pinta_solo_las_columnas_visibles_sin_ordenar_ni_filtrar()
    {
        var cut = Render<TablaDeInforme>(p => p.Add(t => t.Tabla, DatosDelCatalogo.Informe));

        var arbol = cut.FindComponent<SfTreeGrid<TablaDeInforme.FilaDeInforme>>().Instance;
        arbol.IdMapping.Should().Be(nameof(TablaDeInforme.FilaDeInforme.Id));
        arbol.ParentIdMapping.Should().Be(nameof(TablaDeInforme.FilaDeInforme.Padre));
        arbol.AllowSorting.Should().BeFalse();
        arbol.AllowFiltering.Should().BeFalse();
        cut.FindComponents<TreeGridColumn>().Select(c => c.Instance.HeaderText).Should()
            .Equal("Concepto", "Saldo inicial", "Débitos", "Créditos", "Neto", "Saldo");
    }

    [Fact]
    public void La_espera_y_el_error_se_ven()
    {
        var cut = Render<TablaDeInforme>(p => p.Add(t => t.Tabla, null).Add(t => t.Error, "No se pudo consultar."));

        cut.Find("[role=alert]").TextContent.Should().Contain("No se pudo consultar.");
    }

    [Fact]
    public void No_se_repinta_si_la_tabla_no_cambia()
    {
        // 2026-12-21: con miles de filas, repintar el árbol cada vez que se repintaba la pantalla (abrir o cerrar una ventana) la volvía lenta.
        var cut = Render<TablaDeInforme>(p => p.Add(t => t.Tabla, DatosDelCatalogo.Informe));
        var marcado = cut.Markup;
        // Se le pregunta a la tabla misma: el árbol de Syncfusion se repinta solo por dentro y contar sus pintadas no dice nada de ella.
        var quierePintar = typeof(Microsoft.AspNetCore.Components.ComponentBase).GetMethod("ShouldRender",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;

        cut.Render(p => p.Add(t => t.Tabla, DatosDelCatalogo.Informe));
        ((bool)quierePintar.Invoke(cut.Instance, null)!).Should().BeFalse("la misma tabla no se vuelve a pintar");
        cut.Markup.Should().Be(marcado);

        cut.Render(p => p.Add(t => t.Tabla, DatosDelCatalogo.Informe).Add(t => t.Cargando, true));
        cut.Markup.Should().NotBe(marcado, "la espera sí se pinta");
    }
}
