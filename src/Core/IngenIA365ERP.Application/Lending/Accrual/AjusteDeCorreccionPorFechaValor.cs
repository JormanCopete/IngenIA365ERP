using IngenIA365ERP.Application.Common.Integration.Contracts.Lending;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Lending.Common;
using IngenIA365ERP.Application.Lending.Engine;
using IngenIA365ERP.Application.Lending.Integration;
using IngenIA365ERP.Application.Lending.Ledger;
using IngenIA365ERP.Domain.Entities.Lending.Integration;
using IngenIA365ERP.Domain.Entities.Lending.Transactions;
using IngenIA365ERP.Domain.Enums.Lending;
using IngenIA365ERP.Domain.Lending;
using IngenIA365ERP.Domain.Lending.Replay;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Lending.Accrual;

/// <summary>
/// Lo que comparten las corridas que <b>corrigen con fecha valor</b> lo ya causado (la corrección por valor nacional, <c>NationalValueCorrection</c>, y
/// desde el 2026-12-11 la corrección de la tasa de mora, <c>DefaultRateCorrection</c>): sobre unos créditos ya bloqueados, verifica el libro contra la
/// reconstrucción con la información de ahora (que ya ve lo corregido) entre <c>desde</c> y la marca de cada crédito (a lo sumo <c>hasta</c>) y registra
/// cada diferencia por (día valor, concepto, cuota): la causación como <c>AccrualAdjustment</c> con <c>AjusteDeCausacionPorFechaValor</c>, la
/// corrección monetaria de UVR como <c>MonetaryCorrection</c> con <c>CorreccionMonetariaUvrCausada</c>, el reparto de los pagos como
/// <c>PaymentReallocation</c> con <c>PagoRedistribuidoPorValorNacional</c> (el pago y su comprobante no se tocan) y un saldo a favor que no nace de un
/// reparto como <c>CreditBalanceRecognized</c> con <c>SaldoAFavorReconocido</c>; todo con la fecha contable del período abierto y una versión nueva de la
/// posición de cada día cambiado. Escribe sólo por <see cref="RegistroDeCartera"/> y contabiliza sólo por hechos. No guarda ni toma cerrojos: quien la
/// llama abre la transacción, bloquea los créditos, decide la validación previa y guarda. Antes vivía dentro de <see cref="CorreccionDeValorNacional"/>.
/// (nuevo)
/// </summary>
public sealed class AjusteDeCorreccionPorFechaValor(
    IApplicationDbContext db,
    CargadorDeReconstruccion cargador,
    RegistroDeCartera registro,
    PartesDeHechosDeCartera partes,
    FechaContable fechaContable,
    IDateTimeService reloj)
{
    /// <summary>
    /// Registra las diferencias de <paramref name="bloqueados"/> en <paramref name="desde"/>..<paramref name="hasta"/> como hechos de la corrida, con
    /// partes de <paramref name="fuente"/> (la tanda: <c>BatchCount + 1</c>). Suma a <c>ProcessedLoans</c> y <c>FailedLoans</c> de la corrida y devuelve
    /// cuántos créditos cambiaron.
    /// </summary>
    public async Task<int> RegistrarAsync(LendingProcessRun corrida, IReadOnlyCollection<int> bloqueados, DateOnly desde, DateOnly hasta,
        AccountingFactPartSource fuente, CorrectedNationalValueV1? corregido, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(corrida);
        ArgumentNullException.ThrowIfNull(bloqueados);
        var hoy = reloj.HoyLocal;
        var contable = await fechaContable.CalcularAsync(hoy, ct);
        if (contable.IsFailure) throw new InvalidOperationException($"{contable.Error.Code}: {contable.Error.Message}");
        var ahora = reloj.UtcNow;
        var controles = await db.LoanControls.Where(c => bloqueados.Contains(c.LoanId)).ToDictionaryAsync(c => c.LoanId, ct);
        var cargados = await cargador.CargarAsync(bloqueados, null, hasta, ct);
        var libros = await cargador.LibroAsync(bloqueados, hasta, ct);
        var datos = await partes.DatosAsync(cargados.Values.Where(c => c.Listo), ct);

        var conAjuste = new List<(CreditoCargado Cargado, IReadOnlyList<DiferenciaDeLibro> Diferencias)>();
        foreach (var id in bloqueados.Order())
        {
            if (!cargados.TryGetValue(id, out var cargado) || !cargado.Listo) { corrida.FailedLoans += 1; continue; }
            var tope = controles[id].LastAccruedDate < hasta ? controles[id].LastAccruedDate : hasta;
            var diferencias = MotorDeCartera.VerificarSeparandoLaCorreccionMonetaria(cargado.Entrada!, tope, libros[id], separarPagos: true)
                .Where(x => x.Dia >= desde && x.Dia <= tope).ToList();
            if (diferencias.Count > 0) conAjuste.Add((cargado, diferencias));
            corrida.ProcessedLoans += 1;
        }
        if (conAjuste.Count == 0) return 0;

        // El ajuste por partes (sin el saldo a favor, que va por crédito).
        var origen = new OrigenDePartes(fuente, corrida, null,
            new Dictionary<DateOnly, int> { [hasta] = corrida.BatchCount + 1 }, null) { FechaDeRegistro = hoy };
        var lineas = conAjuste.SelectMany(c => c.Diferencias.Where(EsAjuste).GroupBy(x => x.Dia)
            .Select(g => new LineaDeCausacion(datos[c.Cargado.Credito.Id], g.Key,
                g.Select(x => new MovimientoDeLibro(x.Dia, LoanTransactionKind.AccrualAdjustment, x.Concepto, x.Cuota, x.Diferencia)).ToList()))).ToList();
        var masivas = await partes.MasivasAsync(origen, lineas, AjusteDeCausacionPorFechaValorV1.Type, corregido, ct);
        if (masivas.IsFailure) throw new InvalidOperationException($"{masivas.Error.Code}: {masivas.Error.Message}");
        // K6b (fase 24): la corrección monetaria de los créditos en UVR, en su propio hecho.
        var lineasCmu = conAjuste.SelectMany(c => c.Diferencias.Where(x => x.DeCorreccionMonetaria).GroupBy(x => x.Dia)
            .Select(g => new LineaDeCausacion(datos[c.Cargado.Credito.Id], g.Key,
                g.Select(x => new MovimientoDeLibro(x.Dia, LoanTransactionKind.MonetaryCorrection, x.Concepto, x.Cuota, x.Diferencia)).ToList()))).ToList();
        var cmu = lineasCmu.Count == 0
            ? Result.Success(PartesEmitidas.Vacias)
            : await partes.MasivasAsync(origen, lineasCmu, CorreccionMonetariaUvrCausadaV1.Type, corregido, ct);
        if (cmu.IsFailure) throw new InvalidOperationException($"{cmu.Error.Code}: {cmu.Error.Message}");
        // K6b (decisión del dueño del 2026-10-17): el reparto de los pagos de los días corregidos, en su propio hecho.
        var lineasDeReparto = conAjuste.SelectMany(c => c.Diferencias.Where(x => x.DePago).GroupBy(x => x.Dia)
            .Select(g => new LineaDeCausacion(datos[c.Cargado.Credito.Id], g.Key,
                g.Select(x => new MovimientoDeLibro(x.Dia, LoanTransactionKind.PaymentReallocation, x.Concepto, x.Cuota, x.Diferencia)).ToList()))).ToList();
        var reparto = lineasDeReparto.Count == 0
            ? Result.Success(PartesEmitidas.Vacias)
            : await partes.MasivasAsync(origen, lineasDeReparto, PagoRedistribuidoPorValorNacionalV1.Type, corregido, ct);
        if (reparto.IsFailure) throw new InvalidOperationException($"{reparto.Error.Code}: {reparto.Error.Message}");

        var hechos = new List<HechoPorCredito>();
        var filas = new List<LoanTransaction>();
        // US9 (T0702): la categoría contable vigente de cada crédito a la fecha contable del ajuste.
        var categorias = await new CategoriaContableDeCartera(db).VigentesAsync(conAjuste.Select(c => c.Cargado.Credito.Id).ToList(), contable.Value, ct);
        foreach (var (cargado, diferencias) in conAjuste)
        {
            var loanId = cargado.Credito.Id;
            foreach (var x in diferencias.Where(EsAjuste))
                filas.AddRange(RegistroDeCartera.Diferencias(loanId, [x], null, corrida.Id, contable.Value, ahora, masivas.Value.Mensaje(loanId, x.Dia, x.Concepto)));
            foreach (var x in diferencias.Where(x => x.DeCorreccionMonetaria))
                filas.Add(RegistroDeCartera.DiferenciaDeCorreccionMonetaria(loanId, x, corrida.Id, contable.Value, ahora, cmu.Value.Mensaje(loanId, x.Dia, x.Concepto)));
            foreach (var x in diferencias.Where(x => x.DePago))
                filas.Add(RegistroDeCartera.DiferenciaDeReparto(loanId, x, corrida.Id, contable.Value, ahora, reparto.Value.Mensaje(loanId, x.Dia, x.Concepto)));
            var aFavor = diferencias.Where(x => x.Concepto == LoanConcept.CreditBalance && !x.DeCorreccionMonetaria && !x.DePago).ToList();
            if (aFavor.Count > 0)
            {
                var dd = datos[loanId];
                hechos.Add(new HechoPorCredito(SaldoAFavorReconocidoV1.Type, dd, hasta, new SaldoAFavorReconocidoV1
                {
                    Loan = dd.Referencia, DebtorPersonPublicId = dd.DeudorPublicId, ValueDate = aFavor[^1].Dia,
                    RegisteredAt = new DateTimeOffset(DateTime.SpecifyKind(ahora, DateTimeKind.Utc)),
                    Dimensions = EmisionDeCartera.Dimensiones(dd.Hecho(contable.Value), categorias[loanId]),
                    Amounts = [new ConceptAmountV1 { Concept = nameof(LoanConcept.CreditBalance), Amount = aFavor.Sum(x => x.Diferencia) }],
                    RulesVersion = dd.Condiciones.RulesVersion, Cause = PartesDeHechosDeCartera.CausaPorCorreccion,
                }));
                filas.AddRange(aFavor.Select(x => new LoanTransaction
                {
                    LoanId = loanId, ProcessRunId = corrida.Id, Kind = LoanTransactionKind.CreditBalanceRecognized, Concept = LoanConcept.CreditBalance,
                    Amount = x.Diferencia, ValueDate = x.Dia, AccountingDate = contable.Value, RegisteredAt = ahora,
                }));
            }
        }
        var porCredito = await partes.PorCreditoAsync(origen, hechos, ct);
        if (porCredito.IsFailure) throw new InvalidOperationException($"{porCredito.Error.Code}: {porCredito.Error.Message}");
        registro.RegistrarTransacciones(filas);

        // Una versión nueva de la posición de cada día cambiado.
        var primero = conAjuste.Min(c => c.Diferencias[0].Dia);
        var ultimas = await PosicionesDeCartera.UltimasAsync(db, conAjuste.Select(c => c.Cargado.Credito.Id).ToList(), primero, hasta, ct);
        foreach (var (cargado, diferencias) in conAjuste)
        {
            var control = controles[cargado.Credito.Id];
            var tope = control.LastAccruedDate < hasta ? control.LastAccruedDate : hasta;
            for (var dia = diferencias[0].Dia; dia <= tope; dia = dia.AddDays(1))
            {
                var u = ultimas.GetValueOrDefault((cargado.Credito.Id, dia));
                if (u.Version == 0) continue;
                registro.PosicionVersionada(control, MotorDeCartera.Reconstruir(cargado.Entrada!, dia), cargado.Credito, cargado.Vigentes, u.Version, u.Huella, ahora);
            }
        }
        return conAjuste.Count;
    }

    /// <summary>
    /// Lo que va como ajuste de causación: ni el saldo a favor (va por crédito), ni la corrección monetaria ni el reparto de un pago (van en su hecho).
    /// </summary>
    private static bool EsAjuste(DiferenciaDeLibro x) => x.Concepto != LoanConcept.CreditBalance && !x.DeCorreccionMonetaria && !x.DePago;
}
