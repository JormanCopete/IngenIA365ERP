using FluentAssertions;
using IngenIA365ERP.Application.Common.Parameters;
using IngenIA365ERP.Application.Receipts.Common;
using IngenIA365ERP.Application.Receipts.Setup;
using IngenIA365ERP.Domain.Common.Parametros;
using IngenIA365ERP.Domain.Entities.Receipts.Vaults;
using IngenIA365ERP.Domain.Enums.Parameters;
using IngenIA365ERP.Domain.Enums.Receipts;
using Xunit;
using P = IngenIA365ERP.Domain.Receipts.Parameters.ParametrosDeRecaudoYTesoreria;

namespace IngenIA365ERP.Application.Tests.Receipts.Setup;

/// <summary>
/// 2026-12-04 (pedido del dueño, fase 2 de las cajas): <c>Caja.PuntoDeVentaEnRecaudo</c> en «Concentrar» no se pone sin una oficina con caja principal
/// activa («Ver» y «No» no exigen nada), y <c>Caja.CierreDelDiaUnico</c> en «Sí» no se pone sin el punto de venta en «Concentrar» desde esa fecha
/// (apagarlo no exige nada). (nuevo)
/// </summary>
public class PuntoDeVentaEnRecaudoRequisitosTests
{
    private readonly EscenarioDeRecaudo _e = new();

    private ReglasDeParametrosDeRecaudo Reglas() => new(ReglasDeParametrosDeRecaudo.InicioPorDefecto, _e.Db, null, _e.Parametros);

    private static AltaDeParametro Alta(string clave, string valor) =>
        new(CatalogoDeParametros.Buscar(P.ModuloRecaudo, clave)!, ParameterScopeKind.None, null, null, valor, EscenarioDeRecaudo.Hoy, false);

    private void CajaPrincipal(ReceiptsCatalogStatus estado = ReceiptsCatalogStatus.Active)
    {
        var caja = _e.Caja(_e.Punto("P1"), "C1");
        caja.IsMainCashBox = true;
        _e.Db.Vaults.Add(new Vault { BranchId = _e.OficinaA.Id, Mode = VaultMode.MainCashBox, MainCashBoxId = caja.Id, Status = estado });
        _e.Db.SaveChanges();
    }

    [Fact]
    public async Task Concentrar_sin_una_oficina_con_caja_principal_activa_no_se_pone()
    {
        var sinNinguna = await Reglas().EvaluarAsync(Alta(P.CajaPuntoDeVentaEnRecaudo, P.PuntoDeVentaEnRecaudoConcentrar), default);
        CajaPrincipal(ReceiptsCatalogStatus.Inactive);
        var inactiva = await Reglas().EvaluarAsync(Alta(P.CajaPuntoDeVentaEnRecaudo, P.PuntoDeVentaEnRecaudoConcentrar), default);

        sinNinguna.Error.Code.Should().Be(ErroresDeRecaudo.CodigoPuntoDeVentaEnRecaudoSinRequisitos);
        sinNinguna.Error.Message.Should().Contain("caja principal");
        inactiva.Error.Code.Should().Be(ErroresDeRecaudo.CodigoPuntoDeVentaEnRecaudoSinRequisitos);
    }

    [Fact]
    public async Task Concentrar_con_caja_principal_se_pone_y_ver_o_no_no_exigen_nada()
    {
        (await Reglas().EvaluarAsync(Alta(P.CajaPuntoDeVentaEnRecaudo, P.PuntoDeVentaEnRecaudoVer), default)).IsSuccess.Should().BeTrue();
        (await Reglas().EvaluarAsync(Alta(P.CajaPuntoDeVentaEnRecaudo, P.PuntoDeVentaEnRecaudoNo), default)).IsSuccess.Should().BeTrue();

        CajaPrincipal();

        (await Reglas().EvaluarAsync(Alta(P.CajaPuntoDeVentaEnRecaudo, P.PuntoDeVentaEnRecaudoConcentrar), default)).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task El_cierre_del_dia_unico_exige_concentrar_y_apagarlo_no_exige_nada()
    {
        var sinConcentrar = await Reglas().EvaluarAsync(Alta(P.CajaCierreDelDiaUnico, "true"), default);
        var apagado = await Reglas().EvaluarAsync(Alta(P.CajaCierreDelDiaUnico, "false"), default);
        _e.Parametro(P.CajaPuntoDeVentaEnRecaudo, P.PuntoDeVentaEnRecaudoVer);
        var conVer = await Reglas().EvaluarAsync(Alta(P.CajaCierreDelDiaUnico, "true"), default);

        sinConcentrar.Error.Code.Should().Be(ErroresDeRecaudo.CodigoPuntoDeVentaEnRecaudoSinRequisitos);
        sinConcentrar.Error.Message.Should().Contain("Concentrar");
        apagado.IsSuccess.Should().BeTrue();
        conVer.IsFailure.Should().BeTrue("«Ver» no lleva el efectivo del punto de venta a la caja principal");
    }

    [Fact]
    public async Task El_cierre_del_dia_unico_se_pone_con_el_punto_de_venta_concentrando()
    {
        CajaPrincipal();
        _e.Parametro(P.CajaPuntoDeVentaEnRecaudo, P.PuntoDeVentaEnRecaudoConcentrar);

        (await Reglas().EvaluarAsync(Alta(P.CajaCierreDelDiaUnico, "true"), default)).IsSuccess.Should().BeTrue();
    }
}
