using ClosedXML.Excel;
using FluentAssertions;
using IngenIA365ERP.API.Reports.Exportadores;
using IngenIA365ERP.Application.Common.Reports;

namespace IngenIA365ERP.API.IntegrationTests.Reports;

/// <summary>
/// Feature 037: un informe agrupado (el auxiliar por usuario y módulo) sale en los tres archivos con sus niveles: en Excel las filas
/// quedan plegables por nivel y sangradas, sin las columnas ocultas, y el PDF y el Word se arman. Sin contenedores: sólo los exportadores.
/// </summary>
public class InformeConNivelesTests
{
    private static TablaExportable Tabla() => new("Auxiliar por usuario y módulo", "18/12/2026",
        [new("Concepto"), new("Débitos", TipoDeColumna.Moneda), new("Créditos", TipoDeColumna.Moneda), new("Id", Clave: "_id")],
        [
            new FilaExportable(["11050501 · Caja principal", 6_530_000m, 4_050_000m, "/0"]) { Nivel = 0, Clase = ClaseDeFila.Grupo },
            new FilaExportable(["Recaudo", 4_830_000m, 3_900_000m, "/0/0"]) { Nivel = 1, Clase = ClaseDeFila.Grupo },
            new FilaExportable(["RC-15", 4_830_000m, 0m, "/0/0/d0"]) { Nivel = 2 },
        ],
        new FilaExportable(["Total", 6_530_000m, 4_050_000m, null]), ["Una nota"])
    {
        Encabezado = [new DatoDeEncabezado("Período", "18/12/2026")],
        GeneradoEl = new DateTimeOffset(2026, 12, 19, 8, 0, 0, TimeSpan.FromHours(-5)),
    };

    [Fact]
    public void El_excel_deja_las_filas_plegables_por_nivel_y_sin_las_columnas_ocultas()
    {
        var archivo = ExportadorDeTablas.Exportar(Tabla(), "xlsx", "auxiliar");
        using var libro = new XLWorkbook(new MemoryStream(archivo.Contenido));
        var hoja = libro.Worksheets.First();

        var grupo = hoja.CellsUsed().First(c => c.GetString() == "Recaudo");
        var detalle = hoja.CellsUsed().First(c => c.GetString() == "RC-15");
        hoja.Row(grupo.Address.RowNumber).OutlineLevel.Should().Be(1);
        hoja.Row(detalle.Address.RowNumber).OutlineLevel.Should().Be(2);
        detalle.Style.Alignment.Indent.Should().BeGreaterThan(grupo.Style.Alignment.Indent);
        grupo.Style.Font.Bold.Should().BeTrue();
        hoja.CellsUsed().Should().NotContain(c => c.GetString() == "/0/0");
    }

    [Theory]
    [InlineData("pdf")]
    [InlineData("docx")]
    public void El_pdf_y_el_word_se_arman_con_los_niveles(string formato)
    {
        var archivo = ExportadorDeTablas.Exportar(Tabla(), formato, "auxiliar");
        archivo.Contenido.Length.Should().BeGreaterThan(1000);
    }

    /// <summary>2026-12-21, libro auxiliar: dos decimales, coma de miles y punto decimal; el Excel lleva el número con dos decimales.</summary>
    [Fact]
    public void Los_montos_contables_salen_con_centavos_en_los_tres_archivos()
    {
        ExportadorDeTablas.Texto(1234567.891m, TipoDeColumna.MontoContable).Should().Be("1,234,567.89");
        ExportadorDeTablas.Texto(-1500m, TipoDeColumna.MontoContable).Should().Be("-1,500.00");
        ExportadorDeTablas.Texto(1234567.89m, TipoDeColumna.Moneda).Should().Be("1,234,568", "los demás informes van al peso");

        var tabla = new TablaExportable("Libro auxiliar", "Diciembre", [new("Cuenta"), new("Saldo", TipoDeColumna.MontoContable) { Ancho = 3.6f }],
            [new FilaExportable(["1105 Caja", 12_345_678_901.25m])], new FilaExportable(["Totales", 12_345_678_901.25m]), []);
        using var libro = new XLWorkbook(new MemoryStream(ExportadorDeTablas.Exportar(tabla, "xlsx", "libro").Contenido));
        var celdas = libro.Worksheets.First().CellsUsed().Where(c => c.DataType == XLDataType.Number).ToList();
        celdas.Should().HaveCount(2).And.OnlyContain(c => c.GetValue<decimal>() == 12_345_678_901.25m && c.Style.NumberFormat.Format == "#,##0.00");

        using var word = DocumentFormat.OpenXml.Packaging.WordprocessingDocument.Open(new MemoryStream(ExportadorDeTablas.Exportar(tabla, "docx", "libro").Contenido), false);
        word.MainDocumentPart!.Document!.InnerText.Should().Contain("12,345,678,901.25");
        ExportadorDeTablas.Exportar(tabla, "pdf", "libro").Contenido.Length.Should().BeGreaterThan(1000);
    }
}
