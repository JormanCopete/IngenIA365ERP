using IngenIA365ERP.Application.Common.Parameters;
using IngenIA365ERP.Domain.Enums.Accounting;
using IngenIA365ERP.Domain.Lending.Parameters;

namespace IngenIA365ERP.Application.AjustesDeCartera;

/// <summary>Por qué una cuenta del plan no sirve para una línea contable de la nota de ajuste. (nuevo)</summary>
public enum RechazoDeCuentaDeAjuste
{
    Inactiva,
    NoDeMovimiento,
    NoHabilitada,
}

/// <summary>
/// 2026-12-20 (feature 035, pedido del dueño): <b>qué cuenta del plan sirve</b> para una línea contable de la nota de ajuste, en un solo sitio. De fábrica: de
/// movimiento, activa y habilitada para el módulo «Ajustes de cartera». Con el parámetro de Cartera <see cref="ParametrosDeCartera.AjustesCualquierCuentaDelPlan"/>
/// en «Sí» a la fecha valor de la nota, cualquier auxiliar del plan: sólo se exige que sea de movimiento (y no borrada, que nadie la encuentra). Lo consultan el
/// buscador de cuentas, las consultas de saldos de la línea, la validación al salir del campo, la revisión y la cuenta que propone el motivo; el comprobante lo
/// pide al contrato contable con <c>PostingRequest.CualquierCuentaEnAjustes</c>, que perdona sólo las líneas del módulo Ajustes. (nuevo)
/// </summary>
public static class CuentaDeAjuste
{
    /// <summary>¿El parámetro <c>Ajustes.CualquierCuentaDelPlan</c> está en «Sí» a la fecha? Si no se puede leer, «No»: las reglas de siempre.</summary>
    public static async Task<bool> CualquierCuentaDelPlanAsync(ILectorDeParametros lector, DateOnly fecha, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(lector);
        var leido = await lector.LeerComoAsync<bool>(ParametrosDeCartera.Modulo, ParametrosDeCartera.AjustesCualquierCuentaDelPlan, fecha, ct: ct);
        return leido.IsSuccess && leido.Value;
    }

    /// <summary>Por qué no sirve la cuenta, o nulo si sirve. Con <paramref name="cualquierCuenta"/> sólo se mira que sea de movimiento.</summary>
    public static RechazoDeCuentaDeAjuste? Rechazo(bool activa, bool deMovimiento, AccountingModules habilitada, bool cualquierCuenta)
    {
        if (cualquierCuenta) return deMovimiento ? null : RechazoDeCuentaDeAjuste.NoDeMovimiento;
        if (!activa) return RechazoDeCuentaDeAjuste.Inactiva;
        if (!deMovimiento) return RechazoDeCuentaDeAjuste.NoDeMovimiento;
        if (!habilitada.HasFlag(AccountingModules.Adjustments)) return RechazoDeCuentaDeAjuste.NoHabilitada;
        return null;
    }
}
