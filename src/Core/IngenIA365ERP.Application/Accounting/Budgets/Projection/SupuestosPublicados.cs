using IngenIA365ERP.Application.Common.Integration.Payroll;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.NationalValues;
using IngenIA365ERP.Application.Common.Taxation;
using IngenIA365ERP.Domain.Common.NationalValues;
using IngenIA365ERP.Domain.Enums.Accounting;

namespace IngenIA365ERP.Application.Accounting.Budgets.Projection;

/// <summary>Lo que ya está publicado y registrado en la empresa para un supuesto. <c>Value</c> nulo: el del año nuevo todavía no está.</summary>
public sealed record SupuestoPublicado(BudgetFactor Kind, decimal? BaseValue, decimal? Value, string? Source);

/// <summary>
/// Los supuestos de la proyección que la empresa ya tiene (feature 042, plan §5.3): salario mínimo y auxilio de transporte, de los parámetros
/// legales de Nómina; la UVT, de su lector; el IPC, de los valores nacionales. Nada se inventa: lo que falta queda vacío y se escribe como estimado.
/// </summary>
public sealed class SupuestosPublicados(IParametrosLegalesPorAnio legales, IValorUvt uvt, IValoresNacionales valores)
{
    /// <summary>La serie con la variación anual del IPC, la misma que usa la revalorización de aportes.</summary>
    public const string SerieAnualDelIpc = "ANUAL";

    public async Task<IReadOnlyList<SupuestoPublicado>> LeerAsync(int anio, CancellationToken ct)
    {
        var delAnio = await legales.LeerAsync(anio, ct);
        static SupuestoPublicado De(BudgetFactor factor, ValorLegalDelAnio v) => new(factor, v.Anterior, v.Nuevo, v.Fuente);
        return [await IpcAsync(anio, ct), De(BudgetFactor.MinimumWage, delAnio.SalarioMinimo), De(BudgetFactor.TransportAllowance, delAnio.AuxilioDeTransporte), await UvtAsync(anio, ct)];
    }

    /// <summary>La UVT rige desde enero. Si en enero todavía rige la del año anterior, la nueva no se ha registrado.</summary>
    private async Task<SupuestoPublicado> UvtAsync(int anio, CancellationToken ct)
    {
        var (anterior, nueva) = (await uvt.LeerAsync(new DateOnly(anio - 1, 12, 31), ct), await uvt.LeerAsync(new DateOnly(anio, 1, 31), ct));
        UvtVigente? Del(Result<UvtVigente> r, int a) => r.IsSuccess && r.Value.VigenteDesde.Year == a ? r.Value : null;
        var actual = Del(nueva, anio);
        return new(BudgetFactor.Uvt, Del(anterior, anio - 1)?.Valor, actual?.Valor, actual?.Fuente);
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
