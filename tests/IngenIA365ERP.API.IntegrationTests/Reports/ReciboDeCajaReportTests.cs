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

    /// <summary>
    /// 2026-12-20 (pedido del dueño): las observaciones (hasta 500 caracteres) van al final del recibo, antes de «Conserve este recibo», en letra chica; una
    /// palabra larga sin espacios no se sale del ancho. El renglón lleva el nombre del producto, que puede ser largo (150).
    /// </summary>
    private static ReciboModel ConObservaciones(FormatoDeRecibo formato, string? notas, string descripcion = "Libre inversión") =>
        Recibo(formato, null) with
        {
            Notes = notas,
            Lines = [new LineaDelReciboModel(1, descripcion, "CR-000123", 50000m, null, null, false, null) { ProductName = descripcion }],
        };

    [Theory]
    [InlineData(FormatoDeRecibo.Thermal)]
    [InlineData(FormatoDeRecibo.Letter)]
    public void Las_observaciones_de_500_caracteres_y_un_nombre_largo_caben_en_el_recibo(FormatoDeRecibo formato)
    {
        var notas = string.Concat(Enumerable.Repeat("Observación de prueba ", 30))[..499] + "x";
        var largo = string.Concat(Enumerable.Repeat("Línea de crédito con nombre muy largo ", 5))[..150];

        var pdf = DocumentosDeRecaudoReport.Recibo(ConObservaciones(formato, notas, largo));
        var sinEspacios = DocumentosDeRecaudoReport.Recibo(ConObservaciones(formato, new string('W', 500)));

        Encoding.ASCII.GetString(pdf, 0, 5).Should().Be("%PDF-");
        Encoding.ASCII.GetString(sinEspacios, 0, 5).Should().Be("%PDF-");
    }

    [Fact]
    public void La_tirilla_con_observaciones_crece_y_conserva_el_ancho()
    {
        var con = DocumentosDeRecaudoReport.ReciboComoImagen(ConObservaciones(FormatoDeRecibo.Thermal, new string('o', 250) + " " + new string('b', 249)));
        var sin = DocumentosDeRecaudoReport.ReciboComoImagen(ConObservaciones(FormatoDeRecibo.Thermal, null));
        var nombreLargo = DocumentosDeRecaudoReport.ReciboComoImagen(ConObservaciones(FormatoDeRecibo.Thermal, null,
            string.Concat(Enumerable.Repeat("Línea de crédito con nombre muy largo ", 5))[..150]));

        var (anchoCon, altoCon) = Dimensiones(con);
        var (anchoSin, altoSin) = Dimensiones(sin);
        anchoCon.Should().Be(anchoSin);
        altoCon.Should().BeGreaterThan(altoSin, "las observaciones se imprimen");
        var (anchoLargo, altoLargo) = Dimensiones(nombreLargo);
        anchoLargo.Should().Be(anchoSin);
        altoLargo.Should().BeGreaterThan(altoSin, "el nombre largo parte en renglones, no se corta");
    }

    /// <summary>El ancho y el alto de un PNG, de su cabecera IHDR.</summary>
    private static (int Ancho, int Alto) Dimensiones(byte[] png)
    {
        Encoding.ASCII.GetString(png, 1, 3).Should().Be("PNG");
        return (BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16, 4)), BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20, 4)));
    }
}
