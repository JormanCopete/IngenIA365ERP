using IngenIA365ERP.Domain.Common;
using IngenIA365ERP.Domain.Enums.Lending;

namespace IngenIA365ERP.Domain.Lending.Replay;

/// <summary>El anticipo de una cuota del plan: su número y lo que el deudor pagó por ella antes del corte. (nuevo)</summary>
public sealed record AnticipoDeCuota(int Cuota, decimal Monto);

/// <summary>
/// Lo que trae una operación <c>AdvanceAtCutoff</c> (2026-11-29, pedido del dueño): el anticipo de cada cuota pagada por adelantado en el sistema
/// anterior. Va en <see cref="EntradaDeOperacion.Contenido"/>; lo arma <c>CargadorDeReconstruccion</c> desde la decisión que guarda la operación. (nuevo)
/// </summary>
public sealed record ContenidoDeAnticipoAlCorte(IReadOnlyList<AnticipoDeCuota> Cuotas);

/// <summary>
/// Cómo aplica la reconstrucción el anticipo de cuotas al corte (2026-11-29, pedido del dueño): por cada cuota, una fila <c>OpeningBalance</c> con
/// <c>+Advance</c> de esa cuota a la fecha valor —la misma forma con que la carga de migración trae un anticipo—. El plan no cambia y no causa nada:
/// el día que vence la cuota, el paso de anticipos (<c>AplicadorDePagos.AplicarAnticipo</c>) la cubre con él, primero el anticipo de la cuota y lo que
/// sobre pasa al general. Sólo sobre un crédito que ya existe, cuotas del plan y valores mayores que cero. (nuevo)
/// </summary>
public sealed class InterpreteDeAnticipoAlCorte : IInterpreteDeOperacion
{
    public const string CodigoAnticipoInvalido = "Lending.AdvanceAtCutoff.Invalid";

    public void Aplicar(ContextoDeReconstruccion contexto, EntradaDeOperacion operacion)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        ArgumentNullException.ThrowIfNull(operacion);
        var c = operacion.Contenido as ContenidoDeAnticipoAlCorte
            ?? throw new ReglaDeCarteraException(ProblemaDeCartera.Con(ReconstruccionDeCredito.CodigoOperacionNoSoportada,
                "El anticipo al corte no trae sus cuotas: la reconstrucción no lo puede aplicar.", "operation", operacion.Id));
        if (contexto.Plan is null)
            throw new ReglaDeCarteraException(ProblemaDeCartera.Con(ReconstruccionDeCredito.CodigoOrigenInvalido,
                "Un anticipo al corte es sobre un crédito que ya existe.", "operation", operacion.Id));
        if (c.Cuotas.Count == 0)
            throw new ReglaDeCarteraException(ProblemaDeCartera.Con(CodigoAnticipoInvalido,
                "Un anticipo al corte trae al menos una cuota.", "operation", operacion.Id));
        foreach (var a in c.Cuotas)
        {
            if (a.Monto <= 0m || contexto.Plan.Cuotas.All(q => q.Numero != a.Cuota))
                throw new ReglaDeCarteraException(ProblemaDeCartera.Con(CodigoAnticipoInvalido,
                    $"El anticipo de la cuota {a.Cuota} tiene que ser de una cuota del plan y mayor que cero.", "installmentNumber", a.Cuota));
            contexto.Mover(operacion.FechaValor, LoanTransactionKind.OpeningBalance, LoanConcept.Advance, a.Cuota, a.Monto, operacion.Id);
        }
    }
}
