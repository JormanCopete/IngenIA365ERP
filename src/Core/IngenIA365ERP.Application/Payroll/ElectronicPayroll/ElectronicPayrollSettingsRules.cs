using IngenIA365ERP.Domain.Entities.Payroll.ElectronicPayroll;

namespace IngenIA365ERP.Application.Payroll.ElectronicPayroll;

/// <summary>Lo que la habilitación necesita para poder transmitir. Los secretos no se piden: viven en el Secret de la plataforma.</summary>
public static class ElectronicPayrollSettingsRules
{
    public static IReadOnlyList<string> Missing(ElectronicPayrollSettings? s)
    {
        var faltan = new List<string>();
        if (s?.ConectaTenantId is not { } tenant || tenant == Guid.Empty) faltan.Add("el identificador de la cooperativa en Conecta");
        if (string.IsNullOrWhiteSpace(s?.ServiceEndpointKey)) faltan.Add("el servicio de Conecta");
        if (string.IsNullOrWhiteSpace(s?.PayrollPrefix)) faltan.Add("el prefijo de nómina");
        if (string.IsNullOrWhiteSpace(s?.AdjustmentPrefix)) faltan.Add("el prefijo de notas de ajuste");
        return faltan;
    }
}
