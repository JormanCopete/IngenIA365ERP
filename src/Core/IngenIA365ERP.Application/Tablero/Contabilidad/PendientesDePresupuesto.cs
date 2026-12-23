using IngenIA365ERP.Application.Accounting.Budgets.Reports;
using IngenIA365ERP.Application.Accounting.Reports;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Domain.Enums.Accounting;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Tablero.Contabilidad;

/// <summary>Presupuestos enviados que esperan aprobación (feature 042). Sin responsables encendidos no hay envío y no cuenta nada.</summary>
public sealed class PresupuestosPorAprobar(IApplicationDbContext db) : IPendienteDelTablero
{
    public DefinicionDePendiente Definicion { get; } = new("contabilidad.presupuesto-por-aprobar", "Presupuestos por aprobar", "Contabilidad", "Accounting.Budget.Approve", "/contabilidad/presupuesto");

    public Task<int> ContarAsync(ContextoDeIndicador contexto, CancellationToken ct) =>
        db.Budgets.AsNoTracking().CountAsync(b => !b.IsDeleted && b.Status == BudgetStatus.Draft && b.SubmittedAt != null, ct);
}

/// <summary>
/// La alerta de desviación (feature 042): las cuentas que piden atención en el último mes terminado, con los umbrales de la empresa. Es la misma
/// consulta del informe, así que el número es el de sus renglones. Sólo se calcula si el año tiene un presupuesto aprobado.
/// </summary>
public sealed class CuentasDesviadasDelPresupuesto(IApplicationDbContext db, ISender sender) : IPendienteDelTablero
{
    public DefinicionDePendiente Definicion { get; } = new("contabilidad.presupuesto-desviado", "Cuentas desviadas del presupuesto el mes pasado", "Contabilidad", "Accounting.Budget.View",
        "/contabilidad/presupuesto?pestana=informes&vista=deviations");

    public async Task<int> ContarAsync(ContextoDeIndicador contexto, CancellationToken ct)
    {
        var hasta = new DateOnly(contexto.Hoy.Year, contexto.Hoy.Month, 1).AddDays(-1);
        if (!await db.Budgets.AsNoTracking().AnyAsync(b => !b.IsDeleted && b.Status == BudgetStatus.Approved && b.FiscalYear!.Year == hasta.Year, ct)) return 0;
        var r = await sender.Send(new BudgetReportQuery(VistasDePresupuesto.Desviaciones, new OpcionesDelInforme { Show = OpcionesDelInforme.Desviadas },
            new FiltrosDeInforme { From = new DateOnly(hasta.Year, hasta.Month, 1), To = hasta }), ct);
        return r.IsSuccess ? r.Value.Filas.Count : 0;
    }
}
