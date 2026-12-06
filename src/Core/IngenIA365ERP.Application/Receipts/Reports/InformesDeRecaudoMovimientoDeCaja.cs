using System.Text.Json;
using IngenIA365ERP.Application.Common.Reports;
using IngenIA365ERP.Domain.Enums.Core;
using IngenIA365ERP.Domain.Enums.Receipts;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Receipts.Reports;

// 2026-12-01 (pedido del dueño): «Movimiento de caja», para cuadrar la caja de cada cajero. Por sesión (caja, día y cajero): el saldo inicial —la base de
// apertura, en el efectivo—, cada comprobante en orden de hora con su entrada o salida y el saldo que va quedando, y el arqueo de cierre por medio. Suma lo
// mismo que ArqueoDeCaja.Esperado (SesionesDeCaja.CobrosAsync y MovimientosAsync): los recibos por medio con el efectivo neto de las vueltas, el recibo anulado
// y su anulación (en la sesión del recibo, como en el arqueo), los egresos y los egresos anulados, la bóveda, los traslados entre cajas, la reclasificación de
// medio, la custodia y lo que entra del punto de venta con la caja única. Así el último saldo de la sesión es el esperado del arqueo.
// 2026-12-02 (pedido del dueño): con «posDetail» (apagado por defecto) abre, una por una, las ventas y reintegros de la sesión del punto de venta unida
// (caja única) debajo de «Recibido del punto de venta». Son informativas: ya están en esa línea, así que no mueven el saldo ni los totales.
public sealed partial class ReceiptsReportQueryHandler
{
    private const string RecibidoDelPuntoDeVenta = "Recibido del punto de venta";

    private sealed record MovimientoDeCajaFila(DateTime Hora, int Orden, string Concepto, string? Comprobante, string? Detalle, int? Medio, string? MedioTexto,
        decimal Entrada, decimal Salida);

    private async Task<TablaExportable> MovimientoDeCajaAsync(Ambito a, DateOnly desde, DateOnly hasta, bool detalleDelPuntoDeVenta, CancellationToken ct)
    {
        var sesiones = await (from s in db.ReceiptsCashSessions.AsNoTracking()
                              join d in db.CollectionPointDays.AsNoTracking() on s.CollectionPointDayId equals d.Id
                              where d.BusinessDate >= desde && d.BusinessDate <= hasta
                              select new { s.Id, s.PublicId, s.CashBoxId, s.CashierUserId, d.BusinessDate, s.OpenedAt, s.ClosedAt, s.OpeningBase, s.Status,
                                  s.SealedSettingsJson })
            .ToListAsync(ct);
        sesiones = sesiones.Where(s => a.IncluyeCaja(s.CashBoxId))
            .OrderBy(s => a.Cajas[s.CashBoxId].Codigo).ThenBy(s => s.BusinessDate).ThenBy(s => s.OpenedAt).ToList();
        var ids = sesiones.Select(s => s.Id).ToList();

        var recibos = await (from m in db.ReceiptMeans.AsNoTracking()
                             join r in db.IssuedReceipts.AsNoTracking() on m.ReceiptId equals r.Id
                             where r.CashSessionId != null && ids.Contains(r.CashSessionId.Value)
                             orderby r.Id, m.Ordinal
                             select new { Sesion = r.CashSessionId!.Value, r.Id, r.Number, r.RegisteredAt, r.PayerPersonId, r.ChangeGiven, r.Status, m.PaymentMeansId,
                                 m.MeansClass, m.Amount })
            .ToListAsync(ct);
        var idsDeAnulados = recibos.Where(r => r.Status == ReceiptState.Voided).Select(r => r.Id).Distinct().ToList();
        var anulaciones = (await db.ReceiptVoidings.AsNoTracking()
                .Where(v => idsDeAnulados.Contains(v.ReceiptId) && v.Status == ReceiptVoidingState.Applied)
                .Select(v => new { v.ReceiptId, v.Number, Hora = v.DecidedAt ?? v.RequestedAt })
                .ToListAsync(ct))
            .GroupBy(v => v.ReceiptId).ToDictionary(g => g.Key, g => g.OrderByDescending(v => v.Hora).First());
        var movimientos = await db.CashMovements.AsNoTracking()
            .Where(m => (ids.Contains(m.CashSessionId) && m.Kind != CashMovementKindR.Opening)
                        || (m.CounterpartSessionId != null && ids.Contains(m.CounterpartSessionId.Value) && m.Kind == CashMovementKindR.TransferBetweenBoxes))
            .Select(m => new { m.Kind, m.Number, m.CashSessionId, m.CounterpartSessionId, m.FromMeansId, m.ToMeansId, m.Amount, m.MovedAt, m.Reason })
            .ToListAsync(ct);
        var egresos = await db.CashDisbursements.AsNoTracking().Where(e => ids.Contains(e.CashSessionId))
            .Select(e => new { e.CashSessionId, e.Number, e.RegisteredAt, e.BeneficiaryPersonId, e.Amount, e.Kind, Remesa = e.ModuleAuthorizationNumber, Cuenta = e.ProductNumber })
            .ToListAsync(ct);
        var egresosAnulados = await (from v in db.CashDisbursementVoidings.AsNoTracking()
                                     join e in db.CashDisbursements.AsNoTracking() on v.CashDisbursementId equals e.Id
                                     where ids.Contains(v.CashSessionId)
                                     select new { v.CashSessionId, v.Number, v.VoidedAt, Egreso = e.Number, e.BeneficiaryPersonId, e.Amount })
            .ToListAsync(ct);
        var arqueos = await (from c in db.ReceiptsCashCounts.AsNoTracking()
                             join l in db.ReceiptsCashCountLines.AsNoTracking() on c.Id equals l.CashCountId
                             where c.CashSessionId != null && ids.Contains(c.CashSessionId.Value)
                                   && (c.Kind == CashCountKind.Closing || c.Kind == CashCountKind.Correction) && c.ReplacedAt == null
                             select new { Sesion = c.CashSessionId!.Value, Arqueo = c.Id, c.CountedAt, l.PaymentMeansId, l.Expected, l.Counted, l.Difference })
            .ToListAsync(ct);

        var ventasDelPunto = detalleDelPuntoDeVenta && ventasDeLaCajaUnida is not null
            ? await ventasDeLaCajaUnida.PorSesionesDeRecaudoAsync(sesiones.Select(s => s.PublicId).ToList(), ct)
            : [];

        var medios = await db.PaymentMeans.AsNoTracking().IgnoreQueryFilters().ToDictionaryAsync(m => m.Id, m => m.Code, ct);
        var personas = await PersonasAsync(recibos.Select(r => r.PayerPersonId).Concat(egresos.Select(e => e.BeneficiaryPersonId))
            .Concat(egresosAnulados.Select(e => e.BeneficiaryPersonId))
            .Concat(ventasDelPunto.Where(v => v.CounterpartyPersonId is not null).Select(v => v.CounterpartyPersonId!.Value)), ct);
        var usuarios = await UsuariosAsync(sesiones.Select(s => s.CashierUserId), ct);
        var otrasSesiones = movimientos.Where(m => m.Kind == CashMovementKindR.TransferBetweenBoxes)
            .SelectMany(m => new[] { m.CashSessionId, m.CounterpartSessionId ?? 0 }).Where(x => x != 0).Distinct().ToList();
        var cajaDeSesion = await db.ReceiptsCashSessions.AsNoTracking().Where(s => otrasSesiones.Contains(s.Id))
            .ToDictionaryAsync(s => s.Id, s => s.CashBoxId, ct);
        string Medio(int? id) => id is { } x ? medios.GetValueOrDefault(x) ?? string.Empty : string.Empty;
        string Persona(int id) => personas.TryGetValue(id, out var p) ? $"{p.Nombre} ({p.Documento})" : string.Empty;
        string CajaDe(int sesion) => cajaDeSesion.TryGetValue(sesion, out var c) && a.Cajas.TryGetValue(c, out var cc) ? cc.Codigo : string.Empty;

        var desfase = reloj.AhoraLocal.Offset;
        var columnas = new List<ColumnaExportable>
        {
            new("Hora"), new("Concepto"), new("Comprobante"), new("Tercero o detalle"), new("Medio"), new("Entrada", TipoDeColumna.Moneda),
            new("Salida", TipoDeColumna.Moneda), new("Saldo", TipoDeColumna.Moneda), new("Contado", TipoDeColumna.Moneda), new("Diferencia", TipoDeColumna.Moneda),
            new("_sesion", Clave: "_sesion"),
        };
        var filas = new List<FilaExportable>();
        decimal totalEntradas = 0m, totalSalidas = 0m, totalFinal = 0m, totalContado = 0m, totalDiferencia = 0m;
        foreach (var s in sesiones)
        {
            var caja = a.Cajas[s.CashBoxId];
            var punto = a.Puntos.TryGetValue(caja.Punto, out var p) ? p.Codigo : string.Empty;
            var seccion = $"{s.BusinessDate:dd/MM/yyyy} · {punto} / {caja.Codigo} · {usuarios.GetValueOrDefault(s.CashierUserId)}";
            var efectivo = MedioDelEfectivo(s.SealedSettingsJson);
            var lista = new List<MovimientoDeCajaFila>();

            foreach (var recibo in recibos.Where(r => r.Sesion == s.Id).GroupBy(r => r.Id))
            {
                var primero = recibo.First();
                var ultimoEfectivo = recibo.LastOrDefault(r => r.MeansClass == PaymentMeansClass.Cash);
                var porMedio = recibo.Select(r => (r.PaymentMeansId, Valor: ReferenceEquals(r, ultimoEfectivo) ? r.Amount - primero.ChangeGiven : r.Amount)).ToList();
                foreach (var (medio, valor) in porMedio)
                    lista.Add(new(primero.RegisteredAt, 1, "Recibo de caja", primero.Number, Persona(primero.PayerPersonId), medio, null, valor, 0m));
                if (primero.Status != ReceiptState.Voided) continue;
                var anulacion = anulaciones.GetValueOrDefault(primero.Id);
                foreach (var (medio, valor) in porMedio)
                    lista.Add(new(anulacion?.Hora ?? primero.RegisteredAt, 2, $"Anulación del recibo {primero.Number}", anulacion?.Number, Persona(primero.PayerPersonId),
                        medio, null, 0m, valor));
            }
            foreach (var e in egresos.Where(e => e.CashSessionId == s.Id))
                // 2026-12-04: la consignación desde la caja dice a qué cuenta fue y con qué remesa.
                lista.Add(e.Kind == CashDisbursementKind.BankDeposit
                    ? new(e.RegisteredAt, 1, "Consignación al banco", e.Number, $"Cuenta {e.Cuenta} · remesa {e.Remesa} · lleva {Persona(e.BeneficiaryPersonId)}", efectivo, null, 0m,
                        e.Amount)
                    : new(e.RegisteredAt, 1, "Egreso de caja", e.Number, Persona(e.BeneficiaryPersonId), efectivo, null, 0m, e.Amount));
            foreach (var e in egresosAnulados.Where(e => e.CashSessionId == s.Id))
                lista.Add(new(e.VoidedAt, 2, $"Anulación del egreso {e.Egreso}", e.Number, Persona(e.BeneficiaryPersonId), efectivo, null, e.Amount, 0m));
            foreach (var m in movimientos.Where(m => m.CashSessionId == s.Id))
            {
                var medio = m.FromMeansId ?? efectivo;
                var fila = m.Kind switch
                {
                    CashMovementKindR.SupplyFromVault => new MovimientoDeCajaFila(m.MovedAt, 1, "Provisión desde la bóveda", m.Number, m.Reason, medio, null, m.Amount, 0m),
                    CashMovementKindR.WithdrawToVault => new(m.MovedAt, 1, "Traslado a la bóveda", m.Number, m.Reason, medio, null, 0m, m.Amount),
                    CashMovementKindR.Custody => new(m.MovedAt, 1, "Recibido en custodia", m.Number, m.Reason, medio, null, m.Amount, 0m),
                    CashMovementKindR.CustodyRelease => new(m.MovedAt, 1, "Entrega de custodia", m.Number, m.Reason, medio, null, 0m, m.Amount),
                    CashMovementKindR.FromPointOfSale => new(m.MovedAt, 1, RecibidoDelPuntoDeVenta, m.Number, m.Reason, medio, null, m.Amount, 0m),
                    CashMovementKindR.ToPointOfSale => new(m.MovedAt, 1, "Pasado al punto de venta (devolución)", m.Number, m.Reason, medio, null, 0m, m.Amount),
                    CashMovementKindR.TransferBetweenBoxes => new(m.MovedAt, 1, "Traslado a otra caja",
                        m.Number, m.CounterpartSessionId is { } otra ? $"A la caja {CajaDe(otra)}" : m.Reason, medio, null, 0m, m.Amount),
                    CashMovementKindR.MeansReclassification => new(m.MovedAt, 1, "Reclasificación de medio", m.Number, m.Reason, null,
                        $"{Medio(medio)} → {Medio(m.ToMeansId)}", m.Amount, m.Amount),
                    _ => null,
                };
                if (fila is not null) lista.Add(fila);
            }
            foreach (var m in movimientos.Where(m => m.CounterpartSessionId == s.Id && m.Kind == CashMovementKindR.TransferBetweenBoxes))
                lista.Add(new(m.MovedAt, 1, "Traslado desde otra caja", m.Number, $"De la caja {CajaDe(m.CashSessionId)}", m.FromMeansId ?? efectivo, null, m.Amount, 0m));

            var saldo = s.OpeningBase;
            filas.Add(new FilaExportable([s.OpenedAt.HoraLocal(desfase), "Saldo inicial (base de apertura)", null, null, Medio(efectivo), null, null, saldo, null, null,
                s.PublicId], seccion, Resaltada: true));
            var delPunto = ventasDelPunto.Where(v => v.ReceiptsSessionPublicId == s.PublicId).OrderBy(v => v.At).ToList();
            var detalleMostrado = delPunto.Count == 0;
            void DetalleDelPunto(string titulo)
            {
                detalleMostrado = true;
                filas.Add(new FilaExportable([null, titulo, null, null, null, null, null, null, null, null, s.PublicId], seccion));
                foreach (var v in delPunto)
                    filas.Add(new FilaExportable([v.At.HoraLocal(desfase), v.Refund ? "   · Reintegro del punto de venta" : "   · Venta del punto de venta",
                        v.DocumentNumber, v.CounterpartyPersonId is { } c ? Persona(c) : null, v.MeansCode, v.Refund ? null : v.Amount, v.Refund ? v.Amount : null,
                        null, null, null, s.PublicId], seccion));
                filas.Add(new FilaExportable([null, "   Total del punto de venta", $"{delPunto.Count(v => !v.Refund)} pagos", null, null,
                    delPunto.Where(v => !v.Refund).Sum(v => v.Amount), delPunto.Where(v => v.Refund).Sum(v => v.Amount), null, null, null, s.PublicId], seccion));
            }
            foreach (var f in lista.OrderBy(f => f.Hora).ThenBy(f => f.Orden))
            {
                saldo += f.Entrada - f.Salida;
                totalEntradas += f.Entrada;
                totalSalidas += f.Salida;
                filas.Add(new FilaExportable([f.Hora.HoraLocal(desfase), f.Concepto, f.Comprobante, f.Detalle, f.MedioTexto ?? Medio(f.Medio),
                    f.Entrada == 0m ? null : f.Entrada, f.Salida == 0m ? null : f.Salida, saldo, null, null, s.PublicId], seccion));
                if (!detalleMostrado && f.Concepto == RecibidoDelPuntoDeVenta)
                    DetalleDelPunto("   Detalle del punto de venta (informativo: ya está en la línea anterior)");
            }
            if (!detalleMostrado)
                DetalleDelPunto("   Ventas del punto de venta aún no recibidas en la caja (informativo: no están en el saldo)");
            totalFinal += saldo;

            var cierre = arqueos.Where(x => x.Sesion == s.Id).GroupBy(x => x.Arqueo).OrderByDescending(g => g.First().CountedAt).FirstOrDefault();
            if (cierre is null)
            {
                filas.Add(new FilaExportable([(s.ClosedAt is { } cerrada ? cerrada.HoraLocal(desfase) : null), s.Status == CashSessionState.Open ? "Saldo esperado (la sesión sigue abierta)" : "Saldo final esperado",
                    null, null, null, null, null, saldo, null, null, s.PublicId], seccion, Resaltada: true));
                continue;
            }
            var contado = cierre.Sum(x => x.Counted);
            var diferencia = cierre.Sum(x => x.Difference);
            totalContado += contado;
            totalDiferencia += diferencia;
            foreach (var l in cierre)
                filas.Add(new FilaExportable([l.CountedAt.HoraLocal(desfase), "Arqueo de cierre", null, null, Medio(l.PaymentMeansId), null, null, l.Expected, l.Counted,
                    l.Difference, s.PublicId], seccion, Resaltada: l.Difference != 0m));
            filas.Add(new FilaExportable([null, "Saldo final de la sesión", null, null, null, null, null, saldo, contado, diferencia, s.PublicId], seccion,
                Resaltada: true));
        }
        var totales = new FilaExportable(["Total", $"{sesiones.Count} sesiones", null, null, null, totalEntradas, totalSalidas, totalFinal, totalContado,
            totalDiferencia, null]);
        return new TablaExportable("Movimiento de caja", Periodo(desde, hasta), columnas, filas, totales, []);
    }

    /// <summary>El medio de clase efectivo sellado en la sesión (donde va la base), o nulo si la sesión no lo selló.</summary>
    private static int? MedioDelEfectivo(string selladosJson)
    {
        try
        {
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(selladosJson) ? "{}" : selladosJson);
            foreach (var p in doc.RootElement.EnumerateObject())
                if (string.Equals(p.Name, "cashMeansId", StringComparison.OrdinalIgnoreCase) && p.Value.ValueKind == JsonValueKind.Number)
                    return p.Value.GetInt32();
            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

internal static class HoraLocalDeCaja
{
    /// <summary>La hora local (HH:mm) de un instante guardado en UTC.</summary>
    public static string HoraLocal(this DateTime utc, TimeSpan desfase) =>
        new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)).ToOffset(desfase).ToString("HH:mm");
}
