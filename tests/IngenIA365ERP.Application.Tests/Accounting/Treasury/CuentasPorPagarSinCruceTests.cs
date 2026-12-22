using FluentAssertions;
using IngenIA365ERP.Application.Accounting.Treasury;
using IngenIA365ERP.Application.Common.Integration.Accounting;
using IngenIA365ERP.Application.Tests.Accounting.Common;
using IngenIA365ERP.Domain.Entities.Accounting;
using IngenIA365ERP.Domain.Entities.Accounting.Integration;
using IngenIA365ERP.Domain.Entities.Accounting.Transactions;
using IngenIA365ERP.Domain.Enums.Accounting;
using NSubstitute;

namespace IngenIA365ERP.Application.Tests.Accounting.Treasury;

/// <summary>
/// Feature 030: una cuenta por pagar causada a mano en Contabilidad sin documento cruce también la puede pagar Tesorería: su clave es el comprobante («CG#7»), el
/// pago lleva esa clave como cruce y la resta; un comprobante reversado no aparece y lo que llega de otro módulo sin cruce tampoco.
/// </summary>
public class CuentasPorPagarSinCruceTests
{
    private readonly ContabilidadTestData _d = new();
    private readonly ChartOfAccount _acreedores;
    private readonly VoucherType _cg;

    public CuentasPorPagarSinCruceTests()
    {
        _acreedores = _d.Cuenta("24109502", AccountNature.Credit, tercero: true);
        _d.Db.SaveChanges();
        _d.Db.TreasuryPostingRules.Add(Receipts.MatricesDePrueba.Regla<TreasuryPostingRule>(ContabilidadParaTesoreria.RolCuentaPorPagarContable, _acreedores));
        _cg = _d.Db.VoucherTypes.Single(v => v.Code == "CG");
        _d.Db.SaveChanges();
    }

    private AccountingDocument Documento(long numero, decimal credito, decimal debito = 0m, string? cruce = null, string modulo = AccountingDocument.ModuloContabilidad)
    {
        var d = new AccountingDocument
        {
            VoucherTypeId = _cg.Id, Number = numero, Date = ContabilidadTestData.Marzo15, Status = DocumentStatus.Posted, OriginModule = modulo,
            Description = "prueba", RegisteredBy = "test", CreatedBy = "test",
            Lines =
            [
                new JournalEntry
                {
                    LineNumber = 1, AccountId = _acreedores.Id, BranchId = _d.Principal.Id, PersonId = _d.Tercero.Id, CrossDocumentNumber = cruce, Debit = debito,
                    Credit = credito, Date = ContabilidadTestData.Marzo15, IsPosted = true, CreatedBy = "test",
                },
            ],
        };
        _d.Db.AccountingDocuments.Add(d);
        _d.Db.SaveChanges();
        return d;
    }

    private Task<IReadOnlyList<CuentaPorPagarDto>> ListarAsync() =>
        new ContabilidadParaTesoreria(_d.Db, _d.Clock, Substitute.For<MediatR.ISender>()).CuentasPorPagarAsync(new FiltroDeCuentasPorPagar(null, null), default);

    [Fact]
    public async Task La_causada_a_mano_sin_cruce_se_lista_con_su_comprobante_y_el_pago_la_resta()
    {
        Documento(7, 300_000m);
        Documento(8, 100_000m, modulo: "RCD");
        Documento(90, 0m, debito: 120_000m, cruce: ClaveDeCuentaPorPagar.DelComprobante("CG", 7), modulo: "TES");

        var lista = await ListarAsync();

        lista.Should().ContainSingle();
        lista[0].Number.Should().Be("CG#7");
        lista[0].Pending.Should().Be(180_000m);
    }

    [Fact]
    public async Task Un_comprobante_reversado_no_es_cuenta_por_pagar()
    {
        var original = Documento(7, 300_000m);
        var reverso = Documento(9, 0m, debito: 300_000m);
        original.ReversedByDocumentId = reverso.Id;
        reverso.ReversesDocumentId = original.Id;
        _d.Db.SaveChanges();

        (await ListarAsync()).Should().BeEmpty();
    }

    /// <summary>Feature 039: lo que se debe por un cruce, sin contar la nota crédito que se está estudiando aunque ya esté en los libros.</summary>
    [Fact]
    public async Task Lo_pendiente_de_un_cruce_no_cuenta_los_comprobantes_del_origen_excluido()
    {
        var nota = Guid.NewGuid();
        Documento(1, 200_000m, cruce: "FA-10");
        Documento(2, 50_000m, cruce: "FA-11");
        var comprobante = Documento(3, 0m, debito: 80_000m, cruce: "FA-10", modulo: "INV");
        _d.Db.InventoryPostings.Add(new InventoryPosting { SourcePublicId = nota, AccountingDocumentId = comprobante.Id, MessageType = "x", CreatedBy = "test" });
        _d.Db.SaveChanges();
        var puerto = new ContabilidadParaTesoreria(_d.Db, _d.Clock, Substitute.For<MediatR.ISender>());

        (await puerto.PendienteDelCruceAsync(_d.Tercero.PublicId, "FA-10", [], default)).Should().Be(120_000m);
        (await puerto.PendienteDelCruceAsync(_d.Tercero.PublicId, "FA-10", [nota], default)).Should().Be(200_000m);
        (await puerto.PendienteDelCruceAsync(Guid.NewGuid(), "FA-10", [], default)).Should().Be(0m, "otro tercero no debe esa factura");
    }

    [Theory]
    [InlineData("CG#7", true, "CG", 7)]
    [InlineData("FV-12", false, "", 0)]
    [InlineData("#7", false, "", 0)]
    public void La_clave_se_lee_de_vuelta(string clave, bool esClave, string tipo, long numero)
    {
        ClaveDeCuentaPorPagar.TryLeer(clave, out var t, out var n).Should().Be(esClave);
        if (esClave) (t, n).Should().Be((tipo, numero));
    }
}
