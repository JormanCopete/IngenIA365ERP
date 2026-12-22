using System.Text.Json;
using Bunit;
using FluentAssertions;
using IngenIA365ERP.Shared.Components.CatalogoDelKit;
using IngenIA365ERP.Shared.Components.Kit;
using IngenIA365ERP.Shared.Components.Reportes;
using IngenIA365ERP.Shared.Services.Reportes;
using Syncfusion.Blazor.Navigations;
using Syncfusion.Blazor.TreeGrid;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Kit;

/// <summary>
/// 2026-12-21 (libro auxiliar con miles de movimientos): las tablas de informe paginan con los tamaños del kit (10, 20, 50 y 100; 20 de
/// entrada) y no pintan todas las filas de una vez. Sin Paginar se ven todas, como siempre.
/// </summary>
public class PaginacionDeInformesTests : PruebaDelKit
{
    private static TablaReporteDto TablaDe(int filas) => new("Libro", "", [new ColumnaReporteDto("Concepto", "Texto", null)],
        [.. Enumerable.Range(1, filas).Select(i => new FilaReporteDto([JsonSerializer.SerializeToElement($"línea {i}")], null, false))], null, []);

    [Fact]
    public void La_tabla_de_reporte_pinta_una_pagina_y_ofrece_los_tamanos_del_kit()
    {
        var cut = Render<TablaDeReporte>(p => p.Add(t => t.Tabla, TablaDe(45)).Add(t => t.Paginar, true));

        cut.FindAll("tbody tr").Should().HaveCount(MedidasDelKit.TamanoDePagina);
        var paginador = cut.FindComponent<SfPager>().Instance;
        paginador.TotalItemsCount.Should().Be(45);
        paginador.PageSizes.Should().Equal(MedidasDelKit.TamanosDePagina);
    }

    [Theory]
    [InlineData(0, 20, 1)]
    [InlineData(20, 20, 1)]
    [InlineData(21, 20, 2)]
    [InlineData(45, 10, 5)]
    public void Las_paginas_se_cuentan_con_al_menos_una(int total, int tamano, int paginas) =>
        PaginadorDeFilas.PaginasDe(total, tamano).Should().Be(paginas);

    [Fact]
    public void Sin_paginar_o_con_pocas_filas_se_ve_todo_y_no_hay_paginador()
    {
        Render<TablaDeReporte>(p => p.Add(t => t.Tabla, TablaDe(45))).FindAll("tbody tr").Should().HaveCount(45);

        var corta = Render<TablaDeReporte>(p => p.Add(t => t.Tabla, TablaDe(8)).Add(t => t.Paginar, true));
        corta.FindAll("tbody tr").Should().HaveCount(8);
        corta.FindComponents<SfPager>().Should().BeEmpty();
    }

    [Fact]
    public void El_arbol_del_informe_pagina_por_lineas_con_los_tamanos_del_kit()
    {
        var cut = Render<TablaDeInforme>(p => p.Add(t => t.Tabla, DatosDelCatalogo.Informe).Add(t => t.Paginar, true));

        cut.FindComponent<SfTreeGrid<TablaDeInforme.FilaDeInforme>>().Instance.AllowPaging.Should().BeTrue();
        var pagina = cut.FindComponent<TreeGridPageSettings>().Instance;
        pagina.PageSize.Should().Be(MedidasDelKit.TamanoDePagina);
        pagina.PageSizeMode.Should().Be(PageSizeMode.All, "cuenta líneas, no grupos");
    }

    /// <summary>Al subir desde el detalle, la tabla abre en la página de la fila por la que se había entrado, resaltada y con el foco.</summary>
    [Fact]
    public void Con_fila_marcada_abre_en_su_pagina_y_la_resalta()
    {
        var tabla = TablaDe(45);
        var cut = Render<TablaDeReporte>(p => p.Add(t => t.Tabla, tabla).Add(t => t.Paginar, true).Add(t => t.FilaMarcada, tabla.Filas[44]));

        cut.FindAll("tbody tr").Should().HaveCount(5);
        cut.Find("tr.fila-seleccionada").TextContent.Should().Contain("línea 45");
        cut.FindAll(".marca-de-fila").Should().ContainSingle();
        cut.FindComponent<SfPager>().Instance.CurrentPage.Should().Be(3);

        cut.Render(p => p.Add(t => t.Tabla, TablaDe(45)).Add(t => t.FilaMarcada, null));
        cut.FindComponent<SfPager>().Instance.CurrentPage.Should().Be(1, "otra tabla sin marca empieza por el principio");
        cut.FindAll("tr.fila-seleccionada").Should().BeEmpty();
    }

    [Fact]
    public void La_fila_que_se_abre_queda_resaltada_solo_donde_se_pide()
    {
        var cut = Render<TablaDeReporte>(p => p.Add(t => t.Tabla, TablaDe(5)).Add(t => t.FilasClicables, true).Add(t => t.SoloSiCambiaLaTabla, true).Add(t => t.ResaltarLaElegida, true));
        cut.FindAll("tbody tr")[2].Click();
        cut.Find("tr.fila-seleccionada").TextContent.Should().Contain("línea 3");
        cut.FindAll(".marca-de-fila").Should().BeEmpty("no le quita el foco a la ventana que se abre");

        var otra = Render<TablaDeReporte>(p => p.Add(t => t.Tabla, TablaDe(5)).Add(t => t.FilasClicables, true));
        otra.FindAll("tbody tr")[2].Click();
        otra.FindAll("tr.fila-seleccionada").Should().BeEmpty();
    }

    [Fact]
    public void El_arbol_abre_en_la_pagina_de_la_fila_marcada()
    {
        var tabla = TablaDe(45);
        var cut = Render<TablaDeInforme>(p => p.Add(t => t.Tabla, tabla).Add(t => t.Paginar, true).Add(t => t.FilaMarcada, tabla.Filas[25]));

        cut.FindComponent<TreeGridPageSettings>().Instance.CurrentPage.Should().Be(2);
    }
}
