using FluentAssertions;
using IngenIA365ERP.Application.Accounting.Treasury;
using IngenIA365ERP.Application.Common.Integration.Contracts.Receipts;
using IngenIA365ERP.Application.Tests.Common;
using IngenIA365ERP.Domain.Entities.Accounting.Integration;
using static IngenIA365ERP.Application.Tests.Accounting.Receipts.MatricesDePrueba;

namespace IngenIA365ERP.Application.Tests.Accounting.Receipts;

/// <summary>
/// 2026-12-01 (pedido del dueño: SOAT en 24109503 y SOLIDARIA en 24109504): Tesorería paga como cuenta por pagar contable —«Liquidar» de Recaudo para terceros— las
/// cuentas de su rol <c>CuentaPorPagarContable</c> y las de pasivo a las que la matriz de Recaudo lleva un concepto vario, sin repetirlas en su matriz. Una cuenta de
/// ingreso de un concepto no es una cuenta por pagar.
/// </summary>
public class CuentasPorPagarDeConceptosTests
{
    private readonly TestApplicationDbContext _db = TestDbContextFactory.Create();

    [Fact]
    public async Task Suma_las_de_pasivo_de_los_conceptos_varios_a_las_del_rol_de_Tesoreria()
    {
        var acreedores = Cuenta("24109502");
        var soat = Cuenta("24109503");
        var ingreso = Cuenta("42950501");
        _db.ChartOfAccounts.AddRange(acreedores, soat, ingreso);
        _db.TreasuryPostingRules.Add(Regla<TreasuryPostingRule>(CuentasPorPagarContablesRol, acreedores));
        _db.ReceiptsPostingRules.Add(Regla<ReceiptsPostingRule>(RolesDeRecaudo.ConceptoVario, soat, dimensiones: r => r.MiscConceptCode = "SOAT"));
        _db.ReceiptsPostingRules.Add(Regla<ReceiptsPostingRule>(RolesDeRecaudo.ConceptoVario, ingreso, dimensiones: r => r.MiscConceptCode = "RENDIM"));
        _db.ReceiptsPostingRules.Add(Regla<ReceiptsPostingRule>(RolesDeRecaudo.ConceptoVario, acreedores));
        await _db.SaveChangesAsync();

        var ids = await CuentasPorPagarContables.IdsAsync(_db, default);

        ids.Should().BeEquivalentTo([acreedores.Id, soat.Id]);
    }

    private const string CuentasPorPagarContablesRol = ContabilidadParaTesoreria.RolCuentaPorPagarContable;
}
