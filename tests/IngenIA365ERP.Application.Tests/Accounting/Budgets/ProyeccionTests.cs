using FluentAssertions;
using IngenIA365ERP.Application.Accounting.Budgets;
using IngenIA365ERP.Application.Accounting.Budgets.Projection;
using IngenIA365ERP.Application.Accounting.Reports;
using IngenIA365ERP.Application.Common.Imports;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Audit;
using IngenIA365ERP.Application.Common.Interfaces.Files;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.NationalValues;
using IngenIA365ERP.Application.Tests.Accounting.Common;
using IngenIA365ERP.Application.Tests.Common;
using IngenIA365ERP.Domain.Accounting.Budgeting;
using IngenIA365ERP.Domain.Entities.Accounting;
using IngenIA365ERP.Domain.Entities.Accounting.Transactions;
using IngenIA365ERP.Domain.Entities.Payroll;
using IngenIA365ERP.Domain.Enums.Accounting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace IngenIA365ERP.Application.Tests.Accounting.Budgets;

/// <summary>
/// Feature 042, P2: de dónde sale la historia de cada cuenta (un mes, una sola fuente; sin dato no es cero), y el recorrido de un escenario: reglas,
/// supuestos, cálculo, ajuste a mano y paso al presupuesto. El reloj marca el 20 de marzo de 2026: el último mes terminado es febrero.
/// </summary>
public class ProyeccionTests
{
    private sealed class Escenario
    {
        public ContabilidadTestData D { get; } = new();
        public ITabularFileReader Lector { get; } = Substitute.For<ITabularFileReader>();
        public IValoresNacionales Valores { get; } = Substitute.For<IValoresNacionales>();
        public AccountingAuditEmitter Emisor { get; }
        public ArmadoDeEscenario Armado { get; }
        public SupuestosPublicados Publicados { get; }
        public ChartOfAccount Papeleria { get; }
        public ChartOfAccount Aseo { get; }
        public ChartOfAccount Sueldos { get; }
        public ChartOfAccount Ingreso { get; }
        public ChartOfAccount Caja { get; }
        private long _numero;

        public Escenario()
        {
            Emisor = new AccountingAuditEmitter(Substitute.For<IAuditAppendOnlyWriter>(), D.User, D.Clock, NullLogger<AccountingAuditEmitter>.Instance, CooperativaDePrueba.Actual);
            Valores.LeerSerieAsync(default!, default!, default, default, default, default).ReturnsForAnyArgs(new SerieDeValorNacional("IPC", "ANUAL", new Dictionary<DateOnly, ValorNacionalVigente?>()));
            Publicados = new SupuestosPublicados(new IngenIA365ERP.Application.Payroll.LegalParameters.ParametrosLegalesPorAnio(D.Db), new IngenIA365ERP.Application.Common.Taxation.LectorDeUvt(D.Db), Valores);
            Armado = new ArmadoDeEscenario(D.Db, D.Alcance, Publicados);
            Papeleria = D.Cuenta("5110101");
            Aseo = D.Cuenta("5110102");
            Sueldos = D.Cuenta("5105061");
            Ingreso = D.Cuenta("4150101", AccountNature.Credit);
            Caja = D.Cuenta("1105051");
            D.OtroEjercicio(2027, PeriodStatus.Open);
        }

        /// <summary>Un comprobante contabilizado con una sola línea por cuenta; débito positivo, crédito negativo.</summary>
        public AccountingDocument Contabilizar(DateOnly fecha, DocumentKind clase, params (ChartOfAccount Cuenta, decimal Valor)[] lineas)
        {
            var tipo = D.Db.VoucherTypes.Single(v => v.Code == (clase == DocumentKind.Opening ? "AP" : clase == DocumentKind.Closing ? "CI" : "CG"));
            var d = new AccountingDocument
            {
                VoucherTypeId = tipo.Id, Number = ++_numero, Date = fecha, Status = DocumentStatus.Posted, Kind = clase, OriginModule = "CNT", Description = "prueba", RegisteredBy = "test", CreatedBy = "test",
                Lines = lineas.Select((l, i) => new JournalEntry
                {
                    LineNumber = i + 1, AccountId = l.Cuenta.Id, BranchId = D.Principal.Id, Debit = Math.Max(l.Valor, 0m), Credit = Math.Max(-l.Valor, 0m), Date = fecha, IsPosted = true, CreatedBy = "test",
                }).ToList(),
            };
            D.Db.AccountingDocuments.Add(d);
            D.Db.SaveChanges();
            return d;
        }

        public void Historico(int anio, ChartOfAccount cuenta, params decimal?[] meses)
        {
            for (var i = 0; i < meses.Length; i++)
                if (meses[i] is { } v) D.Db.BudgetHistory.Add(new BudgetHistory { Year = anio, Month = (byte)(i + 1), AccountId = cuenta.Id, Amount = v, FileName = "h.xlsx", CreatedBy = "test" });
            D.Db.SaveChanges();
        }

        public async Task<HistoriaDeCuenta?> HistoriaAsync(ChartOfAccount cuenta, int desde = 2025, Func<PedidoDeHistoria, PedidoDeHistoria>? con = null)
        {
            var pedido = new PedidoDeHistoria(desde, new DateOnly(2026, 2, 28), BudgetDetail.Company);
            var todas = await HistoriaParaProyectar.LeerAsync(D.Db, await JerarquiaDelPlan.CargarAsync(D.Db, default), con?.Invoke(pedido) ?? pedido, default);
            return todas.GetValueOrDefault(new ClaveDeProyeccion(cuenta.Id, null, null));
        }

        public async Task<ScenarioDto> CrearAsync(string nombre = "Esperado", Guid? copia = null) => Bien(await new CreateBudgetScenarioCommandHandler(D.Db, Armado, Publicados, D.Clock, D.User, Emisor, PresupuestoDePrueba.Configuracion(D))
            .Handle(new CreateBudgetScenarioCommand(2027, nombre, copia), default));

        public Task<Result<ScenarioDto>> ConfigurarAsync(ScenarioDto e, IReadOnlyList<AssumptionInput> supuestos, params RuleInput[] reglas) =>
            new UpdateBudgetScenarioCommandHandler(D.Db, Armado, D.Clock, D.User, Emisor).Handle(new UpdateBudgetScenarioCommand(e.Summary.PublicId, e.Summary.Revision,
                new ScenarioInput(e.Summary.Name, null, BudgetDetail.Company, e.HistoryFromYear, e.HistoryUntil, null, null, 1, supuestos, reglas)), default);

        public Task<Result<ScenarioDto>> CalcularAsync(ScenarioDto e, bool sinAjustes = false) =>
            new CalculateBudgetScenarioCommandHandler(D.Db, Armado, D.Clock, D.User, Emisor).Handle(new CalculateBudgetScenarioCommand(e.Summary.PublicId, e.Summary.Revision, sinAjustes), default);

        public Task<Result<ScenarioDto>> AjustarAsync(ScenarioDto e, Guid linea, IReadOnlyList<decimal>? meses) =>
            new AdjustBudgetScenarioCommandHandler(D.Db, Armado, D.Clock, D.User, Emisor).Handle(new AdjustBudgetScenarioCommand(e.Summary.PublicId, e.Summary.Revision, [new(linea, meses)]), default);

        public Task<Result<BudgetDto>> ConvertirAsync(ScenarioDto e, string revision, bool reemplazar = false, string? motivo = null) =>
            new ConvertBudgetScenarioCommandHandler(D.Db, Armado, D.Clock, D.User, Emisor, PresupuestoDePrueba.Guarda(D)).Handle(new ConvertBudgetScenarioCommand(e.Summary.PublicId, e.Summary.Revision, revision, reemplazar, motivo), default);

        public Task<Result> GuardarPlantillaAsync(ScenarioDto e) =>
            new SaveBudgetRuleTemplateCommandHandler(D.Db, Armado, D.Clock, D.User, Emisor).Handle(new SaveBudgetRuleTemplateCommand(e.Summary.PublicId), default);

        public EjecutorDeImportacion Ejecutor(DefinicionDePlantilla plantilla, params Dictionary<string, string?>[] filas)
        {
            var columnas = plantilla.Hojas[0].Columnas.Select(c => c.Nombre).ToArray();
            Lector.LeerHojaAsync(default!, default!, default, default, default).ReturnsForAnyArgs(Result.Success(new TablaLeida(columnas,
                filas.Select((f, i) => new FilaLeida(i + 2, columnas.Select(c => f.GetValueOrDefault(c)).ToArray())).ToList(), "xlsx")));
            var permisos = Substitute.For<ICurrentUserPermissions>();
            permisos.EsMaestroGlobal.Returns(true);
            return new EjecutorDeImportacion(D.Db, Lector, permisos, new ServiceCollection().AddSingleton(Substitute.For<IAuditService>()).BuildServiceProvider());
        }

        public Task<Result<ImportResultDto>> CargarHistoricoAsync(ModoDeImportacion modo, bool confirma, params Dictionary<string, string?>[] filas) =>
            new ImportBudgetHistoryCommandHandler(D.Db, Ejecutor(PlantillaDeHistoria.Definicion, filas), D.Alcance, D.Clock, D.User, Emisor)
                .Handle(new ImportBudgetHistoryCommand(modo, new ArchivoDeImportacion("h.xlsx", [1]), confirma), default);
    }

    private static T Bien<T>(Result<T> r)
    {
        r.IsSuccess.Should().BeTrue(r.IsSuccess ? null : r.Error.Message);
        return r.Value;
    }

    private static readonly DateOnly Enero = new(2026, 1, 10), Febrero = new(2026, 2, 10), Marzo = new(2026, 3, 10);
    private static AssumptionInput Ipc(decimal valor = 6.62m) => new(BudgetFactor.Ipc, null, valor, true, "DANE, noviembre");
    private static RuleInput Regla(string prefijo, MetodoDeProyeccion metodo = MetodoDeProyeccion.Annualized, BudgetFactor factor = BudgetFactor.None, decimal extra = 0m, decimal? fijo = null) =>
        new(prefijo, null, null, metodo, factor, extra, FixedAmount: fijo);

    // ------------------------------------------------------------------------------------------------ historia --

    [Fact]
    public async Task El_libro_da_los_meses_terminados_y_un_mes_sin_movimiento_es_cero_pero_uno_que_no_ha_pasado_no()
    {
        var e = new Escenario();
        e.Contabilizar(Enero, DocumentKind.Regular, (e.Papeleria, 100m), (e.Ingreso, -900m));
        e.Contabilizar(Febrero, DocumentKind.Regular, (e.Papeleria, 300m), (e.Aseo, 50m));
        e.Contabilizar(Marzo, DocumentKind.Regular, (e.Papeleria, 999m));

        var papeleria = (await e.HistoriaAsync(e.Papeleria))!.Anios.Should().ContainSingle("2025 no tiene dato: no es un año en cero").Subject;
        papeleria.Meses.Take(3).Should().Equal(100m, 300m, null);
        (await e.HistoriaAsync(e.Aseo))!.Anios[0].Meses.Take(3).Should().Equal(0m, 50m, null);
        (await e.HistoriaAsync(e.Ingreso))!.Anios[0].Meses.Take(2).Should().Equal([900m, 0m], "el ingreso es crédito");
    }

    [Fact]
    public async Task La_apertura_cuenta_como_los_meses_transcurridos_y_lo_registrado_despues_con_fecha_anterior_se_suma_a_ellos()
    {
        var e = new Escenario();
        e.Contabilizar(new(2026, 1, 31), DocumentKind.Opening, (e.Papeleria, 700m), (e.Caja, 5000m));
        e.Contabilizar(Enero, DocumentKind.Regular, (e.Papeleria, 20m));
        e.Contabilizar(Febrero, DocumentKind.Regular, (e.Papeleria, 300m), (e.Caja, 10m));

        var h = await e.HistoriaAsync(e.Papeleria);
        var anio = h!.Anios.Should().ContainSingle().Subject;
        (anio.SinDetalle, anio.MesesSinDetalle, anio.Meses[0], anio.Meses[1], anio.Total).Should().Be((720m, 1, (decimal?)null, (decimal?)300m, 1020m));
        h.Fuentes.Should().Equal("apertura", "libro");

        var caja = (await e.HistoriaAsync(e.Caja))!.Anios.Single();
        (caja.SinDetalle, caja.Meses[1]).Should().Be((0m, (decimal?)10m), "el saldo inicial de caja no es lo movido en el año");
    }

    [Fact]
    public async Task El_historico_con_el_detalle_de_esos_meses_reemplaza_la_apertura_y_dice_si_no_coinciden()
    {
        var e = new Escenario();
        e.Contabilizar(new(2026, 1, 31), DocumentKind.Opening, (e.Papeleria, 700m));
        e.Historico(2026, e.Papeleria, 650m, 9999m);
        e.Contabilizar(Febrero, DocumentKind.Regular, (e.Papeleria, 300m));

        var h = await e.HistoriaAsync(e.Papeleria);
        h!.Anios.Single().Meses.Take(2).Should().Equal([650m, 300m], "febrero lo tiene el libro y manda");
        h.Notas.Should().ContainSingle().Which.Should().Contain("650").And.Contain("700");
    }

    [Fact]
    public async Task Los_anios_anteriores_salen_del_historico_con_meses_o_solo_con_el_total()
    {
        var e = new Escenario();
        e.Contabilizar(Febrero, DocumentKind.Regular, (e.Papeleria, 300m));
        e.Historico(2025, e.Papeleria, [.. Enumerable.Repeat((decimal?)10m, 12)]);
        e.D.Db.BudgetHistory.Add(new BudgetHistory { Year = 2024, AccountId = e.Papeleria.Id, Amount = 80m, FileName = "h", CreatedBy = "test" });
        e.D.Db.SaveChanges();

        var h = (await e.HistoriaAsync(e.Papeleria, 2023))!.Anios;
        h.Select(a => (a.Anio, a.Total, a.MesesConDato, a.ConDetalle)).Should().Equal((2024, 80m, 12, false), (2025, 120m, 12, true), (2026, 300m, 1, false));
    }

    [Fact]
    public async Task No_cuentan_el_cierre_ni_una_apertura_reversada_ni_lo_excluido()
    {
        var e = new Escenario();
        var mala = e.Contabilizar(new(2026, 1, 31), DocumentKind.Opening, (e.Papeleria, 5000m));
        var reversa = e.Contabilizar(new(2026, 2, 15), DocumentKind.Opening, (e.Papeleria, -5000m));
        mala.Status = DocumentStatus.Reversed;
        reversa.ReversesDocumentId = mala.Id;
        e.D.Db.SaveChanges();
        e.Contabilizar(Enero, DocumentKind.Regular, (e.Papeleria, 100m));
        var atipico = e.Contabilizar(Febrero, DocumentKind.Regular, (e.Papeleria, 8000m));
        e.Contabilizar(Febrero, DocumentKind.Regular, (e.Papeleria, 40m));
        e.Contabilizar(Febrero, DocumentKind.Closing, (e.Papeleria, -140m));

        (await e.HistoriaAsync(e.Papeleria, con: p => p with { ComprobantesExcluidos = [atipico.Id] }))!.Anios.Single().Meses.Take(2).Should().Equal(100m, 40m);
        (await e.HistoriaAsync(e.Papeleria, con: p => p with { MesesExcluidos = new HashSet<(int, int)> { (2026, 2) } }))!.Anios.Single().Meses.Take(2).Should().Equal(100m, null);
    }

    // ----------------------------------------------------------------------------------------------- escenario --

    /// <summary>Papelería (100 + 300) ÷ 2 × 12 = 2.400; con IPC 6,62 % son 2.558,88 → 2.559: once meses de 213 y diciembre 216.</summary>
    [Fact]
    public async Task Calcula_con_la_regla_mas_especifica_y_explica_de_donde_salio()
    {
        var e = new Escenario();
        e.Contabilizar(Enero, DocumentKind.Regular, (e.Papeleria, 100m), (e.Aseo, 10m), (e.Sueldos, 1000m), (e.Ingreso, -5000m));
        e.Contabilizar(Febrero, DocumentKind.Regular, (e.Papeleria, 300m), (e.Aseo, 10m), (e.Sueldos, 1000m));
        var s = Bien(await e.ConfigurarAsync(await e.CrearAsync(), [Ipc(), new(BudgetFactor.MinimumWage, 1_750_905m, 1_927_746m, false, "Decreto")],
            Regla("5", factor: BudgetFactor.Ipc), Regla("5105", factor: BudgetFactor.MinimumWage), Regla("5110102", MetodoDeProyeccion.Fixed, fijo: 600m)));
        s = Bien(await e.CalcularAsync(s));

        var papeleria = s.Lines.Single(l => l.AccountCode == "5110101");
        papeleria.Amounts.Should().Equal([.. Enumerable.Repeat(213m, 11), 216m]);
        papeleria.Explanation.Should().Contain("Regla 5:").And.Contain("IPC estimado").And.Contain("6.62 %").And.Contain("libro");
        s.Lines.Single(l => l.AccountCode == "5110102").Total.Should().Be(600m, "el valor fijo de la cuenta gana a la regla de la clase");
        // 12.000 × 1.927.746 ÷ 1.750.905 = 13.211,9973…
        s.Lines.Single(l => l.AccountCode == "5105061").Total.Should().Be(13_212m);
        s.WithoutRule.Should().Equal("4150101");
        (s.Summary.Expense, s.Summary.Income, s.Summary.Pending).Should().Be((2559m + 600m + 13_212m, 0m, 0));
    }

    [Fact]
    public async Task Recalcular_conserva_lo_escrito_a_mano_salvo_que_se_pida_quitarlo()
    {
        var e = new Escenario();
        e.Contabilizar(Febrero, DocumentKind.Regular, (e.Papeleria, 100m));
        var s = Bien(await e.CalcularAsync(Bien(await e.ConfigurarAsync(await e.CrearAsync(), [], Regla("5")))));
        s = Bien(await e.AjustarAsync(s, s.Lines.Single().PublicId, [.. Enumerable.Repeat(7m, 12)]));

        s = Bien(await e.CalcularAsync(s));
        (s.Lines.Single().Total, s.Lines.Single().CalculatedTotal, s.Lines.Single().IsManual).Should().Be((84m, 1200m, true));
        s = Bien(await e.ConfigurarAsync(s, [], Regla("4")));
        s = Bien(await e.CalcularAsync(s));
        s.Lines.Single().Total.Should().Be(84m, "aunque ya no la alcance ninguna regla");
        Bien(await e.CalcularAsync(s, sinAjustes: true)).Lines.Should().BeEmpty();
    }

    [Fact]
    public async Task Una_base_contraria_queda_por_revisar_y_no_pasa_al_presupuesto_hasta_que_se_escriba_su_valor()
    {
        var e = new Escenario();
        e.Contabilizar(Febrero, DocumentKind.Regular, (e.Papeleria, 100m), (e.Aseo, -80m));
        var s = Bien(await e.CalcularAsync(Bien(await e.ConfigurarAsync(await e.CrearAsync(), [], Regla("5")))));
        s.Summary.Pending.Should().Be(1);

        var p = Bien(await e.ConvertirAsync(s, RevisionDePresupuesto.SinPresupuesto));
        p.Status.Should().Be("Draft");
        p.Lines.Should().ContainSingle().Which.Should().Match<BudgetLineDto>(l => l.AccountCode == "5110101" && l.Total == 1200m && l.Origin == "Projection");
        e.D.Db.BudgetLines.Should().OnlyContain(l => l.ScenarioLineId != null);

        s = Bien(await e.Armado.ArmarAsync(s.Summary.PublicId, default));
        s.Summary.ConvertedAt.Should().NotBeNull();
        s = Bien(await e.AjustarAsync(s, s.Lines.Single(l => l.Pending).PublicId, [12m, .. new decimal[11]]));
        s.Summary.Pending.Should().Be(0);
        Bien(await e.ConvertirAsync(s, p.Revision)).Lines.Should().HaveCount(2);
    }

    [Fact]
    public async Task Convertir_respeta_lo_demas_o_lo_reemplaza_y_sobre_un_aprobado_pide_motivo()
    {
        var e = new Escenario();
        e.Contabilizar(Febrero, DocumentKind.Regular, (e.Papeleria, 100m));
        var s = Bien(await e.CalcularAsync(Bien(await e.ConfigurarAsync(await e.CrearAsync(), [], Regla("5")))));
        var previo = Bien(await new SaveBudgetLinesCommandHandler(e.D.Db, e.D.Alcance, e.D.Clock, e.D.User, e.Emisor, PresupuestoDePrueba.Guarda(e.D))
            .Handle(new SaveBudgetLinesCommand(2027, RevisionDePresupuesto.SinPresupuesto, [new BudgetLineInput(e.Ingreso.PublicId, null, null, [500m, .. new decimal[11]])], null), default));

        (await e.ConvertirAsync(s, RevisionDePresupuesto.SinPresupuesto)).Error.Code.Should().Be("Concurrency.BudgetChanged", "alguien guardó un presupuesto entretanto");
        var p = Bien(await e.ConvertirAsync(s, previo.Revision));
        p.Lines.Select(l => l.AccountCode).Should().Equal("4150101", "5110101");

        p = Bien(await new ApproveBudgetCommandHandler(e.D.Db, e.D.Alcance, e.D.Clock, e.D.User, e.Emisor, PresupuestoDePrueba.Guarda(e.D)).Handle(new ApproveBudgetCommand(2027, p.Revision), default));
        s = Bien(await e.Armado.ArmarAsync(s.Summary.PublicId, default));
        (await e.ConvertirAsync(s, p.Revision, reemplazar: true)).Error.Should().Be(BudgetErrors.ReasonRequired);
        p = Bien(await e.ConvertirAsync(s, p.Revision, reemplazar: true, motivo: "Acta 12"));
        (p.Version, p.Status).Should().Be((2, "Approved"));
        p.Lines.Select(l => l.AccountCode).Should().Equal("5110101");
    }

    [Fact]
    public async Task Un_escenario_nuevo_trae_lo_publicado_y_la_plantilla_y_avisa_cuando_sale_el_dato_oficial()
    {
        var e = new Escenario();
        e.Contabilizar(Febrero, DocumentKind.Regular, (e.Papeleria, 100m));
        e.D.Db.PayrollLegalParameters.AddRange(Legal("SMMLV", 2026, 1_750_905m), Legal("SMMLV", 2027, 1_927_746m), Legal("UVT", 2026, 52_374m));
        e.D.Db.SaveChanges();

        var s = await e.CrearAsync();
        s.Assumptions.Should().ContainSingle("la UVT de 2027 no se ha publicado y no se inventa").Which.Should().Match<AssumptionDto>(a => a.Kind == "MinimumWage" && a.IncreasePercent == 10.10m && !a.IsEstimated);
        s = Bien(await e.ConfigurarAsync(s, [new(BudgetFactor.MinimumWage, 1_750_905m, 1_900_000m, true, "Estimado")], Regla("5105", factor: BudgetFactor.MinimumWage)));
        s.Assumptions.Single().OfficialValue.Should().Be(1_927_746m);

        (await e.GuardarPlantillaAsync(s)).IsSuccess.Should().BeTrue();
        (await e.CrearAsync("Optimista")).Rules.Should().ContainSingle().Which.AccountPrefix.Should().Be("5105");
        (await e.CrearAsync("Copia", s.Summary.PublicId)).Assumptions.Single().Value.Should().Be(1_900_000m);

        static PayrollLegalParameter Legal(string codigo, int anio, decimal valor) => new() { Code = codigo, Name = codigo, Value = valor, ValidFrom = new DateTime(anio, 1, 1), Source = "Decreto", CreatedBy = "test" };
    }

    [Fact]
    public async Task Lo_que_no_se_puede_se_dice()
    {
        var e = new Escenario();
        e.Contabilizar(Febrero, DocumentKind.Regular, (e.Papeleria, 100m));
        var s = await e.CrearAsync();
        (await e.CalcularAsync(s)).Error.Should().Be(ScenarioErrors.WithoutRules);
        (await e.ConfigurarAsync(s, [], Regla("5"), Regla("5", MetodoDeProyeccion.Trend))).Error.Message.Should().Contain("dos reglas para 5");
        (await e.ConfigurarAsync(s, [], Regla("5110", MetodoDeProyeccion.Fixed, fijo: 1m))).Error.Message.Should().Contain("cuenta de movimiento");
        (await e.ConfigurarAsync(s, [], Regla("99"))).Error.Message.Should().Contain("Ninguna cuenta");
        var conIpc = Bien(await e.ConfigurarAsync(s, [], Regla("5", factor: BudgetFactor.Ipc)));
        (await e.CalcularAsync(conIpc)).Error.Code.Should().Be("Accounting.BudgetScenario.AssumptionMissing");
        (await e.ConfigurarAsync(s, [Ipc()], Regla("5"))).Error.Should().Be(ScenarioErrors.Changed, "s se leyó antes del último guardado");

        e.D.RestringirA(e.D.Norte);
        (await e.CalcularAsync(conIpc)).Error.Should().Be(ScenarioErrors.ScopeRestricted);
    }

    // --------------------------------------------------------------------------------------------- por archivo --

    [Fact]
    public async Task Cargar_el_historico_reemplaza_el_anio_solo_si_se_confirma_y_un_mes_vacio_no_es_cero()
    {
        var e = new Escenario();
        Dictionary<string, string?> Fila(string anio, string cuenta, string? enero, string? total = null) => new() { ["anio"] = anio, ["cuenta"] = cuenta, ["enero"] = enero, ["total"] = total };

        Bien(await e.CargarHistoricoAsync(ModoDeImportacion.Review, false, Fila("2024", "5110101", "10"))).Valid.Should().BeTrue();
        e.D.Db.BudgetHistory.Should().BeEmpty("revisar no guarda");
        Bien(await e.CargarHistoricoAsync(ModoDeImportacion.Apply, false, Fila("2024", "5110101", "10"), Fila("2025", "5110101", null, "120")));
        e.D.Db.BudgetHistory.Select(h => new { h.Year, h.Month, h.Amount }).Should().BeEquivalentTo([new { Year = 2024, Month = (byte?)1, Amount = 10m }, new { Year = 2025, Month = (byte?)null, Amount = 120m }]);

        (await e.CargarHistoricoAsync(ModoDeImportacion.Apply, false, Fila("2024", "5110102", "5"))).IsFailure.Should().BeTrue();
        e.D.Db.ChangeTracker.Clear();
        Bien(await e.CargarHistoricoAsync(ModoDeImportacion.Apply, true, Fila("2024", "5110102", "5")));
        e.D.Db.BudgetHistory.Where(h => !h.IsDeleted && h.Year == 2024).Should().ContainSingle().Which.AccountId.Should().Be(e.Aseo.Id);
        e.D.Db.BudgetHistory.Count(h => !h.IsDeleted && h.Year == 2025).Should().Be(1, "el año que no viene en el archivo no se toca");
    }

    [Theory]
    [InlineData("2024", "9999", "10", null, "cuenta")]
    [InlineData("2030", "5110101", "10", null, "anio")]
    [InlineData("2024", "5110101", "10", "20", "total")]
    [InlineData("2024", "5110101", "1.234", null, "enero")]
    public async Task Un_error_del_historico_dice_la_fila_y_la_columna(string anio, string cuenta, string? enero, string? total, string columna)
    {
        var r = Bien(await new Escenario().CargarHistoricoAsync(ModoDeImportacion.Review, false, new Dictionary<string, string?> { ["anio"] = anio, ["cuenta"] = cuenta, ["enero"] = enero, ["total"] = total }));
        r.Errors.Should().ContainSingle().Which.Should().Match<ErrorDeFila>(x => x.Row == 2 && x.Column == columna);
    }

    /// <summary>El año pasado: 100 en enero, 300 en diciembre y nada más. Un total de 1.000 se reparte 250 y 750.</summary>
    [Fact]
    public async Task El_presupuesto_desde_archivo_reparte_el_total_segun_la_historia()
    {
        var e = new Escenario();
        e.Historico(2025, e.Papeleria, [100m, .. Enumerable.Repeat((decimal?)0m, 10), 300m]);
        async Task<ImportResultDto> Revisar(string cuenta) => Bien(await new ImportBudgetCommandHandler(e.D.Db,
                e.Ejecutor(PlantillaDePresupuesto.Definicion, new Dictionary<string, string?> { ["cuenta"] = cuenta, ["total"] = "1000", ["distribucion"] = "historica" }), e.D.Alcance, e.D.Clock, e.D.User, e.Emisor, PresupuestoDePrueba.Guarda(e.D))
            .Handle(new ImportBudgetCommand(ModoDeImportacion.Apply, new ArchivoDeImportacion("p.xlsx", [1]), 2027, false, RevisionDePresupuesto.SinPresupuesto), default));

        (await Revisar("5110101")).Applied.Should().BeTrue();
        e.D.Db.BudgetLines.OrderBy(l => l.Month).Select(l => new { l.Month, l.Amount }).ToList().Should().BeEquivalentTo([new { Month = (byte)1, Amount = 250m }, new { Month = (byte)12, Amount = 750m }]);
    }

    [Fact]
    public async Task Un_escenario_nuevo_toma_el_redondeo_de_la_empresa()
    {
        var e = new Escenario();
        (await e.CrearAsync()).RoundTo.Should().Be(1);
        PresupuestoDePrueba.Poner(e.D, IngenIA365ERP.Domain.Accounting.Budgeting.ParametrosDePresupuesto.Redondeo, "1000");
        (await e.CrearAsync("En miles")).RoundTo.Should().Be(1000);
    }
}
