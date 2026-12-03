namespace IngenIA365ERP.Shared.Services.Recaudo;

/// <summary>
/// 2026-12-03 (pedido del dueño): cómo dice la caja lo que debe una cuenta con cuota (aportes, ahorro permanente y contractual), igual que un crédito: lo
/// vencido con sus días —desde la cuota más antigua sin pagar— y lo que está por vencer, y después las cuotas por período.
/// </summary>
public static class CuotasDeCuentaEnCaja
{
    /// <summary>El texto secundario de la cuenta en «Lo que puede pagar».</summary>
    public static string Detalle(IReadOnlyCollection<ExigiblePagableDto> cuotas, DateOnly hoy, Func<decimal, string> valor)
    {
        ArgumentNullException.ThrowIfNull(cuotas);
        ArgumentNullException.ThrowIfNull(valor);
        if (cuotas.Count == 0) return "sin cuotas pendientes · consignación libre";
        var vencidas = cuotas.Where(q => q.DueDate < hoy).ToList();
        var partes = new List<string>();
        if (vencidas.Count > 0)
            partes.Add($"vencido {valor(vencidas.Sum(q => q.Pending))} · {hoy.DayNumber - vencidas.Min(q => q.DueDate).DayNumber} días");
        if (vencidas.Count < cuotas.Count)
            partes.Add($"por vencer {valor(cuotas.Where(q => q.DueDate >= hoy).Sum(q => q.Pending))}");
        partes.Add($"{cuotas.Count} cuota(s): " + string.Join(" · ", cuotas.OrderBy(q => q.DueDate).Select(q => $"{q.Period} {valor(q.Pending)}")));
        return string.Join(" · ", partes);
    }
}
