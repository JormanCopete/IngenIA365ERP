using FluentAssertions;
using IngenIA365ERP.Application.Accounting.Lending.Reglas;
using IngenIA365ERP.Application.Accounting.Posting;
using IngenIA365ERP.Application.Accounting.RecaudoYTesoreria;
using IngenIA365ERP.Application.AjustesDeCartera;
using IngenIA365ERP.Application.Common.Integration.Receipts;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Parameters;
using IngenIA365ERP.Application.Payroll.Services;
using IngenIA365ERP.Application.Tests.Accounting.Common;
using IngenIA365ERP.Domain.Entities.Accounting;
using IngenIA365ERP.Domain.Entities.Adjustments;
using IngenIA365ERP.Domain.Entities.Parameters;
using IngenIA365ERP.Domain.Enums.Accounting;
using IngenIA365ERP.Domain.Enums.Adjustments;
using IngenIA365ERP.Domain.Enums.Parameters;
using IngenIA365ERP.Domain.Lending.Parameters;
using NSubstitute;

namespace IngenIA365ERP.Application.Tests.AjustesDeCartera;

/// <summary>
/// 2026-12-20 (feature 035, pedido del dueño): con el parámetro de Cartera <c>Ajustes.CualquierCuentaDelPlan</c> en «Sí» la nota de ajuste acepta una cuenta
/// auxiliar inactiva o no habilitada para el módulo Ajustes en las cuatro puertas —el buscador, la validación al salir del campo (con su comprobante de prueba),
/// la revisión y el comprobante que arma <see cref="ComprobanteDeLaNota"/>— y en la cuenta que propone el motivo. Apagado (el defecto), todo se rechaza como
/// antes; una cuenta que no es de movimiento se rechaza siempre; y el puente de Recaudo del mismo comprobante sigue con sus reglas.
/// </summary>
public class CualquierCuentaDelPlanTests
{
    private readonly ContabilidadTestData _d = new();
    private readonly ChartOfAccount _contrapartida;
    private readonly ChartOfAccount _inactiva;
    private readonly ChartOfAccount _noHabilitada;
    private readonly ChartOfAccount _mayor;

    public CualquierCuentaDelPlanTests()
    {
        _contrapartida = _d.Cuenta("51050501", modulos: AccountingModules.Adjustments);
        _inactiva = _d.Cuenta("51050502", modulos: AccountingModules.Adjustments, activa: false);
        _noHabilitada = _d.Cuenta("51050503", modulos: AccountingModules.Accounting);
        _mayor = _d.Cuenta("510505", modulos: AccountingModules.Adjustments, movimiento: false);
        _d.Db.VoucherTypes.Add(new VoucherType { Code = "AJ", Name = "Ajustes de cartera", Usage = VoucherUsage.Module, ModuleCode = ModuloContable.Ajustes, CreatedBy = "test" });
        _d.Db.SaveChanges();
        Parametro(ParametrosDeCartera.AjustesTipoDeComprobante, "AJ");
    }

    // ------------------------------------------------------------------------------------------------------ el criterio --

    [Theory]
    [InlineData(true, true, AccountingModules.Adjustments, false, null)]
    [InlineData(false, true, AccountingModules.Adjustments, false, RechazoDeCuentaDeAjuste.Inactiva)]
    [InlineData(true, true, AccountingModules.Accounting, false, RechazoDeCuentaDeAjuste.NoHabilitada)]
    [InlineData(true, false, AccountingModules.Adjustments, false, RechazoDeCuentaDeAjuste.NoDeMovimiento)]
    [InlineData(false, true, AccountingModules.None, true, null)]
    [InlineData(true, true, AccountingModules.Accounting, true, null)]
    [InlineData(false, false, AccountingModules.None, true, RechazoDeCuentaDeAjuste.NoDeMovimiento)]
    public void Encendido_solo_exige_que_sea_de_movimiento(bool activa, bool movimiento, AccountingModules modulos, bool cualquiera, RechazoDeCuentaDeAjuste? esperado) =>
        CuentaDeAjuste.Rechazo(activa, movimiento, modulos, cualquiera).Should().Be(esperado);

    [Fact]
    public async Task El_parametro_viene_apagado_de_fabrica()
    {
        (await CuentaDeAjuste.CualquierCuentaDelPlanAsync(new LectorDeParametros(_d.Db), ContabilidadTestData.Hoy, default)).Should().BeFalse();
        Encender();
        (await CuentaDeAjuste.CualquierCuentaDelPlanAsync(new LectorDeParametros(_d.Db), ContabilidadTestData.Hoy, default)).Should().BeTrue();
    }

    // ------------------------------------------------------------------------------------------------- 1. el buscador --

    [Fact]
    public async Task El_buscador_apagado_ofrece_solo_las_habilitadas_y_encendido_toda_auxiliar()
    {
        var apagado = await Buscador().Handle(new ListAdjustmentAccountsQuery(), default);
        apagado.Value.Select(c => c.Code).Should().Equal("51050501");

        Encender();
        var encendido = await Buscador().Handle(new ListAdjustmentAccountsQuery(Date: ContabilidadTestData.Marzo15), default);
        encendido.Value.Select(c => c.Code).Should().Equal(["51050501", "51050502", "51050503"], "la cuenta mayor no recibe movimiento");
    }

    // ------------------------------------------------------------------------------------ 2. la validación del campo --

    [Fact]
    public async Task Apagado_la_validacion_del_campo_rechaza_como_siempre()
    {
        var nota = await NotaAsync();

        (await ValidarAsync(nota, _inactiva)).Should().Contain(p => p.Code == "Accounting.Account.Inactive");
        (await ValidarAsync(nota, _noHabilitada)).Should().Contain(p => p.Code == "Accounting.Account.ModuleNotEnabled");
        (await ValidarAsync(nota, _contrapartida)).Should().BeEmpty();
    }

    [Fact]
    public async Task Encendido_la_validacion_del_campo_y_su_comprobante_de_prueba_aceptan_inactiva_y_no_habilitada()
    {
        Encender();
        var nota = await NotaAsync();

        (await ValidarAsync(nota, _inactiva)).Should().BeEmpty("ni la nota ni el contrato contable la rechazan");
        (await ValidarAsync(nota, _noHabilitada)).Should().BeEmpty();
    }

    [Fact]
    public async Task Encendido_la_validacion_del_campo_rechaza_la_que_no_es_de_movimiento()
    {
        Encender();
        var nota = await NotaAsync();

        (await ValidarAsync(nota, _mayor)).Should().ContainSingle(p => p.Code == "Accounting.Account.NotMovement");
    }

    // --------------------------------------------------------------------------- 3 y 4. la revisión y el comprobante --

    [Fact]
    public async Task Apagado_la_revision_y_el_comprobante_rechazan_inactiva_y_no_habilitada()
    {
        var inactiva = await RevisarAsync(_inactiva);
        inactiva.Should().Contain(p => p.Field == "account" && p.Message.Contains("está inactiva"));
        inactiva.Should().Contain(p => p.Code == "Accounting.Line.AccountInactive", "el comprobante también la rechaza");

        var noHabilitada = await RevisarAsync(_noHabilitada);
        noHabilitada.Should().Contain(p => p.Field == "account" && p.Message.Contains("no está habilitada"));
        noHabilitada.Should().Contain(p => p.Code == "Accounting.Line.AccountNotEnabledForModule");
    }

    [Fact]
    public async Task Encendido_la_revision_y_el_comprobante_aceptan_inactiva_y_no_habilitada()
    {
        Encender();

        foreach (var cuenta in new[] { _inactiva, _noHabilitada })
        {
            var problemas = await RevisarAsync(cuenta);
            problemas.Should().NotContain(p => p.Field == "account", $"la cuenta {cuenta.Code} sirve con el parámetro encendido");
            problemas.Should().NotContain(p => p.Code.StartsWith("Accounting.Line.Account", StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task Encendido_la_revision_rechaza_la_que_no_es_de_movimiento()
    {
        Encender();

        var problemas = await RevisarAsync(_mayor);
        problemas.Should().Contain(p => p.Field == "account" && p.Message.Contains("no recibe movimiento"));
        problemas.Should().Contain(p => p.Code == "Accounting.Line.AccountNotMovement");
    }

    [Fact]
    public async Task El_comprobante_de_la_nota_pide_la_bandera_solo_con_el_parametro_encendido()
    {
        var carga = Carga(await NotaAsync(), _inactiva);

        (await Comprobante().ArmarAsync(carga, "AJ", default)).Value!.Solicitud.CualquierCuentaEnAjustes.Should().BeFalse();
        Encender();
        var armado = (await Comprobante().ArmarAsync(carga, "AJ", default)).Value!;
        armado.Solicitud.CualquierCuentaEnAjustes.Should().BeTrue();
        (await _d.Poster.PrepareAsync(armado.Solicitud, default)).IsSuccess.Should().BeTrue("el comprobante se contabiliza con la cuenta inactiva");
    }

    [Fact]
    public async Task El_puente_de_Recaudo_del_mismo_comprobante_no_se_relaja()
    {
        Encender();
        var puenteInactivo = _d.Cuenta("28150501", AccountNature.Credit, AccountingModules.Receipts | AccountingModules.Adjustments, activa: false);
        var puenteNoHabilitado = _d.Cuenta("28150502", AccountNature.Credit, AccountingModules.Adjustments);
        var carga = Carga(await NotaAsync(), _inactiva);
        var solicitud = (await Comprobante().ArmarAsync(carga, "AJ", default)).Value!.Solicitud;

        foreach (var puente in new[] { puenteInactivo, puenteNoHabilitado })
        {
            // Las líneas de la nota y, aparte, una que va como de Recaudo (el puente): ésa conserva sus reglas.
            var conPuente = solicitud with
            {
                Lines = [.. solicitud.Lines, PostingLine.Debito(puente.Id, 50m) with { Module = ModuloContable.Recaudo },
                    PostingLine.Credito(_contrapartida.Id, 50m)],
            };
            var validacion = await _d.Poster.ValidarAsync(conPuente, default);
            validacion.Errores.Should().ContainSingle().Which.LineNumber.Should().Be(3);
            validacion.Errores[0].Code.Should().BeOneOf("Accounting.Line.AccountInactive", "Accounting.Line.AccountNotEnabledForModule");
        }
    }

    // ------------------------------------------------------------------------------------------------- 5. el motivo --

    [Fact]
    public void La_cuenta_que_propone_el_motivo_sigue_el_mismo_criterio()
    {
        MotivosDeAjuste.PorQueNoSirve(_inactiva).Should().Be("está inactiva.");
        MotivosDeAjuste.PorQueNoSirve(_noHabilitada).Should().StartWith("no está habilitada");
        MotivosDeAjuste.PorQueNoSirve(_inactiva, cualquierCuenta: true).Should().BeNull();
        MotivosDeAjuste.PorQueNoSirve(_noHabilitada, cualquierCuenta: true).Should().BeNull();
        MotivosDeAjuste.PorQueNoSirve(_mayor, cualquierCuenta: true).Should().Be("no es de movimiento.");
    }

    // ------------------------------------------------------------------------------------------------------- ayudantes --

    private void Encender() => Parametro(ParametrosDeCartera.AjustesCualquierCuentaDelPlan, "true");

    private void Parametro(string clave, string valor)
    {
        _d.Db.ParameterVersions.Add(new ParameterVersion
        {
            Module = ParametrosDeCartera.Modulo, Key = clave, ScopeKind = ParameterScopeKind.None, Value = valor,
            ValidFrom = new DateOnly(2026, 1, 1), Reason = "prueba",
        });
        _d.Db.SaveChanges();
    }

    private async Task<AdjustmentNote> NotaAsync()
    {
        var nota = new AdjustmentNote
        {
            Number = "AJ-000001", ValueDate = ContabilidadTestData.Marzo15, BranchId = _d.Principal.Id, Description = "Prueba", PreparedByUserId = 9,
            CreatedBy = "test",
        };
        _d.Db.AdjustmentNotes.Add(nota);
        await _d.Db.SaveChangesAsync();
        return nota;
    }

    /// <summary>Débito de 100 a <paramref name="probada"/> y crédito de 100 a la contrapartida habilitada, de la misma persona.</summary>
    private CargaDeLaNota Carga(AdjustmentNote nota, ChartOfAccount probada) => new()
    {
        Nota = nota,
        Lineas =
        [
            new AdjustmentNoteLine { Ordinal = 1, PersonId = _d.Tercero.Id, Kind = AdjustmentLineKind.LedgerAccount, Operation = AdjustmentOperation.Debit, Amount = 100m, AccountId = probada.Id },
            new AdjustmentNoteLine { Ordinal = 2, PersonId = _d.Tercero.Id, Kind = AdjustmentLineKind.LedgerAccount, Operation = AdjustmentOperation.Credit, Amount = 100m, AccountId = _contrapartida.Id },
        ],
        Personas = new Dictionary<int, PersonaDeLaNota> { [_d.Tercero.Id] = new(_d.Tercero.Id, _d.Tercero.PublicId, _d.Tercero.TaxId, "Ana Prueba") },
        Creditos = new Dictionary<Guid, CreditoDeLaNota>(),
        Cuentas = new Dictionary<Guid, CuentaDeLaNota>(),
        Conceptos = new Dictionary<int, ConceptoEnRecaudo>(),
        CuentasContables = new Dictionary<int, ChartOfAccount> { [probada.Id] = probada, [_contrapartida.Id] = _contrapartida },
        Centros = new Dictionary<int, (Guid, string)>(),
        Sucursales = new Dictionary<int, (Guid, string)> { [_d.Principal.Id] = (_d.Principal.PublicId, _d.Principal.Name) },
        OficinaPublicId = _d.Principal.PublicId,
        OficinaNombre = _d.Principal.Name,
    };

    private IAjustesEnRecaudo Recaudo()
    {
        var recaudo = Substitute.For<IAjustesEnRecaudo>();
        recaudo.DimensionesDelPuenteAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string>()));
        recaudo.ConceptosAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyDictionary<Guid, ConceptoEnRecaudo>>(new Dictionary<Guid, ConceptoEnRecaudo>()));
        recaudo.ConceptosPorCodigoAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyDictionary<string, ConceptoEnRecaudo>>(new Dictionary<string, ConceptoEnRecaudo>()));
        return recaudo;
    }

    private static IPermissionChecker ConTodosLosPermisos()
    {
        var permisos = Substitute.For<IPermissionChecker>();
        permisos.HasPermissionAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(true);
        return permisos;
    }

    private ComprobanteDeLaNota Comprobante() =>
        new(_d.Db, Recaudo(), new ResolutorDeLaMatriz(_d.Db), new ResolutorDeReglasDeCartera(_d.Db), new LectorDeParametros(_d.Db));

    private ListAdjustmentAccountsQueryHandler Buscador() => new(_d.Db, new LectorDeParametros(_d.Db), _d.Clock);

    private async Task<IReadOnlyList<ProblemaDeLaNotaDto>> ValidarAsync(AdjustmentNote nota, ChartOfAccount cuenta)
    {
        var handler = new ValidateAdjustmentLineQueryHandler(_d.Db, new NotasDeAjuste(_d.Db, Recaudo(), ConTodosLosPermisos()), _d.Poster,
            new LectorDeParametros(_d.Db), ConTodosLosPermisos());
        var r = await handler.Handle(new ValidateAdjustmentLineQuery(nota.PublicId,
            new AdjustmentLineInput(_d.Tercero.PublicId, AdjustmentLineKind.LedgerAccount, AdjustmentOperation.Debit, 100m, AccountPublicId: cuenta.PublicId)), default);
        r.IsSuccess.Should().BeTrue();
        return r.Value;
    }

    /// <summary>La revisión de quien aprueba (sin sus permisos: la cuenta libre no estorba), sin ensayo; lo del soporte no importa aquí.</summary>
    private async Task<IReadOnlyList<ProblemaDeLaNotaDto>> RevisarAsync(ChartOfAccount cuenta)
    {
        var reglas = new ReglasDeLaNotaDeAjuste(Recaudo(), Comprobante(), _d.Poster, null!, null!, new LectorDeParametros(_d.Db), ConTodosLosPermisos(), _d.Clock);
        var resultado = await reglas.RevisarAsync(Carga(await NotaAsync(), cuenta), permisosDelActor: false, ensayar: false, default);
        return resultado.Revision.Problems.Where(p => p.Blocking).ToList();
    }
}
