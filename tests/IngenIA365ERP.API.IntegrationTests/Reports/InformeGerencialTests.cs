using ClosedXML.Excel;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;
using FluentAssertions;
using IngenIA365ERP.API.Reports.Exportadores;
using IngenIA365ERP.Application.Common.Reports;

namespace IngenIA365ERP.API.IntegrationTests.Reports;

/// <summary>
/// 2026-12-21 (pedido del dueño): los informes contables con el diseño del informe diario de ventas. El Excel abre en la tabla, con filtro y
/// encabezado fijo, y el resumen va en otra hoja; el Word es un documento válido. Sin contenedores. Con <c>INFORMES_DE_MUESTRA</c> deja los archivos ahí.
/// </summary>
public class InformeGerencialTests
{
    private static TablaExportable Tabla(int columnasDeMas = 0)
    {
        ColumnaExportable[] mas = [.. Enumerable.Range(1, columnasDeMas).Select(i => new ColumnaExportable($"Saldo {i}", TipoDeColumna.MontoContable))];
        object?[] Mas() => [.. mas.Select(_ => (object?)12_345_678_901.25m)];
        FilaExportable F(string nombre, decimal a, decimal b, string seccion, bool total = false) =>
            new([nombre, a, b, a - b, b == 0 ? null : (a - b) / b * 100, .. Mas(), "x"], seccion, total);
        return new TablaExportable("Estado de situación financiera", "Al 30/11/2026 · comparativo al 30/11/2025",
            [new("Nombre"), new("30/11/2026", TipoDeColumna.MontoContable), new("30/11/2025", TipoDeColumna.MontoContable), new("Variación", TipoDeColumna.MontoContable),
                new("Var. %", TipoDeColumna.PorcentajeContable), .. mas, new("_rubro", Clave: "_rubro")],
            [
                F("Efectivo y equivalentes al efectivo", 1_250_430_118.52m, 980_115_040m, "Activo"),
                F("Cuentas comerciales y otras cuentas por cobrar", 310_000_000m, 0m, "Activo"),
                F("Total activo", 1_560_430_118.52m, 980_115_040m, "Activo", true),
                F("Obligaciones financieras", 400_000_000m, 450_000_000m, "Pasivo"),
                F("Total pasivo", 400_000_000m, 450_000_000m, "Pasivo", true),
            ],
            new FilaExportable(["Total", 1m, 2m, 3m, null, .. Mas(), null]), ["Variación = saldo − comparativo."])
        {
            Membrete = new MembreteDeInforme("Cooperativa de prueba", "900.000.000-1"), Gerencial = true, Horizontal = columnasDeMas > 1,
            Ubicacion = "Contabilidad › Estados financieros", GeneradoEl = new DateTimeOffset(2026, 12, 21, 8, 0, 0, TimeSpan.FromHours(-5)),
            Encabezado = [new("Fecha de corte", "30/11/2026"), new("Comparado con", "30/11/2025"), new("Valores en", "Pesos"),
                new("Pasivo", 400_000_000m, TipoDeColumna.MontoContable), new("Activo", 1_560_430_118.52m, TipoDeColumna.MontoContable, Destacado: true)],
        };
    }

    [Fact]
    public void El_excel_abre_en_la_tabla_con_filtro_y_el_resumen_va_en_otra_hoja()
    {
        using var libro = new XLWorkbook(new MemoryStream(Exportar(Tabla(), "xlsx")));
        libro.Worksheets.Select(h => h.Name).Should().Equal("Estado de situación financiera", "Resumen");
        var hoja = libro.Worksheet(1);
        hoja.Cell(5, 1).GetString().Should().Be("Sección");
        hoja.Cell(5, 3).GetString().Should().Be("30/11/2026");
        hoja.AutoFilter.Range.RangeAddress.ToString().Should().Be("A5:F10", "los totales quedan por fuera del filtro");
        hoja.SheetView.SplitRow.Should().Be(5);
        hoja.Cell(6, 3).GetValue<decimal>().Should().Be(1_250_430_118.52m);
        hoja.CellsUsed().Should().NotContain(c => c.GetString() == "x", "las columnas ocultas no salen");
        libro.Worksheet(2).CellsUsed().Should().Contain(c => c.GetString() == "Valores en");
    }

    [Fact]
    public void El_word_es_valido_y_pone_cada_seccion_una_vez()
    {
        using var doc = WordprocessingDocument.Open(new MemoryStream(Exportar(Tabla(), "docx")), false);
        new OpenXmlValidator().Validate(doc).Should().BeEmpty();
        doc.MainDocumentPart!.Document!.Descendants<DocumentFormat.OpenXml.Wordprocessing.Text>().Count(t => t.Text == "Activo").Should().Be(2, "en el resumen y en su título");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    public void El_pdf_se_arma_con_pocas_y_con_muchas_columnas(int demas) => Exportar(Tabla(demas), "pdf", $"-{demas}").Length.Should().BeGreaterThan(1000);

    [Fact]
    public void En_miles_va_sin_decimales()
    {
        ExportadorDeTablas.Texto(1234567.891m, TipoDeColumna.MontoSinCentavos).Should().Be("1,234,568");
        ExportadorDeTablas.FormatoNumerico(TipoDeColumna.MontoSinCentavos).Should().Be("#,##0");
    }

    private static byte[] Exportar(TablaExportable t, string formato, string sufijo = "")
    {
        var a = ExportadorDeTablas.Exportar(t, formato, "gerencial" + sufijo);
        if (Environment.GetEnvironmentVariable("INFORMES_DE_MUESTRA") is { Length: > 0 } carpeta) File.WriteAllBytes(Path.Combine(carpeta, a.NombreArchivo), a.Contenido);
        return a.Contenido;
    }
}
