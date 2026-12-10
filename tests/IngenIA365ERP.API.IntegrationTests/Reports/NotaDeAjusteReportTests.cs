using System.Text;
using FluentAssertions;
using IngenIA365ERP.API.Reports;
using IngenIA365ERP.Application.Accounting.Documents;
using IngenIA365ERP.Application.AjustesDeCartera;

namespace IngenIA365ERP.API.IntegrationTests.Reports;

/// <summary>
/// 2026-12-10 (pedido del dueño: imprimir la nota de ajuste), sin contenedores: la nota sale en carta vertical en cualquier estado, con las líneas por
/// persona en el orden de la nota y la marca de agua del estado si no está aplicada; aguanta muchas personas en varias páginas. Con <c>NOTA_AJUSTE_PDF_DIR</c>
/// deja los PDF en esa carpeta para mirarlos a mano.
/// </summary>
public class NotaDeAjusteReportTests
{
    static NotaDeAjusteReportTests() => QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;

    private static readonly EmpresaParaImpresion Empresa = new("COOPERATIVA DE PRUEBA", "900123456-7");

    private static AdjustmentNoteLineDto Linea(int ordinal, Guid persona, string documento, string nombre, string clase, string operacion, string lado, decimal valor,
        string? producto = null, string? cuenta = null, string? recibo = null) =>
        new(ordinal, persona, documento, nombre, clase, operacion, lado, valor, null, producto, null, null, null, null, null, null, cuenta,
            cuenta is null ? null : "CUENTAS POR PAGAR A ASOCIADOS", null, cuenta is null ? null : nombre, null, null, null, null, null,
            clase == "LedgerAccount" ? "Cruce de diciembre" : "Cuota de diciembre", null, recibo, null);

    /// <summary>Por persona: tres abonos (dos créditos y la cuota de aportes) contra una cuenta por pagar; cada persona cuadra.</summary>
    private static List<AdjustmentNoteLineDto> Lineas(int personas)
    {
        var lineas = new List<AdjustmentNoteLineDto>();
        var ordinal = 0;
        for (var i = 1; i <= personas; i++)
        {
            var persona = Guid.NewGuid();
            var documento = (1_000_000 + i).ToString(System.Globalization.CultureInfo.InvariantCulture);
            var nombre = $"ASOCIADO DE PRUEBA {i}";
            var recibo = $"NA-{i:000}";
            lineas.Add(Linea(++ordinal, persona, documento, nombre, "Loan", "Pay", "Credit", 13_557m, $"43-20261200{i:0000}", recibo: recibo));
            lineas.Add(Linea(++ordinal, persona, documento, nombre, "Loan", "Pay", "Credit", 73_425m, $"CR-{i:000000}", recibo: recibo));
            lineas.Add(Linea(++ordinal, persona, documento, nombre, "Account", "Pay", "Credit", 35_018m, $"{documento}-{i}", recibo: recibo));
            lineas.Add(Linea(++ordinal, persona, documento, nombre, "LedgerAccount", "Debit", "Debit", 122_000m, cuenta: "24109501"));
        }
        return lineas;
    }

    private static NotaDeAjusteParaImprimir Nota(string estado, int personas)
    {
        var lineas = Lineas(personas);
        var aplicada = estado is "Applied" or "Voided";
        var nota = new AdjustmentNoteDto(Guid.NewGuid(), "AJ-000002", estado, new DateOnly(2026, 12, 9), Guid.NewGuid(), "PRINCIPAL", Guid.NewGuid(), "CXCTER",
            "Cruce con cuentas por pagar", "Cruce de la administración de diciembre por asistencia a la reunión del consejo", null,
            lineas.Where(l => l.Side == "Credit").Sum(l => l.Amount), lineas.Count, "abc", null, null, null, "usuario", new DateTime(2026, 12, 10, 0, 28, 0, DateTimeKind.Utc),
            aplicada ? "aprobador" : null, aplicada ? "Totp" : null, aplicada ? new DateTime(2026, 12, 10, 15, 46, 0, DateTimeKind.Utc) : null, aplicada ? Guid.NewGuid() : null,
            aplicada ? "AJ-1" : null, estado == "Voided" ? "Se cruzó la persona equivocada" : null, estado == "Voided" ? new DateOnly(2026, 12, 10) : null,
            estado == "Voided" ? new DateTime(2026, 12, 10, 18, 0, 0, DateTimeKind.Utc) : null, null, lineas,
            new AccionesDeLaNotaDto(false, false, false, false, false, false, false));
        return new NotaDeAjusteParaImprimir(nota, Empresa, "Ana Pérez", aplicada ? "Luis Gómez" : null);
    }

    [Theory]
    [InlineData("Applied", 5)]
    [InlineData("Draft", 2)]
    [InlineData("PendingApproval", 1)]
    [InlineData("Voided", 3)]
    [InlineData("Applied", 60)]
    public void Sale_en_carta_vertical(string estado, int personas)
    {
        var pdf = NotaDeAjusteReport.Generate(Nota(estado, personas), new DateTimeOffset(2026, 12, 10, 11, 0, 0, TimeSpan.FromHours(-5)));

        Encoding.ASCII.GetString(pdf, 0, 5).Should().Be("%PDF-");
        Encoding.Latin1.GetString(pdf).Should().Contain("/MediaBox [0 0 612 792]");

        if (Environment.GetEnvironmentVariable("NOTA_AJUSTE_PDF_DIR") is { Length: > 0 } carpeta)
            File.WriteAllBytes(Path.Combine(carpeta, $"nota-de-ajuste-{estado}-{personas}.pdf"), pdf);
    }

    [Theory]
    [InlineData("Applied", null)]
    [InlineData("Draft", "BORRADOR")]
    [InlineData("PendingApproval", "POR APROBAR")]
    [InlineData("Voided", "ANULADA")]
    [InlineData("Discarded", "DESCARTADA")]
    public void Lleva_la_marca_de_agua_del_estado_si_no_esta_aplicada(string estado, string? marca) =>
        NotaDeAjusteReport.MarcaDeAgua(estado).Should().Be(marca);

    [Fact]
    public void Agrupa_por_persona_en_el_orden_de_la_nota()
    {
        var ana = Guid.NewGuid();
        var luis = Guid.NewGuid();
        var lineas = new List<AdjustmentNoteLineDto>
        {
            Linea(3, ana, "1", "ANA", "Loan", "Pay", "Credit", 10m, "CR-1"),
            Linea(1, luis, "2", "LUIS", "Loan", "Pay", "Credit", 20m, "CR-2"),
            Linea(2, ana, "1", "ANA", "LedgerAccount", "Debit", "Debit", 10m, cuenta: "24109501"),
            Linea(4, luis, "2", "LUIS", "LedgerAccount", "Debit", "Debit", 20m, cuenta: "24109501"),
        };

        var grupos = NotaDeAjusteReport.PorPersona(lineas);

        grupos.Should().HaveCount(2);
        grupos[0].Select(l => l.Ordinal).Should().Equal(1, 4);
        grupos[1].Select(l => l.Ordinal).Should().Equal(2, 3);
    }

    [Fact]
    public void El_producto_dice_el_numero_y_debajo_que_es()
    {
        var persona = Guid.NewGuid();
        NotaDeAjusteReport.Producto(Linea(1, persona, "1", "ANA", "Account", "Pay", "Credit", 1m, "94315486-793"))
            .Should().Be(("94315486-793", "Cuenta de aportes o ahorro"));
        NotaDeAjusteReport.Producto(Linea(2, persona, "1", "ANA", "LedgerAccount", "Debit", "Debit", 1m, cuenta: "24109501"))
            .Should().Be(("24109501", "CUENTAS POR PAGAR A ASOCIADOS"));
        NotaDeAjusteReport.Producto(Linea(3, persona, "1", "ANA", "CreditBalance", "Create", "Credit", 1m))
            .Should().Be(("Saldo a favor", (string?)null));
    }
}
