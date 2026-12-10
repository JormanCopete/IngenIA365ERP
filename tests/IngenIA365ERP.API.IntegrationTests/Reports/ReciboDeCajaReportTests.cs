using System.Buffers.Binary;
using System.Text;
using FluentAssertions;
using IngenIA365ERP.API.Reports;
using IngenIA365ERP.Application.Receipts.CashDesk;
using IngenIA365ERP.Application.Receipts.Sessions;

namespace IngenIA365ERP.API.IntegrationTests.Reports;

/// <summary>
/// 2026-12-10 (pedido del dueño): el recibo de caja de Recaudo lleva el logotipo de los impresos arriba del nombre de la empresa, como la tirilla de
/// la factura; sin logotipo sale como siempre. Sin contenedores.
/// </summary>
public class ReciboDeCajaReportTests
{
    static ReciboDeCajaReportTests() => QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;

    /// <summary>Un PNG de 1×1 generado aquí: las pruebas no llevan el logotipo de ninguna cooperativa (el repositorio es público).</summary>
    private static readonly byte[] PngMinimo = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

    private static ReciboModel Recibo(FormatoDeRecibo formato, byte[]? logo) =>
        new(new EmpresaDelDocumentoDto("COOPERATIVA DE PRUEBA", "900123456-7"), formato, false, "000081", "ABC123", "Principal", "Punto 1", "CAJA1",
            "Cajero de prueba", new DateOnly(2026, 12, 9), new DateTime(2026, 12, 9, 15, 5, 31, DateTimeKind.Utc), "Persona de prueba", null, false, false,
            50000m, 50000m, 0m, null,
            [new LineaDelReciboModel(1, "SOAT", null, 50000m, null, null, false, null)],
            [new MedioDelReciboModel("EF", 50000m, null, [(1, 50000m)]) { Name = "Efectivo" }])
        {
            Logo = logo,
        };

    [Theory]
    [InlineData(FormatoDeRecibo.Thermal)]
    [InlineData(FormatoDeRecibo.Letter)]
    public void Con_logotipo_el_recibo_lo_lleva_y_sin_el_sale_como_siempre(FormatoDeRecibo formato)
    {
        var conLogo = DocumentosDeRecaudoReport.Recibo(Recibo(formato, PngMinimo));
        var sinLogo = DocumentosDeRecaudoReport.Recibo(Recibo(formato, null));

        Encoding.ASCII.GetString(conLogo, 0, 5).Should().Be("%PDF-");
        // La imagen como objeto del PDF: «/Image» a secas también está en el /ProcSet de toda página.
        Encoding.Latin1.GetString(conLogo).Should().Contain("/Subtype /Image");
        Encoding.Latin1.GetString(sinLogo).Should().NotContain("/Subtype /Image");
    }

    [Fact]
    public void La_tirilla_en_imagen_crece_con_el_logotipo_y_conserva_el_ancho()
    {
        var conLogo = DocumentosDeRecaudoReport.ReciboComoImagen(Recibo(FormatoDeRecibo.Thermal, PngMinimo));
        var sinLogo = DocumentosDeRecaudoReport.ReciboComoImagen(Recibo(FormatoDeRecibo.Thermal, null));

        var (anchoCon, altoCon) = Dimensiones(conLogo);
        var (anchoSin, altoSin) = Dimensiones(sinLogo);
        anchoCon.Should().Be(anchoSin);
        altoCon.Should().BeGreaterThan(altoSin);
    }

    /// <summary>El ancho y el alto de un PNG, de su cabecera IHDR.</summary>
    private static (int Ancho, int Alto) Dimensiones(byte[] png)
    {
        Encoding.ASCII.GetString(png, 1, 3).Should().Be("PNG");
        return (BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16, 4)), BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20, 4)));
    }
}
