using FluentAssertions;
using IngenIA365ERP.Application.Accounting.Budgets;
using IngenIA365ERP.Application.Accounting.Budgets.FollowUp;
using IngenIA365ERP.Application.Accounting.Budgets.Reports;
using IngenIA365ERP.Application.Accounting.Reports;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Tests.Accounting.Common;
using IngenIA365ERP.Application.Tests.Payroll.Common;
using IngenIA365ERP.Domain.Enums.Accounting;
using P = IngenIA365ERP.Domain.Accounting.Budgeting.ParametrosDePresupuesto;

namespace IngenIA365ERP.Application.Tests.Accounting.Budgets;

/// <summary>Feature 042, P4: responsables, envío, devolución, otro aprobador, explicaciones y vistas guardadas. Con todo apagado, nada cambia.</summary>
public class SeguimientoDelPresupuestoTests
{
    private readonly EscenarioDePresupuesto _e = new();
    private readonly ICurrentUserService _jefe = NominaTestData.UsuarioDePrueba("jefe@demo", 10);

    private Task<Result<BudgetDto>> GuardarAsync(string revision, params BudgetLineInput[] cambios) =>
        new SaveBudgetLinesCommandHandler(_e.D.Db, _e.D.Alcance, _e.D.Clock, _e.D.User, _e.Emisor, PresupuestoDePrueba.Guarda(_e.D)).Handle(new SaveBudgetLinesCommand(2026, revision, cambios, "Ajuste"), default);
    private Task<Result<BudgetDto>> AprobarAsync(ICurrentUserService quien) =>
        new ApproveBudgetCommandHandler(_e.D.Db, _e.D.Alcance, _e.D.Clock, quien, _e.Emisor, PresupuestoDePrueba.Guarda(_e.D, quien)).Handle(new ApproveBudgetCommand(2026), default);
    private Task<Result<BudgetDto>> EnviarAsync(string revision) =>
        new SubmitBudgetCommandHandler(_e.D.Db, _e.D.Alcance, _e.D.Clock, _e.D.User, _e.Emisor, PresupuestoDePrueba.Configuracion(_e.D)).Handle(new SubmitBudgetCommand(2026, revision), default);
    private Task<Result<BudgetDto>> DevolverAsync() =>
        new ReturnBudgetCommandHandler(_e.D.Db, _e.D.Alcance, _e.D.Clock, _jefe, _e.Emisor).Handle(new ReturnBudgetCommand(2026, "Revise los gastos"), default);
    private async Task<BudgetDto> LeerAsync() => (await new GetBudgetQueryHandler(_e.D.Db, _e.D.Alcance).Handle(new GetBudgetQuery(2026, null), default)).Value;
    private static BudgetLineInput Linea(Domain.Entities.Accounting.ChartOfAccount cuenta, decimal enero) => new(cuenta.PublicId, null, null, [enero, .. new decimal[11]]);
    private Task<Result<Guid>> ResponsableAsync(string correo, string prefijo) =>
        new AddBudgetOwnerCommandHandler(_e.D.Db, _e.D.Clock, _e.D.User, _e.Emisor).Handle(new AddBudgetOwnerCommand(correo, prefijo, null, null), default);

    [Fact]
    public async Task Sin_encender_nada_quien_elabora_aprueba_y_un_cambio_con_motivo_queda_aprobado()
    {
        var p = (await GuardarAsync("0.0", Linea(_e.Gasto1, 100m))).Value;
        (await EnviarAsync(p.Revision)).Error!.Code.Should().Be("Accounting.Budget.OwnersDisabled");
        (await AprobarAsync(_e.D.User)).IsSuccess.Should().BeTrue();

        var cambio = await GuardarAsync((await LeerAsync()).Revision, Linea(_e.Gasto1, 200m));

        cambio.Value.Version.Should().Be(2);
        cambio.Value.Status.Should().Be(nameof(BudgetStatus.Approved));
    }

    [Fact]
    public async Task Con_otro_aprobador_quien_elaboro_no_aprueba_y_el_cambio_espera_en_borrador()
    {
        PresupuestoDePrueba.Poner(_e.D, P.ExigeOtroAprobador, "true");
        await GuardarAsync("0.0", Linea(_e.Gasto1, 100m));
        (await AprobarAsync(_e.D.User)).Error!.Code.Should().Be("Accounting.Budget.SamePerson");
        (await AprobarAsync(_jefe)).IsSuccess.Should().BeTrue();

        var cambio = await GuardarAsync((await LeerAsync()).Revision, Linea(_e.Gasto1, 200m));

        cambio.Value.Status.Should().Be(nameof(BudgetStatus.Draft));
        _e.D.Db.Budgets.Single(b => b.Version == 1).Status.Should().Be(BudgetStatus.Approved, "la aprobada rige mientras tanto");
        var informe = (await new BudgetReportQueryHandler(_e.D.Db, _e.D.Alcance, _e.D.Clock, _e.D.User, PresupuestoDePrueba.Configuracion(_e.D), _e.Emisor)
            .Handle(new BudgetReportQuery(VistasDePresupuesto.Ejecucion, new OpcionesDelInforme(), new FiltrosDeInforme { From = new(2026, 1, 1), To = new(2026, 3, 31) }), default)).Value;
        informe.Filas.Single(f => (string)f.Valores[0]! == "5105061").Valores[2].Should().Be(100m);

        (await AprobarAsync(_jefe)).IsSuccess.Should().BeTrue();
        _e.D.Db.Budgets.OrderBy(b => b.Version).Select(b => b.Status).Should().Equal(BudgetStatus.Superseded, BudgetStatus.Approved);
    }

    [Fact]
    public async Task Cada_responsable_cambia_solo_lo_suyo_y_quien_no_tiene_area_cambia_todo()
    {
        PresupuestoDePrueba.Poner(_e.D, P.UsaResponsables, "true");
        var p = (await GuardarAsync("0.0", Linea(_e.Gasto1, 100m), Linea(_e.Ingreso, 500m))).Value;
        (await ResponsableAsync("contadora@demo", "5105")).IsSuccess.Should().BeTrue();

        var ajena = await GuardarAsync(p.Revision, Linea(_e.Ingreso, 600m));
        ajena.Error!.Code.Should().Be("Accounting.Budget.NotYours");
        ajena.Error.Message.Should().Contain("4135051");

        (await GuardarAsync((await LeerAsync()).Revision, Linea(_e.Gasto1, 150m), Linea(_e.Ingreso, 500m))).IsSuccess.Should().BeTrue("la del ingreso va igual: no la cambia");
    }

    [Fact]
    public async Task Enviado_no_se_edita_hasta_devolverlo_y_aprobar_exige_envio()
    {
        PresupuestoDePrueba.Poner(_e.D, P.UsaResponsables, "true");
        var p = (await GuardarAsync("0.0", Linea(_e.Gasto1, 100m))).Value;
        (await AprobarAsync(_jefe)).Error!.Code.Should().Be("Accounting.Budget.NotSubmitted");

        var enviado = (await EnviarAsync(p.Revision)).Value;
        enviado.SubmittedBy.Should().Be("contadora@demo");
        (await GuardarAsync(enviado.Revision, Linea(_e.Gasto1, 200m))).Error!.Code.Should().Be("Accounting.Budget.Submitted");

        var devuelto = (await DevolverAsync()).Value;
        devuelto.SubmittedAt.Should().BeNull();
        devuelto.ReturnReason.Should().Be("Revise los gastos");
        var corregido = (await GuardarAsync(devuelto.Revision, Linea(_e.Gasto1, 200m))).Value;
        (await EnviarAsync(corregido.Revision)).IsSuccess.Should().BeTrue();
        (await AprobarAsync(_jefe)).Value.Status.Should().Be(nameof(BudgetStatus.Approved));
    }

    [Fact]
    public async Task Un_responsable_no_se_repite_y_su_cuenta_tiene_que_existir()
    {
        (await ResponsableAsync("Jefe@Demo", "51")).IsSuccess.Should().BeTrue();
        (await ResponsableAsync("jefe@demo", "51")).Error!.Code.Should().Be("Accounting.BudgetOwner.Duplicate");
        (await ResponsableAsync("jefe@demo", "99")).Error!.Code.Should().Be("Accounting.BudgetOwner.PrefixUnknown");
    }

    [Fact]
    public async Task Cada_quien_quita_solo_su_explicacion()
    {
        var id = (await new AddBudgetNoteCommandHandler(_e.D.Db, _e.D.Alcance, _e.D.Clock, _e.D.User, _e.Emisor, PresupuestoDePrueba.Configuracion(_e.D), PresupuestoDePrueba.Guarda(_e.D))
            .Handle(new AddBudgetNoteCommand(2026, 3, _e.Gasto1.PublicId, null, null, "Compra anual"), default)).Value;

        var leidas = (await new ListBudgetNotesQueryHandler(_e.D.Db, _e.D.Alcance, _jefe).Handle(new ListBudgetNotesQuery(2026, _e.Gasto1.PublicId), default)).Value;
        leidas.Should().ContainSingle(n => n.Text == "Compra anual" && !n.Mine);
        (await new DeleteBudgetNoteCommandHandler(_e.D.Db, _e.D.Clock, _jefe, _e.Emisor).Handle(new DeleteBudgetNoteCommand(id), default)).IsFailure.Should().BeTrue();
        (await new DeleteBudgetNoteCommandHandler(_e.D.Db, _e.D.Clock, _e.D.User, _e.Emisor).Handle(new DeleteBudgetNoteCommand(id), default)).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Las_vistas_guardadas_son_propias_salvo_las_compartidas()
    {
        Task<Result<ReportViewDto>> Guardar(string nombre, bool compartir) => new SaveReportViewCommandHandler(_e.D.Db, _e.D.Clock, _e.D.User, _e.Emisor)
            .Handle(new SaveReportViewCommand("execution", nombre, "columns=ejecutado", compartir, true), default);
        await Guardar("Mía", false);
        await Guardar("Mía", false);
        var compartida = (await Guardar("De todos", true)).Value;

        (await new ListReportViewsQueryHandler(_e.D.Db, _e.D.User).Handle(new ListReportViewsQuery("execution"), default)).Value.Should().HaveCount(2, "guardar con el mismo nombre reemplaza");
        (await new ListReportViewsQueryHandler(_e.D.Db, _jefe).Handle(new ListReportViewsQuery("execution"), default)).Value.Should().ContainSingle(v => v.Name == "De todos" && !v.Mine);
        (await new DeleteReportViewCommandHandler(_e.D.Db, _e.D.Clock, _jefe, _e.Emisor).Handle(new DeleteReportViewCommand(compartida.PublicId), default)).Error!.Code.Should().Be("Accounting.ReportView.NotYours");
        new SaveReportViewCommandValidator().Validate(new SaveReportViewCommand("execution", "X", "", true, false)).IsValid.Should().BeFalse();
    }
}
