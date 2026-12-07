using System.Text.Json;
using FluentAssertions;
using IngenIA365ERP.Application.Common.Integration.Accounting;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Payroll.Services;
using IngenIA365ERP.Application.Receipts.CashDesk;
using IngenIA365ERP.Application.Receipts.Common;
using IngenIA365ERP.Application.Receipts.Setup;
using IngenIA365ERP.Domain.Entities.Core;
using IngenIA365ERP.Domain.Entities.Receipts.Configuration;
using IngenIA365ERP.Domain.Enums.Receipts;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Xunit;

namespace IngenIA365ERP.Application.Tests.Receipts.CashDesk;

/// <summary>
/// 2026-12-01 (pedido del dueño: SOAT con varias aseguradoras en 24109503, SOLIDARIA con un tercero fijo en 24109504, y los varios «dinámicos, seguros y
/// flexibles»):
/// <list type="bullet">
/// <item>«el que elija el cajero» con lista de terceros permitidos sólo admite uno de la lista, y con ella el concepto puede ser recaudo para terceros;</item>
/// <item>el documento cruce «por período» lo pone el servidor con la fecha valor si el ítem no trae otro;</item>
/// <item>lo que exige la cuenta del concepto (documento cruce) se pide en la caja, no en la bandeja;</item>
/// <item>la cuenta se fija desde el concepto sólo con el permiso de la matriz, si sirve para Recaudo y si el concepto cumple lo que la cuenta exige.</item>
/// </list>
/// </summary>
public sealed class ConceptosVariosConCuentaYTercerosTests
{
    private readonly CajaConContratos _k = new();
    private readonly Person _andina;
    private readonly Person _bolivar;
    private readonly Person _otro;
    private readonly MiscConcept _soat;
    private readonly IContabilidadParaRecaudo _contabilidad = Substitute.For<IContabilidadParaRecaudo>();
    private readonly IPermissionChecker _permisos = Substitute.For<IPermissionChecker>();

    public ConceptosVariosConCuentaYTercerosTests()
    {
        _andina = new Person { BusinessName = "Aseguradora Andina S.A.", TaxId = "900100200" };
        _bolivar = new Person { BusinessName = "Seguros Bolívar S.A.", TaxId = "860002503" };
        _otro = new Person { FirstName = "Olga", LastName = "Otra", TaxId = "4001" };
        _k.C.E.Db.People.AddRange(_andina, _bolivar, _otro);
        _k.C.E.Db.SaveChanges();
        _soat = new MiscConcept
        {
            Code = "SOAT", Name = "SOAT", Direction = MiscConceptDirection.Income, ThirdPartyMode = MiscConceptThirdPartyMode.ChosenByCashier,
            CrossDocumentMode = MiscConceptCrossDocumentMode.ByPeriod, RequiresCrossDocument = true, CollectedForThirdParty = true,
        };
        _k.C.E.Db.MiscConcepts.Add(_soat);
        _k.C.E.Db.SaveChanges();
        _k.C.E.Db.MiscConceptThirdParties.AddRange(
            new MiscConceptThirdParty { MiscConceptId = _soat.Id, PersonId = _andina.Id, IsDefault = true },
            new MiscConceptThirdParty { MiscConceptId = _soat.Id, PersonId = _bolivar.Id });
        _k.C.E.Db.SaveChanges();
        _contabilidad.CuentasDeConceptosVariosAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<string, CuentaDeConceptoVarioDto>());
        _permisos.HasPermissionAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(true);
    }

    private UpdateCashOperationItemsCommandHandler Items() => new(_k.C.E.Db, _k.C.E.Alcance, _k.Obligaciones, _k.Cuentas, contabilidad: _contabilidad);

    private async Task<Guid> OperacionAsync()
    {
        await _k.AbrirAsync();
        return (await _k.Crear().Handle(new CreateCashOperationCommand(_k.Sesion.PublicId, _k.Asociado.PublicId), default)).Value.PublicId;
    }

    private static ItemPedidoDto Concepto(MiscConcept c, decimal valor, Guid? tercero = null, string? cruce = null) =>
        new(ApplicationTarget.MiscConcept, valor, BeneficiaryPersonPublicId: tercero, MiscConceptPublicId: c.PublicId, CrossDocument: cruce);

    private static string Codigos(Result<CashOperationDto> r) => JsonSerializer.Serialize(((ErrorConDatos)r.Error).Data);

    // -------------------------------------------------------------------------------------------------------- caja --

    [Fact]
    public async Task Con_lista_de_terceros_el_cajero_solo_elige_uno_de_ellos()
    {
        var op = await OperacionAsync();

        var fuera = await Items().Handle(new UpdateCashOperationItemsCommand(op, [Concepto(_soat, 450_000m, _otro.PublicId)]), default);
        fuera.Error.Code.Should().Be(ErroresDeRecaudo.CodigoItemRechazado);
        Codigos(fuera).Should().Contain(TercerosDeConceptos.CodigoTerceroNoPermitido);

        var dentro = await Items().Handle(new UpdateCashOperationItemsCommand(op, [Concepto(_soat, 450_000m, _bolivar.PublicId)]), default);
        dentro.IsSuccess.Should().BeTrue(dentro.IsFailure ? dentro.Error.Message : null);
        dentro.Value.Items.Single().BeneficiaryPersonPublicId.Should().Be(_bolivar.PublicId);
    }

    [Fact]
    public async Task Por_periodo_el_servidor_pone_el_documento_cruce_de_la_fecha_valor()
    {
        var op = await OperacionAsync();

        var r = await Items().Handle(new UpdateCashOperationItemsCommand(op, [Concepto(_soat, 450_000m, _andina.PublicId)]), default);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Message : null);
        r.Value.Items.Single().CrossDocument.Should().Be($"SOAT-{EscenarioDeRecaudo.Hoy:yyyyMM}");
        var otro = await Items().Handle(new UpdateCashOperationItemsCommand(op, [Concepto(_soat, 450_000m, _andina.PublicId, "SOAT-202611")]), default);
        otro.Value.Items.Single().CrossDocument.Should().Be("SOAT-202611", "el cajero puede pagar otro período");
    }

    [Fact]
    public async Task Por_recibo_el_cruce_no_se_exige_al_registrar_aunque_la_cuenta_lo_pida_y_al_confirmar_lleva_el_numero_del_recibo()
    {
        _soat.CrossDocumentMode = MiscConceptCrossDocumentMode.ByReceipt;
        await _k.C.E.Db.SaveChangesAsync();
        _contabilidad.CuentasDeConceptosVariosAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<string, CuentaDeConceptoVarioDto> { ["SOAT"] = new("SOAT", "24109503", "Seguro obligatorio", Guid.NewGuid(), true, true, true) });
        var op = await OperacionAsync();

        var r = await Items().Handle(new UpdateCashOperationItemsCommand(op, [Concepto(_soat, 450_000m, _andina.PublicId)]), default);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Message : null);
        r.Value.Items.Single().CrossDocument.Should().BeNull("el número del recibo todavía no existe");
        var preparada = await _k.PreparadaAsync([Concepto(_soat, 450_000m, _andina.PublicId)], [_k.Efectivo(450_000m)]);
        var recibo = await _k.Confirmacion().ConfirmarAsync(preparada.PublicId, Guid.NewGuid(), null, default);
        recibo.IsSuccess.Should().BeTrue(recibo.IsFailure ? recibo.Error.Code : null);
        var aplicacion = await _k.C.E.Db.ReceiptApplications.AsNoTracking().SingleAsync(a => a.MiscConceptId == _soat.Id);
        aplicacion.CrossDocumentReference.Should().Be(recibo.Value.Number, "cada pago queda como su propia cuenta por pagar");
    }

    [Fact]
    public async Task Por_recibo_la_poliza_que_digita_el_cajero_se_conserva()
    {
        _soat.CrossDocumentMode = MiscConceptCrossDocumentMode.ByReceipt;
        await _k.C.E.Db.SaveChangesAsync();
        await _k.AbrirAsync();

        var preparada = await _k.PreparadaAsync([Concepto(_soat, 450_000m, _andina.PublicId, " POL-778899 ")], [_k.Efectivo(450_000m)]);
        var recibo = await _k.Confirmacion().ConfirmarAsync(preparada.PublicId, Guid.NewGuid(), null, default);

        recibo.IsSuccess.Should().BeTrue(recibo.IsFailure ? recibo.Error.Code : null);
        (await _k.C.E.Db.ReceiptApplications.AsNoTracking().SingleAsync(a => a.MiscConceptId == _soat.Id)).CrossDocumentReference.Should().Be("POL-778899");
    }

    [Theory]
    [InlineData(MiscConceptCrossDocumentMode.ByReceipt, null, "RC-000123")]
    [InlineData(MiscConceptCrossDocumentMode.ByReceipt, "  ", "RC-000123")]
    [InlineData(MiscConceptCrossDocumentMode.ByReceipt, "POL-1", "POL-1")]
    [InlineData(MiscConceptCrossDocumentMode.ByPeriod, null, null)]
    [InlineData(MiscConceptCrossDocumentMode.Required, null, null)]
    [InlineData(MiscConceptCrossDocumentMode.None, " F-9 ", "F-9")]
    public void Al_confirmar_solo_por_recibo_completa_el_cruce_con_el_numero_del_documento(MiscConceptCrossDocumentMode modo, string? delItem, string? esperado)
    {
        var concepto = new MiscConcept { Code = "X", Name = "X", CrossDocumentMode = modo };

        concepto.CruceAlConfirmar(delItem, "RC-000123").Should().Be(esperado);
        concepto.CruceLoCompletaElDocumento.Should().Be(modo == MiscConceptCrossDocumentMode.ByReceipt);
        concepto.CruceDelItem(null, new DateOnly(2026, 12, 7)).Should().Be(modo == MiscConceptCrossDocumentMode.ByPeriod ? "X-202612" : null,
            "por recibo el servidor no inventa el cruce al registrar");
    }

    [Fact]
    public async Task Lo_que_exige_la_cuenta_se_pide_en_la_caja()
    {
        _contabilidad.CuentasDeConceptosVariosAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<string, CuentaDeConceptoVarioDto> { ["CERT"] = new("CERT", "24109502", "Acreedores varios", Guid.NewGuid(), false, true, true) });
        var op = await OperacionAsync();

        var r = await Items().Handle(new UpdateCashOperationItemsCommand(op, [Concepto(_k.Concepto, 10_000m)]), default);

        r.Error.Code.Should().Be(ErroresDeRecaudo.CodigoItemRechazado);
        Codigos(r).Should().Contain(ErroresDeRecaudo.CruceRequerido("CERT").Code);
        (await Items().Handle(new UpdateCashOperationItemsCommand(op, [Concepto(_k.Concepto, 10_000m, cruce: "F-1")]), default)).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Lo_que_puede_pagar_trae_el_modo_del_cruce_y_los_terceros_permitidos_con_el_propuesto_primero()
    {
        var r = await _k.Pagables().Handle(new GetPayablesQuery(_k.Asociado.PublicId), default);

        var soat = r.Value.MiscConcepts.Single(c => c.Code == "SOAT");
        soat.CrossDocumentMode.Should().Be(MiscConceptCrossDocumentMode.ByPeriod);
        soat.AllowedThirdParties!.Select(t => t.PersonPublicId).Should().Equal(_andina.PublicId, _bolivar.PublicId);
        soat.AllowedThirdParties![0].IsDefault.Should().BeTrue();
    }

    // ------------------------------------------------------------------------------------------- configuración --

    private CreateMiscConceptCommandHandler Crear() => new(_k.C.E.Db, _contabilidad, _k.C.E.Reloj, _permisos);

    private static CreateMiscConceptCommand Solidaria(Guid? cuenta = null, MiscConceptCrossDocumentMode? modo = null, Guid? fijo = null) =>
        new("SOLID", "Solidaria", MiscConceptDirection.Income, false, false, false, false, null, MiscConceptThirdPartyMode.FixedThirdParty, fijo,
            CollectedForThirdParty: true, CrossDocumentMode: modo, AccountPublicId: cuenta);

    [Fact]
    public async Task El_recaudo_para_terceros_admite_el_tercero_elegido_solo_con_lista()
    {
        var sinLista = await Crear().Handle(new CreateMiscConceptCommand("SOAT2", "SOAT", MiscConceptDirection.Income, false, false, false, false, null,
            MiscConceptThirdPartyMode.ChosenByCashier, CollectedForThirdParty: true), default);
        sinLista.Error.Code.Should().Be(CodigosDeConceptosVarios.MarcasIncompatibles);

        var conLista = await Crear().Handle(new CreateMiscConceptCommand("SOAT2", "SOAT", MiscConceptDirection.Income, false, false, false, false, null,
            MiscConceptThirdPartyMode.ChosenByCashier, CollectedForThirdParty: true,
            AllowedThirdParties: [new(_andina.PublicId), new(_bolivar.PublicId, IsDefault: true)]), default);

        conLista.IsSuccess.Should().BeTrue(conLista.IsFailure ? conLista.Error.Message : null);
        conLista.Value.CrossDocumentMode.Should().Be(MiscConceptCrossDocumentMode.ByPeriod, "el recaudo para terceros se liquida por período");
        conLista.Value.RequiresCrossDocument.Should().BeTrue();
        conLista.Value.AllowedThirdParties!.Single(t => t.IsDefault).PersonPublicId.Should().Be(_bolivar.PublicId);
    }

    [Fact]
    public async Task Dos_terceros_propuestos_no_se_admiten_y_fuera_del_modo_la_lista_se_suelta()
    {
        (await Crear().Handle(new CreateMiscConceptCommand("X1", "X", MiscConceptDirection.Income, false, false, false, false, null,
            MiscConceptThirdPartyMode.ChosenByCashier, AllowedThirdParties: [new(_andina.PublicId, true), new(_bolivar.PublicId, true)]), default))
            .Error.Code.Should().Be(CodigosDeConceptosVarios.MarcasIncompatibles);

        var editado = await new UpdateMiscConceptCommandHandler(_k.C.E.Db, _contabilidad, _k.C.E.Reloj, _permisos).Handle(new UpdateMiscConceptCommand(_soat.PublicId,
            "SOAT", false, true, false, false, null, MiscConceptThirdPartyMode.FixedThirdParty, _andina.PublicId, AllowedThirdParties: []), default);

        editado.IsSuccess.Should().BeTrue(editado.IsFailure ? editado.Error.Message : null);
        (await _k.C.E.Db.MiscConceptThirdParties.AsNoTracking().CountAsync(t => t.MiscConceptId == _soat.Id)).Should().Be(0);
    }

    [Fact]
    public async Task Fijar_la_cuenta_pide_el_permiso_de_la_matriz()
    {
        _permisos.HasPermissionAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(false);

        var r = await Crear().Handle(Solidaria(Guid.NewGuid(), fijo: _andina.PublicId), default);

        r.Error.Code.Should().Be(ConfiguracionDeConceptos.CodigoCuentaSinPermiso);
        (await _k.C.E.Db.MiscConcepts.AnyAsync(c => c.Code == "SOLID")).Should().BeFalse("nada se guarda");
    }

    [Fact]
    public async Task Fijar_la_cuenta_la_lleva_a_la_matriz_y_respeta_lo_que_exige()
    {
        var cuenta = Guid.NewGuid();
        _contabilidad.CuentaParaConceptoAsync("SOLID", cuenta, Arg.Any<CancellationToken>())
            .Returns(Result.Success(new CuentaDeConceptoVarioDto("SOLID", "24109504", "Tercero Solidaria", cuenta, true, true, true)));
        _contabilidad.FijarCuentaDeConceptoVarioAsync("SOLID", cuenta, EscenarioDeRecaudo.Hoy, Arg.Any<CancellationToken>()).Returns(Result.Success());

        var sinCruce = await Crear().Handle(new CreateMiscConceptCommand("SOLID", "Solidaria", MiscConceptDirection.Income, false, false, false, false, null,
            MiscConceptThirdPartyMode.FixedThirdParty, _andina.PublicId, CrossDocumentMode: MiscConceptCrossDocumentMode.None, AccountPublicId: cuenta), default);
        sinCruce.Error.Code.Should().Be(ConfiguracionDeConceptos.CodigoExigenciasDeLaCuenta, "la cuenta exige documento cruce");

        var r = await Crear().Handle(Solidaria(cuenta, fijo: _andina.PublicId), default);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Message : null);
        await _contabilidad.Received(1).FijarCuentaDeConceptoVarioAsync("SOLID", cuenta, EscenarioDeRecaudo.Hoy, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Una_cuenta_que_no_sirve_para_Recaudo_no_deja_guardar()
    {
        var cuenta = Guid.NewGuid();
        _contabilidad.CuentaParaConceptoAsync("SOLID", cuenta, Arg.Any<CancellationToken>())
            .Returns(Result.Failure<CuentaDeConceptoVarioDto>(new Error("Receipts.MiscConcept.AccountNotEligible", "no habilitada para Recaudo")));

        var r = await Crear().Handle(Solidaria(cuenta, fijo: _andina.PublicId), default);

        r.Error.Code.Should().Be("Receipts.MiscConcept.AccountNotEligible");
        await _contabilidad.DidNotReceive().FijarCuentaDeConceptoVarioAsync(Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Guardar_sin_cambiar_la_cuenta_no_pide_el_permiso()
    {
        _permisos.HasPermissionAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(false);

        var r = await Crear().Handle(Solidaria(fijo: _andina.PublicId), default);

        r.IsSuccess.Should().BeTrue(r.IsFailure ? r.Error.Message : null);
        await _permisos.DidNotReceive().HasPermissionAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(null, false, false, false, MiscConceptCrossDocumentMode.None)]
    [InlineData(null, true, false, false, MiscConceptCrossDocumentMode.Required)]
    [InlineData(null, false, false, true, MiscConceptCrossDocumentMode.ByPeriod)]
    [InlineData(MiscConceptCrossDocumentMode.None, false, true, false, MiscConceptCrossDocumentMode.Required)]
    [InlineData(MiscConceptCrossDocumentMode.None, false, false, true, MiscConceptCrossDocumentMode.ByPeriod)]
    [InlineData(MiscConceptCrossDocumentMode.Required, false, false, true, MiscConceptCrossDocumentMode.Required)]
    public void El_modo_del_cruce_sale_del_pedido_o_de_las_marcas_y_nunca_queda_vacio_con_factura_o_para_terceros(MiscConceptCrossDocumentMode? pedido,
        bool exigeCruce, bool factura, bool paraTerceros, MiscConceptCrossDocumentMode esperado) =>
        ConfiguracionDeConceptos.Modo(pedido, exigeCruce, factura, paraTerceros).Should().Be(esperado);
}
