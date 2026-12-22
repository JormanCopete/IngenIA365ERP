using Bunit;
using FluentAssertions;
using IngenIA365ERP.Shared.Components.Kit;
using Microsoft.AspNetCore.Components.Web;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Kit;

/// <summary>
/// Feature 036 (etapa 3, T312 y T322): las líneas de un documento conservan el recorrido de la tabla de líneas de hoy: cada línea es una
/// zona que vuelve al campo de entrada, el lector va a ese campo, Ctrl+Supr quita la línea y el foco vuelve a la entrada; lo digitado
/// se guarda en la línea y se avisa; el pie suma.
/// </summary>
public class LineasDeDocumentoTests : PruebaDelKit
{
    private sealed class Linea
    {
        public string Producto { get; init; } = "";
        public decimal Cantidad { get; set; }
        public decimal Precio { get; set; }
        public decimal Subtotal => Cantidad * Precio;
    }

    private List<Linea> _lineas = [];
    private int _cambios;

    private IRenderedComponent<LineasDeDocumento<Linea>> Lineas(bool editable = true, bool ctrlSupr = true)
    {
        _lineas =
        [
            new() { Producto = "AZÚCAR 1 KG", Cantidad = 2m, Precio = 4500m },
            new() { Producto = "ARROZ 500 G", Cantidad = 1.5m, Precio = 2000m },
        ];
        return Render<LineasDeDocumento<Linea>>(p => p
            .Add(t => t.Lineas, _lineas)
            .Add(t => t.Editable, editable)
            .Add(t => t.Entrada, "compra-producto")
            .Add(t => t.Prefijo, "compra")
            .Add(t => t.CtrlSuprEnLaFila, ctrlSupr)
            .Add(t => t.Cambio, () => _cambios++)
            .AddChildContent<ColumnaDeLinea<Linea>>(c => c.Add(x => x.Titulo, "Producto").Add(x => x.Valor, l => l.Producto))
            .AddChildContent<ColumnaDeLinea<Linea>>(c => c.Add(x => x.Titulo, "Cantidad").Add(x => x.Valor, l => l.Cantidad)
                .Add(x => x.Formato, FormatoDeColumna.Cantidad).Add(x => x.Editar, (l, v) => l.Cantidad = v).Add(x => x.Lector, true)
                .Add(x => x.Total, true))
            .AddChildContent<ColumnaDeLinea<Linea>>(c => c.Add(x => x.Titulo, "Precio").Add(x => x.Valor, l => l.Precio)
                .Add(x => x.Formato, FormatoDeColumna.Dinero).Add(x => x.Editar, (l, v) => l.Precio = v))
            .AddChildContent<ColumnaDeLinea<Linea>>(c => c.Add(x => x.Titulo, "Subtotal").Add(x => x.Valor, l => l.Subtotal)
                .Add(x => x.Formato, FormatoDeColumna.Dinero).Add(x => x.Total, true)));
    }

    [Fact]
    public void Cada_linea_es_una_zona_que_vuelve_al_campo_de_entrada()
    {
        var cut = Lineas();

        var fila = cut.FindAll("tbody tr")[0];
        fila.HasAttribute("data-linea").Should().BeTrue();
        fila.HasAttribute("data-zona-teclado").Should().BeTrue();
        fila.GetAttribute("data-siguiente").Should().Be("#compra-producto");
        fila.GetAttribute("data-enter").Should().Be("avanza");
        cut.FindAll("thead th").Select(t => t.TextContent.Trim()).Should().Equal("#", "Producto", "Cantidad", "Precio", "Subtotal", "Quitar");
    }

    [Fact]
    public void Las_celdas_que_se_digitan_tienen_su_id_y_la_del_lector_lo_manda_a_la_entrada()
    {
        var cut = Lineas();

        var cantidad = cut.Find("#compra-linea-1-cantidad");
        cantidad.GetAttribute("data-lector").Should().Be("#compra-producto");
        cantidad.GetAttribute("value").Should().Be("1.5000", "como en las líneas de compra de hoy: con decimales, los cuatro");
        cut.Find("#compra-linea-0-precio").HasAttribute("data-lector").Should().BeFalse();
        cut.FindAll("tbody tr")[0].QuerySelectorAll("td")[4].TextContent.Should().Be("9,000.00", "el subtotal no se digita");
    }

    [Fact]
    public void Lo_digitado_se_guarda_en_la_linea_se_avisa_y_el_pie_suma()
    {
        var cut = Lineas();

        cut.Find("#compra-linea-0-cantidad").Change("10");
        cut.Find("#compra-linea-0-precio").Change("4800");

        _lineas[0].Cantidad.Should().Be(10m);
        _lineas[0].Precio.Should().Be(4800m);
        _cambios.Should().Be(2);
        cut.Find(".kit-lineas-pie").TextContent.Should().Be("2 líneas · cantidad 11.5 · subtotal 51,000.00");
    }

    [Fact]
    public void Ctrl_Supr_quita_la_linea_y_el_foco_vuelve_a_la_entrada()
    {
        var cut = Lineas();

        cut.FindAll("tbody tr")[0].FocusIn();
        cut.Instance.LineaActiva.Should().Be(0);
        cut.FindAll("tbody tr")[0].ClassList.Should().Contain("fila-activa");
        cut.FindAll("tbody tr")[0].KeyDown(new KeyboardEventArgs { Key = "Delete", CtrlKey = true });

        _lineas.Select(l => l.Producto).Should().Equal("ARROZ 500 G");
        _cambios.Should().Be(1);
        JSInterop.VerifyInvoke("ingeniaTeclado.enfocar").Arguments.Should().Equal("#compra-producto");
    }

    [Fact]
    public void Sin_Ctrl_Supr_en_la_fila_la_tecla_es_de_la_pantalla()
    {
        var cut = Lineas(ctrlSupr: false);

        cut.FindAll("tbody tr")[0].KeyDown(new KeyboardEventArgs { Key = "Delete", CtrlKey = true });

        _lineas.Should().HaveCount(2);
    }

    [Fact]
    public async Task La_pantalla_manda_el_foco_a_una_celda_despues_de_agregar()
    {
        var cut = Lineas();

        _lineas.Add(new Linea { Producto = "SAL 1 KG", Cantidad = 1m, Precio = 1200m });
        cut.Instance.EnfocarCelda(2, "cantidad");
        await cut.InvokeAsync(() => cut.Render());

        cut.FindAll("tbody tr").Should().HaveCount(3);
        JSInterop.VerifyInvoke("ingeniaTeclado.enfocar").Arguments.Should().Equal("#compra-linea-2-cantidad");
    }

    [Fact]
    public void De_solo_lectura_muestra_los_numeros_con_su_formato_y_no_ofrece_quitar()
    {
        var cut = Lineas(editable: false);

        cut.FindAll("input").Should().BeEmpty();
        cut.FindAll("tbody tr")[1].QuerySelectorAll("td").Select(t => t.TextContent.Trim()).Should().Equal("2", "ARROZ 500 G", "1.5", "2,000.00", "3,000.00");
        cut.FindAll("thead th").Should().HaveCount(5);
    }

    [Fact]
    public void Sin_lineas_lo_dice()
    {
        var cut = Render<LineasDeDocumento<Linea>>(p => p
            .Add(t => t.Lineas, new List<Linea>())
            .Add(t => t.Entrada, "compra-producto")
            .AddChildContent<ColumnaDeLinea<Linea>>(c => c.Add(x => x.Titulo, "Producto").Add(x => x.Valor, l => l.Producto)));

        cut.Find("tr.kit-sin-filas td").TextContent.Should().Be("Aún no hay líneas.");
        cut.FindAll(".kit-lineas-pie").Should().BeEmpty();
    }

    [Fact]
    public void Mientras_la_pantalla_trae_o_guarda_las_lineas_lleva_el_indicador_y_el_error_se_dice()
    {
        var cut = Lineas();
        cut.FindAll("[role=alert]").Should().BeEmpty();
        cut.Find(".zona-cargable").ClassList.Should().NotContain("esta-cargando");

        cut.Render(p => p.Add(t => t.Cargando, true).Add(t => t.Error, "No se pudieron guardar las líneas"));

        cut.Find(".zona-cargable").ClassList.Should().Contain("esta-cargando");
        cut.Find("[role=alert]").TextContent.Should().Be("No se pudieron guardar las líneas");
        cut.FindAll("tbody tr[data-linea]").Should().HaveCount(2, "las líneas siguen a la vista debajo del indicador");
    }

    [Fact]
    public void Con_Filas_las_dibuja_la_pantalla_y_las_columnas_ponen_los_titulos()
    {
        // T436: en el comprobante una línea lleva botones, se selecciona y la activa tiene debajo la fila de saldos.
        var tocado = 0;
        var cut = Render<LineasDeDocumento<Linea>>(p => p
            .Add(t => t.Lineas, new List<Linea> { new() { Producto = "UNO" }, new() { Producto = "DOS" } })
            .Add(t => t.Entrada, "")
            .Add(t => t.Editable, true)
            .Add(t => t.AlTocarElNumero, () => { tocado++; })
            .Add(t => t.Filas, "<tr id=\"mia\"><td>1</td></tr><tr id=\"suya\"><td>2</td></tr>")
            .AddChildContent<ColumnaDeLinea<Linea>>(c => c.Add(x => x.Titulo, "Cuenta").Add(x => x.Valor, l => l.Producto)));

        cut.FindAll("tbody tr").Select(f => f.Id).Should().Equal("mia", "suya");
        cut.FindAll("thead th").Select(t => t.TextContent).Should().Equal("#", "Cuenta", "Acciones");
        cut.FindAll(".kit-lineas-pie").Should().BeEmpty("los totales van en el pie de la ventana");
        cut.Find("thead th").Click();
        tocado.Should().Be(1);
    }

    // ---- Con Huella, cada línea se dibuja sólo si cambió ----

    private readonly Dictionary<string, int> _dibujos = [];

    private IRenderedComponent<LineasDeDocumento<Linea>> ConHuella(bool huella = true)
    {
        _lineas = [.. Enumerable.Range(1, 3).Select(n => new Linea { Producto = $"P{n}", Cantidad = n, Precio = 100m })];
        return Render<LineasDeDocumento<Linea>>(p =>
        {
            p.Add(t => t.Lineas, _lineas).Add(t => t.Editable, true).Add(t => t.Entrada, "compra-producto").Add(t => t.Prefijo, "compra")
                .Add(t => t.Cambio, () => _cambios++)
                .AddChildContent<ColumnaDeLinea<Linea>>(c => c.Add(x => x.Titulo, "Producto").Add(x => x.ChildContent, l => b =>
                {
                    _dibujos[l.Producto] = _dibujos.GetValueOrDefault(l.Producto) + 1;
                    b.AddContent(0, l.Producto);
                }))
                // La cantidad no pasa de diez: la pantalla deja el tope, no lo digitado.
                .AddChildContent<ColumnaDeLinea<Linea>>(c => c.Add(x => x.Titulo, "Cantidad").Add(x => x.Valor, l => l.Cantidad)
                    .Add(x => x.Formato, FormatoDeColumna.Cantidad).Add(x => x.Editar, (l, v) => l.Cantidad = Math.Min(v, 10m)).Add(x => x.Total, true))
                .AddChildContent<ColumnaDeLinea<Linea>>(c => c.Add(x => x.Titulo, "Subtotal").Add(x => x.Valor, l => l.Subtotal)
                    .Add(x => x.Formato, FormatoDeColumna.Dinero).Add(x => x.Total, true));
            if (huella) p.Add(t => t.Huella, l => l.Producto);
        });
    }

    [Fact]
    public void Con_huella_digitar_en_una_linea_dibuja_solo_esa_y_el_pie_suma()
    {
        var cut = ConHuella();
        _dibujos.Clear();

        cut.Find("#compra-linea-1-cantidad").Change("5");

        _dibujos.Keys.Should().Equal("P2");
        cut.FindAll("tbody tr")[1].QuerySelectorAll("td")[3].TextContent.Should().Be("500.00");
        cut.Find(".kit-lineas-pie").TextContent.Should().Be("3 líneas · cantidad 9 · subtotal 900.00");
    }

    [Fact]
    public void Sin_huella_se_dibujan_todas_como_siempre()
    {
        var cut = ConHuella(huella: false);
        _dibujos.Clear();

        cut.Find("#compra-linea-1-cantidad").Change("5");

        _dibujos.Keys.Should().Equal("P1", "P2", "P3");
    }

    [Fact]
    public void Con_huella_lo_que_la_pantalla_no_acepta_no_se_queda_escrito()
    {
        var cut = ConHuella();
        cut.Find("#compra-linea-0-cantidad").Change("10");

        cut.Find("#compra-linea-0-cantidad").Change("50");

        _lineas[0].Cantidad.Should().Be(10m);
        cut.Find("#compra-linea-0-cantidad").GetAttribute("value").Should().Be("10");
    }

    [Fact]
    public void Con_huella_la_activa_se_mueve_y_las_demas_no_se_dibujan()
    {
        var cut = ConHuella();
        cut.FindAll("tbody tr")[0].FocusIn();
        _dibujos.Clear();

        cut.FindAll("tbody tr")[2].FocusIn();

        cut.FindAll("tbody tr").Select(f => f.ClassList.Contains("fila-activa")).Should().Equal(false, false, true);
        _dibujos.Keys.Should().BeEquivalentTo("P1", "P3");
    }

    [Fact]
    public void Si_la_pantalla_vuelve_a_traer_las_lineas_cada_fila_sigue_siendo_la_misma()
    {
        var cut = Lineas();
        var antes = cut.FindComponents<FilaDeDocumento<Linea>>().Select(f => f.Instance).ToList();

        // Al guardar, la pantalla cambia la lista por la que devolvió el servidor: el cursor estaba en una de esas filas.
        _lineas = [.. _lineas.Select(l => new Linea { Producto = l.Producto, Cantidad = l.Cantidad + 1, Precio = l.Precio })];
        cut.Render(p => p.Add(t => t.Lineas, _lineas));

        cut.FindComponents<FilaDeDocumento<Linea>>().Select(f => f.Instance).Should().Equal(antes, "otra fila dejaría el cursor en ninguna parte");
        cut.Find("#compra-linea-1-cantidad").GetAttribute("value").Should().Be("2.5000", "muestra lo que volvió");
        cut.Find("#compra-linea-1-cantidad").Change("7");
        _lineas[1].Cantidad.Should().Be(7m, "se digita en la línea nueva, no en la de antes");
    }

    [Fact]
    public void Al_quitar_una_linea_lo_que_no_se_entendia_no_pasa_a_la_siguiente()
    {
        var cut = ConHuella();
        _lineas[1].Cantidad = _lineas[2].Cantidad = 2m;
        cut.Render();
        cut.Find("#compra-linea-1-cantidad").Change("dos");
        cut.FindAll(".campo-motivo").Should().HaveCount(1);

        cut.FindAll("tbody tr")[1].QuerySelector("button")!.Click();

        cut.FindAll("tbody tr").Select(f => f.QuerySelectorAll("td")[1].TextContent.Trim()).Should().Equal("P1", "P3");
        cut.FindAll(".campo-motivo").Should().BeEmpty();
        cut.Find("#compra-linea-1-cantidad").GetAttribute("value").Should().Be("2");
        cut.FindAll("tbody tr")[1].QuerySelectorAll("td")[0].TextContent.Should().Be("2");
    }

    [Fact]
    public void Con_huella_un_valor_que_no_se_entiende_lo_dice()
    {
        var cut = ConHuella();

        cut.Find("#compra-linea-0-cantidad").Change("dos");

        cut.Find(".campo-motivo").TextContent.Should().NotBeEmpty();
        cut.Find("#compra-linea-0-cantidad").GetAttribute("value").Should().Be("dos");
        _lineas[0].Cantidad.Should().Be(1m);
    }
}
