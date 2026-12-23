using System.Globalization;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Treasury.Common;
using IngenIA365ERP.Domain.Common.Text;
using IngenIA365ERP.Domain.Entities.Treasury.Payments;
using IngenIA365ERP.Domain.Enums.Treasury;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Treasury.Orders;

// Feature 034 (2026-12-03, pedido del dueño): el recorrido de un pago, de punta a punta, para que nadie tenga que adivinar en qué paso va ni quién hizo qué.

/// <summary>Un hito del recorrido: cuándo, en qué etapa, qué pasó, quién y el detalle (número, motivo, referencia). (nuevo)</summary>
public sealed record HitoDelPagoDto(DateTime At, string Stage, string Title, string? Who, string? Detail, bool Problem = false);

/// <summary>
/// El recorrido de una orden: su etapa y estado en palabras, qué sigue y los hitos en orden. <c>NextStep</c> dice qué hace falta para avanzar (o nulo si
/// terminó). <c>Reversible</c> (D-04): el pago confirmado es de los que Tesorería reversa; la vista previa dice si algo más lo impide. (nuevo)
/// </summary>
public sealed record RecorridoDelPagoDto(
    Guid OrderPublicId,
    string OrderNumber,
    string Beneficiary,
    decimal NetAmount,
    string Stage,
    string Status,
    string? NextStep,
    IReadOnlyList<HitoDelPagoDto> Milestones,
    bool Reversible = false);

/// <summary>
/// <c>GET /api/treasury/payment-orders/{id}/trace</c> (<c>Treasury.Orders.View</c>): el recorrido de la orden con lo que ya guardan sus tablas —la orden, los
/// lotes por los que pasó (también de los que salió), los archivos de esos lotes, los resultados y el comprobante de pago—, sin leer la auditoría. (nuevo)
/// </summary>
public sealed record GetPaymentOrderTraceQuery(Guid PublicId) : IRequest<Result<RecorridoDelPagoDto>>;

public sealed class GetPaymentOrderTraceQueryHandler(IApplicationDbContext db) : IRequestHandler<GetPaymentOrderTraceQuery, Result<RecorridoDelPagoDto>>
{
    private static readonly CultureInfo Es = FormatoDelProducto.Cultura;

    public async Task<Result<RecorridoDelPagoDto>> Handle(GetPaymentOrderTraceQuery request, CancellationToken ct)
    {
        var orden = await db.PaymentOrders.AsNoTracking().FirstOrDefaultAsync(o => o.PublicId == request.PublicId, ct);
        if (orden is null) return Result.Failure<RecorridoDelPagoDto>(ErroresDeTesoreria.NoEncontrado("La orden de pago"));

        var items = await db.PaymentBatchItems.AsNoTracking().Where(i => i.PaymentOrderId == orden.Id).OrderBy(i => i.Id).ToListAsync(ct);
        var idsDeLotes = items.Select(i => i.PaymentBatchId).Distinct().ToList();
        var lotes = await db.PaymentBatches.AsNoTracking().Where(b => idsDeLotes.Contains(b.Id)).ToDictionaryAsync(b => b.Id, ct);
        var archivos = await db.PaymentFiles.AsNoTracking().Where(f => idsDeLotes.Contains(f.PaymentBatchId)).OrderBy(f => f.Id).ToListAsync(ct);
        var resultados = await db.DisbursementResults.AsNoTracking().Where(r => r.PaymentOrderId == orden.Id).OrderBy(r => r.RecordedAt).ToListAsync(ct);
        var comprobantes = await db.PaymentVouchers.AsNoTracking().Where(v => v.PaymentOrderId == orden.Id).ToListAsync(ct);
        var idsDeCuentas = lotes.Values.Select(b => b.BankAccountId).Distinct().ToList();
        var cuentas = await db.OwnBankAccounts.AsNoTracking().Where(c => idsDeCuentas.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, c => $"{c.Code} · {c.Name}", ct);

        var idsDeUsuarios = new HashSet<int>();
        foreach (var b in lotes.Values) { idsDeUsuarios.Add(b.PreparedByUserId); if (b.SentByUserId is { } s) idsDeUsuarios.Add(s); }
        foreach (var f in archivos) { idsDeUsuarios.Add(f.GeneratedByUserId); if (f.DownloadedByUserId is { } d) idsDeUsuarios.Add(d); if (f.SentByUserId is { } s) idsDeUsuarios.Add(s); }
        foreach (var i in items) if (i.ExplicitlyReviewedByUserId is { } r) idsDeUsuarios.Add(r);
        foreach (var u in new[] { orden.PreparedByUserId, orden.FirstApprovedByUserId, orden.SecondApprovedByUserId }) if (u is { } x) idsDeUsuarios.Add(x);
        var usuarios = await db.Users.AsNoTracking().IgnoreQueryFilters().Where(u => idsDeUsuarios.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Username, ct);
        string? Quien(int? id) => id is { } x ? usuarios.GetValueOrDefault(x) : null;

        var hitos = new List<HitoDelPagoDto>();
        var origen = orden.Origin switch
        {
            PaymentOrderOrigin.AccountingPayable => $"De la cuenta por pagar {orden.OriginOrderNumber}",
            PaymentOrderOrigin.SupplierInvoice => $"De la factura de proveedor {orden.OriginOrderNumber}",
            _ => $"{NombresDeTesoreria.Origen(orden.Origin)} {orden.OriginOrderNumber}",
        };
        hitos.Add(new(orden.ReceivedAt, NombresDeTesoreria.Programado, $"Orden {orden.Number} creada", orden.CreatedBy,
            string.Create(Es, $"{origen} · {NombresDeTesoreria.Forma(orden.Form)} por {orden.NetAmount:N2} · fecha de pago {orden.PayDate:dd/MM/yyyy}")));
        if (orden.ReplacesOrderId is { } anterior
            && await db.PaymentOrders.AsNoTracking().Where(o => o.Id == anterior).Select(o => o.Number).FirstOrDefaultAsync(ct) is { } numeroAnterior)
            hitos.Add(new(orden.ReceivedAt, NombresDeTesoreria.Programado, "Regiro", null, $"Reemplaza la orden {numeroAnterior}, que no se pudo pagar."));
        if (orden.FirstApprovedAt is { } a1)
            hitos.Add(new(a1, NombresDeTesoreria.Programado, "Orden manual aprobada", Quien(orden.FirstApprovedByUserId), null));
        if (orden.SecondApprovedAt is { } a2)
            hitos.Add(new(a2, NombresDeTesoreria.Programado, "Segunda aprobación de la orden manual", Quien(orden.SecondApprovedByUserId), null));
        if (orden.ValidatedAt is { } v)
        {
            var motivos = ValidadorDeOrdenes.Motivos(orden);
            hitos.Add(motivos.Count == 0 || orden.Status is not PaymentOrderState.Pending
                ? new(v, NombresDeTesoreria.Programado, "Validada: lista para pagar", null, "Beneficiario, cuenta destino y listas revisados.")
                : new(v, NombresDeTesoreria.Programado, "Pendiente: no se puede pagar todavía", null, string.Join(" ", motivos.Select(NombresDeTesoreria.Motivo)),
                    Problem: true));
        }
        if (orden.ConsolidatedIntoOrderId is { } agrupadora
            && await db.PaymentOrders.AsNoTracking().Where(o => o.Id == agrupadora).Select(o => o.Number).FirstOrDefaultAsync(ct) is { } numeroAgrupadora)
            hitos.Add(new(orden.UpdatedAt ?? orden.ReceivedAt, NombresDeTesoreria.EnProceso, $"Agrupada en la orden {numeroAgrupadora}", orden.UpdatedBy,
                "Se paga junto con otras cuentas del mismo beneficiario."));

        foreach (var item in items)
        {
            if (!lotes.TryGetValue(item.PaymentBatchId, out var lote)) continue;
            var cuenta = cuentas.GetValueOrDefault(lote.BankAccountId);
            hitos.Add(new(item.CreatedAt, NombresDeTesoreria.EnProceso, $"Entró al lote {lote.Number}", item.CreatedBy ?? Quien(lote.PreparedByUserId),
                string.Create(Es, $"{NombresDeTesoreria.FormaDeLote(lote.Form)} desde {cuenta} · pago el {lote.PayDate:dd/MM/yyyy}")));
            if (item.ReviewedAt is { } revisado)
                hitos.Add(new(revisado, NombresDeTesoreria.EnProceso, "Revisada la cuenta destino marcada", Quien(item.ExplicitlyReviewedByUserId), item.ReviewNote));
            if (!item.IsLive || item.Status == PaymentBatchItemState.Removed)
            {
                hitos.Add(new(item.UpdatedAt ?? item.CreatedAt, NombresDeTesoreria.Programado, $"Salió del lote {lote.Number}", item.UpdatedBy,
                    "Volvió a quedar programada para otro lote.", Problem: true));
                continue;
            }
            if (lote.SubmittedAt is { } enviadoAAprobar)
                hitos.Add(new(enviadoAAprobar, NombresDeTesoreria.EnProceso, $"Lote {lote.Number} enviado a aprobación", Quien(lote.PreparedByUserId), null));
            if (lote.ApprovedAt is { } aprobado)
                hitos.Add(new(aprobado, NombresDeTesoreria.EnProceso, $"Lote {lote.Number} aprobado", null, null));
            foreach (var f in archivos.Where(f => f.PaymentBatchId == lote.Id))
            {
                hitos.Add(new(f.GeneratedAt, NombresDeTesoreria.EnProceso, $"Archivo {f.FileName} generado (versión {f.Version})", Quien(f.GeneratedByUserId),
                    string.Create(Es, $"{f.LineCount} líneas por {f.Total:N2}")));
                if (f.DownloadedAt is { } bajado)
                    hitos.Add(new(bajado, NombresDeTesoreria.EnProceso, "Archivo descargado", Quien(f.DownloadedByUserId), null));
                if (f.SentAt is { } enviado)
                    hitos.Add(new(enviado, NombresDeTesoreria.EnProceso, "Archivo cargado en el banco", Quien(f.SentByUserId),
                        $"Lo cargó {f.UploadedAtBankBy}; lo autorizó {f.AuthorizedAtBankBy}."));
                if (f.VoidedAt is { } anulado)
                    hitos.Add(new(anulado, NombresDeTesoreria.Programado, "Archivo anulado", f.UpdatedBy, f.VoidReason, Problem: true));
                if (f.RejectedByBankAt is { } rechazado)
                    hitos.Add(new(rechazado, NombresDeTesoreria.Devuelto, "Archivo rechazado por el banco", f.UpdatedBy, f.RejectedByBankReason, Problem: true));
            }
            if (lote.Form == PaymentBatchForm.BankPortal && lote.SentAt is { } porPortal)
                hitos.Add(new(porPortal, NombresDeTesoreria.EnProceso, "Pago registrado en el portal del banco", Quien(lote.SentByUserId),
                    $"Lo digitó {lote.UploadedAtBankBy}; lo autorizó {lote.AuthorizedAtBankBy}."));
            else if (lote.Form == PaymentBatchForm.Checks && lote.SentAt is { } cheques)
                hitos.Add(new(cheques, NombresDeTesoreria.EnProceso, "Cheque emitido", Quien(lote.SentByUserId), null));
        }

        foreach (var r in resultados)
        {
            var bueno = r.Outcome == DisbursementOutcome.Disbursed;
            hitos.Add(new(r.RecordedAt, bueno ? NombresDeTesoreria.Pagado : NombresDeTesoreria.Devuelto, NombresDeTesoreria.Resultado(r.Outcome), r.RecordedByName,
                string.Create(Es, $"El {r.OccurredOn:dd/MM/yyyy} por {r.Amount:N2} · referencia {r.TreasuryReference}{(r.CheckNumber is null ? "" : $" · cheque {r.CheckNumber}")} · {NombresDeTesoreria.FuenteDelResultado(r.Source)}{(r.Reason is null ? "" : $" · {r.Reason}")}"),
                Problem: !bueno));
        }
        var reverso = resultados.FirstOrDefault(r => r.Outcome == DisbursementOutcome.Reversed);
        foreach (var c in comprobantes)
        {
            hitos.Add(new(c.IssuedAt, NombresDeTesoreria.Pagado, $"Comprobante de pago {c.Number}", null,
                string.Create(Es, $"Bruto {c.GrossAmount:N2} · retención {c.WithholdingAmount:N2} · neto {c.NetAmount:N2}")));
            if (c.SentAt is { } enviado)
                hitos.Add(new(enviado, NombresDeTesoreria.Pagado, "Comprobante enviado al beneficiario", null, c.SentTo));
            // Feature 034, D-04: reversado el pago, su comprobante queda anulado.
            if (reverso is not null)
                hitos.Add(new(reverso.RecordedAt, NombresDeTesoreria.Devuelto, $"Comprobante de pago {c.Number} anulado", reverso.RecordedByName,
                    "El pago se reversó: el comprobante ya no vale.", Problem: true));
        }
        if (orden.Status == PaymentOrderState.Voided && resultados.All(r => r.Outcome != DisbursementOutcome.Voided))
            hitos.Add(new(orden.UpdatedAt ?? orden.ReceivedAt, NombresDeTesoreria.Devuelto, "Orden anulada", orden.VoidedByName ?? orden.UpdatedBy, orden.VoidReason,
                Problem: true));

        return Result.Success(new RecorridoDelPagoDto(orden.PublicId, orden.Number, orden.BeneficiaryName, orden.NetAmount, NombresDeTesoreria.EtapaDeOrden(orden.Status),
            NombresDeTesoreria.Orden(orden.Status), QueSigue(orden, items.Where(i => i.IsLive).Select(i => lotes.GetValueOrDefault(i.PaymentBatchId)).FirstOrDefault()),
            hitos.OrderBy(h => h.At).ToList(), Reversible(orden)));
    }

    /// <summary>Feature 034, D-04: el pago confirmado es de los que Tesorería reversa (sin mirar las agrupadas, la conciliación ni la persona: eso lo dice la vista previa).</summary>
    public static bool Reversible(PaymentOrder orden) =>
        Domain.Treasury.Resultados.ReversoDelPago.Evaluar(orden.Status, orden.Form, orden.Origin,
            orden.ConsolidatedIntoOrderId is not null && !AgrupacionDeOrdenes.EsAgrupadora(orden), []) is null;

    /// <summary>Qué hace falta para que la orden avance, en palabras de la persona; nulo si terminó.</summary>
    public static string? QueSigue(PaymentOrder orden, PaymentBatch? lote) => orden.Status switch
    {
        PaymentOrderState.Received => "Validarla (Volver a validar en la bandeja).",
        PaymentOrderState.Pending => string.Join(" ", ValidadorDeOrdenes.Motivos(orden).Select(NombresDeTesoreria.Motivo)) is { Length: > 0 } m
            ? m + " Después, Volver a validar."
            : "Volver a validarla.",
        PaymentOrderState.Ready => "Meterla en un lote: «Pagar seleccionadas» en la bandeja.",
        PaymentOrderState.InBatch when lote is { Status: PaymentBatchState.Draft } => $"Enviar el lote {lote.Number} a aprobación.",
        PaymentOrderState.InBatch => $"Aprobar el lote {lote?.Number}: lo hace quien tiene el permiso de aprobar lotes.",
        PaymentOrderState.Approved when lote is { Form: PaymentBatchForm.File, Status: PaymentBatchState.Approved } => $"Generar el archivo del lote {lote.Number}.",
        PaymentOrderState.Approved when lote is { Form: PaymentBatchForm.File } => $"Descargar el archivo del lote {lote.Number}, cargarlo en el banco y marcarlo enviado.",
        PaymentOrderState.Approved when lote is { Form: PaymentBatchForm.BankPortal } => "Hacer el pago en el portal del banco y marcar el lote enviado.",
        PaymentOrderState.Approved => "Emitir el cheque y entregarlo.",
        PaymentOrderState.Sent => "Registrar el resultado: confirmar el pago con su constancia (Resultados) o cargar la respuesta del banco.",
        PaymentOrderState.Grouped => "Se paga con su orden agrupadora.",
        PaymentOrderState.Rejected or PaymentOrderState.RejectedOnArrival => "El origen decide si la vuelve a girar (regiro) con otra cuenta o forma.",
        PaymentOrderState.Reversed when orden.Origin == PaymentOrderOrigin.AccountingPayable =>
            "Nada en esta orden: el pago se reversó. La cuenta por pagar vuelve a «Por pagar» cuando Contabilidad registre el reverso; prográmela otra vez si hay que pagarla.",
        PaymentOrderState.Reversed => "Nada en esta orden: el pago se reversó. Si hay que pagarla, registre una orden manual nueva.",
        _ => null,
    };
}
