using Bunit;
using FluentAssertions;
using IngenIA365ERP.Shared.Components.Kit;
using Syncfusion.Blazor.Grids;
using Syncfusion.Blazor.TreeGrid;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Kit;

/// <summary>
/// Feature 036 (etapa 3, T313 y T322): el árbol sobre SfTreeGrid. Filas planas con su padre, la primera columna abre y cierra, ordena y
/// filtra, no pagina; las columnas llevan el formato de su clase; la espera y el error se ven.
/// </summary>
public class ArbolDeDatosTests : PruebaDelKit
{
    public sealed record Centro(int Id, int? PadreId, string Nombre, decimal Presupuesto);

    private static readonly Centro[] Centros =
    [
        new(1, null, "Administración", 1000m),
        new(2, 1, "Gerencia", 600m),
        new(3, 1, "Contabilidad", 400m),
    ];

    private IRenderedComponent<ArbolDeDatos<Centro>> Arbol(Action<ComponentParameterCollectionBuilder<ArbolDeDatos<Centro>>>? mas = null) =>
        Render<ArbolDeDatos<Centro>>(p =>
        {
            p.Add(t => t.Filas, Centros).Add(t => t.Id, nameof(Centro.Id)).Add(t => t.Padre, nameof(Centro.PadreId))
             .AddChildContent<ColumnaDeArbol<Centro>>(c => c.Add(x => x.Campo, nameof(Centro.Nombre)).Add(x => x.Titulo, "Centro de costo"))
             .AddChildContent<ColumnaDeArbol<Centro>>(c => c.Add(x => x.Campo, nameof(Centro.Presupuesto)).Add(x => x.Titulo, "Presupuesto")
                 .Add(x => x.Formato, FormatoDeColumna.Dinero));
            mas?.Invoke(p);
        });

    [Fact]
    public void Las_filas_planas_se_arman_por_su_padre_y_la_primera_columna_abre_y_cierra()
    {
        var cut = Arbol();

        var arbol = cut.FindComponent<SfTreeGrid<Centro>>().Instance;
        arbol.IdMapping.Should().Be("Id");
        arbol.ParentIdMapping.Should().Be("PadreId");
        arbol.TreeColumnIndex.Should().Be(0);
        arbol.AllowSorting.Should().BeTrue();
        arbol.AllowFiltering.Should().BeTrue();
        arbol.AllowPaging.Should().BeFalse("un árbol se abre y se cierra, no se pagina");
    }

    [Fact]
    public void Las_columnas_llevan_el_formato_y_la_alineacion_de_su_clase()
    {
        var cut = Arbol();

        var columnas = cut.FindComponents<TreeGridColumn>().Select(c => c.Instance).ToList();
        columnas.Select(c => c.HeaderText).Should().Equal("Centro de costo", "Presupuesto");
        columnas.Select(c => c.Format).Should().Equal(null, "N2");
        columnas.Select(c => c.TextAlign).Should().Equal(TextAlign.Left, TextAlign.Right);
    }

    [Fact]
    public void Mientras_espera_lleva_el_indicador_y_el_error_se_dice()
    {
        var cut = Arbol(p => p.Add(t => t.Cargando, true).Add(t => t.Error, "No se pudieron traer los centros de costo"));

        cut.Find(".zona-cargable").ClassList.Should().Contain("esta-cargando");
        cut.Find("[role=alert]").TextContent.Should().Be("No se pudieron traer los centros de costo");
        cut.FindAll(".kit-arbol-datos .e-treegrid, .kit-arbol-datos .e-grid").Should().NotBeEmpty();
    }

    [Fact]
    public void Puede_empezar_recogido()
    {
        var cut = Arbol(p => p.Add(t => t.Recogido, true));

        cut.FindComponent<SfTreeGrid<Centro>>().Instance.EnableCollapseAll.Should().BeTrue();
    }
}
