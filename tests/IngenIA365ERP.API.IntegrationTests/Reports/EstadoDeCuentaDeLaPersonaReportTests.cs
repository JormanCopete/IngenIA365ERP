using System.Text;
using ClosedXML.Excel;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;
using FluentAssertions;
using IngenIA365ERP.API.Reports;
using IngenIA365ERP.Application.Lending.Documents;
using IngenIA365ERP.Application.Lending.PersonStatement;
using IngenIA365ERP.Domain.Lending.PersonStatement;
using QuestPDF.Infrastructure;

namespace IngenIA365ERP.API.IntegrationTests.Reports;

/// <summary>
/// 2026-12-17: los tres archivos del estado de cuenta de una persona (PDF, Word y Excel), sin contenedores. Con <c>MUESTRAS_ESTADO_DE_CUENTA</c>
/// puesta en una carpeta, deja ahí los archivos para mirarlos. Los datos son ficticios. (nuevo)
/// </summary>
public class EstadoDeCuentaDeLaPersonaReportTests
{
    private static readonly DateOnly Corte = new(2026, 12, 17);
    private static readonly DateTimeOffset Generado = new(2026, 12, 17, 10, 30, 0, TimeSpan.FromHours(-5));
    private const string Texto = "Apreciado asociado: lo invitamos a ponerse al día antes del 30 de diciembre.\nSi ya realizó el pago, haga caso omiso de este mensaje.";

    // Un círculo morado de 80 × 80.
    private const string Logotipo =
        "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAFAAAABQCAIAAAABc2X6AAABY0lEQVR42u3cy43DMAwE0CkkpaSCbWNbTGs5J1vAwtaHpEjOCD5bfCBgWBQlfMgGBBZ4b/w8fmefeuAFZBgeaalObCSnmrNRgmrIRiGqCRsVtTtmVKTusFFau2BGde2sGQ20U2b00I6b0UY7aEYn7YgZzbS35mNg75evgOM/oQEzwnXus/+toeAMS84JcJ71unkk9uBUBaMhcB6qR1Rm4IAKqws4LL3v1/NIkhGW3j/h9ROTZARob6lT7M0gd8G2Wj9zEHhBO2I+BnbSepj/Adumd1N7a16O1gVsor02HwB7p9c8yV5gQ61tkgUWWGBicJjW0KwMCyywwAJ3/pemWy2VXw/TVTxU01LVsl9dmm7ngXFviW73kHF/mK4DgLHHg66Lh7FPi64Tj7HXkrGblq5fmrEjnvHMQwnzoELnlgqap+LX2cM67LWwdX44PXszWt0BkJJtGKHu8UiAd41Hd/F0H1+zLVl72ei6+AAAAABJRU5ErkJggg==";

    static EstadoDeCuentaDeLaPersonaReportTests() => QuestPDF.Settings.License = LicenseType.Community;

    private static ProductoDelEstadoDeCuentaDto Credito(int i, decimal saldo, decimal vencido, int dias, string rol = "Deudor") => new(
        "Credito", Guid.NewGuid(), $"20-{120000 + i}", i % 2 == 0 ? "LIBREINV · Libre inversión" : "EDUCA · Crédito educativo", "Crédito", rol, "Vigente", "Principal",
        new DateOnly(2026, 1 + i % 9, 10), saldo * 2, saldo, saldo + 12_450m, 185_300m, "Mensual", 24, 24, 21.5m, "Cuota fija", new DateOnly(2026, 2, 10),
        new DateOnly(2027, 1, 10), 185_300m, new DateOnly(2028, 1, 10), 9, 15, vencido > 0 ? 2 : 0, 0, 0, dias, vencido, 9_450m, 3_000m, 0m, 0m, null, "A");

    private static ProductoDelEstadoDeCuentaDto Aportes(decimal pendiente) => new(
        "Cuenta", Guid.NewGuid(), "AP-000451", "APORTES · Aportes sociales", "Aportes", "Titular", "Activa", "Principal", new DateOnly(2021, 3, 1),
        null, 2_845_000m, pendiente, 45_000m, "Mensual", null, null, null, null, null, new DateOnly(2026, 12, 31), 45_000m, null, null, 1, 1, null, null, 17, pendiente,
        null, null, null, null, null, null);

    private static ProductoDelEstadoDeCuentaDto Ahorro() => new(
        "Cuenta", Guid.NewGuid(), "AH-000982", "AHORROVISTA · Ahorro a la vista", "Ahorro a la vista", "Titular", "Activa", "Principal", new DateOnly(2022, 8, 15),
        null, 734_250m, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, 734_250m, null);

    private static EstadoDeCuentaDeLaPersonaDto Estado(int creditos, bool conLogotipo = true)
    {
        var productos = Enumerable.Range(1, creditos).Select(i => Credito(i, 1_250_000m + i * 310_000m, i % 3 == 0 ? 370_600m : 0m, i % 3 == 0 ? 37 : 0)).ToList();
        productos.Add(Credito(90, 4_800_000m, 0m, 0, "Codeudor"));
        productos.Add(Aportes(90_000m));
        productos.Add(Ahorro());
        var deudor = productos.Where(p => p is { Clase: "Credito", Rol: "Deudor" }).ToList();
        var (saldo, total, vencido) = (deudor.Sum(p => p.Saldo), deudor.Sum(p => p.ParaCancelar!.Value), deudor.Sum(p => p.ValorVencido!.Value));
        return new EstadoDeCuentaDeLaPersonaDto(
            new PersonaDelEstadoDeCuentaDto(Guid.NewGuid(), "MARÍA FERNANDA EJEMPLO DE PRUEBA", "1000000001", "maria.ejemplo@correo.example", "300 000 0000", true), Corte, productos,
            new TotalesDelEstadoDeCuentaDto(saldo, total + 90_000m, vencido + 90_000m, 37, 2_845_000m, 734_250m, 8_000_000m, 1_950_000m, saldo, 9_450m * creditos,
                3_000m * creditos, 0m, 0m)
            { VencidoEnCreditos = vencido, VencidoEnAportes = 90_000m, ParaCancelarEnCreditos = total, AportesPendientes = 90_000m }, [],
            new MembreteDto("Cooperativa de Ejemplo", "900.000.000-1", conLogotipo ? Logotipo : null));
    }

    [Theory]
    [InlineData(2, false, false, null)]
    [InlineData(2, false, true, Texto)]
    [InlineData(45, false, false, Texto)]
    [InlineData(12, true, true, Texto)]
    public void El_pdf_sale_con_pocos_y_con_muchos_productos(int creditos, bool horizontal, bool decimales, string? texto)
    {
        string[]? columnas = horizontal ? [.. HojaDelEstadoDeCuenta.PorDefecto, "fecha", "tasa", "estado"] : null;
        var r = EstadoDeCuentaDeLaPersonaReport.Exportar(Estado(creditos), "pdf", columnas, horizontal, decimales, texto, Generado);

        r.NombreArchivo.Should().Be("estado-de-cuenta-1000000001-20261217.pdf");
        Encoding.ASCII.GetString(r.Contenido, 0, 5).Should().Be("%PDF-");
        Guardar($"pdf-{creditos}-{(horizontal ? "horizontal" : "vertical")}-{(decimales ? "centavos" : "pesos")}", r.Contenido, "pdf");
    }

    [Theory]
    [InlineData(6, false, true)]
    [InlineData(45, true, false)]
    public void El_word_es_valido_lleva_el_texto_y_el_total(int creditos, bool horizontal, bool conLogotipo)
    {
        var r = EstadoDeCuentaDeLaPersonaReport.Exportar(Estado(creditos, conLogotipo), "docx", null, horizontal, false, Texto + "", Generado);
        Guardar($"word-{creditos}", r.Contenido, "docx");

        using var doc = WordprocessingDocument.Open(new MemoryStream(r.Contenido), false);
        new OpenXmlValidator().Validate(doc).Select(e => $"{e.Path?.XPath}: {e.Description}").Should().BeEmpty();
        var contenido = doc.MainDocumentPart!.Document!.Body!.InnerText;
        contenido.Should().Contain("COOPERATIVA DE EJEMPLO").And.Contain("Total para cancelar").And.Contain("CRÉDITOS COMO CODEUDOR")
            .And.Contain("Cuotas de aportes pendientes").And.Contain("Si ya realizó el pago");
        doc.MainDocumentPart.ImageParts.Count().Should().Be(conLogotipo ? 1 : 0);
    }

    [Fact]
    public void El_excel_lleva_todas_las_columnas_de_la_pantalla_y_el_texto_no_es_formula()
    {
        var todas = ColumnasDelEstadoDeCuenta.Todas.Select(c => c.Codigo).ToList();
        var r = EstadoDeCuentaDeLaPersonaReport.Exportar(Estado(6), "xlsx", todas, false, true, "=1+1", Generado);
        Guardar("excel-todas", r.Contenido, "xlsx");
        Guardar("excel", EstadoDeCuentaDeLaPersonaReport.Exportar(Estado(6), "xlsx", null, false, false, Texto, Generado).Contenido, "xlsx");

        using var libro = new XLWorkbook(new MemoryStream(r.Contenido));
        var hoja = libro.Worksheets.Single();
        var encabezado = hoja.RowsUsed().First(f => f.Cell(1).GetString() == "Clase");
        encabezado.CellsUsed().Count().Should().Be(todas.Count + 1);
        hoja.Pictures.Count.Should().Be(1);
        var texto = hoja.CellsUsed(c => c.GetString() == "=1+1").Single();
        texto.HasFormula.Should().BeFalse();
    }

    [Fact]
    public void Un_logotipo_danado_no_impide_el_documento()
    {
        var e = Estado(2) with { Membrete = new MembreteDto("Cooperativa de Ejemplo", null, "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAIAAAAB") };
        foreach (var formato in new[] { "pdf", "docx", "xlsx" })
            EstadoDeCuentaDeLaPersonaReport.Exportar(e, formato, null, false, false, null, Generado).Contenido.Should().NotBeEmpty();
    }

    private static void Guardar(string nombre, byte[] contenido, string extension)
    {
        if (Environment.GetEnvironmentVariable("MUESTRAS_ESTADO_DE_CUENTA") is { Length: > 0 } carpeta)
            File.WriteAllBytes(Path.Combine(carpeta, $"{nombre}.{extension}"), contenido);
    }
}
