using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Domain.Treasury.Resultados;

namespace IngenIA365ERP.Application.Treasury.Common;

// Feature 034, D-04 (2026-12-04, pedido del dueño): los errores del reverso controlado de un pago confirmado por error. Cada uno dice qué pasó y qué hacer. (nuevo)
public static partial class ErroresDeTesoreria
{
    public const string CodigoReversoYaReversada = "Treasury.Reversal.AlreadyReversed";
    public const string CodigoReversoEnExtracto = "Treasury.Reversal.InStatement";
    public const string CodigoReversoConciliado = "Treasury.Reversal.Reconciled";
    public const string CodigoReversoOriginalRechazado = "Treasury.Reversal.OriginalRejected";
    public const string CodigoReversoMismaPersona = "Treasury.Reversal.SamePerson";

    /// <summary>El mensaje del impedimento de <see cref="ReversoDelPago.Evaluar"/> para la orden.</summary>
    public static Error ReversoNoAdmitido(string codigo, string orden, string estado, string origen, string? agrupadora) => codigo switch
    {
        ReversoDelPago.CodigoAgrupada => new ErrorConDatos(codigo,
            $"La orden {orden} se pagó dentro de la orden agrupada {agrupadora}: reverse la agrupada y se reversan todas juntas.", new { order = orden, groupedIn = agrupadora }),
        ReversoDelPago.CodigoNoPagada => new ErrorConDatos(codigo,
            $"La orden {orden} está «{estado}»: sólo se reversa un pago confirmado (en «Pagado»).", new { order = orden, state = estado }),
        ReversoDelPago.CodigoCheque => new ErrorConDatos(codigo,
            $"La orden {orden} se pagó con cheque: el cheque tiene su propio camino en Cheques girados (anularlo o marcarlo no cobrado).", new { order = orden }),
        ReversoDelPago.CodigoFacturaDeProveedor => new ErrorConDatos(codigo,
            $"La orden {orden} paga una factura de proveedor, que ya se informó a Comercial: ese pago todavía no se reversa desde Tesorería. " +
            "Si el banco devuelve el dinero, regístrelo como nota bancaria y pida a Comercial la nota del proveedor.", new { order = orden }),
        ReversoDelPago.CodigoDeUnOrigen => new ErrorConDatos(codigo,
            $"La orden {orden} es de {origen}, que ya recibió el «pagado» y actuó con él: no se reversa desde Tesorería. Si el dinero vuelve, entra por Recaudo como " +
            $"giro devuelto y {origen} emite una orden nueva.", new { order = orden, origin = origen }),
        _ => new ErrorConDatos(codigo, $"La orden {orden} no se puede reversar.", new { order = orden }),
    };

    public static Error ReversoYaReversada(string orden) => new ErrorConDatos(CodigoReversoYaReversada,
        $"La orden {orden} ya está reversada: mire su recorrido para ver quién la reversó y por qué.", new { order = orden });

    public static Error ReversoFecha(string codigo, DateOnly pagado, DateOnly hoy) => codigo == ReversoDelPago.CodigoFechaAntesDelPago
        ? new ErrorConDatos(codigo, $"La fecha del reverso no puede ser anterior a la del pago ({pagado:dd/MM/yyyy}).", new { paidOn = pagado })
        : new ErrorConDatos(codigo, $"La fecha del reverso no puede ser posterior a hoy ({hoy:dd/MM/yyyy}).", new { today = hoy });

    public static Error ReversoEnExtracto(string orden) => new ErrorConDatos(CodigoReversoEnExtracto,
        $"El pago de la orden {orden} se confirmó con una línea del extracto del banco: el dinero salió de la cuenta. Si el banco lo devuelve, regístrelo como nota " +
        "bancaria; no se reversa.", new { order = orden });

    public static Error ReversoConciliado(string orden) => new ErrorConDatos(CodigoReversoConciliado,
        $"El pago de la orden {orden} ya está conciliado con el extracto: el dinero salió de la cuenta. Si el cruce fue un error, deshágalo en la conciliación primero.",
        new { order = orden });

    public static Error ReversoOriginalRechazado(string orden) => new ErrorConDatos(CodigoReversoOriginalRechazado,
        $"Contabilidad rechazó el registro del pago de la orden {orden}: resuélvalo en la bandeja de mensajes de Tesorería (Contabilidad) antes de reversarlo, " +
        "para que el reverso deshaga lo que quedó contabilizado.", new { order = orden });

    public static Error ReversoPorQuienConfirmo(string orden) => new ErrorConDatos(CodigoReversoMismaPersona,
        $"Usted confirmó el pago de la orden {orden}: el reverso lo hace otra persona con el permiso de reversar pagos.", new { order = orden });
}
