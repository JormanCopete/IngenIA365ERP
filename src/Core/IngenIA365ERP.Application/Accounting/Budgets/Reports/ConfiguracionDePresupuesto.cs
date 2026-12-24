using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Parameters;
using IngenIA365ERP.Domain.Accounting.Budgeting;
using P = IngenIA365ERP.Domain.Accounting.Budgeting.ParametrosDePresupuesto;

namespace IngenIA365ERP.Application.Accounting.Budgets.Reports;

public sealed record ReglasDelPresupuesto(bool ExigeOtroAprobador, bool UsaResponsables, UmbralesDePresupuesto Umbrales, int Redondeo);

/// <summary>El único lector de los parámetros del presupuesto, a la fecha de hoy. (nuevo)</summary>
public sealed class ConfiguracionDePresupuesto(ILectorDeParametros parametros, IDateTimeService clock)
{
    public async Task<Result<ReglasDelPresupuesto>> LeerAsync(CancellationToken ct)
    {
        var hoy = clock.HoyLocal;
        var otro = await parametros.LeerComoAsync<bool>(P.Modulo, P.ExigeOtroAprobador, hoy, ct: ct);
        var responsables = await parametros.LeerComoAsync<bool>(P.Modulo, P.UsaResponsables, hoy, ct: ct);
        var atencion = await parametros.LeerComoAsync<decimal>(P.Modulo, P.UmbralDeAtencion, hoy, ct: ct);
        var desviacion = await parametros.LeerComoAsync<decimal>(P.Modulo, P.UmbralDeDesviacion, hoy, ct: ct);
        var minima = await parametros.LeerComoAsync<decimal>(P.Modulo, P.DesviacionMinima, hoy, ct: ct);
        var redondeo = await parametros.LeerComoAsync<string>(P.Modulo, P.Redondeo, hoy, ct: ct);
        foreach (var leido in new Result[] { otro, responsables, atencion, desviacion, minima, redondeo })
            if (leido.IsFailure) return Result.Failure<ReglasDelPresupuesto>(leido.Error);
        return Result.Success(new ReglasDelPresupuesto(otro.Value, responsables.Value,
            new UmbralesDePresupuesto(atencion.Value, desviacion.Value, minima.Value), int.TryParse(redondeo.Value, out var r) ? r : 1));
    }
}
