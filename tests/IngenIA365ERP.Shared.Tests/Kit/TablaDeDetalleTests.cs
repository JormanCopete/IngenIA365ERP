using Bunit;
using FluentAssertions;
using IngenIA365ERP.Shared.Components.Kit;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Kit;

/// <summary>
/// Feature 036 (etapa 3, T311 y T322): la tabla de detalle. Sus columnas salen desde el primer pintado, en orden; el formato decide el
/// texto y la alineación; el pie suma; sin filas lo dice; la espera y el error se ven; con AlElegir la fila se elige con clic o Enter.
/// </summary>
public class TablaDeDetalleTests : PruebaDelKit
{
    private sealed record Cuota(int Numero, DateOnly Vence, decimal Valor, bool EnMora = false);

    private static readonly Cuota[] Cuotas =
    [
        new(1, new DateOnly(2026, 1, 31), 150000m),
        new(2, new DateOnly(2026, 2, 28), 150000.5m, EnMora: true),
    ];

    private IRenderedComponent<TablaDeDetalle<Cuota>> Tabla(
        IEnumerable<Cuota> filas, Action<ComponentParameterCollectionBuilder<TablaDeDetalle<Cuota>>>? mas = null, bool conVence = true) =>
        Render<TablaDeDetalle<Cuota>>(p =>
        {
            p.Add(t => t.Filas, filas)
             .AddChildContent<ColumnaDeDetalle<Cuota>>(c => c.Add(x => x.Titulo, "Cuota").Add(x => x.Valor, f => f.Numero))
             .AddChildContent<ColumnaDeDetalle<Cuota>>(c => c.Add(x => x.Titulo, "Vence").Add(x => x.Valor, f => f.Vence)
                 .Add(x => x.Formato, FormatoDeColumna.Fecha).Add(x => x.Visible, conVence))
             .AddChildContent<ColumnaDeDetalle<Cuota>>(c => c.Add(x => x.Titulo, "Valor").Add(x => x.Valor, f => f.Valor)
                 .Add(x => x.Formato, FormatoDeColumna.Dinero).Add(x => x.Total, true));
            mas?.Invoke(p);
        });

    [Fact]
    public void Las_columnas_salen_en_orden_desde_el_primer_pintado_con_su_formato()
    {
        var cut = Tabla(Cuotas);

        cut.FindAll("thead th").Select(t => t.TextContent).Should().Equal("Cuota", "Vence", "Valor");
        var primera = cut.FindAll("tbody tr")[0].QuerySelectorAll("td").Select(t => t.TextContent.Trim()).ToList();
        primera.Should().Equal("1", "31/01/2026", "150,000.00");
        cut.FindAll("tbody tr")[0].QuerySelectorAll("td")[2].ClassList.Should().Contain("numero", "el dinero va a la derecha");
        cut.Find("table").ClassList.Should().Contain("data-grid").And.Contain("kit-tabla-detalle");
    }

    [Fact]
    public void El_pie_suma_lo_que_se_pide_y_la_primera_celda_dice_total()
    {
        var cut = Tabla(Cuotas);

        cut.FindAll("tfoot th").Select(t => t.TextContent.Trim()).Should().Equal("Total", "", "300,000.50");
    }

    [Fact]
    public void Una_columna_escondida_no_se_ve()
    {
        var cut = Tabla(Cuotas, conVence: false);

        cut.FindAll("thead th").Select(t => t.TextContent).Should().Equal("Cuota", "Valor");
    }

    [Fact]
    public void Sin_filas_lo_dice_y_no_suma()
    {
        var cut = Tabla([], p => p.Add(t => t.SinFilas, "La persona no tiene cuotas pendientes."));

        cut.Find("tr.kit-sin-filas td").TextContent.Should().Be("La persona no tiene cuotas pendientes.");
        cut.Find("tr.kit-sin-filas td").GetAttribute("colspan").Should().Be("3");
        cut.FindAll("tfoot").Should().BeEmpty();
    }

    [Fact]
    public void Mientras_espera_lleva_el_indicador_y_el_error_se_dice()
    {
        var cut = Tabla([], p => p.Add(t => t.Cargando, true).Add(t => t.Error, "No se pudieron traer las cuotas"));

        cut.Find(".zona-cargable").ClassList.Should().Contain("esta-cargando");
        cut.Find("[role=alert]").TextContent.Should().Be("No se pudieron traer las cuotas");
        cut.FindAll("tr.kit-sin-filas").Should().BeEmpty("mientras carga no se dice que no hay nada");
    }

    [Fact]
    public void Con_AlElegir_la_fila_se_elige_con_clic_o_con_Enter_y_la_de_alerta_se_marca()
    {
        var elegidas = new List<int>();
        var cut = Tabla(Cuotas, p => p
            .Add(t => t.AlElegir, (Cuota c) => elegidas.Add(c.Numero))
            .Add(t => t.Elegida, Cuotas[0])
            .Add(t => t.EnAlerta, c => c.EnMora));

        var filas = cut.FindAll("tbody tr");
        filas[0].ClassList.Should().Contain("clicable").And.Contain("fila-seleccionada");
        filas[0].GetAttribute("tabindex").Should().Be("0");
        filas[0].GetAttribute("aria-selected").Should().Be("true");
        filas[0].GetAttribute("data-enter").Should().Be("propio", "Enter en la fila la elige; teclado.js no la recorre");
        filas[1].ClassList.Should().Contain("fila-alerta");

        filas[1].Click();
        cut.FindAll("tbody tr")[0].KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "Enter" });

        elegidas.Should().Equal(2, 1);
    }

    [Fact]
    public void Con_AlAbrir_el_doble_clic_abre_y_Enter_elige_y_abre()
    {
        // T421: en el estado de cuenta, el doble clic en un producto abre sus cuotas; Enter en la fila hace lo mismo.
        var hechos = new List<string>();
        var cut = Tabla(Cuotas, p => p
            .Add(t => t.AlElegir, (Cuota c) => hechos.Add($"elige {c.Numero}"))
            .Add(t => t.AlAbrir, (Cuota c) => hechos.Add($"abre {c.Numero}")));

        cut.FindAll("tbody tr")[1].DoubleClick();
        cut.FindAll("tbody tr")[0].KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "Enter" });

        hechos.Should().Equal("abre 2", "elige 1", "abre 1");
    }

    [Fact]
    public void Con_solo_AlAbrir_la_fila_tambien_recibe_el_cursor()
    {
        var abiertas = new List<int>();
        var cut = Tabla(Cuotas, p => p.Add(t => t.AlAbrir, (Cuota c) => abiertas.Add(c.Numero)));

        cut.FindAll("tbody tr")[0].GetAttribute("tabindex").Should().Be("0");
        cut.FindAll("tbody tr")[0].Click();
        cut.FindAll("tbody tr")[0].KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "Enter" });

        abiertas.Should().Equal([1], "el clic sólo elige");
    }

    [Fact]
    public void Sin_AlElegir_las_filas_no_son_elegibles()
    {
        var cut = Tabla(Cuotas);

        var fila = cut.FindAll("tbody tr")[0];
        fila.ClassList.Should().NotContain("clicable");
        fila.HasAttribute("tabindex").Should().BeFalse();
        fila.HasAttribute("aria-selected").Should().BeFalse();
        // Revisión del #505: sin AlElegir, la fila no se queda con Enter. Con data-enter="propio", teclado.js no avanzaba desde un campo
        // de la fila (la vista previa de variantes, la cantidad de un componente), y la fila escuchaba cada tecla sin hacer nada.
        fila.HasAttribute("data-enter").Should().BeFalse();
        fila.Attributes.Select(a => a.Name).Should().NotContain(n => n.StartsWith("blazor:on"), "sin AlElegir no escucha clics ni teclas");
    }

    [Fact]
    public void El_titulo_que_ordena_avisa_y_dice_como_quedo()
    {
        // T436: las líneas de un comprobante contabilizado se ordenan por cualquier título; las ordena quien usa la tabla.
        var pulsado = 0;
        var cut = Render<TablaDeDetalle<Cuota>>(p => p.Add(t => t.Filas, Cuotas)
            .AddChildContent<ColumnaDeDetalle<Cuota>>(c => c.Add(x => x.Titulo, "Cuota").Add(x => x.Valor, f => f.Numero)
                .Add(x => x.AlOrdenar, () => { pulsado++; }).Add(x => x.Orden, SentidoDelOrden.Descendente))
            .AddChildContent<ColumnaDeDetalle<Cuota>>(c => c.Add(x => x.Titulo, "Valor").Add(x => x.Valor, f => f.Valor)));

        cut.Find("thead th button").Click();

        pulsado.Should().Be(1);
        cut.FindAll("thead th")[0].GetAttribute("aria-sort").Should().Be("descending");
        cut.FindAll("thead th")[1].HasAttribute("aria-sort").Should().BeFalse();
        cut.FindAll("thead th")[1].QuerySelectorAll("button").Should().BeEmpty("sin AlOrdenar el título es sólo texto");
        cut.FindAll("tr.kit-fila-de-filtros").Should().BeEmpty();
    }

    [Fact]
    public void Con_AlFiltrar_lleva_un_campo_bajo_el_titulo_y_avisa_con_cada_tecla()
    {
        string? escrito = null;
        var cut = Render<TablaDeDetalle<Cuota>>(p => p.Add(t => t.Filas, Cuotas)
            .AddChildContent<ColumnaDeDetalle<Cuota>>(c => c.Add(x => x.Titulo, "Cuota").Add(x => x.Valor, f => f.Numero)
                .Add(x => x.AlFiltrar, v => { escrito = v; }))
            .AddChildContent<ColumnaDeDetalle<Cuota>>(c => c.Add(x => x.Titulo, "Valor").Add(x => x.Valor, f => f.Valor)));

        var campos = cut.FindAll("tr.kit-fila-de-filtros input");
        campos.Should().ContainSingle("la otra columna no se filtra");
        campos[0].GetAttribute("aria-label").Should().Be("Filtrar Cuota");
        campos[0].Input("2");

        escrito.Should().Be("2");
    }

    [Fact]
    public void Una_fila_desplegada_muestra_lo_suyo_debajo_a_todo_lo_ancho()
    {
        var cut = Tabla(Cuotas, p => p.Add(t => t.BajoLaFila, f => $"Detalle de la {f.Numero}").Add(t => t.Desplegada, f => f.Numero == 1));

        var filas = cut.FindAll("tbody tr");
        filas.Should().HaveCount(3, "la segunda cuota no está desplegada");
        filas[1].ClassList.Should().Contain("kit-fila-desplegada");
        filas[1].QuerySelector("td")!.GetAttribute("colspan").Should().Be("3");
        filas[1].TextContent.Trim().Should().Be("Detalle de la 1");
    }
}
