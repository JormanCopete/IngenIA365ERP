using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.NationalValues;
using IngenIA365ERP.Domain.Common.NationalValues;
using IngenIA365ERP.Domain.Enums.Accounting;
using IngenIA365ERP.Domain.Payroll.Calculation;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Accounting.Budgets.Projection;

/// <summary>Lo que ya está publicado y registrado en la empresa para un supuesto. <c>Value</c> nulo: el del año nuevo todavía no está.</summary>
public sealed record SupuestoPublicado(BudgetFactor Kind, decimal? BaseValue, decimal? Value, string? Source);

/// <summary>
/// Los supuestos de la proyección que la empresa ya tiene (feature 042, plan §5.3): salario mínimo, auxilio de transporte y UVT, de los parámetros legales;
/// IPC, de los valores nacionales. Nada se inventa: lo que falta queda vacío y se escribe como estimado.
/// </summary>
public sealed class SupuestosPublicados(IApplicationDbContext db, IValoresNacionales valores)
{
    /// <summary>La serie con la variación anual del IPC, la misma que usa la revalorización de aportes.</summary>
    public const string SerieAnualDelIpc = "ANUAL";

    private static readonly (BudgetFactor Factor, string Codigo)[] Legales =
        [(BudgetFactor.MinimumWage, LegalParameterCodes.Smmlv), (BudgetFactor.TransportAllowance, LegalParameterCodes.TransportAllowance), (BudgetFactor.Uvt, LegalParameterCodes.Uvt)];

    public async Task<IReadOnlyList<SupuestoPublicado>> LeerAsync(int anio, CancellationToken ct)
    {
        var codigos = Legales.Select(l => l.Codigo).ToList();
        var (inicio, fin) = (new DateTime(anio - 1, 1, 1), new DateTime(anio, 12, 31));
        var vigencias = await db.PayrollLegalParameters.AsNoTracking()
            .Where(p => !p.IsDeleted && codigos.Contains(p.Code) && p.Value != null && p.ValidFrom >= inicio && p.ValidFrom <= fin)
            .Select(p => new { p.Code, p.Value, p.ValidFrom, p.Source }).ToListAsync(ct);

        var supuestos = new List<SupuestoPublicado> { await IpcAsync(anio, ct) };
        foreach (var (factor, codigo) in Legales)
        {
            // La última del año base y la que empieza en el año nuevo; una del año base que sigue vigente no es el dato nuevo.
            var anterior = vigencias.Where(v => v.Code == codigo && v.ValidFrom.Year == anio - 1).MaxBy(v => v.ValidFrom);
            var nuevo = vigencias.Where(v => v.Code == codigo && v.ValidFrom.Year == anio).MinBy(v => v.ValidFrom);
            supuestos.Add(new(factor, anterior?.Value, nuevo?.Value, nuevo?.Source));
        }
        return supuestos;
    }

    /// <summary>La variación del año base completo, que se publica en enero. Un dato de un mes anterior no se da por el del año.</summary>
    private async Task<SupuestoPublicado> IpcAsync(int anio, CancellationToken ct)
    {
        var fecha = new DateOnly(anio, 1, 31);
        var valor = (await valores.LeerSerieAsync(CodigosDeValorNacional.Ipc, SerieAnualDelIpc, fecha, fecha, ct: ct)).En(fecha);
        var delAnio = valor is { Valor: not null } && (valor.ReferenceDate ?? valor.ValidFrom) >= new DateOnly(anio - 1, 12, 1);
        return delAnio ? new(BudgetFactor.Ipc, null, valor!.Valor * 100m, valor.Fuente) : new(BudgetFactor.Ipc, null, null, null);
    }
}
