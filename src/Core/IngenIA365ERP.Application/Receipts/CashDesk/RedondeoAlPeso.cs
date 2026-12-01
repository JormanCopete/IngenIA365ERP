using IngenIA365ERP.Application.Common.Integration.Lending;
using IngenIA365ERP.Application.Receipts.Common;
using IngenIA365ERP.Domain.Enums.Receipts;

namespace IngenIA365ERP.Application.Receipts.CashDesk;

/// <summary>
/// 2026-12-01 (pedido del dueño, <c>Caja.RedondeoAlPeso</c>): la caja cobra cada crédito en pesos enteros. Si lo que el recibo paga de un crédito (sus ítems,
/// menos el descuento por pago anticipado) trae centavos, agrega detrás de sus ítems un ítem del mismo crédito, valor libre, por los centavos que faltan para el
/// peso siguiente. Cartera lo simula encadenado sobre lo que dejan los ítems anteriores: cubre lo exigible que quedara y, si no, anticipa la cuota siguiente.
/// <list type="bullet">
/// <item>Si Cartera no lo recibe entero (rechazo o excedente: un crédito que se cancela no tiene dónde), no se agrega: el crédito se cobra con sus centavos y el
/// ítem lo avisa.</item>
/// <item>Es un ítem como los demás para la imputación, el contrato y la contabilidad; las reglas de la caja no lo miran (<see cref="ItemDeCajaDto.IsRounding"/>)
/// porque no lo elige el cajero.</item>
/// </list>
/// (nuevo)
/// </summary>
public static class RedondeoAlPeso
{
    public const string Aviso = "Redondeo al peso: los centavos que faltan entran a este crédito como anticipo.";

    /// <summary>Los centavos que le faltan a <paramref name="valor"/> para el peso siguiente (cero si ya es entero o no es positivo).</summary>
    public static decimal Faltante(decimal valor) => valor <= 0m ? 0m : decimal.Ceiling(valor) - valor;

    /// <summary>
    /// Los ítems con el redondeo de cada crédito detrás de su último ítem. <paramref name="previos"/> son los pagos ya simulados de cada crédito, en orden (los
    /// del paso de ítems).
    /// </summary>
    public static async Task<List<ItemDeCajaDto>> AgregarAsync(IContratoDeObligaciones obligaciones, DateOnly fechaValor, IReadOnlyList<ItemDeCajaDto> items,
        IReadOnlyDictionary<Guid, List<PagoPrevioDeSimulacion>> previos, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(obligaciones);
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(previos);
        var resultado = items.Where(i => !i.IsRounding).ToList();
        var creditos = resultado.Where(i => i.Target == ApplicationTarget.Loan && i.ProductPublicId is not null)
            .GroupBy(i => i.ProductPublicId!.Value).ToList();
        foreach (var credito in creditos)
        {
            var faltante = Faltante(credito.Sum(i => i.AmountToPay));
            if (faltante <= 0m) continue;
            var ultimo = credito.Last();
            var r = await obligaciones.SimularAsync(new SolicitudDeSimulacion(ClavesDeRecaudo.Recaudador, credito.Key, ModalidadDePago.FreeAmount, faltante,
                fechaValor, null, null) { Previous = previos.TryGetValue(credito.Key, out var antes) ? [.. antes] : [] }, ct);
            var posicion = resultado.IndexOf(ultimo);
            if (r.Result == ResultadoDelContrato.Rejected || r.Value is not { } s || s.Surplus > 0m)
            {
                resultado[posicion] = ultimo with
                {
                    Notices = [.. ultimo.Notices, $"Este crédito no admite más valor: se cobra con sus centavos ({faltante:N2} no se redondean)."],
                };
                continue;
            }
            resultado.Insert(posicion + 1, new ItemDeCajaDto(Guid.NewGuid(), ApplicationTarget.Loan, faltante, credito.Key, ultimo.ProductNumber,
                ultimo.BeneficiaryPersonPublicId, ModalidadDePago.FreeAmount, null, null, null, null, true, null, null, null, s.SimulationId, s.AppliedAmount,
                s.Surplus, false, false, [], [Aviso, .. AvisosDelContratoDeObligaciones.Textos(s.Notices)])
            {
                Breakdown = DesgloseDelPago.DeCredito(s), IsRounding = true,
            });
        }
        return resultado;
    }
}
