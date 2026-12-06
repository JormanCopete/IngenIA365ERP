using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Reports;
using IngenIA365ERP.Application.Treasury.Common;
using IngenIA365ERP.Application.Treasury.Payables;
using IngenIA365ERP.Domain.Entities.Treasury.BankAccounts;
using IngenIA365ERP.Domain.Enums.Treasury;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Treasury.Reports;

// Feature 034 (2026-12-03, pedido del dueño; FR-04): lo que muestran la bandeja, los archivos de pago y los resultados, a Excel, con los estados en español y el
// alcance por cuenta propia de las demás vistas. Sólo leen.
public sealed partial class TreasuryReportQueryHandler
{
    private async Task<Result<TablaExportable>> CuentasPorPagarAsync(CancellationToken ct)
    {
        var lista = await sender.Send(new ListPayablesQuery(), ct);
        if (lista.IsFailure) return Result.Failure<TablaExportable>(lista.Error);
        var filas = lista.Value;
        var columnas = new List<ColumnaExportable>
        {
            new("Origen"), new("Documento"), new("Tercero"), new("Causada el", TipoDeColumna.Fecha), new("Pendiente", TipoDeColumna.Moneda),
            new("En órdenes", TipoDeColumna.Moneda), new("Por programar", TipoDeColumna.Moneda), new("Orden"), new("Estado de la orden"),
        };
        var tabla = filas.Select(f =>
        {
            var porProgramar = f.Source == CuentasPorPagarDeTesoreria.ClaseContable ? Math.Max(0m, f.Pending - f.InOrders) : 0m;
            return new FilaExportable(
            [
                f.Source == CuentasPorPagarDeTesoreria.ClaseContable ? "Cuenta por pagar contable" : "Factura de proveedor", f.Document, f.PersonName, f.DueDate, f.Pending,
                f.InOrders, porProgramar, f.OrderNumber, f.OrderStatus is { } e ? NombresDeTesoreria.Orden(e) : null,
            ], Resaltada: porProgramar > 0m);
        }).ToList();
        return Result.Success(new TablaExportable("Cuentas por pagar", $"Pendientes al {reloj.HoyLocal:dd/MM/yyyy}", columnas, tabla,
            new FilaExportable(["Total", null, null, null, filas.Sum(f => f.Pending), filas.Sum(f => f.InOrders),
                filas.Where(f => f.Source == CuentasPorPagarDeTesoreria.ClaseContable).Sum(f => Math.Max(0m, f.Pending - f.InOrders)), null, null]),
            ["«Causada el» es la fecha del primer movimiento de la cuenta por pagar en Contabilidad; el libro no guarda vencimientos.",
             "«Por programar» es lo que todavía no está en una orden: se programa desde la bandeja con «Programar pago»."]));
    }

    private async Task<TablaExportable> ArchivosDePagoAsync(Func<int, bool> ve, Dictionary<int, OwnBankAccount> cuentas, DateOnly desde, DateOnly hasta,
        CancellationToken ct)
    {
        var inicio = desde.ToDateTime(TimeOnly.MinValue);
        var fin = hasta.AddDays(1).ToDateTime(TimeOnly.MinValue);
        var archivos = await (from f in db.PaymentFiles.AsNoTracking()
                              join b in db.PaymentBatches.AsNoTracking() on f.PaymentBatchId equals b.Id
                              where f.GeneratedAt >= inicio && f.GeneratedAt < fin
                              orderby f.GeneratedAt
                              select new { Archivo = f, Lote = b.Number, b.BankAccountId }).ToListAsync(ct);
        archivos = archivos.Where(a => ve(a.BankAccountId)).ToList();
        var ids = archivos.SelectMany(a => new[] { (int?)a.Archivo.GeneratedByUserId, a.Archivo.DownloadedByUserId, a.Archivo.SentByUserId })
            .Where(x => x is not null).Select(x => x!.Value).Distinct().ToList();
        var usuarios = await db.Users.AsNoTracking().IgnoreQueryFilters().Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Username, ct);
        string Quien(int? id) => id is { } x ? usuarios.GetValueOrDefault(x) ?? string.Empty : string.Empty;
        static string? Cuando(DateTime? f) => f?.ToString("yyyy-MM-dd HH:mm");
        var columnas = new List<ColumnaExportable>
        {
            new("Lote"), new("Versión", TipoDeColumna.Entero), new("Archivo"), new("Cuenta de origen"), new("Líneas", TipoDeColumna.Entero), new("Total", TipoDeColumna.Moneda),
            new("Estado"), new("Generado"), new("Generó"), new("Descargado"), new("Descargó"), new("Enviado"), new("Marcó enviado"), new("Cargó en el banco"),
            new("Autorizó en el banco"), new("Motivo de anulación o rechazo"),
        };
        var filas = archivos.Select(a => new FilaExportable(
        [
            a.Lote, a.Archivo.Version, a.Archivo.FileName, Cuenta(cuentas, a.BankAccountId), a.Archivo.LineCount, a.Archivo.Total, NombresDeTesoreria.Archivo(a.Archivo),
            Cuando(a.Archivo.GeneratedAt), Quien(a.Archivo.GeneratedByUserId), Cuando(a.Archivo.DownloadedAt), Quien(a.Archivo.DownloadedByUserId), Cuando(a.Archivo.SentAt),
            Quien(a.Archivo.SentByUserId), a.Archivo.UploadedAtBankBy, a.Archivo.AuthorizedAtBankBy, a.Archivo.VoidReason ?? a.Archivo.RejectedByBankReason,
        ], Resaltada: a.Archivo.SentAt is null && a.Archivo.VoidedAt is null && a.Archivo.RejectedByBankAt is null)).ToList();
        return new TablaExportable("Archivos de pago", Periodo(desde, hasta), columnas, filas,
            new FilaExportable(["Total", null, null, null, archivos.Sum(a => a.Archivo.LineCount), archivos.Sum(a => a.Archivo.Total), null, null, null, null, null, null, null,
                null, null, null]),
            ["Resaltados: los generados que todavía no se marcan enviados. Marcar enviado no deja nada girado: eso lo dice la respuesta del banco."]);
    }

    private async Task<TablaExportable> ResultadosDelGiroAsync(Func<int, bool> ve, int? filtro, Dictionary<int, OwnBankAccount> cuentas, DateOnly desde, DateOnly hasta,
        CancellationToken ct)
    {
        var resultados = await (from r in db.DisbursementResults.AsNoTracking()
                                join o in db.PaymentOrders.AsNoTracking() on r.PaymentOrderId equals o.Id
                                join i in db.PaymentBatchItems.AsNoTracking().Where(x => x.IsLive) on o.Id equals i.PaymentOrderId into its
                                from i in its.DefaultIfEmpty()
                                join b in db.PaymentBatches.AsNoTracking() on i.PaymentBatchId equals b.Id into bs
                                from b in bs.DefaultIfEmpty()
                                where r.OccurredOn >= desde && r.OccurredOn <= hasta
                                orderby r.OccurredOn, o.Number
                                select new
                                {
                                    r.OccurredOn, r.Outcome, Orden = o.Number, o.PublicId, o.BeneficiaryName, o.BeneficiaryTaxId, o.Form, r.Amount, r.TreasuryReference,
                                    r.CheckNumber, r.Source, r.RecordedByName, r.RecordedAt, r.Reason, Lote = b != null ? b.Number : null,
                                    Cuenta = b != null ? (int?)b.BankAccountId : null,
                                }).ToListAsync(ct);
        resultados = resultados.Where(r => r.Cuenta is int c ? ve(c) : filtro is null).ToList();
        var columnas = new List<ColumnaExportable>
        {
            new("Fecha", TipoDeColumna.Fecha), new("Resultado"), new("Orden"), new("Beneficiario"), new("Documento"), new("Forma"), new("Valor", TipoDeColumna.Moneda),
            new("Referencia"), new("Cheque"), new("Cómo se registró"), new("Registró"), new("Registrado"), new("Motivo"), new("Lote"), new("Cuenta de origen"),
            new("_orden", Clave: "_orden"),
        };
        var filas = resultados.Select(r => new FilaExportable(
        [
            r.OccurredOn, NombresDeTesoreria.Resultado(r.Outcome), r.Orden, r.BeneficiaryName, r.BeneficiaryTaxId, NombresDeTesoreria.Forma(r.Form), r.Amount,
            r.TreasuryReference, r.CheckNumber, NombresDeTesoreria.FuenteDelResultado(r.Source), r.RecordedByName, r.RecordedAt.ToString("yyyy-MM-dd HH:mm"), r.Reason, r.Lote,
            r.Cuenta is int c ? Cuenta(cuentas, c) : null, r.PublicId,
        ], Seccion: NombresDeTesoreria.Resultado(r.Outcome), Resaltada: r.Outcome != DisbursementOutcome.Disbursed)).ToList();
        // Feature 034, D-04: lo reversado resta del total girado (su «girada» sigue en la lista, con el reverso al lado).
        var girado = resultados.Where(r => r.Outcome == DisbursementOutcome.Disbursed).Sum(r => r.Amount)
                     - resultados.Where(r => r.Outcome == DisbursementOutcome.Reversed).Sum(r => r.Amount);
        return new TablaExportable("Resultados del giro", Periodo(desde, hasta), columnas, filas,
            new FilaExportable(["Total girado", null, null, null, null, null, girado, null, null, null, null, null, null, null, null, null]), []);
    }
}
