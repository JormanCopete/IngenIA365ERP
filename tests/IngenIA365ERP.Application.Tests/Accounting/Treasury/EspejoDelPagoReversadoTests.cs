using FluentAssertions;
using IngenIA365ERP.Application.Accounting.RecaudoYTesoreria;
using IngenIA365ERP.Application.Accounting.Treasury;
using IngenIA365ERP.Application.Common.Integration.Contracts.Treasury;
using IngenIA365ERP.Domain.Entities.Accounting;
using IngenIA365ERP.Domain.Entities.Accounting.Integration;
using static IngenIA365ERP.Application.Tests.Accounting.Receipts.MatricesDePrueba;

namespace IngenIA365ERP.Application.Tests.Accounting.Treasury;

/// <summary>
/// Feature 034, D-04 (2026-12-04, pedido del dueño): el espejo de un pago reversado (<c>PagoGiradoReversado</c>, PGR) resuelve cada línea con las reglas del hecho
/// que deshace (<c>originalFactType</c>), así cae en las mismas cuentas que el pago sin reglas nuevas: débito al banco, crédito a la cuenta por pagar donde estaba la
/// deuda. Sin el tipo de comprobante del PGR, no se contabiliza. (nuevo)
/// </summary>
public class EspejoDelPagoReversadoTests
{
    private static readonly Guid Sucursal = Guid.NewGuid();
    private static readonly Guid Tercero = Guid.NewGuid();
    private static readonly Guid Propia = Guid.NewGuid();

    private static (MatrizVigente Matriz, ChartOfAccount Costos, ChartOfAccount Salarios) Escenario()
    {
        var costos = Cuenta("233595", tercero: true, cruce: true);
        var salarios = Cuenta("250505", tercero: true, cruce: true);
        var banco = Cuenta("111005");
        var matriz = Matriz(MatricesDeRecaudoYTesoreria.Tesoreria,
            [Regla<TreasuryPostingRule>(ContabilidadParaTesoreria.RolCuentaPorPagarContable, costos)],
            [costos, salarios, banco],
            [new OwnBankAccountLink { OwnBankAccountPublicId = Propia, ChartOfAccountId = banco.Id, ValidFrom = Hoy.AddYears(-1) }]);
        return (matriz, costos, salarios);
    }

    private static readonly Dictionary<string, (string, string?)> Mapeos = new()
    {
        [PagoDeCuentaPorPagarGiradoV1.Type] = ("TP", "OT"),
        [PagoGiradoReversadoV1.Type] = ("TP", "OT"),
    };

    private static HechoContableDeModulo Espejo() => HechoContableDeModulo.De(Mensaje("TES", new
    {
        paymentOrderPublicId = Guid.NewGuid(), orderNumber = "OP-1", beneficiaryPersonPublicId = Tercero, amount = 500_000m, reason = "Se confirmó la orden equivocada",
        lines = new object[]
        {
            new { role = ContabilidadParaTesoreria.RolCuentaPorPagarContable, side = "Credit", amount = 500_000m, thirdPartyPersonPublicId = Tercero, crossDocument = "CXP-77",
                dimensions = new { orderOrigin = "AccountingPayable", orderKind = "AccountingPayable", ownBankAccountPublicId = Propia },
                originalFactType = PagoDeCuentaPorPagarGiradoV1.Type },
            new { role = RolesDeTesoreria.Banco, side = "Debit", amount = 500_000m, crossDocument = "OP-1", dimensions = new { ownBankAccountPublicId = Propia },
                originalFactType = PagoDeCuentaPorPagarGiradoV1.Type },
        },
    }, PagoGiradoReversadoV1.Type, sucursal: Sucursal, persona: Tercero, numero: "OP-1"));

    [Fact]
    public void Lee_el_tipo_original_de_cada_linea() =>
        Espejo().Lineas.Should().OnlyContain(l => l.TipoDelOriginal == PagoDeCuentaPorPagarGiradoV1.Type);

    [Fact]
    public void Debita_el_banco_y_acredita_la_cuenta_por_pagar_con_las_reglas_del_pago()
    {
        var (m, _, _) = Escenario();

        var r = ConstructorDeComprobanteDeModulo.Construir(MatricesDeRecaudoYTesoreria.Tesoreria, [Espejo()],
            new CatalogosDeModulo(m, Mapeos, new Dictionary<Guid, int> { [Tercero] = 9 }, new Dictionary<Guid, int> { [Sucursal] = 1 }));

        r.EsValida.Should().BeTrue(string.Join("; ", r.Fallos.Select(f => f.Error.Message)));
        r.Request!.Lines.Single(l => l.Debit > 0m).AccountCode.Should().Be("111005");
        var credito = r.Request.Lines.Single(l => l.Credit > 0m);
        credito.AccountCode.Should().Be("233595");
        credito.PersonId.Should().Be(9);
        credito.CrossDocumentNumber.Should().Be("CXP-77");
    }

    [Fact]
    public void Devuelve_la_deuda_a_la_cuenta_donde_estaba()
    {
        var (m, _, salarios) = Escenario();

        var r = ConstructorDeComprobanteDeModulo.Construir(MatricesDeRecaudoYTesoreria.Tesoreria, [Espejo()],
            new CatalogosDeModulo(m, Mapeos, new Dictionary<Guid, int> { [Tercero] = 9 }, new Dictionary<Guid, int> { [Sucursal] = 1 },
                new Dictionary<(Guid, string), ChartOfAccount> { [(Tercero, "CXP-77")] = salarios }));

        r.EsValida.Should().BeTrue(string.Join("; ", r.Fallos.Select(f => f.Error.Message)));
        r.Request!.Lines.Single(l => l.Credit > 0m).AccountCode.Should().Be("250505");
    }

    [Fact]
    public void Sin_el_tipo_de_comprobante_del_espejo_no_se_contabiliza()
    {
        var (m, _, _) = Escenario();

        var r = ConstructorDeComprobanteDeModulo.Construir(MatricesDeRecaudoYTesoreria.Tesoreria, [Espejo()],
            new CatalogosDeModulo(m, new Dictionary<string, (string, string?)> { [PagoDeCuentaPorPagarGiradoV1.Type] = ("TP", "OT") },
                new Dictionary<Guid, int> { [Tercero] = 9 }, new Dictionary<Guid, int> { [Sucursal] = 1 }));

        r.EsValida.Should().BeFalse();
    }

    [Fact]
    public void El_catalogo_lo_sugiere_en_TP() =>
        MatricesDeRecaudoYTesoreria.Tesoreria.Hecho(PagoGiradoReversadoV1.Type)!.ComprobanteSugerido.Should().Be("TP");
}
