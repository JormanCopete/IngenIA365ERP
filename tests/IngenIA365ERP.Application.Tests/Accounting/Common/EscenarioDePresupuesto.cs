using FluentAssertions;
using IngenIA365ERP.Application.Tests.Common;
using IngenIA365ERP.Application.Accounting.Budgets;
using IngenIA365ERP.Application.Accounting.Posting;
using IngenIA365ERP.Application.Accounting.Reports;
using IngenIA365ERP.Application.Common.Interfaces.Audit;
using IngenIA365ERP.Application.Common.Reports;
using IngenIA365ERP.Application.Tests.Accounting.Common;
using IngenIA365ERP.Domain.Entities.Accounting;
using IngenIA365ERP.Domain.Enums.Accounting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace IngenIA365ERP.Application.Tests.Accounting.Common;

/// <summary>Un plan pequeño con presupuesto y movimientos de valores conocidos, para comprobar los informes con cuentas hechas a mano.</summary>
internal sealed class EscenarioDePresupuesto
{
    public ContabilidadTestData D { get; } = new();
    public AccountingAuditEmitter Emisor { get; }
    public IAuditAppendOnlyWriter Auditoria { get; } = Substitute.For<IAuditAppendOnlyWriter>();

    public ChartOfAccount Clase5 { get; }
    public ChartOfAccount Grupo51 { get; }
    public ChartOfAccount Cuenta5105 { get; }
    public ChartOfAccount Sub510506 { get; }
    public ChartOfAccount Gasto1 { get; }
    public ChartOfAccount Gasto2 { get; }
    public ChartOfAccount Clase4 { get; }
    public ChartOfAccount Ingreso { get; }
    public ChartOfAccount Caja { get; }

    public EscenarioDePresupuesto()
    {
        Emisor = new AccountingAuditEmitter(Auditoria, D.User, D.Clock, NullLogger<AccountingAuditEmitter>.Instance, CooperativaDePrueba.Actual);
        Clase5 = Agrupacion("5", 1, null);
        Grupo51 = Agrupacion("51", 2, Clase5);
        Cuenta5105 = Agrupacion("5105", 3, Grupo51);
        Sub510506 = Agrupacion("510506", 4, Cuenta5105);
        Gasto1 = Movimiento("5105061", Sub510506);
        Gasto2 = Movimiento("5105062", Sub510506);
        Clase4 = Agrupacion("4", 1, null, AccountNature.Credit);
        Ingreso = Movimiento("4135051", Clase4, AccountNature.Credit);
        Caja = D.Cuenta("1105051");
        // Febrero está cerrado en el escenario base; aquí se abre para poder fechar movimientos antes del mes consultado.
        var febrero = D.Db.AccountingPeriods.Single(p => p.Month == 2);
        febrero.Status = PeriodStatus.Open;
        D.Db.SaveChanges();
    }

    private ChartOfAccount Agrupacion(string code, byte level, ChartOfAccount? padre, AccountNature nature = AccountNature.Debit)
    {
        var c = D.Cuenta(code, nature, movimiento: false);
        c.Level = level;
        c.ParentId = padre?.Id;
        D.Db.SaveChanges();
        return c;
    }

    private ChartOfAccount Movimiento(string code, ChartOfAccount padre, AccountNature nature = AccountNature.Debit)
    {
        var c = D.Cuenta(code, nature);
        c.ParentId = padre.Id;
        D.Db.SaveChanges();
        return c;
    }

    public BudgetExecutionQueryHandler Consulta() => new(D.Db, D.Alcance, D.Clock, D.User, Emisor);
    public CreateBudgetCommandHandler Creador() => new(D.Db, D.Alcance, D.Clock, D.User, Emisor, PresupuestoDePrueba.Guarda(D));
    public ApproveBudgetCommandHandler Aprobador() => new(D.Db, D.Alcance, D.Clock, D.User, Emisor, PresupuestoDePrueba.Guarda(D));
    public UpdateBudgetCommandHandler Modificador() => new(D.Db, D.Alcance, D.Clock, D.User, Emisor, PresupuestoDePrueba.Guarda(D));

    public static decimal[] Meses(params (int Mes, decimal Valor)[] porMes)
    {
        var montos = new decimal[12];
        foreach (var (mes, valor) in porMes) montos[mes - 1] = valor;
        return montos;
    }

    /// <summary>Un CG contabilizado: débito a <paramref name="debito"/>, crédito a <paramref name="credito"/>, en la sucursal indicada (la principal si no viene).</summary>
    public async Task ContabilizarAsync(ChartOfAccount debito, ChartOfAccount credito, decimal valor, DateOnly fecha, int? sucursalId = null)
    {
        var r = await D.Poster.PrepareAsync(new PostingRequest("CG", fecha, "Prueba", ContabilidadTestData.Manual(),
        [
            PostingLine.Debito(debito.Id, valor) with { BranchId = sucursalId },
            PostingLine.Credito(credito.Id, valor) with { BranchId = sucursalId },
        ]), CancellationToken.None);
        r.IsSuccess.Should().BeTrue(r.Error?.Message);
        await D.Db.SaveChangesAsync();
    }

    /// <summary>Presupuesto aprobado: Gasto1 100 en enero, febrero y marzo; Gasto2 50 en marzo sólo en Norte; Ingreso 500 en marzo.</summary>
    public async Task PresupuestoAprobadoAsync()
    {
        var r = await Creador().Handle(new CreateBudgetCommand(2026,
        [
            new BudgetLineInput(Gasto1.PublicId, null, null, Meses((1, 100m), (2, 100m), (3, 100m))),
            new BudgetLineInput(Gasto2.PublicId, D.Norte.PublicId, null, Meses((3, 50m))),
            new BudgetLineInput(Ingreso.PublicId, null, null, Meses((3, 500m))),
        ]), CancellationToken.None);
        r.IsSuccess.Should().BeTrue(r.Error?.Message);
        (await Aprobador().Handle(new ApproveBudgetCommand(2026), CancellationToken.None)).IsSuccess.Should().BeTrue();
    }

    /// <summary>
    /// Movimientos: Gasto1 80 en febrero y 120 en marzo (principal) más 30 en marzo en Norte;
    /// Gasto2 10 en marzo en la principal y 5 en Norte; Ingreso 400 en marzo.
    /// </summary>
    public async Task MovimientosAsync()
    {
        await ContabilizarAsync(Gasto1, Caja, 80m, new DateOnly(2026, 2, 10));
        await ContabilizarAsync(Gasto1, Caja, 120m, new DateOnly(2026, 3, 5));
        await ContabilizarAsync(Gasto1, Caja, 30m, new DateOnly(2026, 3, 8), D.Norte.Id);
        await ContabilizarAsync(Gasto2, Caja, 10m, new DateOnly(2026, 3, 9));
        await ContabilizarAsync(Gasto2, Caja, 5m, new DateOnly(2026, 3, 9), D.Norte.Id);
        await ContabilizarAsync(Caja, Ingreso, 400m, ContabilidadTestData.Marzo15);
    }
}
