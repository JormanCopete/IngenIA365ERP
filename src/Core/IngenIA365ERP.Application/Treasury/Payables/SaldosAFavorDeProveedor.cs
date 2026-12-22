using System.Globalization;
using IngenIA365ERP.Application.Common.Approvals;
using IngenIA365ERP.Application.Common.Integration;
using IngenIA365ERP.Application.Common.Integration.Accounting;
using IngenIA365ERP.Application.Common.Integration.Treasury;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Treasury.Batches;
using IngenIA365ERP.Application.Treasury.Common;
using IngenIA365ERP.Domain.Entities.Treasury.Payments;
using IngenIA365ERP.Domain.Enums.Integration;
using IngenIA365ERP.Domain.Enums.Treasury;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Treasury.Payables;

/// <summary>Los errores del saldo a favor de un proveedor (feature 039). (nuevo)</summary>
public static class ErroresDeSaldosAFavor
{
    private static readonly CultureInfo Es = IngenIA365ERP.Domain.Common.Text.FormatoDelProducto.Cultura;

    public const string CodigoUsado = "Treasury.SupplierCredit.InUse";

    /// <summary>La nota (o su saldo) no se anula: el saldo ya pagó otra factura.</summary>
    public static Error EnUso(SupplierCredit c, IReadOnlyList<string> facturas) => new ErrorConDatos(CodigoUsado,
        string.Create(Es, $"El saldo a favor de la nota {c.NoteNumber} ya se usó ({c.UsedAmount:N2} en {string.Join(", ", facturas)}): retire esa aplicación en Tesorería › Saldos a favor de proveedores y vuelva a anularla."),
        new { note = c.NoteNumber, used = c.UsedAmount, invoices = facturas });

    /// <summary>La factura no se anula: se pagó con saldo a favor.</summary>
    public static Error FacturaPagadaConSaldo(IReadOnlyList<string> notas) => new ErrorConDatos("Treasury.SupplierCredit.AppliedToInvoice",
        $"La factura se pagó en todo o en parte con el saldo a favor de {string.Join(", ", notas)}: retire esa aplicación en Tesorería › Saldos a favor de proveedores y vuelva a anularla.",
        new { notes = notas });

    public static Error NoDisponible(string nota) => new("Treasury.SupplierCredit.NotAvailable", $"El saldo a favor de la nota {nota} ya no se puede usar: su nota se anuló o se está anulando.");

    public static Error SobreElSaldo(decimal disponible) => new ErrorConDatos("Treasury.SupplierCredit.OverAvailable",
        string.Create(Es, $"El saldo a favor disponible es {disponible:N2}."), new { available = disponible });

    public static Error SobreLaDeuda(string factura, decimal pendiente) => new ErrorConDatos("Treasury.SupplierCredit.OverPending",
        string.Create(Es, $"De {factura} se pueden pagar {pendiente:N2} con saldo a favor."), new { pending = pendiente });

    public static Error OtroProveedor() => new("Treasury.SupplierCredit.OtherSupplier", "El saldo a favor sólo paga facturas del mismo proveedor.");

    public static Error OrdenNoAplica(string orden, string estado) => new ErrorConDatos("Treasury.SupplierCredit.OrderNotOpen",
        $"La orden {orden} está «{estado}»: el saldo a favor se aplica a una factura de proveedor o cuenta por pagar que todavía no salió a pagarse.", new { order = orden, state = estado });

    public static Error PagoYaSalio(string factura) => new ErrorConDatos("Treasury.SupplierCredit.PaymentAlreadySent",
        $"El pago de {factura} ya salió: la aplicación del saldo a favor no se retira.", new { invoice = factura });

    public static Error YaRetirada() => new("Treasury.SupplierCredit.AlreadyReversed", "Esa aplicación del saldo a favor ya se retiró.");
}

/// <summary>Cambiar lo que paga una orden que todavía no salió: sacarla de su lote o de su agrupación. Lo comparten las notas del proveedor y el saldo a favor. (nuevo)</summary>
public static class OrdenesPorAjustar
{
    /// <summary>
    /// 2026-11-15: una orden agrupada no cambia de valor mientras su agrupadora la paga. Si la agrupadora todavía no salió al banco, se deshace la agrupación
    /// (la agrupadora sale de su lote y queda anulada; todas sus agrupadas vuelven a quedar listas) y la orden sigue como cualquier otra; si ya salió (enviada o
    /// girada), devuelve falso y se trata como una orden enviada.
    /// </summary>
    public static async Task<bool> DesagruparSiHaceFaltaAsync(IApplicationDbContext db, IMotorDeAprobaciones motor, PaymentOrder orden, string motivo, DateTime ahora,
        CancellationToken ct)
    {
        if (orden.Status != PaymentOrderState.Grouped || orden.ConsolidatedIntoOrderId is not { } id) return true;
        var agrupadora = await db.PaymentOrders.FirstAsync(o => o.Id == id, ct);
        if (agrupadora.Status is PaymentOrderState.Sent or PaymentOrderState.Disbursed) return false;
        await SacarDelLoteAsync(db, motor, agrupadora, motivo, ahora, ct);
        await Orders.AgrupacionDeOrdenes.LiberarAsync(db, agrupadora, ct);
        (agrupadora.Status, agrupadora.VoidReason) = (PaymentOrderState.Voided, CuentasPorPagarDeTesoreria.Recortar($"Desagrupada: {motivo}", 500));
        return true;
    }

    /// <summary>Una orden en un lote no enviado sale de él antes de cambiar su valor (el lote se recalcula y su aprobación se invalida).</summary>
    public static async Task SacarDelLoteAsync(IApplicationDbContext db, IMotorDeAprobaciones motor, PaymentOrder orden, string motivo, DateTime ahora, CancellationToken ct)
    {
        if (orden.Status is PaymentOrderState.InBatch or PaymentOrderState.Approved
            && await db.PaymentBatchItems.FirstOrDefaultAsync(i => i.PaymentOrderId == orden.Id && i.IsLive, ct) is { } item)
            await LotesDePago.SacarAsync(db, motor, item, motivo, ahora, ct);
    }

    public static bool YaSalio(PaymentOrder orden) => orden.Status is PaymentOrderState.Sent or PaymentOrderState.Disbursed;

    /// <summary>El motivo con que una aplicación de saldo a favor deja en cero y cierra una orden sin giro.</summary>
    public const string MotivoSaldoEnCero = "Pagada con saldo a favor";

    /// <summary>¿La orden se cerró porque una nota crédito o un saldo a favor la dejó en cero? (no la anuló nadie: se puede reabrir)</summary>
    public static bool CerradaEnCero(PaymentOrder orden) =>
        orden is { Status: PaymentOrderState.Voided, VoidRequested: false }
        && (orden.VoidReason?.StartsWith(ConsumeSupplierInvoiceMessageCommandHandler.MotivoNotaEnCero, StringComparison.Ordinal) == true
            || orden.VoidReason?.StartsWith(MotivoSaldoEnCero, StringComparison.Ordinal) == true);
}

/// <summary>
/// Cuánto se debe de verdad por un documento cruce (feature 039). Los libros pueden ir atrás —la nota o la aplicación todavía en la bandeja de Contabilidad— o
/// ya traerlas: se piden sin ellas y Tesorería las descuenta, estén o no contabilizadas. Así el saldo a favor no se duplica y la cuenta por pagar no se paga dos
/// veces. (nuevo)
/// </summary>
public sealed class DeudaPorCruce(IApplicationDbContext db, IContabilidadParaTesoreria contabilidad)
{
    /// <summary>
    /// Las cuentas por pagar contables, con las notas y los saldos a favor ya descontados aunque Contabilidad no los haya registrado. Las que quedan en cero no
    /// salen; la que los libros dan por saldada por una nota ya anulada, tampoco hasta que se registre.
    /// </summary>
    public async Task<IReadOnlyList<CuentaPorPagarDto>> CuentasPorPagarAsync(FiltroDeCuentasPorPagar filtro, CancellationToken ct)
    {
        var contables = await contabilidad.CuentasPorPagarAsync(filtro, ct);
        if (contables.Count == 0) return contables;
        var ajustados = await CrucesAjustadosAsync(filtro.PersonPublicId, ct);
        if (ajustados.Count == 0) return contables;
        var lista = new List<CuentaPorPagarDto>(contables.Count);
        foreach (var c in contables)
        {
            var pendiente = ajustados.Contains((c.PersonPublicId, c.Number)) ? await PendienteAsync(c.PersonPublicId, c.Number, ct) : c.Pending;
            if (pendiente > 0m) lista.Add(c with { Pending = pendiente });
        }
        return lista;
    }

    /// <summary>Lo que se debe del cruce: los libros sin las notas ni las aplicaciones, menos lo que las vigentes le bajan. Puede dar negativo.</summary>
    public async Task<decimal> PendienteAsync(Guid proveedor, string cruce, CancellationToken ct)
    {
        var persona = await db.People.AsNoTracking().IgnoreQueryFilters().Where(p => p.PublicId == proveedor).Select(p => p.Id).FirstOrDefaultAsync(ct);
        var delCruce = await db.SupplierCredits.AsNoTracking().Where(c => c.SupplierPersonId == persona && c.CrossDocumentNumber == cruce).ToListAsync(ct);
        var ids = delCruce.Select(c => c.Id).ToList();
        var usos = await db.SupplierCreditApplications.AsNoTracking()
            .Where(a => ids.Contains(a.SupplierCreditId) || (a.TargetCrossDocument == cruce && db.SupplierCredits.Any(c => c.Id == a.SupplierCreditId && c.SupplierPersonId == persona)))
            .ToListAsync(ct);
        var sinOrigenes = delCruce.Select(c => c.NotePublicId).Concat(delCruce.Select(c => c.VoidingPublicId).OfType<Guid>())
            .Concat(usos.Select(a => a.PublicId)).Concat(usos.Select(a => a.ReversalPublicId).OfType<Guid>()).Distinct().ToList();
        var enLibros = await contabilidad.PendienteDelCruceAsync(proveedor, cruce, sinOrigenes, ct);
        return enLibros - delCruce.Where(c => c.Status != SupplierCreditState.Voided).Sum(c => c.AbsorbedAmount)
                        - usos.Where(a => a.TargetCrossDocument == cruce && a.Vigente).Sum(a => a.Amount);
    }

    /// <summary>
    /// ¿La factura todavía no está contabilizada? Mientras tanto no se sabe si se debe, y la nota espera. (Lee la bandeja común de mensajes, no las tablas de
    /// Comercial.)
    /// </summary>
    public Task<bool> SinContabilizarAsync(Guid factura, CancellationToken ct) =>
        (from m in db.IntegrationMessages.AsNoTracking()
         join d in db.IntegrationMessageDeliveries.AsNoTracking() on m.Id equals d.MessageId
         where m.OriginPublicId == factura && d.Destination == IntegrationDestinations.Accounting
               && (d.Status == DeliveryStatus.Pending || d.Status == DeliveryStatus.InBatch || d.Status == DeliveryStatus.Rejected)
         select m.Id).AnyAsync(ct);

    private async Task<HashSet<(Guid, string)>> CrucesAjustadosAsync(Guid? proveedor, CancellationToken ct)
    {
        var notas = await (from c in db.SupplierCredits.AsNoTracking()
                           join p in db.People.AsNoTracking().IgnoreQueryFilters() on c.SupplierPersonId equals p.Id
                           where proveedor == null || p.PublicId == proveedor
                           select new { p.PublicId, Cruce = c.CrossDocumentNumber }).Distinct().ToListAsync(ct);
        var usos = await (from a in db.SupplierCreditApplications.AsNoTracking()
                          join c in db.SupplierCredits.AsNoTracking() on a.SupplierCreditId equals c.Id
                          join p in db.People.AsNoTracking().IgnoreQueryFilters() on c.SupplierPersonId equals p.Id
                          where proveedor == null || p.PublicId == proveedor
                          select new { p.PublicId, Cruce = a.TargetCrossDocument }).Distinct().ToListAsync(ct);
        return notas.Concat(usos).Select(x => (x.PublicId, x.Cruce)).ToHashSet();
    }
}

/// <summary>Lo que Tesorería le responde a Comercial antes de anular una nota o una factura del proveedor (feature 039). (nuevo)</summary>
public sealed class SaldosAFavorDeProveedor(IApplicationDbContext db, ICerrojoDeTesoreria cerrojo) : ISaldosAFavorDeProveedor
{
    public async Task<Error?> ImpedimentoParaAnularAsync(Guid notePublicId, CancellationToken ct)
    {
        var credito = await db.SupplierCredits.AsNoTracking().FirstOrDefaultAsync(c => c.NotePublicId == notePublicId, ct);
        return credito is { UsedAmount: > 0m } ? ErroresDeSaldosAFavor.EnUso(credito, await FacturasAsync(db, credito.Id, ct)) : null;
    }

    public async Task<Error?> BloquearPorAnulacionAsync(Guid notePublicId, CancellationToken ct)
    {
        if (!await db.SupplierCredits.AsNoTracking().AnyAsync(c => c.NotePublicId == notePublicId, ct)) return null;
        await cerrojo.TomarSetupAsync(exclusivo: true, ct: ct);
        var credito = await db.SupplierCredits.FirstAsync(c => c.NotePublicId == notePublicId, ct);
        if (credito.UsedAmount > 0m) return ErroresDeSaldosAFavor.EnUso(credito, await FacturasAsync(db, credito.Id, ct));
        if (credito.Status == SupplierCreditState.Available) credito.Status = SupplierCreditState.Blocked;
        return null;
    }

    public async Task<Error?> ImpedimentoParaAnularFacturaAsync(Guid invoicePublicId, CancellationToken ct)
    {
        var notas = await (from a in db.SupplierCreditApplications.AsNoTracking()
                           join c in db.SupplierCredits.AsNoTracking() on a.SupplierCreditId equals c.Id
                           join o in db.PaymentOrders.AsNoTracking() on a.PaymentOrderId equals o.Id
                           where a.ReversedAt == null && o.Origin == PaymentOrderOrigin.SupplierInvoice && o.OriginOrderPublicId == invoicePublicId
                           select c.NoteNumber).Distinct().ToListAsync(ct);
        return notas.Count == 0 ? null : ErroresDeSaldosAFavor.FacturaPagadaConSaldo(notas);
    }

    public static async Task<IReadOnlyList<string>> FacturasAsync(IApplicationDbContext db, int credito, CancellationToken ct) =>
        await db.SupplierCreditApplications.AsNoTracking().Where(a => a.SupplierCreditId == credito && a.ReversedAt == null).Select(a => a.TargetNumber).Distinct().ToListAsync(ct);
}
