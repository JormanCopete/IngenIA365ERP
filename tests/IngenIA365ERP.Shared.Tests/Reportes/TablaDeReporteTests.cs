using System.Text.Json;
using System.Text.RegularExpressions;
using FluentAssertions;
using IngenIA365ERP.Shared.Services.Reportes;
using IngenIA365ERP.Shared.Tests.Helpers;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Reportes;

/// <summary>
/// Feature 009 E2: el pie de <c>TablaDeReporte</c> pinta la fila de totales que arma el servidor, cuya
/// primera celda ya dice «Totales». Cuando la tabla tiene secciones, la celda de la columna «Sección»
/// del pie va vacía, como en <c>ReportesNomina.razor</c> y como en los exportadores; hasta el
/// 2026-09-20 el componente ponía ahí su propio «Totales» y el balance de prueba, el libro diario, la
/// relación de comprobantes y el estado de cuenta mostraban «Totales | Totales». No hay bUnit en el
/// repositorio: se lee el marcado.
/// </summary>
public class TablaDeReporteTests
{
    private static readonly Regex PieConSeccion = new(@"<tfoot>(?<pie>[\s\S]*?)</tfoot>", RegexOptions.Compiled);

    [Theory]
    [InlineData("Components/Reportes/TablaDeReporte.razor")]
    [InlineData("Pages/Reportes/ReportesNomina.razor")]
    public void La_celda_de_seccion_del_pie_va_vacia(string archivo)
    {
        var marcado = File.ReadAllText(Path.Combine(Repositorio.Shared(), archivo));
        var pie = PieConSeccion.Match(marcado);
        pie.Success.Should().BeTrue("la tabla pinta sus totales en un <tfoot>");

        pie.Groups["pie"].Value.Should().MatchRegex(@"@if \(conSeccion\)\s*\{\s*<td></td>\s*\}",
            "la primera celda de la fila de totales que arma el servidor ya dice «Totales»; la de sección va vacía para que pantalla y archivo coincidan");
    }

    /// <summary>
    /// 2026-12-09 (informe diario de ventas): el servidor manda el encabezado y los bloques; la pantalla los lee y los pinta con el mismo
    /// formato que las celdas, con centavos y «$» donde la columna los pide, como en el PDF.
    /// </summary>
    [Fact]
    public void El_encabezado_y_los_bloques_se_leen_del_json_del_servidor()
    {
        const string json = """
            {"titulo":"Informe diario de ventas","subtitulo":"07/12/2026","columnas":[],"filas":[],"totales":null,"notas":[],
             "encabezado":[{"etiqueta":"Valor de las transacciones","valor":4265993.40,"tipo":"MonedaConCentavos"},
                           {"etiqueta":"Documentos de venta","valor":52,"tipo":"Entero"},{"etiqueta":"Fecha","valor":"07/12/2026","tipo":"Texto"}],
             "bloques":[{"titulo":"Por tarifa de IVA","subtitulo":"","columnas":[{"nombre":"Tarifa de IVA","tipo":"Texto","clave":null},
                         {"nombre":"IVA","tipo":"MonedaConCentavos","clave":null}],
                         "filas":[{"valores":["IVA 19 %",310709.53],"seccion":null,"resaltada":false}],"totales":null,"notas":[],"encabezado":[],"bloques":[]}]}
            """;

        var t = JsonSerializer.Deserialize<TablaReporteDto>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

        t.Encabezado.Select(d => d.Texto).Should().Equal("$ 4,265,993.40", "52", "07/12/2026");
        t.Encabezado[0].EsNumerico.Should().BeTrue();
        var bloque = t.Bloques.Should().ContainSingle().Which;
        bloque.Columnas[1].EsNumerica.Should().BeTrue("los pesos con centavos se alinean a la derecha");
        TablaReporteDto.Texto(bloque.Filas[0].Valores[1], bloque.Columnas[1].Tipo).Should().Be("$ 310,709.53");
        t.Membrete.Should().BeNull("el json no lo trae");
        t.Encabezado.Should().OnlyContain(d => !d.Destacado, "sin la marca, ningún dato es el destacado");
        t.EsCompuesta.Should().BeTrue();
    }

    /// <summary>2026-12-09 (diseño como el PDF): el membrete y el dato destacado viajan del servidor y el resumen va en dos columnas.</summary>
    [Fact]
    public void El_membrete_y_el_neto_destacado_se_leen_y_el_resumen_va_en_dos_columnas()
    {
        const string json = """
            {"titulo":"Informe diario de ventas","subtitulo":"07/12/2026","columnas":[],"filas":[],"totales":null,"notas":[],
             "membrete":{"nombre":"Cooperativa de Ejemplo","nit":"900.123.456-7"},
             "encabezado":[{"etiqueta":"Fecha","valor":"07/12/2026","tipo":"Texto","destacado":false},
                           {"etiqueta":"Documentos de venta","valor":52,"tipo":"Entero","destacado":false},
                           {"etiqueta":"Caja","valor":"Todas","tipo":"Texto","destacado":false},
                           {"etiqueta":"Neto","valor":4254093.40,"tipo":"MonedaConCentavos","destacado":true}],
             "bloques":[]}
            """;

        var t = JsonSerializer.Deserialize<TablaReporteDto>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

        t.Membrete.Should().Be(new MembreteDeInformeDto("Cooperativa de Ejemplo", "900.123.456-7"));
        t.Encabezado.Single(d => d.Destacado).Etiqueta.Should().Be("Neto");
        var (izquierda, derecha) = t.EncabezadoEnDosColumnas();
        izquierda.Select(d => d.Etiqueta).Should().Equal(["Fecha", "Caja"], "los textos a la izquierda");
        derecha.Select(d => d.Etiqueta).Should().Equal(["Documentos de venta", "Neto"], "las cifras a la derecha, en su orden");
    }

    [Fact]
    public void Sin_cifras_el_resumen_se_parte_por_la_mitad()
    {
        var texto = JsonSerializer.SerializeToElement("x");
        var t = new TablaReporteDto("T", "", [], [], null, [])
        {
            Encabezado = [new("A", texto, "Texto"), new("B", texto, "Texto"), new("C", texto, "Texto")],
        };

        var (izquierda, derecha) = t.EncabezadoEnDosColumnas();

        izquierda.Select(d => d.Etiqueta).Should().Equal("A", "B");
        derecha.Select(d => d.Etiqueta).Should().Equal("C");
    }

    [Fact]
    public void Una_tabla_sin_encabezado_ni_bloques_se_lee_como_siempre()
    {
        var t = JsonSerializer.Deserialize<TablaReporteDto>("""{"titulo":"T","subtitulo":"","columnas":[],"filas":[],"totales":null,"notas":[]}""",
            new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

        t.Encabezado.Should().BeEmpty();
        t.Bloques.Should().BeEmpty();
        t.EsCompuesta.Should().BeFalse("se pinta como siempre, sin membrete ni resumen enmarcado");
    }

    [Fact]
    public void Los_bloques_se_pintan_con_el_mismo_componente()
    {
        var marcado = File.ReadAllText(Path.Combine(Repositorio.Shared(), "Components/Reportes/TablaDeReporte.razor"));

        marcado.Should().Contain("class=\"informe-encabezado\"", "el encabezado va como lista de datos");
        marcado.Should().Contain("informe-compuesto", "un informe con encabezado o bloques se pinta como su PDF");
        marcado.Should().Contain("class=\"informe-membrete\"", "con el membrete centrado");
        marcado.Should().MatchRegex(@"<TablaDeReporte Tabla=""@bloque""[^>]*Incrustada=""true""", "cada bloque con sus propias columnas, sin tarjeta propia");
    }

    /// <summary>2026-12-21, libro auxiliar: «1,234,567.89» sin importar la cultura del equipo, y a la derecha.</summary>
    [Fact]
    public void Los_montos_contables_llevan_coma_de_miles_punto_decimal_y_van_a_la_derecha()
    {
        static string Texto(string json, string tipo) => TablaReporteDto.Texto(JsonDocument.Parse(json).RootElement, tipo);

        Texto("1234567.891", "MontoContable").Should().Be("1,234,567.89");
        Texto("-1500", "MontoContable").Should().Be("-1,500.00");
        Texto("0", "MontoContable").Should().Be("0.00");
        TablaReporteDto.EsTipoNumerico("MontoContable").Should().BeTrue();
        Texto("1234567.89", "Moneda").Should().Be("1,234,568", "los demás informes van al peso");
    }

    /// <summary>2026-12-21: al subir en el libro auxiliar la tabla abre en la página de la fila por la que se había entrado.</summary>
    [Theory]
    [InlineData(0, 20, 1)]
    [InlineData(19, 20, 1)]
    [InlineData(20, 20, 2)]
    [InlineData(44, 10, 5)]
    [InlineData(44, 100, 1)]
    public void La_fila_marcada_dice_en_que_pagina_se_abre(int indice, int tamano, int pagina)
    {
        var filas = Enumerable.Range(1, 45).Select(_ => new FilaReporteDto([], null, false)).ToList();
        var tabla = new TablaReporteDto("T", "", [], filas, null, []);

        IngenIA365ERP.Shared.Components.Reportes.TablaDeReporte.PaginaDe(tabla, filas[indice], tamano).Should().Be(pagina);
        IngenIA365ERP.Shared.Components.Reportes.TablaDeReporte.PaginaDe(tabla, null, tamano).Should().Be(1);
        IngenIA365ERP.Shared.Components.Reportes.TablaDeReporte.PaginaDe(tabla, new FilaReporteDto([], null, false), tamano).Should().Be(1);
    }

    /// <summary>2026-12-21: los saldos de arriba del libro auxiliar llegan en el json, con centavos.</summary>
    [Fact]
    public void El_resumen_del_libro_se_lee_del_json_del_servidor()
    {
        const string json = """{"titulo":"L","subtitulo":"","columnas":[],"filas":[],"totales":null,"notas":[],"resumen":[{"etiqueta":"Saldo final","valor":1234567.8,"tipo":"MontoContable","destacado":true}]}""";

        var t = JsonSerializer.Deserialize<TablaReporteDto>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

        t.Resumen.Should().ContainSingle().Which.Texto.Should().Be("1,234,567.80");
        t.EsCompuesta.Should().BeFalse("el resumen no cambia cómo se pinta la tabla");
    }
}
