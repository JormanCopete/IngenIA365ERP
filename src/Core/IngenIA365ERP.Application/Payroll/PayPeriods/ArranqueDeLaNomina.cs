using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Payroll.Services;

namespace IngenIA365ERP.Application.Payroll.PayPeriods;

/// <summary>
/// Ningún período de pago empieza antes del arranque de la nómina en el sistema (política
/// <c>ArranqueNominaFecha</c>, la vigente hoy): lo anterior se liquidó por fuera y entra como saldo
/// inicial. Sin política, no hay límite.
/// </summary>
public static class ArranqueDeLaNomina
{
    public const string ErrorCode = "Payroll.PeriodBeforePayrollStart";

    public static async Task<Error?> ValidarAsync(PayrollPolicyReader policies, DateTime start, DateOnly hoy, CancellationToken ct)
    {
        var politicas = await policies.LeerAsync(hoy, ct);
        if (politicas.IsFailure || politicas.Value.ArranqueNominaFecha is not { } arranque) return null;
        if (DateOnly.FromDateTime(start) >= arranque) return null;
        return new Error(ErrorCode,
            $"La nómina arranca en el sistema el {arranque:dd/MM/yyyy}: no se crean períodos que empiecen antes ({start:dd/MM/yyyy}). " +
            "Lo liquidado antes del arranque entra como saldo inicial en Nómina › Saldos iniciales; la fecha de arranque se cambia en Nómina › Políticas.");
    }
}
