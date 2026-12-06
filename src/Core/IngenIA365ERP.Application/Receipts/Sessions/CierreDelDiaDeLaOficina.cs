using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Scope;
using IngenIA365ERP.Application.Inventory.Cash;
using IngenIA365ERP.Application.Receipts.Common;
using IngenIA365ERP.Domain.Entities.Receipts.Sessions;
using IngenIA365ERP.Domain.Enums.Receipts;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Receipts.Sessions;

/// <summary>Cómo está un paso de la lista de verificación del cierre del día de la oficina. (nuevo)</summary>
public enum EstadoEnElCierreDeLaOficina
{
    /// <summary>Cerrado o listo para cerrar.</summary>
    Listo = 0,

    /// <summary>Falta algo antes de cerrar el día (una caja abierta, una diferencia por aprobar…).</summary>
    Falta = 1,

    /// <summary>Para saber; no impide cerrar.</summary>
    Aviso = 2,
}

/// <summary>Un paso de la lista de verificación: de Recaudo o del punto de venta, qué es, cómo está y por qué. (nuevo)</summary>
public sealed record PasoDelCierreDeLaOficinaDto(string Area, string Name, EstadoEnElCierreDeLaOficina State, string Detail);

/// <summary>
/// La lista de verificación del cierre del día de la oficina (<c>GET /api/receipts/collection-points/{id}/days/{date}/office-close</c>). Sin el cierre
/// único (<see cref="Applies"/> en falso) el día se cierra punto por punto, como siempre. (nuevo)
/// </summary>
public sealed record CierreDeLaOficinaDto(bool Applies, string? BranchName, DateOnly BusinessDate, bool Ready, IReadOnlyList<PasoDelCierreDeLaOficinaDto> Steps);

/// <summary>
/// 2026-12-04 (pedido del dueño, fase 2 de las cajas, <c>Caja.CierreDelDiaUnico</c>): un solo cierre del día por oficina desde Recaudo. Con el cierre
/// único vigente ese día y la oficina concentrando el efectivo del punto de venta en su caja principal, cerrar el día de un punto de recaudo cierra el de
/// todos los puntos de recaudo de la oficina y el de sus puntos de venta (sin remesa: el efectivo ya está en Recaudo), y reabrirlo reabre todo junto. Antes
/// de cerrar se revisa la lista de verificación: con algo pendiente no se cierra nada. Coordinador sin transacción propia, como la caja única: cada cierre
/// es su propio comando con una clave derivada de la de la petición, así repetir la petición termina lo que quedó a medias sin repetir lo hecho. Sin el
/// cierre único, los mismos comandos de siempre. (nuevo)
/// </summary>
public sealed class CierreDelDiaDeLaOficina(
    IApplicationDbContext db,
    IAlcanceDeRecaudo alcance,
    ParametrosDeCaja parametros,
    IDateTimeService reloj,
    ISender sender)
{
    private const string AreaDeRecaudo = "Recaudo";
    private const string AreaDelPuntoDeVenta = "Punto de venta";

    /// <summary>La lista de verificación del día de la oficina del punto de recaudo <paramref name="puntoPublicId"/>.</summary>
    public async Task<Result<CierreDeLaOficinaDto>> ListaAsync(Guid puntoPublicId, DateOnly dia, CancellationToken ct)
    {
        var punto = await Setup.AlcanceDePuntos.PuntoVisibleAsync(db, alcance, puntoPublicId, seguir: false, ct);
        if (punto is null) return Result.Failure<CierreDeLaOficinaDto>(ErroresDeRecaudo.NoEncontrado("El punto de recaudo"));
        if (!await CierreDelDiaUnico.LoCierraRecaudoAsync(db, parametros, punto.BranchId, dia, ct))
            return Result.Success(new CierreDeLaOficinaDto(false, null, dia, false, []));
        return Result.Success(await ArmarAsync(punto.BranchId, dia, ct));
    }

    /// <summary>
    /// Cierra el día: con el cierre único, el de toda la oficina (primero el punto de recaudo elegido, después los demás puntos de recaudo con día abierto y
    /// al final los puntos de venta, con su cierre ligado al del punto elegido); sin él, sólo el del punto, como siempre.
    /// </summary>
    public async Task<Result<DayCloseDto>> CerrarAsync(Guid puntoPublicId, DateOnly dia, Guid clave, CancellationToken ct)
    {
        var punto = await Setup.AlcanceDePuntos.PuntoVisibleAsync(db, alcance, puntoPublicId, seguir: false, ct);
        if (punto is null) return Result.Failure<DayCloseDto>(ErroresDeRecaudo.NoEncontrado("El punto de recaudo"));
        var oficina = punto.BranchId;
        if (!await CierreDelDiaUnico.LoCierraRecaudoAsync(db, parametros, oficina, dia, ct))
            return await sender.Send(new CloseCollectionPointDayCommand(puntoPublicId, dia) { OperationKey = clave }, ct);
        if (!(await alcance.ObtenerAsync(ct)).IncluyeOficina(oficina)) return Result.Failure<DayCloseDto>(ErroresDeRecaudo.DiaDeLaOficinaFueraDeAlcance());
        if (dia > reloj.HoyLocal) return Result.Failure<DayCloseDto>(ErroresDeRecaudo.DiaQueNoHaLlegado());

        var lista = await ArmarAsync(oficina, dia, ct);
        if (!lista.Ready)
            return Result.Failure<DayCloseDto>(ErroresDeRecaudo.DiaDeLaOficinaPendiente(lista.Steps
                .Where(p => p.State == EstadoEnElCierreDeLaOficina.Falta).Select(p => $"{p.Name}: {p.Detail}").ToList()));

        // El punto elegido primero: su cierre es al que quedan ligados los del punto de venta. Si ese día no tuvo cajas, el día se crea para cerrarlo (el
        // día de la oficina queda cerrado también en él).
        var elegido = await AsegurarDiaAsync(punto.Id, dia, ct);
        DayClose? vigente;
        if (elegido.Status == CollectionPointDayStatus.Closed)
            vigente = await CierresDelDia.VigenteAsync(db, elegido.Id, ct);
        else
        {
            var cerrado = await sender.Send(new CloseCollectionPointDayCommand(puntoPublicId, dia) { OperationKey = CajaUnica.Derivada(clave, $"recaudo:{puntoPublicId:N}") }, ct);
            if (cerrado.IsFailure) return cerrado;
            vigente = await CierresDelDia.VigenteAsync(db, elegido.Id, ct);
        }
        if (vigente is null) return Result.Failure<DayCloseDto>(ErroresDeRecaudo.DiaNoCerrado());

        foreach (var otro in await DiasDeRecaudoAsync(oficina, dia, ct))
        {
            if (otro.PuntoId == punto.Id || otro.Estado == CollectionPointDayStatus.Closed) continue;
            var cerrado = await sender.Send(new CloseCollectionPointDayCommand(otro.PuntoPublicId, dia)
                { OperationKey = CajaUnica.Derivada(clave, $"recaudo:{otro.PuntoPublicId:N}") }, ct);
            if (cerrado.IsFailure) return cerrado;
        }

        var delPunto = await sender.Send(new ListPosDaysForReceiptsQuery(oficina, dia), ct);
        if (delPunto.IsFailure) return Result.Failure<DayCloseDto>(delPunto.Error);
        foreach (var p in delPunto.Value.Where(p => p.DayClosePublicId is null))
        {
            var cerrado = await sender.Send(new ExecuteDayCloseCommand(p.PointOfSalePublicId, dia)
            {
                DesdeRecaudo = true,
                ReceiptsDayClosePublicId = vigente.PublicId,
                OperationKey = CajaUnica.Derivada(clave, $"punto-de-venta:{p.PointOfSalePublicId:N}"),
            }, ct);
            if (cerrado.IsFailure) return Result.Failure<DayCloseDto>(cerrado.Error);
        }
        return Result.Success(await CierresDelDia.DtoAsync(db, vigente, ct));
    }

    /// <summary>
    /// Reabre el día: si el cierre del punto cerró también el del punto de venta (o rige el cierre único), reabre todo junto —el punto elegido, los demás
    /// puntos de recaudo cerrados de la oficina y los cierres del punto de venta que hizo Recaudo—; si no, sólo el del punto, como siempre.
    /// </summary>
    public async Task<Result<DayCloseDto>> ReabrirAsync(Guid puntoPublicId, DateOnly dia, string motivo, Guid clave, CancellationToken ct)
    {
        var punto = await Setup.AlcanceDePuntos.PuntoVisibleAsync(db, alcance, puntoPublicId, seguir: false, ct);
        if (punto is null) return Result.Failure<DayCloseDto>(ErroresDeRecaudo.NoEncontrado("El punto de recaudo"));
        var oficina = punto.BranchId;
        var delPunto = await sender.Send(new ListPosDaysForReceiptsQuery(oficina, dia), ct);
        if (delPunto.IsFailure) return Result.Failure<DayCloseDto>(delPunto.Error);
        var deRecaudo = delPunto.Value.Where(p => p.DayClosePublicId is not null && p.ReceiptsDayClosePublicId is not null).ToList();
        var junta = deRecaudo.Count > 0 || await CierreDelDiaUnico.LoCierraRecaudoAsync(db, parametros, oficina, dia, ct);
        if (!junta) return await sender.Send(new ReopenCollectionPointDayCommand(puntoPublicId, dia, motivo) { OperationKey = clave }, ct);
        if (!(await alcance.ObtenerAsync(ct)).IncluyeOficina(oficina)) return Result.Failure<DayCloseDto>(ErroresDeRecaudo.DiaDeLaOficinaFueraDeAlcance());

        var reabierto = await sender.Send(new ReopenCollectionPointDayCommand(puntoPublicId, dia, motivo)
            { OperationKey = CajaUnica.Derivada(clave, $"recaudo:{puntoPublicId:N}") }, ct);
        if (reabierto.IsFailure) return reabierto;
        foreach (var otro in await DiasDeRecaudoAsync(oficina, dia, ct))
        {
            if (otro.PuntoId == punto.Id || otro.Estado != CollectionPointDayStatus.Closed) continue;
            var r = await sender.Send(new ReopenCollectionPointDayCommand(otro.PuntoPublicId, dia, motivo)
                { OperationKey = CajaUnica.Derivada(clave, $"recaudo:{otro.PuntoPublicId:N}") }, ct);
            if (r.IsFailure) return r;
        }
        foreach (var p in deRecaudo)
        {
            var r = await sender.Send(new ReopenDayCloseCommand(p.DayClosePublicId!.Value, motivo)
            {
                DesdeRecaudo = true,
                OperationKey = CajaUnica.Derivada(clave, $"punto-de-venta:{p.PointOfSalePublicId:N}"),
            }, ct);
            if (r.IsFailure) return Result.Failure<DayCloseDto>(r.Error);
        }
        return reabierto;
    }

    /// <summary>La lista de verificación: cada punto de recaudo de la oficina con día, cada punto de venta con sesiones y las entregas por recibir.</summary>
    private async Task<CierreDeLaOficinaDto> ArmarAsync(int oficina, DateOnly dia, CancellationToken ct)
    {
        var pasos = new List<PasoDelCierreDeLaOficinaDto>();
        var nombre = await db.Branches.AsNoTracking().IgnoreQueryFilters().Where(b => b.Id == oficina).Select(b => b.Name).FirstOrDefaultAsync(ct);

        var dias = await DiasDeRecaudoAsync(oficina, dia, ct);
        var idsDeDias = dias.Select(d => d.DiaId).ToList();
        var sesiones = await db.ReceiptsCashSessions.AsNoTracking().Where(s => idsDeDias.Contains(s.CollectionPointDayId))
            .Select(s => new { s.Id, s.CollectionPointDayId, s.Status }).ToListAsync(ct);
        var idsDeSesiones = sesiones.Select(s => s.Id).ToList();
        var reaperturas = await db.CashSessionReopenRequests.AsNoTracking()
            .Where(r => idsDeSesiones.Contains(r.CashSessionId) && r.Status == CashSessionReopenRequestState.Pending)
            .Select(r => r.CashSessionId).ToListAsync(ct);
        foreach (var d in dias)
        {
            var nombreDelPunto = $"{d.Codigo} · {d.Nombre}";
            if (d.Estado == CollectionPointDayStatus.Closed)
            {
                pasos.Add(new(AreaDeRecaudo, nombreDelPunto, EstadoEnElCierreDeLaOficina.Listo, "Día cerrado."));
                continue;
            }
            var suyas = sesiones.Where(s => s.CollectionPointDayId == d.DiaId).ToList();
            var faltas = new List<string>();
            var abiertas = suyas.Count(s => s.Status is CashSessionState.Open or CashSessionState.Closing or CashSessionState.ForgottenOpen);
            if (abiertas > 0) faltas.Add($"{abiertas} caja(s) abierta(s)");
            var diferencias = suyas.Count(s => s.Status == CashSessionState.ClosedWithDifferencePending);
            if (diferencias > 0) faltas.Add($"{diferencias} caja(s) con diferencias por aprobar");
            var solicitudes = suyas.Count(s => reaperturas.Contains(s.Id));
            if (solicitudes > 0) faltas.Add($"{solicitudes} solicitud(es) para reabrir una caja sin decidir");
            pasos.Add(faltas.Count == 0
                ? new(AreaDeRecaudo, nombreDelPunto, EstadoEnElCierreDeLaOficina.Listo, $"Listo para cerrar ({suyas.Count} caja(s) cerrada(s)).")
                : new(AreaDeRecaudo, nombreDelPunto, EstadoEnElCierreDeLaOficina.Falta, string.Join(", ", faltas) + "."));
        }

        var delPunto = await sender.Send(new ListPosDaysForReceiptsQuery(oficina, dia), ct);
        foreach (var p in delPunto.IsSuccess ? delPunto.Value : [])
        {
            var nombreDelPunto = $"{p.Code} · {p.Name}";
            if (p.DayClosePublicId is not null)
            {
                pasos.Add(new(AreaDelPuntoDeVenta, nombreDelPunto, EstadoEnElCierreDeLaOficina.Listo,
                    p.ReceiptsDayClosePublicId is null ? "Día cerrado en el punto de venta." : "Día cerrado desde Recaudo."));
                continue;
            }
            var faltas = new List<string>();
            if (p.OpenSessions.Count > 0)
                faltas.Add("cerrar primero " + string.Join(", ", p.OpenSessions.Select(s => $"la caja {s.CashRegisterCode} de {s.CashierName}")));
            if (p.DifferencesPending.Count > 0) faltas.Add($"diferencias de arqueo por aprobar ({string.Join(", ", p.DifferencesPending)})");
            pasos.Add(faltas.Count == 0
                ? new(AreaDelPuntoDeVenta, nombreDelPunto, EstadoEnElCierreDeLaOficina.Listo, $"Listo para cerrar ({p.Sessions} caja(s) cerrada(s)).")
                : new(AreaDelPuntoDeVenta, nombreDelPunto, EstadoEnElCierreDeLaOficina.Falta, string.Join("; ", faltas) + "."));
        }

        // Lo que una caja del punto de venta entregó y la caja principal todavía no recibió no impide cerrar: lo recibe la caja principal en su próxima sesión.
        var retiros = await sender.Send(new ListPosWithdrawalsToSafeQuery(oficina, dia, dia), ct);
        if (retiros.IsSuccess && retiros.Value.Count > 0)
        {
            var ids = retiros.Value.Select(r => (Guid?)r.DocumentPublicId).ToList();
            var recibidos = await db.CashMovements.AsNoTracking().Where(m => ids.Contains(m.PosMovementDocumentPublicId))
                .Select(m => m.PosMovementDocumentPublicId).ToListAsync(ct);
            var porRecibir = retiros.Value.Where(r => !recibidos.Contains(r.DocumentPublicId)).ToList();
            if (porRecibir.Count > 0)
                pasos.Add(new(AreaDelPuntoDeVenta, "Entregas a la caja principal", EstadoEnElCierreDeLaOficina.Aviso,
                    $"{porRecibir.Count} entrega(s) por recibir por {porRecibir.Sum(r => r.Amount):N0} "
                    + $"({string.Join(", ", porRecibir.Select(EntregasDelPuntoDeVenta.Rotulo).Distinct())}): las recibe la caja principal en su próxima sesión."));
        }

        return new CierreDeLaOficinaDto(true, nombre, dia, pasos.All(p => p.State != EstadoEnElCierreDeLaOficina.Falta), pasos);
    }

    private sealed record DiaDeRecaudo(int PuntoId, Guid PuntoPublicId, string Codigo, string Nombre, int DiaId, CollectionPointDayStatus Estado);

    /// <summary>Los días de los puntos de recaudo de la oficina en esa fecha (un punto sin cajas ese día no tiene día).</summary>
    private async Task<IReadOnlyList<DiaDeRecaudo>> DiasDeRecaudoAsync(int oficina, DateOnly dia, CancellationToken ct) =>
        await (from d in db.CollectionPointDays.AsNoTracking()
               join p in db.CollectionPoints.AsNoTracking() on d.CollectionPointId equals p.Id
               where p.BranchId == oficina && d.BusinessDate == dia
               orderby p.Code
               select new DiaDeRecaudo(p.Id, p.PublicId, p.Code, p.Name, d.Id, d.Status)).ToListAsync(ct);

    /// <summary>El día del punto en esa fecha; si no tuvo cajas, se crea abierto para cerrarlo con la oficina.</summary>
    private async Task<CollectionPointDay> AsegurarDiaAsync(int punto, DateOnly dia, CancellationToken ct)
    {
        var existente = await db.CollectionPointDays.AsNoTracking().FirstOrDefaultAsync(d => d.CollectionPointId == punto && d.BusinessDate == dia, ct);
        if (existente is not null) return existente;
        var nuevo = new CollectionPointDay { CollectionPointId = punto, BusinessDate = dia };
        db.CollectionPointDays.Add(nuevo);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Otra petición lo creó a la vez: vale el suyo.
            db.DescartarCambios();
            return await db.CollectionPointDays.AsNoTracking().FirstAsync(d => d.CollectionPointId == punto && d.BusinessDate == dia, ct);
        }
        return nuevo;
    }
}
