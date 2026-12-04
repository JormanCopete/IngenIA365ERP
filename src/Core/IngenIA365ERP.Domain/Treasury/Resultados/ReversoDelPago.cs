using IngenIA365ERP.Domain.Enums.Treasury;

namespace IngenIA365ERP.Domain.Treasury.Resultados;

/// <summary>
/// Feature 034, D-04 (2026-12-04, pedido del dueño): qué pago confirmado se puede reversar por error, pura. Sólo los pagos de Tesorería que nadie más conoce
/// —la cuenta por pagar contable (también la del egreso directo) y la orden manual—, por transferencia o pago a tercero:
/// <list type="bullet">
/// <item>el de un origen (Cartera, Captaciones, Recaudo) ya se informó «girado» y el origen actuó: sigue FR-199 de la 015 (el dinero devuelto entra por
/// Recaudo como giro devuelto y el origen emite una orden nueva);</item>
/// <item>el cheque tiene su propio camino (anular, no cobrado) en Cheques girados;</item>
/// <item>la factura de proveedor ya se informó a Comercial y su orden es única por factura: queda para una entrega aparte;</item>
/// <item>una orden agrupada se reversa con su agrupadora.</item>
/// </list>
/// La fecha del reverso va entre la del pago y hoy. (nuevo)
/// </summary>
public static class ReversoDelPago
{
    public const string CodigoNoPagada = "Treasury.Reversal.NotDisbursed";
    public const string CodigoCheque = "Treasury.Reversal.Check";
    public const string CodigoDeUnOrigen = "Treasury.Reversal.FromOrigin";
    public const string CodigoFacturaDeProveedor = "Treasury.Reversal.SupplierInvoice";
    public const string CodigoAgrupada = "Treasury.Reversal.Grouped";
    public const string CodigoFechaAntesDelPago = "Treasury.Reversal.DateBeforePayment";
    public const string CodigoFechaFutura = "Treasury.Reversal.DateInFuture";

    /// <summary>Los orígenes cuyo pago confirmado se reversa desde Tesorería.</summary>
    public static IReadOnlySet<PaymentOrderOrigin> OrigenesReversables { get; } =
        new HashSet<PaymentOrderOrigin> { PaymentOrderOrigin.AccountingPayable, PaymentOrderOrigin.Manual };

    /// <summary>
    /// El código del impedimento, o nulo si el pago se puede reversar. <paramref name="esAgrupada"/>: la paga otra orden (agrupadora);
    /// <paramref name="origenesDeLasAgrupadas"/>: el origen de cada orden que paga una agrupadora (vacío en las demás).
    /// </summary>
    public static string? Evaluar(PaymentOrderState estado, PaymentForm forma, PaymentOrderOrigin origen, bool esAgrupada,
        IEnumerable<PaymentOrderOrigin> origenesDeLasAgrupadas)
    {
        ArgumentNullException.ThrowIfNull(origenesDeLasAgrupadas);
        if (esAgrupada) return CodigoAgrupada;
        if (estado != PaymentOrderState.Disbursed) return CodigoNoPagada;
        if (forma == PaymentForm.Check) return CodigoCheque;
        var hijas = origenesDeLasAgrupadas.ToList();
        if (origen == PaymentOrderOrigin.SupplierInvoice || hijas.Contains(PaymentOrderOrigin.SupplierInvoice)) return CodigoFacturaDeProveedor;
        if (!OrigenesReversables.Contains(origen) || hijas.Any(h => !OrigenesReversables.Contains(h))) return CodigoDeUnOrigen;
        return null;
    }

    /// <summary>El código si la fecha del reverso no va entre la del pago y hoy; nulo si cabe.</summary>
    public static string? EvaluarFecha(DateOnly pagado, DateOnly reverso, DateOnly hoy) =>
        reverso < pagado ? CodigoFechaAntesDelPago
        : reverso > hoy ? CodigoFechaFutura
        : null;

    /// <summary>El lado contrario de una línea de un hecho (<c>Debit</c> ↔ <c>Credit</c>), para el espejo.</summary>
    public static string LadoContrario(string lado) =>
        string.Equals(lado, "Debit", StringComparison.OrdinalIgnoreCase) ? "Credit"
        : string.Equals(lado, "Credit", StringComparison.OrdinalIgnoreCase) ? "Debit"
        : throw new ArgumentException($"«{lado}» no es un lado de una línea contable (Debit o Credit).", nameof(lado));
}
