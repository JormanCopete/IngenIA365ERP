using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Inventory.Cash;
using IngenIA365ERP.Application.Inventory.Common;
using IngenIA365ERP.Domain.Enums.Core;
using IngenIA365ERP.Domain.Enums.Inventory;
using IngenIA365ERP.Domain.Enums.Receipts;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Inventory.Sales;

/// <summary>
/// 2026-12-05 (pedido del dueño): una nota con reintegro en efectivo no deja la caja de quien la hace en negativo. El 05/12 una nota en efectivo se
/// confirmó en una caja sin efectivo, la caja quedó en −14.000 y sólo se supo al cerrar (la caja única rechaza un medio en negativo). Compara, por sesión y
/// medio que se cuenta físicamente, lo que la nota reintegra con lo esperado confirmado de la sesión.
/// <list type="bullet">
/// <item>La confirmación mira sólo la caja del punto de venta (<see cref="FaltanteAsync"/> sin Recaudo): así la caja nunca queda en negativo.</item>
/// <item>Si la caja está unida a Recaudo y su oficina concentra el efectivo (<c>Caja.PuntoDeVentaEnRecaudo</c> en «Concentrar»), lo que ya pasó a Recaudo
/// también respalda la devolución (opción B del dueño): antes de confirmar, el coordinador de la caja única trae lo que falta
/// (<see cref="GetCashRefundShortfallsQuery"/>, el traspaso inverso). El borrador avisa contando ese efectivo.</item>
/// </list>
/// Si no alcanza, <see cref="ErroresDeVentas.RefundExceedsCash"/> con lo que falta y las salidas. Sólo mira el efectivo (clase <c>Cash</c>): la tarjeta
/// se reintegra por el datáfono y el cheque se gira, no sale del cajón. Dentro de la confirmación el control se repite con el cerrojo de la sesión
/// (<see cref="BloquearYRevisarAsync"/>): dos notas a la vez sobre la misma caja no se pasan. (nuevo)
/// </summary>
public sealed class EfectivoParaReintegros(IApplicationDbContext db, SesionesDeCaja sesiones, ICerrojoPorClave? cerrojo = null)
{
    /// <summary>Un reintegro que sale de una sesión: la sesión, el medio, su código y el valor.</summary>
    public sealed record Reintegro(int SesionId, int MedioId, string CodigoDelMedio, decimal Valor);

    /// <summary>Lo que le falta a una sesión en un medio: lo que tiene, lo que devuelve y si su efectivo se mueve desde Recaudo (y con qué sesión).</summary>
    public sealed record Falta(CashSessionSnapshot Sesion, int MedioId, string CodigoDelMedio, decimal Disponible, decimal Valor)
    {
        public decimal Faltante => Valor - Disponible;
    }

    /// <summary>
    /// Lo que hace falta saber de la sesión del punto de venta. <see cref="Ciego"/>: el cajero cuenta el efectivo sin ver lo esperado (<c>Caja.CierreCiego</c>),
    /// así que los mensajes no dicen cuánto hay (2026-12-05).
    /// </summary>
    public sealed record CashSessionSnapshot(int Id, Guid PublicId, string Caja, Guid? Recaudo, bool MueveDesdeRecaudo, bool Ciego = false);

    /// <summary>Todo lo que falta, por sesión y medio, contando sólo lo que tiene la caja del punto de venta.</summary>
    public async Task<IReadOnlyList<Falta>> FaltasAsync(IReadOnlyList<Reintegro> reintegros, CancellationToken ct)
    {
        var faltas = new List<Falta>();
        if (reintegros.Count == 0) return faltas;
        var medios = reintegros.Select(r => r.MedioId).Distinct().ToList();
        var fisicos = await db.PaymentMeans.AsNoTracking().IgnoreQueryFilters()
            .Where(m => medios.Contains(m.Id) && m.CountMethod == CashCountMethod.PhysicalCount && m.Class == PaymentMeansClass.Cash)
            .Select(m => m.Id).ToListAsync(ct);
        foreach (var grupo in reintegros.Where(r => fisicos.Contains(r.MedioId) && r.Valor > 0m).GroupBy(r => r.SesionId))
        {
            var sesion = await db.CashSessions.AsNoTracking().FirstOrDefaultAsync(s => s.Id == grupo.Key, ct);
            if (sesion is null) continue;
            var esperado = await sesiones.EsperadoAsync(sesion, null, ct);
            CashSessionSnapshot? foto = null;
            foreach (var porMedio in grupo.GroupBy(r => r.MedioId))
            {
                var disponible = Math.Max(0m, esperado.Lines.Where(l => l.Medio.PaymentMeansId == porMedio.Key).Sum(l => l.Expected));
                var valor = porMedio.Sum(r => r.Valor);
                if (valor <= disponible) continue;
                foto ??= new CashSessionSnapshot(sesion.Id, sesion.PublicId,
                    await db.CashRegisters.AsNoTracking().IgnoreQueryFilters().Where(c => c.Id == sesion.CashRegisterId).Select(c => c.Code).FirstOrDefaultAsync(ct)
                        ?? string.Empty,
                    sesion.LinkedSessionPublicId, await sesiones.MueveDesdeRecaudoAsync(sesion, ct),
                    IngenIA365ERP.Application.Receipts.Common.CierreCiego.Oculta(await sesiones.AlcanceDelCierreCiegoAsync(sesion.IsBlindCount, ct), esEfectivo: true));
                faltas.Add(new Falta(foto, porMedio.Key, porMedio.First().CodigoDelMedio, disponible, valor));
            }
        }
        return faltas;
    }

    /// <summary>
    /// El primer faltante o nulo si todo cabe. Con <paramref name="contarRecaudo"/>, en una caja que mueve su efectivo desde Recaudo también cuenta el
    /// efectivo de la sesión de Recaudo unida (lo que el coordinador puede traer).
    /// </summary>
    public async Task<Error?> FaltanteAsync(IReadOnlyList<Reintegro> reintegros, CancellationToken ct, bool contarRecaudo = false)
    {
        foreach (var f in await FaltasAsync(reintegros, ct))
        {
            var deRecaudo = contarRecaudo && f.Sesion.MueveDesdeRecaudo && f.Sesion.Recaudo is { } r && await EsElEfectivoAsync(f.MedioId, ct)
                ? await EfectivoDeRecaudoAsync(r, ct)
                : (decimal?)null;
            if (deRecaudo is { } extra && f.Disponible + extra >= f.Valor) continue;
            return f.Sesion.Ciego
                ? ErroresDeVentas.RefundExceedsCashSinCifra(f.Sesion.Caja, f.CodigoDelMedio, deRecaudo is not null)
                : ErroresDeVentas.RefundExceedsCash(f.Sesion.Caja, f.CodigoDelMedio, f.Disponible + (deRecaudo ?? 0m), f.Valor, deRecaudo is not null);
        }
        return null;
    }

    /// <summary>
    /// Dentro de la transacción de la confirmación: toma el cerrojo de cada sesión de la que sale efectivo (en orden de Id) y vuelve a mirar, ya sin
    /// carreras, que la caja lo tenga. Nulo si cabe.
    /// </summary>
    public async Task<Error?> BloquearYRevisarAsync(IReadOnlyList<Reintegro> reintegros, CancellationToken ct)
    {
        if (cerrojo is not null)
            foreach (var id in reintegros.Where(r => r.Valor > 0m).Select(r => r.SesionId).Distinct().Order())
                await cerrojo.BloquearAsync(ClavesDeCerrojo.SesionDeCaja(id), ct);
        return await FaltanteAsync(reintegros, ct);
    }

    /// <summary>¿Es el medio de efectivo (el que el traspaso lleva a Recaudo)?</summary>
    public async Task<bool> EsElEfectivoAsync(int medio, CancellationToken ct) => (await sesiones.EfectivoAsync(ct))?.Id == medio;

    /// <summary>Lo que la sesión de Recaudo puede dar para una devolución, si está abierta (<see cref="DisponibleEnRecaudoAsync"/>); cero si no.</summary>
    public Task<decimal> EfectivoDeRecaudoAsync(Guid sesionDeRecaudo, CancellationToken ct) => DisponibleEnRecaudoAsync(db, sesionDeRecaudo, ct);

    /// <summary>
    /// 2026-12-05: el efectivo de la sesión de Recaudo abierta menos lo que ya se trajo a sus cajas unidas para devoluciones y todavía no salió de
    /// Recaudo (el traspaso inverso confirmado en el punto de venta sin su <c>ToPointOfSale</c>): así dos traspasos inversos seguidos no cuentan dos
    /// veces el mismo dinero. Cero si la sesión no está abierta. (nuevo)
    /// </summary>
    public static async Task<decimal> DisponibleEnRecaudoAsync(IApplicationDbContext db, Guid sesionDeRecaudo, CancellationToken ct)
    {
        var sesion = await db.ReceiptsCashSessions.AsNoTracking().FirstOrDefaultAsync(s => s.PublicId == sesionDeRecaudo, ct);
        if (sesion is null || sesion.Status != CashSessionState.Open) return 0m;
        var efectivo = await IngenIA365ERP.Application.Receipts.Sessions.SesionesDeCaja.EfectivoAsync(db, sesion, ct);
        var entrados = db.CashMovements.AsNoTracking().Where(m => m.PosMovementDocumentPublicId != null).Select(m => m.PosMovementDocumentPublicId!.Value);
        var porSalir = await (from d in db.InventoryDocuments.AsNoTracking()
                              join m in db.CashMovementDetails.AsNoTracking() on d.Id equals m.DocumentId
                              join s in db.CashSessions.AsNoTracking() on m.CashSessionId equals s.Id
                              where s.LinkedSessionPublicId == sesionDeRecaudo && !m.IsDeleted && d.Class == DocumentClass.CashMovement
                                    && d.Status == DocumentStatus.Confirmed && d.Reason == TraspasosDeLaCajaUnida.MotivoInverso
                                    && !entrados.Contains(d.PublicId)
                              select (decimal?)m.Amount).SumAsync(ct) ?? 0m;
        return Math.Max(0m, efectivo - porSalir);
    }
}

/// <summary>Lo que le falta a una caja unida a Recaudo para devolver el efectivo de una nota, y que puede traer de Recaudo. (nuevo)</summary>
public sealed record FaltaDeEfectivoDto(Guid PosSessionPublicId, Guid ReceiptsSessionPublicId, string CashRegisterCode, string PaymentMeansCode,
    decimal Available, decimal Refund, decimal Shortfall, bool BlindCount = false);

/// <summary>
/// 2026-12-05: lo que le falta en efectivo a cada caja del punto de venta de los reintegros del borrador de la nota <see cref="DocumentPublicId"/>, sólo
/// donde la caja mueve su efectivo desde Recaudo (unida y su oficina concentra). Vacío si es otro documento, no está en borrador ni en aprobación, o nada falta. Sin ruta: lo
/// pide el coordinador de la caja única antes de confirmar la nota. (nuevo)
/// </summary>
public sealed record GetCashRefundShortfallsQuery(Guid DocumentPublicId) : IRequest<Result<IReadOnlyList<FaltaDeEfectivoDto>>>;

public sealed class GetCashRefundShortfallsQueryHandler(IApplicationDbContext db, EfectivoParaReintegros efectivo)
    : IRequestHandler<GetCashRefundShortfallsQuery, Result<IReadOnlyList<FaltaDeEfectivoDto>>>
{
    public async Task<Result<IReadOnlyList<FaltaDeEfectivoDto>>> Handle(GetCashRefundShortfallsQuery request, CancellationToken ct)
    {
        var nota = await db.InventoryDocuments.AsNoTracking().Where(d => d.PublicId == request.DocumentPublicId)
            .Select(d => new { d.Id, d.Status }).FirstOrDefaultAsync(ct);
        if (nota is null || nota.Status is not (DocumentStatus.Draft or DocumentStatus.PendingApproval)) return Result.Success<IReadOnlyList<FaltaDeEfectivoDto>>([]);
        var reintegros = await db.DocumentPayments.AsNoTracking()
            .Where(p => p.DocumentId == nota.Id && !p.IsDeleted && p.Direction == PaymentDirection.Refunded && p.CashSessionId != null)
            .Select(p => new EfectivoParaReintegros.Reintegro(p.CashSessionId!.Value, p.PaymentMeansId, p.MeansCode, p.Amount)).ToListAsync(ct);
        var lista = new List<FaltaDeEfectivoDto>();
        foreach (var f in await efectivo.FaltasAsync(reintegros, ct))
            if (f.Sesion.MueveDesdeRecaudo && f.Sesion.Recaudo is { } recaudo && await efectivo.EsElEfectivoAsync(f.MedioId, ct))
                lista.Add(new FaltaDeEfectivoDto(f.Sesion.PublicId, recaudo, f.Sesion.Caja, f.CodigoDelMedio, f.Disponible, f.Valor, f.Faltante, f.Sesion.Ciego));
        return Result.Success<IReadOnlyList<FaltaDeEfectivoDto>>(lista);
    }
}
