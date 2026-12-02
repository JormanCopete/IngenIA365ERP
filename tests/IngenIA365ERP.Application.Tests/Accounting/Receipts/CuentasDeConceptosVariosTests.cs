using FluentAssertions;
using IngenIA365ERP.Application.Accounting.Receipts;
using IngenIA365ERP.Application.Accounting.RecaudoYTesoreria;
using IngenIA365ERP.Application.Common.Integration.Contracts.Receipts;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Domain.Enums.Accounting;
using Microsoft.EntityFrameworkCore;
using IngenIA365ERP.Application.Tests.Common;
using IngenIA365ERP.Domain.Entities.Accounting.Integration;
using MediatR;
using NSubstitute;
using static IngenIA365ERP.Application.Tests.Accounting.Receipts.MatricesDePrueba;

namespace IngenIA365ERP.Application.Tests.Accounting.Receipts;

/// <summary>
/// 2026-11-16 (pedido del dueño): la cuenta a la que va cada concepto vario según la matriz de Recaudo, que la configuración de los conceptos muestra
/// (<c>IContabilidadParaRecaudo.CuentasDeConceptosVariosAsync</c>): la regla del rol <c>ConceptoVario</c> con el código del concepto gana a la general; sin la de su
/// código, la general; una regla de una sola oficina no casa sin la oficina; sin regla, el concepto no viene.
/// </summary>
public class CuentasDeConceptosVariosTests
{
    private readonly TestApplicationDbContext _db = TestDbContextFactory.Create();

    private ContabilidadParaRecaudo Contabilidad => new(Substitute.For<ISender>(), _db, new ResolutorDeLaMatriz(_db));

    [Fact]
    public async Task La_regla_del_concepto_gana_a_la_general_y_la_de_una_oficina_no_casa_sin_ella()
    {
        var soat = Cuenta("24459501");
        var general = Cuenta("42950501");
        var deOficina = Cuenta("42950502");
        _db.ChartOfAccounts.AddRange(soat, general, deOficina);
        _db.ReceiptsPostingRules.Add(Regla<ReceiptsPostingRule>(RolesDeRecaudo.ConceptoVario, soat, dimensiones: r => r.MiscConceptCode = "SOAT"));
        _db.ReceiptsPostingRules.Add(Regla<ReceiptsPostingRule>(RolesDeRecaudo.ConceptoVario, general));
        _db.ReceiptsPostingRules.Add(Regla<ReceiptsPostingRule>(RolesDeRecaudo.ConceptoVario, deOficina, dimensiones: r =>
        {
            r.MiscConceptCode = "CERT";
            r.BranchCode = "NORTE";
        }));
        await _db.SaveChangesAsync();

        var cuentas = await Contabilidad.CuentasDeConceptosVariosAsync(["SOAT", "CERT"], Hoy, default);

        cuentas["SOAT"].AccountCode.Should().Be("24459501");
        cuentas["SOAT"].AccountName.Should().Be("Cuenta 24459501");
        cuentas["CERT"].AccountCode.Should().Be("42950501", "la de la oficina NORTE no casa sin la oficina: se informa la general");
    }

    [Fact]
    public async Task Sin_regla_ni_resolutor_el_concepto_no_viene()
    {
        (await Contabilidad.CuentasDeConceptosVariosAsync(["SOAT"], Hoy, default)).Should().BeEmpty();
        (await new ContabilidadParaRecaudo(Substitute.For<ISender>()).CuentasDeConceptosVariosAsync(["SOAT"], Hoy, default)).Should().BeEmpty();
    }

    // ------------------------------------------------------------- 2026-12-01: la cuenta del concepto desde su configuración --

    private readonly ISender _sender = Substitute.For<ISender>();

    private ContabilidadParaRecaudo ConSender => new(_sender, _db, new ResolutorDeLaMatriz(_db));

    [Fact]
    public async Task Dice_si_la_regla_es_la_propia_del_concepto_y_lo_que_exige_la_cuenta()
    {
        var soat = Cuenta("24109503", tercero: true, cruce: true);
        var general = Cuenta("24109502", tercero: true);
        _db.ChartOfAccounts.AddRange(soat, general);
        _db.ReceiptsPostingRules.Add(Regla<ReceiptsPostingRule>(RolesDeRecaudo.ConceptoVario, soat, dimensiones: r => r.MiscConceptCode = "SOAT"));
        _db.ReceiptsPostingRules.Add(Regla<ReceiptsPostingRule>(RolesDeRecaudo.ConceptoVario, general));
        await _db.SaveChangesAsync();

        var cuentas = await Contabilidad.CuentasDeConceptosVariosAsync(["SOAT", "RENDIM"], Hoy, default);

        cuentas["SOAT"].Specific.Should().BeTrue();
        cuentas["SOAT"].RequiresCrossDocument.Should().BeTrue();
        cuentas["SOAT"].RequiresThirdParty.Should().BeTrue();
        cuentas["SOAT"].AccountPublicId.Should().Be(soat.PublicId);
        cuentas["RENDIM"].Specific.Should().BeFalse("lo captura la regla general");
    }

    [Fact]
    public async Task Una_cuenta_sin_Recaudo_no_sirve_y_dice_como_habilitarla()
    {
        var cuenta = Cuenta("24109504", AccountingModules.Accounting | AccountingModules.Treasury);
        _db.ChartOfAccounts.Add(cuenta);
        await _db.SaveChangesAsync();

        var r = await Contabilidad.CuentaParaConceptoAsync("SOLID", cuenta.PublicId, default);

        r.Error.Code.Should().Be(ContabilidadParaRecaudo.CodigoCuentaNoElegible);
        r.Error.Message.Should().Contain("no está habilitada para Recaudo");
        (await Contabilidad.FijarCuentaDeConceptoVarioAsync("SOLID", cuenta.PublicId, Hoy, default)).IsFailure.Should().BeTrue();
        await _sender.DidNotReceiveWithAnyArgs().Send(default(CreateModulePostingRuleCommand)!, default);
    }

    [Fact]
    public async Task Sin_regla_propia_crea_la_del_concepto_por_el_comando_de_la_matriz()
    {
        var cuenta = Cuenta("24109504");
        _db.ChartOfAccounts.Add(cuenta);
        await _db.SaveChangesAsync();
        _sender.Send(Arg.Any<CreateModulePostingRuleCommand>(), Arg.Any<CancellationToken>()).Returns(Result.Failure<ReglaDeModuloDto>(new Error("x", "y")));

        await ConSender.FijarCuentaDeConceptoVarioAsync("SOLID", cuenta.PublicId, Hoy, default);

        await _sender.Received(1).Send(Arg.Is<CreateModulePostingRuleCommand>(c => c.Module == "REC" && c.Role == RolesDeRecaudo.ConceptoVario
            && c.Dimensions!.MiscConceptCode == "SOLID" && c.AccountPublicId == cuenta.PublicId && c.ValidFrom == Hoy && c.FactType == null), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Si_ya_va_a_esa_cuenta_no_hace_nada_y_la_del_mismo_dia_sin_movimientos_se_corrige_en_su_sitio()
    {
        var antes = Cuenta("24109503");
        var ahora = Cuenta("24109504");
        _db.ChartOfAccounts.AddRange(antes, ahora);
        var regla = Regla<ReceiptsPostingRule>(RolesDeRecaudo.ConceptoVario, antes, desde: Hoy, dimensiones: r => r.MiscConceptCode = "SOLID");
        _db.ReceiptsPostingRules.Add(regla);
        await _db.SaveChangesAsync();

        (await ConSender.FijarCuentaDeConceptoVarioAsync("SOLID", antes.PublicId, Hoy, default)).IsSuccess.Should().BeTrue();
        (await ConSender.FijarCuentaDeConceptoVarioAsync("SOLID", ahora.PublicId, Hoy, default)).IsSuccess.Should().BeTrue();

        (await _db.ReceiptsPostingRules.AsNoTracking().SingleAsync()).AccountId.Should().Be(ahora.Id, "corregida en su sitio, sin versión de un día");
        await _sender.DidNotReceiveWithAnyArgs().Send(default(CreateModulePostingRuleCommand)!, default);
    }
}
