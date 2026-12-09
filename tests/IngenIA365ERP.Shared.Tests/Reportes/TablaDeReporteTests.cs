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
    /// formato que las celdas, con centavos donde la columna los pide.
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

        t.Encabezado.Select(d => d.Texto).Should().Equal("4.265.993,40", "52", "07/12/2026");
        t.Encabezado[0].EsNumerico.Should().BeTrue();
        var bloque = t.Bloques.Should().ContainSingle().Which;
        bloque.Columnas[1].EsNumerica.Should().BeTrue("los pesos con centavos se alinean a la derecha");
        TablaReporteDto.Texto(bloque.Filas[0].Valores[1], bloque.Columnas[1].Tipo).Should().Be("310.709,53");
    }

    [Fact]
    public void Una_tabla_sin_encabezado_ni_bloques_se_lee_como_siempre()
    {
        var t = JsonSerializer.Deserialize<TablaReporteDto>("""{"titulo":"T","subtitulo":"","columnas":[],"filas":[],"totales":null,"notas":[]}""",
            new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

        t.Encabezado.Should().BeEmpty();
        t.Bloques.Should().BeEmpty();
    }

    [Fact]
    public void Los_bloques_se_pintan_con_el_mismo_componente()
    {
        var marcado = File.ReadAllText(Path.Combine(Repositorio.Shared(), "Components/Reportes/TablaDeReporte.razor"));

        marcado.Should().Contain("class=\"informe-encabezado\"", "el encabezado va como lista de datos");
        marcado.Should().MatchRegex(@"<TablaDeReporte Tabla=""@bloque""[^>]*Incrustada=""true""", "cada bloque con sus propias columnas, sin tarjeta propia");
    }
}
