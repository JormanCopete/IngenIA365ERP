using FluentAssertions;
using IngenIA365ERP.Application.Lending.Disbursements;
using IngenIA365ERP.Application.Tests.Common;
using IngenIA365ERP.Domain.Entities.Core;
using IngenIA365ERP.Domain.Enums.Lending;
using Xunit;

namespace IngenIA365ERP.Application.Tests.Lending.Disbursements;

/// <summary>
/// 2026-12-04 (producción): la cuenta del beneficiario de un giro sale de <see cref="BeneficiarioDelGiro"/>, la misma para el desembolso y el giro nuevo. El giro
/// nuevo tenía su propia copia y un pago a tercero girado de nuevo llegaba a Tesorería sin la cuenta escrita.
/// </summary>
public class BeneficiarioDelGiroTests
{
    private readonly TestApplicationDbContext _db = TestDbContextFactory.Create();
    private readonly Person _deudor = new() { PublicId = Guid.NewGuid(), FirstName = "Ana", LastName = "Ruiz", TaxId = "900", IdType = "CC" };
    private readonly Person _tercero = new() { PublicId = Guid.NewGuid(), BusinessName = "Aseguradora", FirstName = "Aseguradora", TaxId = "900000001", IdType = "NI" };
    private readonly Bank _banco = new() { PublicId = Guid.NewGuid(), Name = "Banco de prueba", TransferCode = "1007", CreatedBy = "test" };

    private async Task SembrarAsync()
    {
        _db.People.AddRange(_deudor, _tercero);
        _db.Banks.Add(_banco);
        await _db.SaveChangesAsync();
    }

    [Fact]
    public async Task Un_pago_a_tercero_conserva_la_cuenta_escrita()
    {
        await SembrarAsync();

        var r = await BeneficiarioDelGiro.ResolverAsync(_db, DisbursementForm.ThirdPartyPayment,
            new BeneficiaryInput(_tercero.PublicId, _banco.PublicId, BeneficiaryInput.Corriente, " 00099988877 "), _deudor, default);

        r.IsSuccess.Should().BeTrue();
        r.Value.PersonPublicId.Should().Be(_tercero.PublicId);
        r.Value.BankTransferCode.Should().Be("1007");
        r.Value.AccountType.Should().Be((byte)2);
        r.Value.AccountNumber.Should().Be("00099988877");
    }

    [Fact]
    public async Task Una_transferencia_sin_cuenta_no_sale_y_un_cheque_no_lleva_cuenta()
    {
        await SembrarAsync();

        var sinCuenta = await BeneficiarioDelGiro.ResolverAsync(_db, DisbursementForm.Transfer, new BeneficiaryInput(_tercero.PublicId), _deudor, default);
        sinCuenta.IsFailure.Should().BeTrue();
        sinCuenta.Error.Code.Should().Be(ErroresDeDesembolso.CodigoSinCuentaDelBeneficiario);

        var cheque = await BeneficiarioDelGiro.ResolverAsync(_db, DisbursementForm.Check,
            new BeneficiaryInput(_tercero.PublicId, _banco.PublicId, BeneficiaryInput.Ahorros, "123"), _deudor, default);
        cheque.IsSuccess.Should().BeTrue();
        cheque.Value.AccountNumber.Should().BeNull();
        cheque.Value.BankId.Should().BeNull();
    }

    [Fact]
    public async Task Sin_beneficiario_es_el_deudor()
    {
        await SembrarAsync();

        var r = await BeneficiarioDelGiro.ResolverAsync(_db, DisbursementForm.Check, null, _deudor, default);

        r.IsSuccess.Should().BeTrue();
        r.Value.PersonPublicId.Should().Be(_deudor.PublicId);
    }
}
