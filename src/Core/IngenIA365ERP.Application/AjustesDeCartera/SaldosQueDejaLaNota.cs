using System.Globalization;
using IngenIA365ERP.Application.Accounting.Documents;
using IngenIA365ERP.Application.Accounting.RecaudoYTesoreria;
using IngenIA365ERP.Application.Common.Integration.Lending;
using IngenIA365ERP.Application.Receipts.Common;
using IngenIA365ERP.Domain.Common.Text;
using IngenIA365ERP.Domain.Entities.Accounting;
using IngenIA365ERP.Domain.Entities.Adjustments;
using IngenIA365ERP.Domain.Enums.Accounting;
using IngenIA365ERP.Domain.Enums.Adjustments;
using MediatR;

namespace IngenIA365ERP.Application.AjustesDeCartera;

/// <summary>Hasta dónde se mira el saldo de una cuenta contable de la nota: la cuenta, la cuenta del tercero o el documento cruce del tercero. (nuevo)</summary>
public enum NivelDeSaldoContable
{
    Cuenta = 1,
    Tercero = 2,
    DocumentoCruce = 3,
}

/// <summary>
/// Lo que la nota mueve en una cuenta contable a un nivel: la suma de sus líneas por naturaleza de la cuenta (positivo = sube el saldo normal). (nuevo)
/// </summary>
public sealed record MovimientoContableDeLaNota(
    int PrimeraLinea,
    int AccountId,
    Guid AccountPublicId,
    string AccountCode,
    AccountNature Nature,
    NivelDeSaldoContable Nivel,
    int? TerceroId,
    string? TipoDeCruce,
    string? NumeroDeCruce,
    decimal Efecto);

/// <summary>
/// 2026-12-09 (feature 035, entrega E; pedido del dueño: «al revisar, que advierta que no queden saldos volteados o sobregirados»): las reglas puras de los
/// saldos que deja la nota, que la revisión muestra como <b>avisos</b> —no bloquean: el ensayo de los recibos dice lo que los contratos rechazan—.
/// <list type="bullet">
/// <item><b>Créditos</b>: lo que la nota abona a cada crédito contra lo que lo cancela a la fecha valor (sobra, no alcanza la cancelación, o lo cancela sin la
/// modalidad «Cancelación»).</item>
/// <item><b>Cuentas</b> con modalidad «Cuotas»: lo que se consigna contra lo pendiente de sus cuotas exigibles.</item>
/// <item><b>Cuentas contables</b>: el saldo contabilizado a la fecha valor —del documento cruce si la cuenta lo exige, del tercero si lo exige, o de la cuenta—
/// más lo que la nota mueve; si queda contra la naturaleza de la cuenta y la nota lo empujó hacia allá, avisa.</item>
/// </list>
/// (nuevo)
/// </summary>
public static class SaldosQueDejaLaNota
{
    public const string Codigo = "Lending.Adjustment.BalanceWarning";

    private static readonly CultureInfo Co = FormatoDelProducto.Cultura;

    /// <summary>Lo que la nota abona a cada crédito contra lo que lo cancela; <paramref name="cancelacion"/> por <c>PublicId</c> del crédito.</summary>
    public static IReadOnlyList<ProblemaDeLaNotaDto> DeLosCreditos(IEnumerable<AdjustmentNoteLine> lineas,
        IReadOnlyDictionary<Guid, (string Numero, decimal Cancelacion)> cancelacion, DateOnly fecha)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        ArgumentNullException.ThrowIfNull(cancelacion);
        var avisos = new List<ProblemaDeLaNotaDto>();
        foreach (var g in lineas.Where(l => l.Kind == AdjustmentLineKind.Loan && l.ProductPublicId is not null && l.Amount > 0m)
                     .GroupBy(l => l.ProductPublicId!.Value).OrderBy(g => g.Min(l => l.Ordinal)))
        {
            if (!cancelacion.TryGetValue(g.Key, out var credito)) continue;
            var primera = g.Min(l => l.Ordinal);
            var abona = g.Sum(l => l.Amount);
            var conCancelacion = g.Any(l => l.LoanModality == (int)ModalidadDePago.FullPayoff);
            if (conCancelacion && abona != credito.Cancelacion)
                avisos.Add(Aviso(primera, "amount", $"La cancelación del crédito {credito.Numero} a la {fecha:yyyy-MM-dd} es de {P(credito.Cancelacion)} y la nota "
                    + $"abona {P(abona)}: ajuste el valor a la cancelación."));
            else if (!conCancelacion && abona > credito.Cancelacion)
                avisos.Add(Aviso(primera, "amount", $"El crédito {credito.Numero} se cancela con {P(credito.Cancelacion)} a la {fecha:yyyy-MM-dd} y la nota le "
                    + $"abona {P(abona)}: sobran {P(abona - credito.Cancelacion)}, que el crédito no recibe. Baje el valor o lleve el exceso a saldo a favor."));
            else if (!conCancelacion && abona == credito.Cancelacion)
                avisos.Add(Aviso(primera, "loanModality", $"La nota abona al crédito {credito.Numero} justo lo que lo cancela: use la modalidad «Cancelación» "
                    + "para que quede cancelado."));
        }
        return avisos;
    }

    /// <summary>Lo que la nota consigna con la modalidad «Cuotas» contra lo pendiente de las cuotas exigibles de cada cuenta.</summary>
    public static IReadOnlyList<ProblemaDeLaNotaDto> DeLasCuentas(IEnumerable<AdjustmentNoteLine> lineas,
        IReadOnlyDictionary<Guid, (string Numero, decimal Pendiente)> cuotas)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        ArgumentNullException.ThrowIfNull(cuotas);
        var avisos = new List<ProblemaDeLaNotaDto>();
        foreach (var g in lineas.Where(l => l.Kind == AdjustmentLineKind.Account && l.ProductPublicId is not null && l.Amount > 0m
                         && l.AccountModality == (int)ModalidadDeConsignacion.Installments)
                     .GroupBy(l => l.ProductPublicId!.Value).OrderBy(g => g.Min(l => l.Ordinal)))
        {
            var consigna = g.Sum(l => l.Amount);
            var (numero, pendiente) = cuotas.TryGetValue(g.Key, out var c) ? c : (string.Empty, 0m);
            if (consigna <= pendiente) continue;
            var primera = g.Min(l => l.Ordinal);
            avisos.Add(Aviso(primera, "accountModality", pendiente == 0m
                ? $"La cuenta{Sufijo(numero)} no tiene cuotas exigibles: con la modalidad «Cuotas» no hay a qué abonar; use «Libre»."
                : $"La cuenta{Sufijo(numero)} tiene {P(pendiente)} en cuotas exigibles y la nota consigna {P(consigna)}: el exceso de {P(consigna - pendiente)} "
                  + "sigue lo que diga la línea; si quiere consignarlo libre, use «Libre»."));
        }
        return avisos;
    }

    /// <summary>
    /// Agrupa las líneas contables por el nivel en que se mira su saldo: con documento cruce y cuenta que lo exige, por cruce del tercero; con cuenta que exige
    /// tercero, por tercero; si no, por cuenta. El tercero es el de la línea o, sin él, la persona de la fila, como en el comprobante.
    /// </summary>
    public static IReadOnlyList<MovimientoContableDeLaNota> Agrupar(IEnumerable<AdjustmentNoteLine> lineas, IReadOnlyDictionary<int, ChartOfAccount> cuentas,
        string cruceOtro)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        ArgumentNullException.ThrowIfNull(cuentas);
        var movimientos = new List<MovimientoContableDeLaNota>();
        var conCuenta = lineas.Where(l => l.Kind == AdjustmentLineKind.LedgerAccount && l.AccountId is not null && l.Amount > 0m
                                          && cuentas.ContainsKey(l.AccountId.Value))
            .Select(l =>
            {
                var cuenta = cuentas[l.AccountId!.Value];
                var tipo = ContenidoDeLaNota.TipoDeCruce(l, cruceOtro);
                var nivel = cuenta.RequiresCrossDocument && tipo is not null ? NivelDeSaldoContable.DocumentoCruce
                    : cuenta.RequiresThirdParty ? NivelDeSaldoContable.Tercero
                    : NivelDeSaldoContable.Cuenta;
                var tercero = nivel == NivelDeSaldoContable.Cuenta ? (int?)null : l.ThirdPartyPersonId ?? l.PersonId;
                return (Linea: l, Cuenta: cuenta, Nivel: nivel, Tercero: tercero,
                    Tipo: nivel == NivelDeSaldoContable.DocumentoCruce ? tipo : null,
                    Numero: nivel == NivelDeSaldoContable.DocumentoCruce ? l.CrossDocument!.Trim() : null);
            });
        foreach (var g in conCuenta.GroupBy(x => (x.Cuenta.Id, x.Nivel, x.Tercero, x.Tipo, Numero: x.Numero?.ToUpperInvariant())))
        {
            var cuenta = g.First().Cuenta;
            var debitos = g.Where(x => x.Linea.Operation == AdjustmentOperation.Debit).Sum(x => x.Linea.Amount);
            var creditos = g.Where(x => x.Linea.Operation == AdjustmentOperation.Credit).Sum(x => x.Linea.Amount);
            var efecto = cuenta.Nature == AccountNature.Credit ? creditos - debitos : debitos - creditos;
            movimientos.Add(new MovimientoContableDeLaNota(g.Min(x => x.Linea.Ordinal), cuenta.Id, cuenta.PublicId, cuenta.Code, cuenta.Nature, g.Key.Nivel,
                g.Key.Tercero, g.Key.Tipo, g.First().Numero, efecto));
        }
        return movimientos.OrderBy(m => m.PrimeraLinea).ToList();
    }

    /// <summary>
    /// El aviso de un movimiento si deja el saldo contra la naturaleza de la cuenta: sólo cuando la nota lo empuja hacia allá (un efecto negativo); si ya estaba
    /// sobregirada y la nota lo mejora, no.
    /// </summary>
    public static ProblemaDeLaNotaDto? Sobregiro(MovimientoContableDeLaNota movimiento, decimal saldo, string? nombreDelTercero, DateOnly fecha)
    {
        ArgumentNullException.ThrowIfNull(movimiento);
        var queda = saldo + movimiento.Efecto;
        if (movimiento.Efecto >= 0m || queda >= 0m) return null;
        var donde = movimiento.Nivel switch
        {
            NivelDeSaldoContable.DocumentoCruce => $" de {nombreDelTercero} en el documento {movimiento.TipoDeCruce} {movimiento.NumeroDeCruce}",
            NivelDeSaldoContable.Tercero => $" de {nombreDelTercero}",
            _ => string.Empty,
        };
        var naturaleza = movimiento.Nature == AccountNature.Credit ? "crédito" : "débito";
        return Aviso(movimiento.PrimeraLinea, "amount", $"La cuenta {movimiento.AccountCode}{donde} tenía {P(saldo)} a la {fecha:yyyy-MM-dd} y la nota la "
            + $"mueve {P(movimiento.Efecto)}: queda en {P(queda)}, contra su naturaleza {naturaleza} (se voltea). Revise el valor, el lado o el tercero.");
    }

    /// <summary>El saldo que corresponde al nivel del movimiento en lo que respondió Contabilidad.</summary>
    public static decimal SaldoDelNivel(NivelDeSaldoContable nivel, SaldosDeLaLineaDto saldos)
    {
        ArgumentNullException.ThrowIfNull(saldos);
        return nivel switch
        {
            NivelDeSaldoContable.DocumentoCruce => saldos.CrossDocument ?? 0m,
            NivelDeSaldoContable.Tercero => saldos.ThirdParty ?? 0m,
            _ => saldos.Account,
        };
    }

    private static string Sufijo(string numero) => string.IsNullOrWhiteSpace(numero) ? string.Empty : $" {numero}";

    private static ProblemaDeLaNotaDto Aviso(int linea, string campo, string mensaje) => new(linea, campo, Codigo, mensaje, Blocking: false);

    /// <summary>Un valor en pesos, sin decimales, como lo muestra la pantalla.</summary>
    private static string P(decimal valor) => valor.ToString("C0", Co);
}

/// <summary>
/// 2026-12-09 (feature 035, entrega E): lee lo que necesitan las reglas de <see cref="SaldosQueDejaLaNota"/> —la cancelación de los créditos por el contrato de
/// obligaciones, las cuotas exigibles por el contrato de cuentas y los saldos contables por la misma consulta de los saldos para digitar comprobantes— y
/// devuelve sus avisos. A lo sumo <see cref="TopeDeConsultasContables"/> consultas contables por revisión; las demás se avisan sin revisar. (nuevo)
/// </summary>
public sealed class RevisionDeSaldosDeLaNota(IContratoDeObligaciones obligaciones, IContratoDeCuentas cuentas, ISender mediador)
{
    public const int TopeDeConsultasContables = 60;

    public async Task<IReadOnlyList<ProblemaDeLaNotaDto>> AvisosAsync(CargaDeLaNota carga, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(carga);
        var fecha = carga.Nota.ValueDate;
        var lineas = carga.Lineas;
        var avisos = new List<ProblemaDeLaNotaDto>();

        // Créditos: la cancelación a la fecha valor, persona por persona.
        var deudores = lineas.Where(l => l.Kind == AdjustmentLineKind.Loan && l.ProductPublicId is not null).Select(l => l.PersonId).Distinct().ToList();
        if (deudores.Count > 0)
        {
            var cancelacion = new Dictionary<Guid, (string, decimal)>();
            foreach (var persona in deudores)
            {
                var publico = carga.Persona(persona).PublicId;
                if (publico == Guid.Empty) continue;
                var listado = await obligaciones.ListarAsync(new SolicitudDeListado(ClavesDeRecaudo.Recaudador, publico, fecha), ct);
                foreach (var o in listado.Value?.Obligations ?? []) cancelacion[o.ObligationPublicId] = (o.Number, o.PayoffAmount);
            }
            avisos.AddRange(SaldosQueDejaLaNota.DeLosCreditos(lineas, cancelacion, fecha));
        }

        // Cuentas con «Cuotas»: lo pendiente de sus cuotas exigibles.
        var conCuotas = lineas.Where(l => l.Kind == AdjustmentLineKind.Account && l.ProductPublicId is not null
                                          && l.AccountModality == (int)ModalidadDeConsignacion.Installments).ToList();
        if (conCuotas.Count > 0)
        {
            var personas = conCuotas.Select(l => carga.Persona(l.PersonId).PublicId).Where(p => p != Guid.Empty).Distinct().ToList();
            var exigibles = await cuentas.ListarExigiblesAsync(new SolicitudDeExigibles(ClavesDeRecaudo.Recaudador, personas, fecha), ct);
            var pendiente = (exigibles.Value?.Installments ?? []).GroupBy(e => e.AccountPublicId)
                .ToDictionary(g => g.Key, g => (g.First().AccountNumber, g.Sum(e => e.Pending)));
            foreach (var l in conCuotas)
                if (!pendiente.ContainsKey(l.ProductPublicId!.Value))
                    pendiente[l.ProductPublicId.Value] = (carga.Cuentas.TryGetValue(l.ProductPublicId.Value, out var a) ? a.Number : string.Empty, 0m);
            avisos.AddRange(SaldosQueDejaLaNota.DeLasCuentas(lineas, pendiente));
        }

        // Cuentas contables: el saldo contabilizado a la fecha valor por el nivel de cada movimiento.
        var movimientos = SaldosQueDejaLaNota.Agrupar(lineas, carga.CuentasContables, ConstructorDeComprobanteDeModulo.CruceOtro)
            .Where(m => m.Efecto < 0m).ToList();
        foreach (var m in movimientos.Take(TopeDeConsultasContables))
        {
            var tercero = m.TerceroId is { } t ? carga.Persona(t) : null;
            var leido = await mediador.Send(new EntryBalancesQuery(m.AccountPublicId, fecha, tercero?.PublicId is { } p && p != Guid.Empty ? p : null,
                m.TipoDeCruce, m.NumeroDeCruce), ct);
            if (leido.IsFailure) continue;
            if (SaldosQueDejaLaNota.Sobregiro(m, SaldosQueDejaLaNota.SaldoDelNivel(m.Nivel, leido.Value), tercero?.Name, fecha) is { } aviso) avisos.Add(aviso);
        }
        if (movimientos.Count > TopeDeConsultasContables)
            avisos.Add(new ProblemaDeLaNotaDto(null, "lines", SaldosQueDejaLaNota.Codigo,
                $"Se revisaron los saldos de {TopeDeConsultasContables} movimientos contables de {movimientos.Count}: los demás no se revisaron.", Blocking: false));
        return avisos;
    }
}
