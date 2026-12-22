using IngenIA365ERP.Shared.Components.Reportes;
using Bunit;
using FluentAssertions;
using IngenIA365ERP.Shared.Components.Kit;
using Syncfusion.Blazor.Grids;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Kit;

/// <summary>
/// Feature 036 (etapa 3, T310 y T322): la tabla de datos sobre SfGrid. Ordena, filtra, elige columnas y pagina con un solo tamaño de
/// página, 20, salvo el que la persona eligió antes, que se le recuerda; las columnas llevan el formato y la alineación de su clase;
/// la espera y el error se ven.
/// </summary>
public class TablaDeDatosTests : PruebaDelKit
{
    public sealed record Banco(int Codigo, string Nombre, decimal Saldo, DateTime Apertura);

    private static readonly Banco[] Bancos =
    [
        new(1, "Banco Uno", 1500000m, new DateTime(2026, 1, 15)),
        new(2, "Banco Dos", 250.5m, new DateTime(2026, 3, 1)),
    ];

    private IRenderedComponent<TablaDeDatos<Banco>> Tabla(Action<ComponentParameterCollectionBuilder<TablaDeDatos<Banco>>>? mas = null) =>
        Render<TablaDeDatos<Banco>>(p =>
        {
            p.Add(t => t.Filas, Bancos)
             .AddChildContent<Columna<Banco>>(c => c.Add(x => x.Campo, nameof(Banco.Codigo)).Add(x => x.Titulo, "Código")
                 .Add(x => x.Formato, FormatoDeColumna.Entero).Add(x => x.EsClave, true))
             .AddChildContent<Columna<Banco>>(c => c.Add(x => x.Campo, nameof(Banco.Nombre)).Add(x => x.Titulo, "Nombre"))
             .AddChildContent<Columna<Banco>>(c => c.Add(x => x.Campo, nameof(Banco.Saldo)).Add(x => x.Titulo, "Saldo")
                 .Add(x => x.Formato, FormatoDeColumna.Dinero))
             .AddChildContent<Columna<Banco>>(c => c.Add(x => x.Campo, nameof(Banco.Apertura)).Add(x => x.Titulo, "Apertura")
                 .Add(x => x.Formato, FormatoDeColumna.Fecha));
            mas?.Invoke(p);
        });

    [Fact]
    public void Ordena_filtra_elige_columnas_y_pagina_de_a_20()
    {
        var cut = Tabla();

        var grid = cut.FindComponent<SfGrid<Banco>>().Instance;
        grid.AllowSorting.Should().BeTrue();
        grid.AllowFiltering.Should().BeTrue();
        grid.AllowPaging.Should().BeTrue();
        grid.ShowColumnChooser.Should().BeTrue();
        cut.Instance.TamanoDePagina.Should().Be(20);
        var pagina = cut.FindComponent<GridPageSettings>().Instance;
        pagina.PageSize.Should().Be(20);
        pagina.PageSizes.Should().BeEquivalentTo(new[] { 10, 20, 50, 100 });
    }

    [Fact]
    public void Las_columnas_llevan_el_formato_y_la_alineacion_de_su_clase_sin_ancho()
    {
        var cut = Tabla();

        var columnas = cut.FindComponents<GridColumn>().Select(c => c.Instance).ToList();
        columnas.Select(c => c.HeaderText).Should().Equal("Código", "Nombre", "Saldo", "Apertura");
        columnas.Select(c => c.Format).Should().Equal("N0", null, "N2", "dd/MM/yyyy");
        columnas.Select(c => c.TextAlign).Should().Equal(TextAlign.Right, TextAlign.Left, TextAlign.Right, TextAlign.Left);
        columnas.Should().OnlyContain(c => string.IsNullOrEmpty(c.Width), "las columnas no llevan ancho escrito");
        columnas[0].IsPrimaryKey.Should().BeTrue();
        columnas[0].ShowInColumnChooser.Should().BeFalse("la clave no se esconde");
    }

    [Fact]
    public void Con_muchas_columnas_cada_una_dice_cual_de_los_cuatro_anchos_le_toca()
    {
        // T436: diez columnas repartidas por igual quedaban de 100 px y el título «Comprobante» salía cortado.
        var cut = Render<TablaDeDatos<Banco>>(p => p.Add(t => t.Filas, Bancos)
            .AddChildContent<Columna<Banco>>(c => c.Add(x => x.Campo, nameof(Banco.Nombre)).Add(x => x.Titulo, "Nombre").Add(x => x.Ancho, AnchoDeColumna.Amplia)));

        var columna = cut.FindComponent<GridColumn>().Instance;
        columna.Width.Should().Be("320");
        columna.ClipMode.Should().Be(ClipMode.EllipsisWithTooltip, "lo que no cabe se lee al pasar el ratón");
        Enum.GetValues<AnchoDeColumna>().Select(MedidasDelKit.AnchoDe).Should().Equal(null, "110", "150", "220", "320");
    }

    [Fact]
    public void Se_le_recuerda_a_la_persona_el_tamano_que_eligio()
    {
        JSInterop.Setup<string?>("localStorage.getItem", TamanoDePaginaRecordado.ClaveDe(null)).SetResult("50");

        var cut = Tabla();

        cut.WaitForAssertion(() => cut.Instance.TamanoDePagina.Should().Be(50));
        cut.FindComponent<GridPageSettings>().Instance.PageSize.Should().Be(50);
    }

    [Theory]
    [InlineData("50", 50)]
    [InlineData("100", 100)]
    [InlineData("7", 20)]
    [InlineData("abc", 20)]
    [InlineData(null, 20)]
    public void Solo_se_recuerda_un_tamano_de_los_que_se_ofrecen(string? guardado, int esperado) =>
        TamanoDePaginaRecordado.Interpretar(guardado).Should().Be(esperado);

    [Fact]
    public void La_clave_lleva_al_usuario()
    {
        TamanoDePaginaRecordado.ClaveDe("u-123").Should().Be("erp-kit-tamano-de-pagina:u-123");
        TamanoDePaginaRecordado.ClaveDe(" ").Should().Be("erp-kit-tamano-de-pagina:anonimo");
    }

    [Fact]
    public void Mientras_espera_lleva_el_indicador_y_el_error_se_dice()
    {
        var cut = Tabla(p => p.Add(t => t.Cargando, true).Add(t => t.Error, "No se pudieron traer los bancos"));

        cut.Find(".zona-cargable").ClassList.Should().Contain("esta-cargando");
        cut.Find("[role=alert]").TextContent.Should().Be("No se pudieron traer los bancos");
        cut.FindAll(".kit-tabla-datos .e-grid").Should().ContainSingle();
    }

    [Fact]
    public void Sin_paginar_no_hay_paginador_ni_se_lee_el_tamano()
    {
        var cut = Tabla(p => p.Add(t => t.Paginar, false).Add(t => t.Filtrar, false).Add(t => t.ElegirColumnas, false));

        var grid = cut.FindComponent<SfGrid<Banco>>().Instance;
        grid.AllowPaging.Should().BeFalse();
        grid.AllowFiltering.Should().BeFalse();
        grid.ShowColumnChooser.Should().BeFalse();
        JSInterop.Invocations.Should().NotContain(i => i.Identifier == "localStorage.getItem");
    }

    [Fact]
    public void Con_AlOrdenar_el_titulo_avisa_y_la_tabla_no_ordena_la_pagina()
    {
        // T436: la lista de comprobantes viene por páginas; ordenar sólo la que se ve engañaría.
        var pulsado = 0;
        var cut = Render<TablaDeDatos<Banco>>(p => p.Add(t => t.Filas, Bancos)
            .AddChildContent<Columna<Banco>>(c => c.Add(x => x.Campo, nameof(Banco.Nombre)).Add(x => x.Titulo, "Nombre")
                .Add(x => x.AlOrdenar, () => { pulsado++; }).Add(x => x.Orden, SentidoDelOrden.Ascendente)));

        cut.FindComponent<GridColumn>().Instance.AllowSorting.Should().BeFalse();
        var titulo = cut.Find("button.encabezado-ordenable");
        titulo.ClassList.Should().Contain("activo");
        titulo.Click();
        // La tabla de Syncfusion sigue dibujándose un momento: el clic espera su turno.
        cut.WaitForAssertion(() => pulsado.Should().Be(1));
    }
}
