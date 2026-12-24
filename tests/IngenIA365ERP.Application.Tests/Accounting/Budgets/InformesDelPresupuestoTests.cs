using FluentAssertions;
using IngenIA365ERP.Application.Accounting.Budgets;
using IngenIA365ERP.Application.Accounting.Budgets.Reports;
using IngenIA365ERP.Application.Accounting.Reports;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Reports;
using IngenIA365ERP.Application.Tests.Accounting.Common;
using IngenIA365ERP.Domain.Entities.Accounting;
using IngenIA365ERP.Domain.Entities.Accounting.Transactions;
using IngenIA365ERP.Domain.Enums.Accounting;
using NSubstitute;
using O = IngenIA365ERP.Application.Accounting.Budgets.Reports.OpcionesDelInforme;
using V = IngenIA365ERP.Application.Accounting.Budgets.Reports.VistasDePresupuesto;

namespace IngenIA365ERP.Application.Tests.Accounting.Budgets;

/// <summary>
/// Feature 042, P3: los ocho informes con las cuentas hechas a mano. De enero a marzo: Gasto1 300 contra 230; Gasto2 50 (sólo Norte) contra 5; Ingreso
/// 500 contra 400. Clase 5: 350 contra 235. Resultado: 150 contra 165.
/// </summary>
public class InformesDelPresupuestoTests
{
    private static readonly FiltrosDeInforme EneroAMarzo = new() { From = new DateOnly(2026, 1, 1), To = new DateOnly(2026, 3, 31) };

    private static async Task<EscenarioDePresupuesto> ConDatosAsync()
    {
        var e = new EscenarioDePresupuesto();
        await e.PresupuestoAprobadoAsync();
        await e.MovimientosAsync();
        return e;
    }

    private static Task<Result<TablaExportable>> PedirAsync(EscenarioDePresupuesto e, string vista, O? opciones = null, FiltrosDeInforme? filtros = null) =>
        new BudgetReportQueryHandler(e.D.Db, e.D.Alcance, e.D.Clock, e.D.User, PresupuestoDePrueba.Configuracion(e.D), e.Emisor)
            .Handle(new BudgetReportQuery(vista, opciones ?? new O(), filtros ?? EneroAMarzo), default);

    private static async Task<TablaExportable> TablaAsync(EscenarioDePresupuesto e, string vista, O? opciones = null, FiltrosDeInforme? filtros = null)
    {
        var r = await PedirAsync(e, vista, opciones, filtros);
        r.IsSuccess.Should().BeTrue(r.Error?.Message);
        return r.Value;
    }

    /// <summary>La celda por código de cuenta (vacío: la fila de Resultado) y nombre de columna.</summary>
    private static object? Celda(TablaExportable t, string codigo, string columna)
    {
        var i = t.Columnas.ToList().FindIndex(c => c.Nombre == columna);
        i.Should().BeGreaterThanOrEqualTo(0, $"falta la columna «{columna}»: {string.Join(", ", t.Columnas.Select(c => c.Nombre))}");
        return t.Filas.Single(f => (string)f.Valores[0]! == codigo).Valores[i];
    }

    [Fact]
    public async Task Ejecucion_compara_suma_por_el_plan_y_dice_si_es_favorable()
    {
        var t = await TablaAsync(await ConDatosAsync(), V.Ejecucion);

        Celda(t, "5105061", "Presupuestado").Should().Be(300m);
        Celda(t, "5105061", "Ejecutado").Should().Be(230m);
        Celda(t, "5105061", "Diferencia").Should().Be(-70m);
        Celda(t, "5105061", "% ejecutado").Should().Be(76.67m);
        Celda(t, "5105061", "Efecto").Should().Be("Favorable");
        Celda(t, "5105061", "Estado").Should().Be("En lo previsto");
        Celda(t, "5105062", "Ejecutado").Should().Be(5m, "su presupuesto es sólo de Norte");
        Celda(t, "5", "Presupuestado").Should().Be(350m);
        Celda(t, "5", "Ejecutado").Should().Be(235m);
        Celda(t, "4135051", "Efecto").Should().Be("Desfavorable");
        Celda(t, "4135051", "Estado").Should().Be("Desviada", "20 % menos de ingreso pasa el 10 %");
        Celda(t, "", "Presupuestado").Should().Be(150m);
        Celda(t, "", "Ejecutado").Should().Be(165m);
        t.Filas.Should().NotContain(f => (string)f.Valores[0]! == "1105051", "la caja se mueve, pero nadie la presupuestó");
    }

    [Fact]
    public async Task Las_columnas_salen_en_el_orden_pedido_y_ejecutado_no_se_puede_quitar()
    {
        var t = await TablaAsync(await ConDatosAsync(), V.Ejecucion, filtros: EneroAMarzo with { Columns = "presupuesto-anual,presupuesto" });

        t.Columnas.Select(c => c.Nombre).Take(5).Should().Equal("Código", "Nombre", "Ejecutado", "Ppto. del año", "Presupuestado");
    }

    [Fact]
    public async Task Una_cuenta_contraria_a_su_superior_resta()
    {
        var e = await ConDatosAsync();
        var devolucion = e.D.Cuenta("4175051");
        devolucion.ParentId = e.Clase4.Id;
        e.D.Db.SaveChanges();
        await e.ContabilizarAsync(devolucion, e.Caja, 40m, new DateOnly(2026, 3, 12));

        var t = await TablaAsync(e, V.Ejecucion);

        Celda(t, "4175051", "Ejecutado").Should().Be(40m);
        Celda(t, "4", "Ejecutado").Should().Be(360m);
        Celda(t, "", "Ejecutado").Should().Be(125m);
    }

    [Fact]
    public async Task Lo_de_antes_de_la_apertura_solo_entra_si_se_pide()
    {
        var e = await ConDatosAsync();
        var tipo = e.D.Db.VoucherTypes.Single(v => v.Code == "AP");
        e.D.Db.AccountingDocuments.Add(new AccountingDocument
        {
            VoucherTypeId = tipo.Id, Number = 1, Date = new DateOnly(2026, 1, 31), Status = DocumentStatus.Posted, Kind = DocumentKind.Opening, OriginModule = "CNT", Description = "apertura",
            RegisteredBy = "test", CreatedBy = "test",
            Lines = [new JournalEntry { LineNumber = 1, AccountId = e.Gasto1.Id, BranchId = e.D.Principal.Id, Debit = 60m, Date = new DateOnly(2026, 1, 31), IsPosted = true, CreatedBy = "test" }],
        });
        e.D.Db.SaveChanges();

        Celda(await TablaAsync(e, V.Ejecucion), "5105061", "Ejecutado").Should().Be(230m);
        var con = await TablaAsync(e, V.Ejecucion, new O { IncludeOpening = true });
        Celda(con, "5105061", "Antes de la apertura").Should().Be(60m);
        Celda(con, "5105061", "Ejecutado").Should().Be(290m);
        var soloMarzo = await TablaAsync(e, V.Ejecucion, new O { IncludeOpening = true }, EneroAMarzo with { From = new DateOnly(2026, 3, 1) });
        Celda(soloMarzo, "5105061", "Ejecutado").Should().Be(150m, "la apertura no se puede partir por meses");
    }

    [Fact]
    public async Task Por_sucursal_lo_que_es_de_toda_la_empresa_sale_aparte()
    {
        var e = await ConDatosAsync();
        var t = await TablaAsync(e, V.Ejecucion, filtros: EneroAMarzo with { Branch = e.D.Norte.PublicId });

        Celda(t, "5105061", "Presupuestado").Should().Be(0m);
        Celda(t, "5105061", "Ejecutado").Should().Be(30m);
        Celda(t, "5105062", "Presupuestado").Should().Be(50m);
        var bloque = t.Bloques!.Single(b => b.Titulo.StartsWith("Sin asignar", StringComparison.Ordinal));
        bloque.Filas.Single(f => (string)f.Valores[0]! == "5105061").Valores[2].Should().Be(300m);
    }

    [Fact]
    public async Task Quien_solo_ve_una_sucursal_no_recibe_lo_de_las_demas()
    {
        var e = await ConDatosAsync();
        e.D.Alcance.ObtenerAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult(new AlcanceDeSucursales(true, new HashSet<int> { e.D.Principal.Id }, null)));

        var t = await TablaAsync(e, V.Ejecucion);

        Celda(t, "5105061", "Ejecutado").Should().Be(200m);
        t.Filas.Should().NotContain(f => (string)f.Valores[0]! == "5105062" && !0m.Equals(f.Valores[2]), "su presupuesto es de Norte");
    }

    [Fact]
    public async Task Mes_a_mes_pone_cada_mes_en_su_columna()
    {
        var t = await TablaAsync(await ConDatosAsync(), V.MesAMes);
        Celda(t, "5105061", "Febrero").Should().Be(80m);
        Celda(t, "5105061", "Marzo").Should().Be(150m);
        Celda(t, "5105061", "Total").Should().Be(230m);

        var d = await TablaAsync(await ConDatosAsync(), V.MesAMes, new O { Measure = O.Diferencia });
        Celda(d, "5105061", "Febrero").Should().Be(-20m);
        Celda(d, "5105061", "Total").Should().Be(-70m);
    }

    [Fact]
    public async Task Desviaciones_van_de_mayor_a_menor_con_su_explicacion()
    {
        var e = await ConDatosAsync();
        e.D.Db.BudgetNotes.Add(new BudgetNote { Year = 2026, Month = 3, AccountId = e.Ingreso.Id, Text = "Un cliente aplazó", CreatedBy = "test" });
        e.D.Db.SaveChanges();

        var t = await TablaAsync(e, V.Desviaciones);
        t.Filas.Select(f => f.Valores[0]).Should().Equal("4135051", "5105061", "5105062");
        Celda(t, "4135051", "Dif. %").Should().Be(-20m);
        Celda(t, "4135051", "Explicación").Should().Be("marzo: Un cliente aplazó");

        (await TablaAsync(e, V.Desviaciones, new O { MinAmount = 71m })).Filas.Select(f => f.Valores[0]).Should().Equal("4135051");
        (await TablaAsync(e, V.Desviaciones, new O { Show = O.Desviadas })).Filas.Select(f => f.Valores[0]).Should().Equal("4135051");
    }

    [Fact]
    public async Task El_cierre_se_completa_con_lo_presupuestado_o_con_la_tendencia()
    {
        var e = await ConDatosAsync();
        var actual = await e.Modificador().Handle(new UpdateBudgetCommand(2026,
            [new BudgetLineInput(e.Gasto1.PublicId, null, null, EscenarioDePresupuesto.Meses((1, 100m), (2, 100m), (3, 100m), (4, 40m), (12, 10m)))], "Faltaban meses"), default);
        actual.IsSuccess.Should().BeTrue(actual.Error?.Message);

        var restante = await TablaAsync(e, V.Cierre);
        Celda(restante, "5105061", "Ejecutado a la fecha").Should().Be(230m);
        Celda(restante, "5105061", "Por venir").Should().Be(50m);
        Celda(restante, "5105061", "Cierre estimado").Should().Be(280m);
        Celda(restante, "5105061", "Diferencia").Should().Be(-70m);

        // Se empezó a contabilizar en febrero: 230 en 2 meses son 115, por los 9 que faltan.
        var tendencia = await TablaAsync(e, V.Cierre, new O { ClosingMethod = O.Tendencia });
        Celda(tendencia, "5105061", "Por venir").Should().Be(1_035m);
        Celda(tendencia, "5105061", "Cierre estimado").Should().Be(1_265m);
    }

    [Fact]
    public async Task Contra_anios_anteriores_usa_el_historico_y_avisa_lo_incompleto()
    {
        var e = await ConDatosAsync();
        e.D.Db.BudgetHistory.AddRange(Enumerable.Range(1, 12).Select(m => new BudgetHistory { Year = 2025, Month = (byte)m, AccountId = e.Gasto1.Id, Amount = 20m, FileName = "h.xlsx", CreatedBy = "test" }));
        e.D.Db.SaveChanges();

        var t = await TablaAsync(e, V.AniosAnteriores, new O { Years = 2 });

        Celda(t, "5105061", "Ejecutado 2024").Should().Be(0m);
        Celda(t, "5105061", "Ejecutado 2025").Should().Be(240m);
        Celda(t, "5105061", "Diferencia con 2025").Should().Be(60m);
        Celda(t, "5105061", "Dif. %").Should().Be(25m);
        t.Notas.Should().Contain(n => n.Contains("2024 sin información"));
    }

    [Fact]
    public async Task Por_sucursal_pone_una_columna_por_cada_una()
    {
        var t = await TablaAsync(await ConDatosAsync(), V.PorDimension);
        Celda(t, "5105061", "Principal").Should().Be(200m);
        Celda(t, "5105061", "Norte").Should().Be(30m);
        Celda(t, "5105061", "Total").Should().Be(230m);

        var ppto = await TablaAsync(await ConDatosAsync(), V.PorDimension, new O { Measure = O.Presupuestado });
        Celda(ppto, "5105061", "Sin asignar").Should().Be(300m);
        Celda(ppto, "5105062", "Norte").Should().Be(50m);
    }

    [Fact]
    public async Task Comparativo_dice_que_cambio_entre_dos_versiones()
    {
        var e = await ConDatosAsync();
        (await PedirAsync(e, V.Comparativo)).Error!.Code.Should().Be("Accounting.BudgetReport.NothingToCompare");
        (await e.Modificador().Handle(new UpdateBudgetCommand(2026,
            [new BudgetLineInput(e.Gasto1.PublicId, null, null, EscenarioDePresupuesto.Meses((1, 120m), (2, 120m), (3, 120m)))], "Subió el arriendo"), default)).IsSuccess.Should().BeTrue();

        var t = await TablaAsync(e, V.Comparativo);

        Celda(t, "5105061", "Antes").Should().Be(300m);
        Celda(t, "5105061", "Ahora").Should().Be(360m);
        Celda(t, "5105061", "Cambio").Should().Be(60m);
        Celda(t, "5105061", "Cambio %").Should().Be(20m);
        Celda(t, "4135051", "Cambio").Should().Be(-500m);
        t.Notas.Should().Contain(n => n.Contains("Subió el arriendo"));
    }

    [Fact]
    public async Task El_aprobado_es_el_documento_resumido_con_sus_firmas()
    {
        var t = await TablaAsync(await ConDatosAsync(), V.Aprobado);

        t.Titulo.Should().Be("Presupuesto 2026");
        Celda(t, "5105", "Total del año").Should().Be(350m);
        t.Filas.Should().NotContain(f => (string)f.Valores[0]! == "5105061");
        t.Bloques!.Should().Contain(b => b.Titulo == "Firmas");
    }

    [Fact]
    public async Task Un_anio_sin_presupuesto_responde_en_cero_y_lo_dice()
    {
        var e = new EscenarioDePresupuesto();
        await e.MovimientosAsync();

        var t = await TablaAsync(e, V.Ejecucion);

        Celda(t, "5105061", "Presupuestado").Should().Be(0m);
        Celda(t, "5105061", "Estado").Should().Be("Sin presupuesto");
        t.Notas.Should().Contain(n => n.Contains("no tiene presupuesto"));
    }

    [Fact]
    public async Task Todos_los_informes_salen_por_el_total_del_anio_futuro()
    {
        var e = await ConDatosAsync();
        foreach (var v in V.Todas.Where(v => v.Clave != V.Comparativo))
            (await PedirAsync(e, v.Clave, filtros: new() { From = new DateOnly(2027, 1, 1), To = new DateOnly(2027, 12, 31) })).IsSuccess.Should().BeTrue(v.Nombre);
    }
}
