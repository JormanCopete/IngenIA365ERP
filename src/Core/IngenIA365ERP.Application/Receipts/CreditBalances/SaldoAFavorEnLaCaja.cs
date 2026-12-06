using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Receipts.Common;
using IngenIA365ERP.Domain.Entities.Core.Payments;
using IngenIA365ERP.Domain.Entities.Receipts.Operations;
using IngenIA365ERP.Domain.Enums.Receipts;
using IngenIA365ERP.Domain.Receipts.Parameters;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Receipts.CreditBalances;

/// <summary>Lo que la caja ofrece de los saldos a favor genéricos de la persona: el total y el medio con que se usan. (nuevo)</summary>
public sealed record SaldoAFavorDisponibleDto(decimal Balance, Guid MeansPublicId, string MeansCode, string MeansName);

/// <summary>
/// Feature 031 (FR-006): los saldos a favor genéricos de la persona (los que no son anticipo de un concepto: recibo anulado con la caja cerrada, reverso de un
/// módulo, sobrante de un giro, devolución no girada, saldo de un crédito pasado a Recaudo…) como medio de pago en la caja. El medio es el que diga
/// <c>RCD/Caja.MedioDeSaldoAFavor</c>; no entra dinero: la matriz lleva su rol «Medio por cobrar» a la cuenta donde viven los saldos (la del «Puente de
/// devolución»), así que el recibo debita ese pasivo y acredita lo que paga, sin un hecho aparte. Se usan de lo más antiguo a lo más nuevo, con el movimiento
/// <c>AppliedByReceipt</c> y la nota <see cref="Nota"/> (que distingue este uso de la aplicación de un saldo a un recibo ya pagado). Anular el recibo los devuelve
/// (<c>ReopenedByVoiding</c>), y el reverso de una porción pagada con el medio también (<c>ReturnedByModuleReversal</c>). Lo mismo que
/// <see cref="AnticiposDeConcepto"/> hace con un anticipo, sin concepto. Escribe en la unidad de trabajo de quien llama. (nuevo)
/// </summary>
public static class SaldoAFavorEnLaCaja
{
    public const string CodigoInsuficiente = "Receipts.CreditBalance.MeansInsufficient";
    public const string CodigoSinMedio = "Receipts.CreditBalance.MeansNotConfigured";

    /// <summary>La nota de los movimientos que bajan un saldo por usarlo como medio en la caja.</summary>
    public const string Nota = "Usado en la caja con el medio «Saldo a favor».";

    public static Error Insuficiente(decimal disponible, decimal pedido) => new ErrorConDatos(CodigoInsuficiente,
        $"La persona tiene {disponible:N0} de saldo a favor y se quieren usar {pedido:N0}.", new { available = disponible, requested = pedido });

    /// <summary>El medio de los saldos a favor vigente en <paramref name="fecha"/>, si el parámetro lo nombra y el medio existe y está activo.</summary>
    public static async Task<PaymentMeans?> MedioAsync(IApplicationDbContext db, ParametrosDeCaja? parametros, DateOnly fecha, CancellationToken ct)
    {
        if (parametros is null) return null;
        var codigo = (await parametros.TextoAsync(ParametrosDeRecaudoYTesoreria.CajaMedioDeSaldoAFavor, fecha, ct) ?? string.Empty).Trim();
        if (codigo.Length == 0) return null;
        return await db.PaymentMeans.AsNoTracking().Where(m => m.Code == codigo && m.IsActive).OrderBy(m => m.Id).FirstOrDefaultAsync(ct);
    }

    /// <summary>El Id del medio, o nulo (atajo de <see cref="MedioAsync"/>).</summary>
    public static async Task<int?> MedioIdAsync(IApplicationDbContext db, ParametrosDeCaja? parametros, DateOnly fecha, CancellationToken ct) =>
        (await MedioAsync(db, parametros, fecha, ct))?.Id;

    /// <summary>Los saldos genéricos abiertos de la persona con algo disponible (sin los anticipos de concepto).</summary>
    private static IQueryable<PayerCreditBalance> Abiertos(IApplicationDbContext db, int persona) =>
        db.PayerCreditBalances.Where(s => s.PersonId == persona && s.Status == PayerCreditBalanceState.Open && s.Balance > 0m && s.MiscConceptId == null
                                          && s.Origin != PayerCreditBalanceOrigin.ConceptAdvance && s.Origin != PayerCreditBalanceOrigin.MigratedAdvance
                        && s.Origin != PayerCreditBalanceOrigin.AdjustmentAdvance);

    /// <summary>Lo disponible de la persona.</summary>
    public static async Task<decimal> DisponibleAsync(IApplicationDbContext db, int persona, CancellationToken ct) =>
        await Abiertos(db, persona).AsNoTracking().SumAsync(s => (decimal?)s.Balance, ct) ?? 0m;

    /// <summary>Lo que la caja ofrece a la persona: nulo sin medio configurado o sin saldo.</summary>
    public static async Task<SaldoAFavorDisponibleDto?> OfrecidoAsync(IApplicationDbContext db, ParametrosDeCaja? parametros, int persona, DateOnly fecha,
        CancellationToken ct)
    {
        var medio = await MedioAsync(db, parametros, fecha, ct);
        if (medio is null) return null;
        var disponible = await DisponibleAsync(db, persona, ct);
        return disponible <= 0m ? null : new SaldoAFavorDisponibleDto(disponible, medio.PublicId, medio.Code, medio.Name);
    }

    /// <summary>Que lo usado con el medio en el recibo no pase de lo disponible del titular (bajo su cerrojo).</summary>
    public static async Task<Result> ValidarUsoAsync(IApplicationDbContext db, int? medioId, int persona, IEnumerable<(int MedioId, decimal Valor)> usos,
        CancellationToken ct)
    {
        if (medioId is not { } medio) return Result.Success();
        var pedido = usos.Where(u => u.MedioId == medio).Sum(u => u.Valor);
        if (pedido <= 0m) return Result.Success();
        var disponible = await DisponibleAsync(db, persona, ct);
        return pedido > disponible ? Result.Failure(Insuficiente(disponible, pedido)) : Result.Success();
    }

    /// <summary>
    /// Al confirmar el recibo (ya guardados sus medios): baja de los saldos del titular, de lo más antiguo a lo más nuevo, lo que se pagó con el medio. Guarda.
    /// </summary>
    public static async Task RegistrarAsync(IApplicationDbContext db, int? medioId, Receipt recibo, int persona, IReadOnlyCollection<ReceiptMeans> medios, int? usuario,
        DateTime ahora, CancellationToken ct)
    {
        if (medioId is not { } medio) return;
        var pendiente = medios.Where(m => m.PaymentMeansId == medio).Sum(m => m.Amount);
        if (pendiente <= 0m) return;
        var saldos = await Abiertos(db, persona).OrderBy(s => s.OpenedOn).ThenBy(s => s.Id).ToListAsync(ct);
        foreach (var saldo in saldos)
        {
            if (pendiente <= 0m) break;
            var baja = Math.Min(saldo.Balance, pendiente);
            SaldosAFavor.Bajar(db, saldo, PayerCreditBalanceMovementKind.AppliedByReceipt, baja, recibo.PublicId, recibo.Number, usuario, ahora, Nota);
            pendiente -= baja;
        }
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Al anular el recibo: devuelve a cada saldo lo que este recibo usó con el medio y no volvió por un reverso. Sin guardar.</summary>
    public static async Task AlAnularAsync(IApplicationDbContext db, Receipt recibo, Guid anulacion, string numeroDeAnulacion, int? usuario, DateTime ahora,
        CancellationToken ct)
    {
        foreach (var (saldo, pendiente) in await UsadoSinDevolverAsync(db, recibo, ct))
            Devolver(db, saldo, pendiente, PayerCreditBalanceMovementKind.ReopenedByVoiding, anulacion, numeroDeAnulacion, usuario, ahora,
                $"Se anuló el recibo {recibo.Number}, que lo había usado.");
    }

    /// <summary>Si el recibo usó saldos a favor con el medio.</summary>
    public static async Task<bool> UsoSaldosAsync(IApplicationDbContext db, Receipt recibo, CancellationToken ct) =>
        await (from m in db.PayerCreditBalanceMovements
               join s in db.PayerCreditBalances on m.PayerCreditBalanceId equals s.Id
               where m.Kind == PayerCreditBalanceMovementKind.AppliedByReceipt && m.DocumentPublicId == recibo.PublicId && m.Note == Nota && s.MiscConceptId == null
               select m.Id).AnyAsync(ct);

    /// <summary>Si <paramref name="medioId"/> es el medio de los saldos a favor con que el recibo los usó (el del parámetro a su fecha valor).</summary>
    public static async Task<bool> EsElMedioDelReciboAsync(IApplicationDbContext db, ParametrosDeCaja? parametros, Receipt recibo, int medioId, CancellationToken ct) =>
        await MedioIdAsync(db, parametros, recibo.ValueDate, ct) == medioId && await UsoSaldosAsync(db, recibo, ct);

    /// <summary>
    /// El módulo reversó una porción pagada con el medio: no hay dinero que confirmar; el valor vuelve a los saldos que el recibo usó, de lo más nuevo a lo más
    /// antiguo, y el reverso queda resuelto. Devuelve si lo resolvió (si el recibo no usó saldos, nada). Sin guardar.
    /// </summary>
    public static async Task<bool> ResolverReversoAsync(IApplicationDbContext db, ModuleReversal reverso, Receipt recibo, int? usuario, DateTime ahora, CancellationToken ct)
    {
        var pendientes = await UsadoSinDevolverAsync(db, recibo, ct);
        if (pendientes.Count == 0) return false;
        reverso.Cause = ModuleReversalCause.ReturnedToAdvance;
        reverso.ConfirmedByUserId = usuario;
        reverso.ConfirmedAt = ahora;
        reverso.ConfirmationNote = "Se pagó con el medio «Saldo a favor»: no hubo dinero, el valor vuelve al saldo a favor.";
        var resta = reverso.Amount;
        foreach (var (saldo, pendiente) in pendientes.OrderByDescending(x => x.Saldo.OpenedOn).ThenByDescending(x => x.Saldo.Id))
        {
            if (resta <= 0m) break;
            var vuelve = Math.Min(pendiente, resta);
            Devolver(db, saldo, vuelve, PayerCreditBalanceMovementKind.ReturnedByModuleReversal, reverso.PublicId, reverso.ModuleReversalNumber, usuario, ahora,
                $"El módulo reversó el pago del recibo {recibo.Number}, que lo había usado.");
            resta -= vuelve;
        }
        return true;
    }

    private static async Task<List<(PayerCreditBalance Saldo, decimal Pendiente)>> UsadoSinDevolverAsync(IApplicationDbContext db, Receipt recibo, CancellationToken ct)
    {
        var usados = await (from m in db.PayerCreditBalanceMovements
                            join s in db.PayerCreditBalances on m.PayerCreditBalanceId equals s.Id
                            where m.Kind == PayerCreditBalanceMovementKind.AppliedByReceipt && m.DocumentPublicId == recibo.PublicId && m.Note == Nota
                                  && s.MiscConceptId == null
                            select new { m.Amount, Saldo = s }).ToListAsync(ct);
        if (usados.Count == 0) return [];
        var ids = usados.Select(u => u.Saldo.Id).Distinct().ToList();
        var reversos = await (from r in db.ModuleReversals
                              join a in db.ReceiptApplications on r.ReceiptApplicationId equals a.Id
                              where a.ReceiptId == recibo.Id
                              select r.PublicId).ToListAsync(ct);
        var devueltos = reversos.Count == 0
            ? []
            : (await db.PayerCreditBalanceMovements.AsNoTracking()
                .Where(m => m.Kind == PayerCreditBalanceMovementKind.ReturnedByModuleReversal && ids.Contains(m.PayerCreditBalanceId) && m.DocumentPublicId != null
                            && reversos.Contains(m.DocumentPublicId.Value))
                .Select(m => new { m.PayerCreditBalanceId, m.Amount }).ToListAsync(ct))
                .GroupBy(m => m.PayerCreditBalanceId).ToDictionary(g => g.Key, g => g.Sum(m => m.Amount));
        return usados.GroupBy(u => u.Saldo.Id)
            .Select(g => (g.First().Saldo, Pendiente: g.Sum(u => u.Amount) - devueltos.GetValueOrDefault(g.Key)))
            .Where(x => x.Pendiente > 0m).ToList();
    }

    private static void Devolver(IApplicationDbContext db, PayerCreditBalance saldo, decimal valor, PayerCreditBalanceMovementKind clase, Guid documento,
        string numero, int? usuario, DateTime ahora, string nota)
    {
        saldo.Balance += valor;
        saldo.Status = PayerCreditBalanceState.Open;
        db.PayerCreditBalanceMovements.Add(new PayerCreditBalanceMovement
        {
            PayerCreditBalanceId = saldo.Id, Kind = clase, Amount = valor, DocumentPublicId = documento, DocumentNumber = numero, RecordedByUserId = usuario,
            RecordedAt = ahora, Note = nota,
        });
    }
}
