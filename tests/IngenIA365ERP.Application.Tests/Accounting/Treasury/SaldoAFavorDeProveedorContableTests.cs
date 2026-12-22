using FluentAssertions;
using IngenIA365ERP.Application.Accounting.RecaudoYTesoreria;
using IngenIA365ERP.Application.Accounting.Treasury;
using IngenIA365ERP.Application.Common.Integration.Contracts.Treasury;
using IngenIA365ERP.Domain.Entities.Accounting;
using IngenIA365ERP.Domain.Entities.Accounting.Integration;
using static IngenIA365ERP.Application.Tests.Accounting.Receipts.MatricesDePrueba;

namespace IngenIA365ERP.Application.Tests.Accounting.Treasury;

/// <summary>
/// Feature 039: el saldo a favor que paga otra factura mueve el cruce dentro de la misma cuenta por pagar: débito a la que se paga, crédito a la de la nota. Lo que
/// se le debe al proveedor no cambia. (nuevo)
/// </summary>
public class SaldoAFavorDeProveedorContableTests
{
    private static readonly Guid Sucursal = Guid.NewGuid();
    private static readonly Guid Proveedor = Guid.NewGuid();

    private static HechoContableDeModulo Hecho(string rolDeLaDeuda) => HechoContableDeModulo.De(Mensaje("TES", new
    {
        amount = 50_000m,
        lines = new object[]
        {
            new { role = rolDeLaDeuda, side = "Debit", amount = 50_000m, thirdPartyPersonPublicId = Proveedor, crossDocument = "FE-200", dimensions = new { } },
            new { role = RolesDeTesoreriaT2.CuentasPorPagarProveedores, side = "Credit", amount = 50_000m, thirdPartyPersonPublicId = Proveedor, crossDocument = "A-100", dimensions = new { } },
        },
    }, SaldoAFavorDeProveedorAplicadoV1.Type, sucursal: Sucursal, persona: Proveedor, numero: "NP-1"));

    [Theory]
    [InlineData(RolesDeTesoreriaT2.CuentasPorPagarProveedores)]
    [InlineData(RolesDeTesoreriaT2.CuentaPorPagarContable)]
    public void Mueve_el_cruce_sin_cambiar_el_total_que_se_debe(string rolDeLaDeuda)
    {
        var proveedores = Cuenta("220505", tercero: true, cruce: true);
        var matriz = Matriz(MatricesDeRecaudoYTesoreria.Tesoreria,
            [Regla<TreasuryPostingRule>(RolesDeTesoreriaT2.CuentasPorPagarProveedores, proveedores), Regla<TreasuryPostingRule>(ContabilidadParaTesoreria.RolCuentaPorPagarContable, proveedores)],
            [proveedores], []);

        var r = ConstructorDeComprobanteDeModulo.Construir(MatricesDeRecaudoYTesoreria.Tesoreria, [Hecho(rolDeLaDeuda)], new CatalogosDeModulo(matriz,
            new Dictionary<string, (string, string?)> { [SaldoAFavorDeProveedorAplicadoV1.Type] = ("TP", "FC") }, new Dictionary<Guid, int> { [Proveedor] = 9 },
            new Dictionary<Guid, int> { [Sucursal] = 1 }));

        r.EsValida.Should().BeTrue(string.Join("; ", r.Fallos.Select(f => f.Error.Message)));
        r.Request!.Lines.Select(l => (l.AccountCode, l.PersonId, l.CrossDocumentNumber, l.Debit, l.Credit)).Should().BeEquivalentTo(new[]
        {
            ("220505", (int?)9, (string?)"FE-200", 50_000m, 0m), ("220505", 9, "A-100", 0m, 50_000m),
        });
    }
}
