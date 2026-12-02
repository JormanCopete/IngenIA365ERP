using FluentAssertions;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Lending.Deposits.Accounts;
using IngenIA365ERP.Application.Lending.Deposits.BulkAccounts;
using IngenIA365ERP.Application.Lending.Deposits.Ledger;
using IngenIA365ERP.Application.Lending.Deposits.Lines;
using IngenIA365ERP.Domain.Entities.Core;
using IngenIA365ERP.Domain.Entities.Lending.Integration;
using IngenIA365ERP.Domain.Entities.Parameters;
using IngenIA365ERP.Domain.Enums.Lending;
using IngenIA365ERP.Domain.Lending.Parameters;
using Microsoft.EntityFrameworkCore;
using M = IngenIA365ERP.Domain.Lending.Deposits.ReglasDeCorridasDeAportes.Motivos;

namespace IngenIA365ERP.Application.Tests.Lending.Deposits.Contributions;

/// <summary>
/// 2026-12-01 (pedido del dueño): las corridas masivas de aportes. La actualización cambia la cuota de las cuentas de cuota propia desde un mes (el mes en
/// curso al confirmar; el futuro, programado para el primer día de ese mes), deja fuera lo que no cambia y lo que cambió desde la vista previa, y se
/// deshace mientras ninguna cuenta haya generado cuota con el valor nuevo. La apertura abre una cuenta de aportes a cada asociado sin una, por tandas.
/// </summary>
public sealed class CorridasMasivasDeAportesTests : IDisposable
{
    private static readonly DateOnly Diciembre = new(2026, 12, 1);
    private static readonly DateOnly Enero = new(2027, 1, 1);

    private readonly AportesDePrueba _a = new();

    public void Dispose() => _a.Dispose();

    // --------------------------------------------------------------------------------------------------------- piezas --

    private CorridasMasivasDeAportes Corridas() => new(_a.Db, _a.G.Alcance, _a.G.Auditoria, _a.C.Parametros(), _a.G.Reloj, _a.G.Valores);

    private AplicacionDeCuotasMasivas Aplicacion() => new(_a.Db, Corridas());

    private async Task CuotaDeLaCuentaAsync()
    {
        _a.Db.ParameterVersions.Add(new ParameterVersion
        {
            Module = ParametrosDeCartera.Modulo, Key = ParametrosDeCartera.AportesOrigenDeLaCuota, Value = ParametrosDeCartera.CuotaDeLaCuenta,
            ValidFrom = Diciembre.AddDays(-1), Reason = "prueba",
        });
        await _a.Db.SaveChangesAsync();
    }

    private async Task<MemberAccountDto> CuentaAsync(LendingLineDto linea, Person titular, decimal? cuota, DateOnly? primerDescuento = null)
    {
        var cuenta = await _a.C.AbiertaAsync(_a.C.Apertura(linea, titular) with
        {
            ContributionInstallment = new ContributionAccountInstallmentInput(cuota, null, primerDescuento ?? new DateOnly(2026, 12, 10),
                cuota is null ? null : RepaymentChannel.Cashier),
        });
        _a.Db.ChangeTracker.Clear();
        return cuenta;
    }

    private async Task<decimal?> CuotaPropiaAsync(MemberAccountDto cuenta) =>
        await _a.Db.MemberAccounts.AsNoTracking().Where(a => a.PublicId == cuenta.PublicId).Select(a => a.ContributionInstallmentAmount).SingleAsync();

    private async Task<ContributionBulkRunDto> CrearAsync(ContributionBulkRunKind clase, ContributionBulkRunInput entrada)
    {
        var r = await new CreateContributionBulkRunCommandHandler(_a.Db, Corridas(), _a.Numerador(), _a.G.Actor, _a.G.Reloj)
            .Handle(new CreateContributionBulkRunCommand(clase, entrada) { OperationKey = Guid.NewGuid() }, default);
        _a.Db.ChangeTracker.Clear();
        r.IsSuccess.Should().BeTrue(r.IsFailure ? $"{r.Error.Code}: {r.Error.Message}" : string.Empty);
        return r.Value;
    }

    private async Task<Result<ContributionBulkRunDto>> ConfirmarAsync(ContributionBulkRunDto run, string? huella = null)
    {
        var r = await new ConfirmContributionBulkRunCommandHandler(_a.Db, Corridas(), Aplicacion(), _a.Numerador(), _a.G.Auditoria, _a.G.Actor, _a.G.Reloj)
            .Handle(new ConfirmContributionBulkRunCommand(run.Kind, run.PublicId, huella ?? run.PreviewSha256!, "Aporte de prueba")
            {
                OperationKey = Guid.NewGuid(),
            }, default);
        _a.Db.ChangeTracker.Clear();
        return r;
    }

    private async Task<Result<ContributionBulkRunDto>> DeshacerAsync(ContributionBulkRunDto run)
    {
        var r = await new UndoContributionBulkRunCommandHandler(_a.Db, Corridas(), Aplicacion(), _a.Numerador(), _a.G.Auditoria, _a.G.Actor, _a.G.Reloj)
            .Handle(new UndoContributionBulkRunCommand(run.PublicId, "Se equivocó el valor") { OperationKey = Guid.NewGuid() }, default);
        _a.Db.ChangeTracker.Clear();
        return r;
    }

    private async Task ProgramadasAsync(DateOnly d)
    {
        await new CuotasMasivasProgramadas(_a.Db, Aplicacion(), _a.Numerador(), _a.G.Auditoria, _a.G.Reloj)
            .EjecutarAsync(new LendingProcessRun { Id = 1 }, d, default);
        _a.Db.ChangeTracker.Clear();
    }

    private async Task<List<ContributionBulkLineDto>> LineasAsync(ContributionBulkRunDto run) =>
        [.. (await new ListContributionBulkLinesQueryHandler(_a.Db, _a.G.Alcance)
            .Handle(new ListContributionBulkLinesQuery(run.Kind, run.PublicId), default)).Value.Items];

    private static ContributionBulkRunInput Poner(LendingLineDto linea, decimal valor, DateOnly desde, ContributionBulkFiltersInput? filtros = null) => new()
    {
        CreditLinePublicId = linea.PublicId, Action = ContributionInstallmentAction.SetAmount, Amount = valor, EffectiveFrom = desde, Filters = filtros,
    };

    // ------------------------------------------------------------------------------------------------- actualización --

    [Fact]
    public async Task Poner_un_valor_desde_este_mes_cambia_ya_las_cuentas_que_cumplen_los_filtros()
    {
        await CuotaDeLaCuentaAsync();
        var linea = await _a.C.LineaDeAportesAsync(propia: AportesDePrueba.Version());
        var ana = await CuentaAsync(linea, _a.C.Ana, 35_018m);
        var beto = await CuentaAsync(linea, _a.C.Beto, 36_000m);

        var run = await CrearAsync(ContributionBulkRunKind.InstallmentUpdate,
            Poner(linea, 40_000m, Diciembre, new ContributionBulkFiltersInput { OwnInstallment = true, AmountFrom = 35_018m, AmountTo = 35_018m }));
        (run.IncludedCount, run.WillBeScheduled).Should().Be((1, false));

        var confirmada = await ConfirmarAsync(run);
        confirmada.IsSuccess.Should().BeTrue(confirmada.IsFailure ? confirmada.Error.Message : string.Empty);
        (confirmada.Value.Status, confirmada.Value.AppliedCount, confirmada.Value.Reason).Should().Be((ContributionBulkRunStatus.Completed, 1, "Aporte de prueba"));
        (await CuotaPropiaAsync(ana)).Should().Be(40_000m);
        (await CuotaPropiaAsync(beto)).Should().Be(36_000m, "no cumplía el filtro de la cuota");
        (await _a.G.EventosAsync()).Should().Contain(["Lending.ContributionBulk.Confirmed", "Lending.ContributionBulk.Applied"]);
    }

    [Fact]
    public async Task Un_mes_que_no_empieza_queda_programado_y_lo_aplica_el_paso_del_primer_dia_antes_de_generar_la_cuota()
    {
        await CuotaDeLaCuentaAsync();
        var linea = await _a.C.LineaDeAportesAsync(propia: AportesDePrueba.Version());
        var ana = await CuentaAsync(linea, _a.C.Ana, 35_018m);
        await _a.GenerarAsync(ana, new DateOnly(2026, 12, 10));

        var run = await CrearAsync(ContributionBulkRunKind.InstallmentUpdate, Poner(linea, 40_000m, Enero));
        run.WillBeScheduled.Should().BeTrue();
        (await ConfirmarAsync(run)).Value.Status.Should().Be(ContributionBulkRunStatus.Scheduled);
        (await CuotaPropiaAsync(ana)).Should().Be(35_018m, "todavía no llega enero");

        await ProgramadasAsync(new DateOnly(2026, 12, 31));
        (await CuotaPropiaAsync(ana)).Should().Be(35_018m);
        await ProgramadasAsync(Enero);
        (await CuotaPropiaAsync(ana)).Should().Be(40_000m);
        (await _a.Db.ContributionBulkRuns.AsNoTracking().SingleAsync()).Status.Should().Be(ContributionBulkRunStatus.Completed);

        await _a.GenerarAsync(ana, new DateOnly(2027, 1, 10));
        var cuotas = await _a.Db.AccountInstallments.AsNoTracking().OrderBy(c => c.DueDate).Select(c => new { c.DueDate, c.Amount }).ToListAsync();
        cuotas.Should().ContainSingle(c => c.DueDate == new DateOnly(2027, 1, 10)).Which.Amount.Should().Be(40_000m);
        cuotas.Single(c => c.DueDate == new DateOnly(2026, 12, 10)).Amount.Should().Be(35_018m, "la de diciembre ya era la de antes");
    }

    [Fact]
    public async Task El_porcentaje_sube_la_cuota_propia_y_deja_fuera_la_que_sigue_la_linea_y_volver_a_la_linea_quita_la_propia()
    {
        var linea = await _a.C.LineaDeAportesAsync(propia: AportesDePrueba.Version());
        var beto = await CuentaAsync(linea, _a.C.Beto, null);
        await CuotaDeLaCuentaAsync();
        var ana = await CuentaAsync(linea, _a.C.Ana, 40_000m);

        var subir = await CrearAsync(ContributionBulkRunKind.InstallmentUpdate, new ContributionBulkRunInput
        {
            CreditLinePublicId = linea.PublicId, Action = ContributionInstallmentAction.ChangePercent, Percent = 5m, EffectiveFrom = Diciembre,
        });
        (subir.IncludedCount, subir.SkippedCount).Should().Be((1, 1));
        (await LineasAsync(subir)).Should().ContainSingle(l => l.Reason == M.SigueLaLinea);
        (await ConfirmarAsync(subir)).IsSuccess.Should().BeTrue();
        (await CuotaPropiaAsync(ana)).Should().Be(42_000m);
        (await CuotaPropiaAsync(beto)).Should().BeNull();

        var volver = await CrearAsync(ContributionBulkRunKind.InstallmentUpdate, new ContributionBulkRunInput
        {
            CreditLinePublicId = linea.PublicId, Action = ContributionInstallmentAction.FollowLine, EffectiveFrom = Diciembre,
        });
        (await LineasAsync(volver)).Single(l => l.Reason is null).EffectiveAfter.Should().Be(50_000m, "la de la línea");
        (await ConfirmarAsync(volver)).IsSuccess.Should().BeTrue();
        (await CuotaPropiaAsync(ana)).Should().BeNull();
    }

    [Fact]
    public async Task Si_una_cuenta_cambia_despues_de_la_vista_previa_no_se_confirma_y_la_programada_la_deja_fuera()
    {
        await CuotaDeLaCuentaAsync();
        var linea = await _a.C.LineaDeAportesAsync(propia: AportesDePrueba.Version());
        var ana = await CuentaAsync(linea, _a.C.Ana, 35_018m);
        var run = await CrearAsync(ContributionBulkRunKind.InstallmentUpdate, Poner(linea, 40_000m, Diciembre));

        await CambiarCuotaAsync(ana, 30_000m);
        (await ConfirmarAsync(run)).Error.Code.Should().Be(ErroresDeCorridasDeAportes.CodigoVistaCambiada);

        var programada = await CrearAsync(ContributionBulkRunKind.InstallmentUpdate, Poner(linea, 45_000m, Enero));
        (await ConfirmarAsync(programada)).Value.Status.Should().Be(ContributionBulkRunStatus.Scheduled);
        await CambiarCuotaAsync(ana, 31_000m);
        await ProgramadasAsync(Enero);
        (await CuotaPropiaAsync(ana)).Should().Be(31_000m, "cambió por otra vía después de programarla");
        (await LineasAsync(programada)).Single().Reason.Should().Be(M.Cambiada);
    }

    [Fact]
    public async Task Una_programada_se_cancela_con_motivo_y_otra_corrida_no_toma_sus_cuentas_mientras_tanto()
    {
        await CuotaDeLaCuentaAsync();
        var linea = await _a.C.LineaDeAportesAsync(propia: AportesDePrueba.Version());
        await CuentaAsync(linea, _a.C.Ana, 35_018m);
        var programada = await CrearAsync(ContributionBulkRunKind.InstallmentUpdate, Poner(linea, 40_000m, Enero));
        (await ConfirmarAsync(programada)).IsSuccess.Should().BeTrue();

        var otra = await CrearAsync(ContributionBulkRunKind.InstallmentUpdate, Poner(linea, 41_000m, new DateOnly(2027, 2, 1)));
        (await LineasAsync(otra)).Single().Reason.Should().Be(M.EnOtraProgramada);

        var descartar = new DiscardContributionBulkRunCommandHandler(_a.Db, Corridas(), _a.Numerador(), _a.G.Auditoria, _a.G.Actor, _a.G.Reloj);
        (await descartar.Handle(new DiscardContributionBulkRunCommand(ContributionBulkRunKind.InstallmentUpdate, programada.PublicId, null)
            { OperationKey = Guid.NewGuid() }, default)).Error.Code.Should().Be(ErroresDeCorridasDeAportes.CodigoDatosInvalidos, "pide el motivo");
        var cancelada = await descartar.Handle(new DiscardContributionBulkRunCommand(ContributionBulkRunKind.InstallmentUpdate, programada.PublicId, "Se aplaza")
            { OperationKey = Guid.NewGuid() }, default);
        (cancelada.Value.Status, cancelada.Value.DiscardReason).Should().Be((ContributionBulkRunStatus.Discarded, "Se aplaza"));
        (await _a.G.EventosAsync()).Should().Contain("Lending.ContributionBulk.Discarded");
    }

    [Fact]
    public async Task Se_deshace_mientras_ninguna_cuenta_haya_generado_cuota_con_el_valor_nuevo()
    {
        await CuotaDeLaCuentaAsync();
        var linea = await _a.C.LineaDeAportesAsync(propia: AportesDePrueba.Version());
        var ana = await CuentaAsync(linea, _a.C.Ana, 35_018m);
        await _a.GenerarAsync(ana, new DateOnly(2026, 12, 10));

        var run = await CrearAsync(ContributionBulkRunKind.InstallmentUpdate, Poner(linea, 40_000m, Diciembre));
        (await ConfirmarAsync(run)).IsSuccess.Should().BeTrue();
        var deshecha = await DeshacerAsync(run);
        (deshecha.Value.Status, deshecha.Value.UndoneCount).Should().Be((ContributionBulkRunStatus.Undone, 1));
        (await CuotaPropiaAsync(ana)).Should().Be(35_018m);

        var otra = await CrearAsync(ContributionBulkRunKind.InstallmentUpdate, Poner(linea, 40_000m, Diciembre));
        (await ConfirmarAsync(otra)).IsSuccess.Should().BeTrue();
        await _a.GenerarAsync(ana, new DateOnly(2027, 1, 10));
        (await DeshacerAsync(otra)).Error.Code.Should().Be(ErroresDeCorridasDeAportes.CodigoNoSeDeshace, "enero ya se generó con 40.000");
        (await CuotaPropiaAsync(ana)).Should().Be(40_000m);
    }

    // ------------------------------------------------------------------------------------------------------- apertura --

    [Fact]
    public async Task La_apertura_abre_por_tandas_una_cuenta_a_cada_asociado_sin_cuenta_en_la_linea()
    {
        await CuotaDeLaCuentaAsync();
        var linea = await _a.C.LineaDeAportesAsync(propia: AportesDePrueba.Version());
        await CuentaAsync(linea, _a.C.Ana, 35_018m);

        var run = await CrearAsync(ContributionBulkRunKind.AccountOpening, new ContributionBulkRunInput
        {
            CreditLinePublicId = linea.PublicId, FirstDueDate = new DateOnly(2026, 12, 10), RepaymentChannel = RepaymentChannel.Cashier,
            OfficePublicId = _a.C.Oficina.PublicId,
        });
        run.IncludedCount.Should().Be(1, "Ana ya tiene cuenta en la línea; Beto no");
        (await LineasAsync(run)).Single().EffectiveAfter.Should().Be(50_000m, "propone la cuota de la línea");

        (await ConfirmarAsync(run)).Value.Status.Should().Be(ContributionBulkRunStatus.Running);
        var apertura = new AperturaMasivaDeAportes(_a.Db, _a.C.Contexto, _a.C.Titularidad(), _a.C.Parametros(), _a.C.Listas, _a.G.Intervenciones(),
            new RegistroDeCuentas(_a.Db), _a.Numerador(), _a.C.Cerrojo, _a.G.Alcance, _a.G.Auditoria, _a.G.Reloj);
        var tanda = await new AdvanceContributionOpeningRunCommandHandler(_a.Db, Corridas(), apertura, _a.G.Auditoria, _a.G.Reloj)
            .Handle(new AdvanceContributionOpeningRunCommand(run.PublicId) { OperationKey = Guid.NewGuid() }, default);
        _a.Db.ChangeTracker.Clear();
        tanda.IsSuccess.Should().BeTrue(tanda.IsFailure ? tanda.Error.Message : string.Empty);
        (tanda.Value.Opened, tanda.Value.Failed, tanda.Value.Pending, tanda.Value.Run.Status).Should().Be((1, 0, 0, ContributionBulkRunStatus.Completed));

        var nueva = await _a.Db.MemberAccounts.AsNoTracking().SingleAsync(a => a.HolderPersonId == _a.C.Beto.Id);
        (nueva.ContributionInstallmentAmount, nueva.ContributionFirstDueDate, nueva.ContributionPaymentChannel, nueva.Status)
            .Should().Be((50_000m, new DateOnly(2026, 12, 10), RepaymentChannel.Cashier, MemberAccountStatus.Active));
        (await LineasAsync(run)).Single().AccountNumber.Should().Be(nueva.Number);
    }

    private async Task CambiarCuotaAsync(MemberAccountDto cuenta, decimal cuota)
    {
        var fila = await _a.Db.MemberAccounts.SingleAsync(a => a.PublicId == cuenta.PublicId);
        fila.ContributionInstallmentAmount = cuota;
        await _a.Db.SaveChangesAsync();
        _a.Db.ChangeTracker.Clear();
    }
}
