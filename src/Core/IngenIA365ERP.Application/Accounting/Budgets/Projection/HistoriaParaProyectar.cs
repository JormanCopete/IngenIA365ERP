using IngenIA365ERP.Application.Accounting.Reports;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Domain.Accounting.Budgeting;
using IngenIA365ERP.Domain.Enums.Accounting;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Accounting.Budgets.Projection;

public readonly record struct ClaveDeProyeccion(int Cuenta, int? Sucursal, int? Centro);

public sealed record PedidoDeHistoria(int DesdeAnio, DateOnly Hasta, BudgetDetail Detalle)
{
    public IReadOnlySet<(int Anio, int Mes)> MesesExcluidos { get; init; } = new HashSet<(int, int)>();
    public IReadOnlyList<long> ComprobantesExcluidos { get; init; } = [];
}

/// <summary>Los años de una cuenta y de dónde salieron: libro, apertura o histórico.</summary>
public sealed record HistoriaDeCuenta(IReadOnlyList<HistoriaDelAnio> Anios, IReadOnlyList<string> Fuentes, IReadOnlyList<string> Notas);

/// <summary>
/// Lo que se sabe de cada cuenta en los años anteriores (feature 042, plan §5.1). Un mes sale de una sola fuente: el libro; si el libro empezó con una
/// apertura a mitad de año, el acumulado de esa apertura cuenta como los meses transcurridos; y lo que falte, del histórico cargado. El histórico con el
/// detalle de todos los meses de la apertura la reemplaza, porque dice lo mismo mes a mes. Un mes sin dato queda nulo: no es cero.
/// </summary>
public static class HistoriaParaProyectar
{
    public const string Libro = "libro", Apertura = "apertura", Historico = "histórico";

    /// <summary>Ingresos, gastos y costos: en una apertura su saldo es lo movido en el año. El de las demás cuentas viene de años atrás.</summary>
    public static readonly string[] ClasesDeResultado = ["4", "5", "6", "7"];

    public static bool EsDeResultado(string codigo) => codigo.Length > 0 && ClasesDeResultado.Contains(codigo[..1]);

    /// <summary>El primer mes que el libro cubre por completo y, si empezó con una apertura, el año y los meses que ella resume.</summary>
    private sealed record Inicio(int Anio, int Mes, int AnioDeApertura, int MesesDeApertura)
    {
        public bool Cubre(int anio, int mes) => anio * 12 + mes >= Anio * 12 + Mes;
        public bool EnApertura(int anio, int mes) => anio == AnioDeApertura && mes <= MesesDeApertura;
    }

    public static async Task<IReadOnlyDictionary<ClaveDeProyeccion, HistoriaDeCuenta>> LeerAsync(IApplicationDbContext db, JerarquiaDelPlan plan, PedidoDeHistoria pedido, CancellationToken ct)
    {
        var inicio = await InicioDelLibroAsync(db, ct);
        var desde = new DateOnly(pedido.DesdeAnio, 1, 1);
        var excluidos = pedido.ComprobantesExcluidos.ToList();

        var movimientos = await db.JournalEntries.AsNoTracking()
            .Where(e => e.IsPosted && e.Date >= desde && e.Date <= pedido.Hasta && !excluidos.Contains(e.DocumentId)
                        && e.Document!.Kind != DocumentKind.Opening && e.Document.Kind != DocumentKind.Closing)
            .GroupBy(e => new { e.AccountId, e.BranchId, e.CostCenterId, e.Date.Year, e.Date.Month })
            .Select(g => new { g.Key.AccountId, g.Key.BranchId, g.Key.CostCenterId, g.Key.Year, g.Key.Month, Debitos = g.Sum(e => e.Debit), Creditos = g.Sum(e => e.Credit) })
            .ToListAsync(ct);
        // Sólo la apertura que rige: una reversada y su reversa se anulan entre sí y pueden tener fechas distintas.
        var aperturas = inicio is not { MesesDeApertura: > 0 } || inicio.AnioDeApertura < pedido.DesdeAnio
            ? []
            : await db.JournalEntries.AsNoTracking()
                .Where(e => e.IsPosted && e.Document!.Kind == DocumentKind.Opening && e.Document.Status == DocumentStatus.Posted && e.Document.ReversesDocumentId == null
                            && ClasesDeResultado.Contains(e.Account!.Code.Substring(0, 1)))
                .GroupBy(e => new { e.AccountId, e.BranchId, e.CostCenterId })
                .Select(g => new { g.Key.AccountId, g.Key.BranchId, g.Key.CostCenterId, Debitos = g.Sum(e => e.Debit), Creditos = g.Sum(e => e.Credit) })
                .ToListAsync(ct);
        var cargado = await db.BudgetHistory.AsNoTracking().Where(h => !h.IsDeleted && h.Year >= pedido.DesdeAnio && h.Year <= pedido.Hasta.Year)
            .Select(h => new { h.Year, h.Month, h.AccountId, h.BranchId, h.CostCenterId, h.Amount }).ToListAsync(ct);

        ClaveDeProyeccion Clave(int cuenta, int? sucursal, int? centro) => pedido.Detalle switch
        {
            BudgetDetail.Company => new(cuenta, null, null),
            BudgetDetail.Branch => new(cuenta, sucursal, null),
            _ => new(cuenta, sucursal, centro),
        };
        decimal Neto(int cuenta, decimal debitos, decimal creditos) => (plan.PorId(cuenta)?.Nature ?? AccountNature.Debit) == AccountNature.Debit ? debitos - creditos : creditos - debitos;

        var delLibro = new Dictionary<(ClaveDeProyeccion, int, int), decimal>();
        foreach (var m in movimientos) Sumar(delLibro, (Clave(m.AccountId, m.BranchId, m.CostCenterId), m.Year, m.Month), Neto(m.AccountId, m.Debitos, m.Creditos));
        var deApertura = new Dictionary<ClaveDeProyeccion, decimal>();
        foreach (var a in aperturas) Sumar(deApertura, Clave(a.AccountId, a.BranchId, a.CostCenterId), Neto(a.AccountId, a.Debitos, a.Creditos));
        var historico = new Dictionary<(ClaveDeProyeccion, int, int), decimal>(); // mes 0: sólo el total del año
        foreach (var h in cargado) Sumar(historico, (Clave(h.AccountId, h.BranchId, h.CostCenterId), h.Year, h.Month ?? 0), h.Amount);

        // Una apertura sin cuentas de resultado (31 de diciembre) no dice nada del año: sus meses quedan sin dato.
        var hayApertura = deApertura.Values.Any(v => v != 0m);
        var claves = delLibro.Keys.Select(k => k.Item1).Concat(deApertura.Keys).Concat(historico.Keys.Select(k => k.Item1)).Distinct();
        return claves.ToDictionary(c => c, c =>
        {
            var fuentes = new List<string>();
            var notas = new List<string>();
            var anios = Enumerable.Range(pedido.DesdeAnio, pedido.Hasta.Year - pedido.DesdeAnio + 1).Select(ElAnio).OfType<HistoriaDelAnio>().ToList();
            return new HistoriaDeCuenta(anios, fuentes.Distinct().ToList(), notas);

            HistoriaDelAnio? ElAnio(int anio)
            {
                var meses = new decimal?[MotorDeProyeccion.Meses];
                decimal? DelHistorico(int mes) => historico.TryGetValue((c, anio, mes), out var v) ? v : null;
                decimal DelMes(int mes) => delLibro.GetValueOrDefault((c, anio, mes));
                bool Excluido(int mes) => pedido.MesesExcluidos.Contains((anio, mes));

                var (acumulado, resumidos) = (0m, 0);
                var esElDeApertura = hayApertura && inicio is not null && inicio.AnioDeApertura == anio && EsDeResultado(plan.PorId(c.Cuenta)?.Code ?? string.Empty);
                if (esElDeApertura)
                {
                    // Lo que se registró después con fecha anterior al corte también es de esos meses.
                    var total = deApertura.GetValueOrDefault(c) + Enumerable.Range(1, inicio!.MesesDeApertura).Sum(DelMes);
                    var detalle = Enumerable.Range(1, inicio.MesesDeApertura).Select(DelHistorico).ToList();
                    if (detalle.All(d => d is not null))
                    {
                        for (var i = 0; i < detalle.Count; i++) meses[i] = Excluido(i + 1) ? null : detalle[i];
                        fuentes.Add(Historico);
                        if (detalle.Sum() != total) notas.Add($"El histórico de {anio} suma {detalle.Sum():N0} hasta el corte y la apertura {total:N0}: se usó el histórico.");
                    }
                    else if (total == 0m) for (var i = 0; i < inicio.MesesDeApertura; i++) meses[i] = Excluido(i + 1) ? null : 0m;
                    else
                    {
                        (acumulado, resumidos) = (total, inicio.MesesDeApertura);
                        fuentes.Add(Apertura);
                    }
                }

                for (var mes = 1; mes <= MotorDeProyeccion.Meses; mes++)
                {
                    if (Excluido(mes) || (esElDeApertura && inicio!.EnApertura(anio, mes))) continue;
                    var enElRango = new DateOnly(anio, mes, 1) <= pedido.Hasta;
                    if (enElRango && inicio is not null && inicio.Cubre(anio, mes))
                    {
                        meses[mes - 1] = DelMes(mes);
                        fuentes.Add(Libro);
                    }
                    else if (enElRango && DelHistorico(mes) is { } valor)
                    {
                        meses[mes - 1] = valor;
                        fuentes.Add(Historico);
                    }
                }

                if (DelHistorico(0) is { } anual)
                {
                    if (meses.All(m => m is null) && resumidos == 0)
                    {
                        (acumulado, resumidos) = (anual, MotorDeProyeccion.Meses);
                        fuentes.Add(Historico);
                    }
                    else notas.Add($"El histórico de {anio} sólo trae el total del año y ya hay meses de otra fuente: no se usó.");
                }
                return meses.All(m => m is null) && resumidos == 0 ? null : new HistoriaDelAnio(anio, meses, acumulado, resumidos);
            }
        });
    }

    private static async Task<Inicio?> InicioDelLibroAsync(IApplicationDbContext db, CancellationToken ct)
    {
        var apertura = await db.AccountingDocuments.AsNoTracking()
            .Where(d => !d.IsDeleted && d.Kind == DocumentKind.Opening && d.Status == DocumentStatus.Posted && d.ReversesDocumentId == null)
            .Select(d => (DateOnly?)d.Date).MaxAsync(ct);
        if (apertura is { } fecha)
        {
            // Los meses que ya habían terminado en el corte.
            var terminados = fecha.AddDays(1).Month == fecha.Month ? fecha.Month - 1 : fecha.Month;
            var siguiente = new DateOnly(fecha.Year, 1, 1).AddMonths(terminados);
            return new Inicio(siguiente.Year, siguiente.Month, fecha.Year, terminados);
        }
        var primero = await db.JournalEntries.AsNoTracking().Where(e => e.IsPosted).Select(e => (DateOnly?)e.Date).MinAsync(ct);
        return primero is { } p ? new Inicio(p.Year, p.Month, 0, 0) : null;
    }

    private static void Sumar<TClave>(Dictionary<TClave, decimal> d, TClave clave, decimal valor) where TClave : notnull => d[clave] = d.GetValueOrDefault(clave) + valor;
}
