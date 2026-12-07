using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Inventory.Common;
using IngenIA365ERP.Application.Inventory.Documents;
using IngenIA365ERP.Application.Inventory.Pos;
using IngenIA365ERP.Application.Inventory.Reports;
using IngenIA365ERP.Application.Payroll.Services;
using IngenIA365ERP.Application.Receipts.Common;
using IngenIA365ERP.Domain.Entities.Core.Payments;
using IngenIA365ERP.Domain.Entities.Inventory.Documents;
using IngenIA365ERP.Domain.Entities.Inventory.Pos;
using IngenIA365ERP.Domain.Enums.Core;
using IngenIA365ERP.Domain.Enums.Inventory;
using IngenIA365ERP.Domain.Inventory.Documents;
using IngenIA365ERP.Domain.Sales.Cash;
using IngenIA365ERP.Domain.Sales.Payments;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Inventory.Cash;

/// <summary>
/// Lo que comparten los comandos y las consultas de la caja (feature 012, I3, T617–T620; contracts/api.md §21):
/// <list type="bullet">
/// <item>la sesión visible: existe, su punto está en el alcance y es del usuario —o quien pregunta tiene
/// <c>Inventory.CashSessions.ViewAll</c>—; si no, nula (el mismo 404 que la inexistente);</item>
/// <item>el esperado de una sesión por <see cref="CalculadoraDeEsperado"/> (pura): el catálogo de medios, la base del fondo fijo en el
/// efectivo, los pagos de los documentos <b>confirmados</b> de la sesión y los movimientos de caja que la tocan como origen o destino
/// (sólo cuentan los confirmados);</item>
/// <item>el medio de efectivo (el primero activo de clase <c>Cash</c> por orden de presentación) y el <see cref="CashSessionDto"/>.</item>
/// </list>
/// (nuevo)
/// </summary>
public sealed class SesionesDeCaja(
    IApplicationDbContext db,
    IActorActual actorActual,
    IAlcanceDeInventario alcanceDeLaPeticion,
    IPermissionChecker permisos,
    IngenIA365ERP.Application.Receipts.Common.ParametrosDeCaja? parametros = null,
    IDateTimeService? reloj = null)
{
    /// <summary>
    /// 2026-11-24: si rige el arqueo estricto (<c>Caja.ArqueoEstricto</c>, parámetro de la caja que comparten Recaudo y el punto de venta). Sin lector
    /// de parámetros (las pruebas que construyen el servicio a mano) rige el estricto, como hasta ese día.
    /// </summary>
    public async Task<bool> ArqueoEstrictoAsync(CancellationToken ct) =>
        parametros is null || reloj is null || await IngenIA365ERP.Application.Receipts.Common.ArqueoEstricto.EsAsync(parametros, reloj.HoyLocal, ct);

    /// <summary>
    /// 2026-12-02: si el cajero cuenta sin ver lo esperado: con el arqueo estricto, lo sellado en la sesión (<paramref name="selladoEnLaSesion"/>); con el
    /// sencillo, <c>Caja.CierreCiego</c> (el de Recaudo, común a las dos cajas). Sin lector de parámetros, lo sellado, como con el estricto.
    /// </summary>
    public async Task<bool> CierreCiegoAsync(bool selladoEnLaSesion, CancellationToken ct) =>
        await AlcanceDelCierreCiegoAsync(selladoEnLaSesion, ct) != AlcanceDelCierreCiego.Ninguno;

    /// <summary>2026-12-03: qué medios se cuentan sin ver lo esperado (todos, sólo el efectivo o ninguno). Sin lector de parámetros, lo sellado.</summary>
    public async Task<AlcanceDelCierreCiego> AlcanceDelCierreCiegoAsync(bool selladoEnLaSesion, CancellationToken ct) =>
        parametros is null || reloj is null
            ? selladoEnLaSesion ? AlcanceDelCierreCiego.TodosLosMedios : AlcanceDelCierreCiego.Ninguno
            : await CierreCiego.AlcanceAsync(parametros, selladoEnLaSesion, reloj.HoyLocal, ct);

    /// <summary>
    /// 2026-11-25: si sólo los cajeros asignados abren la caja (<c>Caja.SoloCajerosAsignados</c>, parámetro de la caja que comparten Recaudo y el punto de
    /// venta). Sin lector de parámetros rige encendido, su defecto.
    /// </summary>
    public async Task<bool> SoloCajerosAsignadosAsync(CancellationToken ct) =>
        parametros is null || reloj is null || await IngenIA365ERP.Application.Receipts.Common.SoloCajerosAsignados.EsAsync(parametros, reloj.HoyLocal, ct);

    /// <summary>
    /// 2026-11-26: un cajero, una sesión (<c>Caja.UnaSesionPorCajero</c>, el de Recaudo, común a las dos cajas). Sin lector de parámetros, encendido.
    /// </summary>
    public async Task<bool> UnaSesionPorCajeroAsync(CancellationToken ct) =>
        parametros is null || reloj is null
        || await parametros.SiNoAsync(IngenIA365ERP.Domain.Receipts.Parameters.ParametrosDeRecaudoYTesoreria.CajaUnaSesionPorCajero, reloj.HoyLocal, ct);

    /// <summary>
    /// 2026-11-26: el tratamiento del faltante (<c>Caja.TratamientoFaltante</c>, el de Recaudo, común a las dos cajas), en el vocabulario del punto de venta.
    /// Con el arqueo sencillo, el de Caja.FaltanteDelArqueoSencillo, como en Recaudo. Sin lector de parámetros, al gasto.
    /// </summary>
    public async Task<string> TratamientoDelFaltanteAsync(CancellationToken ct)
    {
        if (parametros is null || reloj is null) return EvaluadorDeArqueo.FaltanteAlGasto;
        // 2026-11-28: con el arqueo sencillo manda Caja.FaltanteDelArqueoSencillo (al gasto por defecto, o al cajero).
        if (!await ArqueoEstrictoAsync(ct))
            return await IngenIA365ERP.Application.Receipts.Common.FaltanteDelArqueoSencillo.AlCajeroAsync(parametros, reloj.HoyLocal, ct)
                ? EvaluadorDeArqueo.FaltanteACargoDelCajero : EvaluadorDeArqueo.FaltanteAlGasto;
        var valor = await parametros.TextoAsync(IngenIA365ERP.Domain.Receipts.Parameters.ParametrosDeRecaudoYTesoreria.CajaTratamientoFaltante, reloj.HoyLocal, ct);
        return valor == "CashierReceivable" ? EvaluadorDeArqueo.FaltanteACargoDelCajero : EvaluadorDeArqueo.FaltanteAlGasto;
    }

    /// <summary>
    /// 2026-12-04 (fase 2 de las cajas, <c>Caja.PuntoDeVentaEnRecaudo</c> en «Concentrar»): si una caja suelta del punto de venta de la oficina
    /// <paramref name="sucursal"/> entrega todo su efectivo a la caja principal al cerrar (o lo lleva a la caja fuerte). Sin lector de parámetros, no.
    /// </summary>
    public async Task<bool> ConcentraEnLaCajaPrincipalAsync(int sucursal, CancellationToken ct) =>
        parametros is not null && reloj is not null
        && await IngenIA365ERP.Application.Receipts.Common.PuntoDeVentaEnRecaudo.OficinaConcentraAsync(db, parametros, sucursal, reloj.HoyLocal, ct);

    /// <summary>
    /// 2026-12-07 (pedido del dueño: el movimiento de efectivo del punto de venta igual al de Recaudo): si las cajas sueltas del punto de venta de la oficina
    /// <paramref name="sucursal"/> le entregan el efectivo a la caja principal (<c>Caja.PuntoDeVentaEntregaALaCajaPrincipal</c> o «Concentrar», con caja
    /// principal). Sin lector de parámetros, no. (nuevo)
    /// </summary>
    public async Task<bool> EntregaALaCajaPrincipalAsync(int sucursal, CancellationToken ct) =>
        parametros is not null && reloj is not null
        && await IngenIA365ERP.Application.Receipts.Common.PuntoDeVentaEnRecaudo.OficinaEntregaALaPrincipalAsync(db, parametros, sucursal, reloj.HoyLocal, ct);

    /// <summary>
    /// 2026-12-04 (fase 2 de las cajas): si la caja unida a Recaudo (caja única) de la sesión <paramref name="sesion"/> mueve su efectivo sólo desde Recaudo:
    /// unida y su oficina concentra el efectivo del punto de venta en la caja principal. Sin lector de parámetros, no.
    /// </summary>
    public async Task<bool> MueveDesdeRecaudoAsync(CashSession sesion, CancellationToken ct) =>
        sesion.LinkedSessionPublicId is not null
        && await ConcentraEnLaCajaPrincipalAsync(await db.PointsOfSale.AsNoTracking().IgnoreQueryFilters()
            .Where(p => p.Id == sesion.PointOfSaleId).Select(p => p.BranchId).FirstAsync(ct), ct);

    public const string PermisoVerTodas = "Inventory.CashSessions.ViewAll";

    private bool? _veTodas;

    /// <summary>¿Quien pregunta ve (y cierra) las sesiones de otros cajeros? Memorizado por petición.</summary>
    public async Task<bool> VeTodasAsync(CancellationToken ct) => _veTodas ??= await permisos.HasPermissionAsync(PermisoVerTodas, ct);

    /// <summary>El <c>SEC_Users.Id</c> de quien pregunta (nunca el entero del token), o nulo.</summary>
    public async Task<int?> UsuarioAsync(CancellationToken ct) => (await actorActual.ObtenerAsync(ct)).UserId;

    /// <summary>La sesión <paramref name="publicId"/> si quien pregunta la ve; nula si no existe, está fuera del alcance o es ajena sin <c>ViewAll</c>.</summary>
    public async Task<CashSession?> VisibleAsync(Guid publicId, bool seguir, CancellationToken ct)
    {
        var consulta = seguir ? db.CashSessions : db.CashSessions.AsNoTracking();
        var sesion = await consulta.FirstOrDefaultAsync(s => s.PublicId == publicId, ct);
        if (sesion is null) return null;
        var alcance = await alcanceDeLaPeticion.ObtenerAsync(ct);
        if (!alcance.IncluyePunto(sesion.PointOfSaleId)) return null;
        if (sesion.CashierUserId == await UsuarioAsync(ct)) return sesion;
        return await VeTodasAsync(ct) ? sesion : null;
    }

    /// <summary>Las sesiones que quien pregunta ve: de su alcance y, sin <c>ViewAll</c>, sólo las suyas.</summary>
    public async Task<IQueryable<CashSession>> VisiblesAsync(CancellationToken ct)
    {
        var alcance = await alcanceDeLaPeticion.ObtenerAsync(ct);
        var consulta = db.CashSessions.AsNoTracking().PorPunto(alcance, s => s.PointOfSaleId);
        if (await VeTodasAsync(ct)) return consulta;
        var usuario = await UsuarioAsync(ct) ?? -1;
        return consulta.Where(s => s.CashierUserId == usuario);
    }

    /// <summary>El medio al que entra la base: el primer medio activo de clase efectivo por orden de presentación.</summary>
    public async Task<PaymentMeans?> EfectivoAsync(CancellationToken ct) =>
        await db.PaymentMeans.AsNoTracking().Where(m => m.Class == PaymentMeansClass.Cash && m.IsActive)
            .OrderBy(m => m.DisplayOrder).ThenBy(m => m.Code).FirstOrDefaultAsync(ct);

    // --------------------------------------------------------------------------------------------- esperado --

    /// <summary>
    /// El esperado de <paramref name="sesion"/> (§21.2). <paramref name="adicionales"/> son medios que se contaron sin tener línea
    /// (efectivo sin movimiento, por ejemplo): entran con esperado cero para que el arqueo los mida.
    /// </summary>
    public async Task<EsperadoDeLaSesion> EsperadoAsync(CashSession sesion, IReadOnlyCollection<int>? adicionales, CancellationToken ct)
    {
        var medios = await db.PaymentMeans.AsNoTracking().IgnoreQueryFilters()
            .OrderBy(m => m.DisplayOrder).ThenBy(m => m.Code)
            .Select(m => new MedioDeArqueo(m.Id, m.Code, m.Class, m.CountMethod, m.ToleranceAmount))
            .ToListAsync(ct);

        BaseDeApertura? @base = null;
        if (sesion.BaseMode == CashSession.BaseFondoFijo && sesion.OpeningBase > 0m && await EfectivoAsync(ct) is { } efectivo)
            @base = new BaseDeApertura(efectivo.Id, sesion.OpeningBase);

        var pagos = await (from p in db.DocumentPayments.AsNoTracking()
                           join d in db.InventoryDocuments.AsNoTracking() on p.DocumentId equals d.Id
                           where p.CashSessionId == sesion.Id && !p.IsDeleted && d.Status == DocumentStatus.Confirmed
                           orderby p.Id
                           select new { p.Id, p.PaymentMeansId, p.Direction, p.Amount, p.CardTerminalId, p.Reference, d.Prefix, d.Number })
            .ToListAsync(ct);

        var movimientos = await MovimientosAsync(sesion.Id, ct);
        var calculado = CalculadoraDeEsperado.Calcular(new PedidoDeEsperado(sesion.Id, medios, @base,
            pagos.Select(p => new PagoDeLaSesion(p.Id, p.PaymentMeansId, p.Direction, p.Amount, p.CardTerminalId, p.Reference,
                VistaDeDocumentos.NumeroVisible(p.Prefix, p.Number))).ToList(),
            movimientos));

        if (adicionales is not { Count: > 0 }) return calculado;
        var lineas = calculado.Lines.ToList();
        foreach (var faltante in adicionales.Where(a => lineas.All(l => l.Medio.PaymentMeansId != a)))
        {
            var medio = medios.FirstOrDefault(m => m.PaymentMeansId == faltante);
            if (medio is not null) lineas.Add(new EsperadoPorMedio(medio, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0, [], []));
        }
        var orden = medios.Select((m, i) => (m.PaymentMeansId, i)).ToDictionary(x => x.PaymentMeansId, x => x.i);
        return new EsperadoDeLaSesion(lineas.OrderBy(l => orden[l.Medio.PaymentMeansId]).ToList());
    }

    /// <summary>
    /// Los movimientos de caja que tocan la sesión (origen o destino), con si están confirmados. Una reclasificación sale del datáfono
    /// del pago que corrige y, si no dice otro, entra al mismo: el voucher pasó por ese datáfono aunque se registró con otro medio.
    /// Hasta el 2026-09-27 el datáfono de origen iba nulo y el lote del datáfono seguía esperando lo reclasificado: el cierre pedía
    /// motivo para dos diferencias que no existían (e2e T566).
    /// </summary>
    public async Task<IReadOnlyList<MovimientoDeCaja>> MovimientosAsync(int sesionId, CancellationToken ct) =>
        await (from m in db.CashMovementDetails.AsNoTracking()
               join d in db.InventoryDocuments.AsNoTracking() on m.DocumentId equals d.Id
               join p in db.DocumentPayments.AsNoTracking() on m.ReclassifiedPaymentId equals (int?)p.Id into corregidos
               from p in corregidos.DefaultIfEmpty()
               where !m.IsDeleted && (m.CashSessionId == sesionId || m.DestinationCashSessionId == sesionId)
               orderby m.Id
               select new MovimientoDeCaja(m.DocumentId, m.Kind, d.Status == DocumentStatus.Confirmed, m.CashSessionId, m.DestinationCashSessionId,
                   m.SourcePaymentMeansId, m.TargetPaymentMeansId, m.Amount, p == null ? null : p.CardTerminalId,
                   m.TargetCardTerminalId ?? (p == null ? null : p.CardTerminalId)))
            .ToListAsync(ct);

    /// <summary>
    /// El <see cref="CashSessionExpectedDto"/> (§21.2). Con arqueo ciego, <c>blind</c> y las cifras nulas para el cajero de la sesión y para quien no
    /// tiene <c>ViewAll</c>; quien lo tiene ve lo esperado de las sesiones ajenas. 2026-12-02: la propia también es ciega con <c>ViewAll</c> (en COOFLOPAL
    /// los cajeros son administradores y, si no, el cierre ciego no les regía). 2026-12-03: con el cierre ciego sólo del efectivo, sólo las líneas de
    /// efectivo van sin cifras; <c>blind</c> dice que algún medio se oculta y el total no va.
    /// </summary>
    public async Task<CashSessionExpectedDto> EsperadoDtoAsync(CashSession sesion, CancellationToken ct)
    {
        var esperado = await EsperadoAsync(sesion, null, ct);
        // 2026-12-02: con el arqueo sencillo, el cierre ciego (Caja.CierreCiego).
        var alcance = await AlcanceDelCierreCiegoAsync(sesion.IsBlindCount, ct);
        if (alcance != AlcanceDelCierreCiego.Ninguno && sesion.CashierUserId != await UsuarioAsync(ct) && await VeTodasAsync(ct))
            alcance = AlcanceDelCierreCiego.Ninguno;
        var ciego = alcance != AlcanceDelCierreCiego.Ninguno;
        var ids = esperado.Lines.Select(l => l.Medio.PaymentMeansId).ToList();
        var medios = await db.PaymentMeans.AsNoTracking().IgnoreQueryFilters().Where(m => ids.Contains(m.Id))
            .ToDictionaryAsync(m => m.Id, m => new { m.PublicId, m.Name }, ct);
        var terminalIds = esperado.Lines.SelectMany(l => l.Terminals).Select(t => t.CardTerminalId).Distinct().ToList();
        var terminales = await (from t in db.CardTerminals.AsNoTracking().IgnoreQueryFilters()
                                join a in db.CardAcquirers.AsNoTracking().IgnoreQueryFilters() on t.CardAcquirerId equals a.Id into aa
                                from a in aa.DefaultIfEmpty()
                                where terminalIds.Contains(t.Id)
                                select new { t.Id, t.PublicId, t.Code, Acquirer = a == null ? null : a.Code })
            .ToDictionaryAsync(t => t.Id, ct);
        var pagoIds = esperado.Lines.SelectMany(l => l.References).Select(r => r.DocumentPaymentId).ToList();
        var pagos = await db.DocumentPayments.AsNoTracking().Where(p => pagoIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.PublicId, ct);

        var lineas = esperado.Lines.Select(l =>
        {
            var oculta = CierreCiego.Oculta(alcance, l.Medio.Class == PaymentMeansClass.Cash);
            decimal? Cifra(decimal v) => oculta ? null : v;
            var medio = medios.GetValueOrDefault(l.Medio.PaymentMeansId);
            return new CashExpectedLineDto(
                new CashExpectedMeansDto(medio?.PublicId ?? Guid.Empty, l.Medio.Code, medio?.Name ?? l.Medio.Code, l.Medio.Class, l.Medio.CountMethod),
                Cifra(l.OpeningBase), Cifra(l.Sales), Cifra(l.Refunds), Cifra(l.MovementsIn), Cifra(l.MovementsOut),
                Cifra(l.ReclassificationsIn), Cifra(l.ReclassificationsOut), Cifra(l.Expected), l.Tolerance, l.PaymentsCount,
                l.Terminals.Count == 0 ? null : l.Terminals.Select(t =>
                {
                    var term = terminales.GetValueOrDefault(t.CardTerminalId);
                    return new CashExpectedTerminalDto(term?.PublicId ?? Guid.Empty, term?.Code ?? string.Empty, term?.Acquirer, Cifra(t.Expected), t.PaymentsCount);
                }).ToList(),
                l.References.Count == 0 ? null : l.References
                    .Select(r => new CashExpectedReferenceDto(pagos.GetValueOrDefault(r.DocumentPaymentId), r.DocumentNumber, r.Reference, r.Amount)).ToList());
        }).ToList();
        // 2026-12-04 (fase 2 de las cajas): la caja suelta de una oficina que concentra el efectivo en la caja principal sólo lo entrega a ella o a la caja
        // fuerte al cerrar; la pantalla del cierre ofrece sólo esas dos.
        var concentra = sesion.LinkedSessionPublicId is null && sesion.EstaAbierta
                        && await ConcentraEnLaCajaPrincipalAsync(await db.PointsOfSale.AsNoTracking().IgnoreQueryFilters()
                            .Where(p => p.Id == sesion.PointOfSaleId).Select(p => p.BranchId).FirstAsync(ct), ct);
        var desdeRecaudo = sesion.EstaAbierta && await MueveDesdeRecaudoAsync(sesion, ct);
        return new CashSessionExpectedDto(ciego, lineas, ciego ? null : esperado.Total, concentra, desdeRecaudo);
    }

    // ------------------------------------------------------------------------------------------------ DTO --

    public async Task<CashSessionDto> DtoAsync(CashSession sesion, CancellationToken ct) => (await DtosAsync([sesion], ct))[0];

    /// <summary>Los <see cref="CashSessionDto"/> de varias sesiones, en su orden.</summary>
    public async Task<IReadOnlyList<CashSessionDto>> DtosAsync(IReadOnlyList<CashSession> sesiones, CancellationToken ct)
    {
        if (sesiones.Count == 0) return [];
        var puntoIds = sesiones.Select(s => s.PointOfSaleId).Distinct().ToList();
        var puntos = await db.PointsOfSale.AsNoTracking().IgnoreQueryFilters().Where(p => puntoIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        var cajaIds = sesiones.Select(s => s.CashRegisterId).Distinct().ToList();
        var cajas = await db.CashRegisters.AsNoTracking().IgnoreQueryFilters().Where(c => cajaIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, c => new ReferenciaDto(c.PublicId, c.Code, c.Name), ct);
        var usuarioIds = sesiones.Select(s => s.CashierUserId).Concat(sesiones.Select(s => s.ClosedByUserId).OfType<int>()).Distinct().ToList();
        var usuarios = await db.Users.AsNoTracking().IgnoreQueryFilters().Where(u => usuarioIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => new { u.PublicId, u.Username }, ct);
        var personaIds = sesiones.Select(s => s.CashierPersonId).OfType<int>().Distinct().ToList();
        var personas = await db.People.AsNoTracking().IgnoreQueryFilters().Where(p => personaIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.PublicId, ct);
        var sesionIds = sesiones.Select(s => s.Id).ToList();
        // Lo vendido: la misma regla del informe de ventas por sesión (el POS por el encabezado, la factura de oficina por sus pagos),
        // neto de notas crédito, y aparte lo que se vendió a crédito.
        var filas = await VentasDeLasSesiones.LeerAsync(db, sesionIds, ct);
        var docIds = filas.Select(f => f.Id).ToList();
        var creditoPorDocumento = docIds.Count == 0 ? [] : (await db.DocumentPayments.AsNoTracking()
                .Where(p => docIds.Contains(p.DocumentId) && !p.IsDeleted && p.Direction == PaymentDirection.Received)
                .Select(p => new { p.DocumentId, p.MeansClass, p.Amount }).ToListAsync(ct))
            .Where(p => ClasesDeMedio.EsCredito(p.MeansClass))
            .GroupBy(p => p.DocumentId).ToDictionary(g => g.Key, g => g.Sum(p => p.Amount));
        var ventas = filas.GroupBy(f => f.CashSessionId!.Value).ToDictionary(g => g.Key, g => new
        {
            Cantidad = g.Count(f => !f.EsDevolucion),
            Total = CifrasDeVenta.De(g).Neto,
            Credito = g.Sum(f => (f.EsDevolucion ? -1m : 1m) * creditoPorDocumento.GetValueOrDefault(f.Id)),
        });
        var diferencias = await (from c in db.CashCounts.AsNoTracking()
                                 join d in db.InventoryDocuments.AsNoTracking() on c.DifferenceDocumentId equals d.Id
                                 where sesionIds.Contains(c.CashSessionId) && !c.IsDeleted
                                 select new { c.CashSessionId, d.PublicId, d.Prefix, d.Number, d.Status })
            .ToDictionaryAsync(x => x.CashSessionId, ct);

        return sesiones.Select(s =>
        {
            var punto = puntos[s.PointOfSaleId];
            var cajero = usuarios.GetValueOrDefault(s.CashierUserId);
            var venta = ventas.GetValueOrDefault(s.Id);
            var diferencia = diferencias.GetValueOrDefault(s.Id);
            return new CashSessionDto(s.PublicId, CashSessionPointOfSaleDto.De(punto), cajas[s.CashRegisterId],
                new CashSessionCashierDto(cajero?.PublicId, s.CashierName, s.CashierPersonId is int per ? personas.GetValueOrDefault(per) : null),
                s.OperatingDate, s.OpenedAt, s.OpeningBase, s.BaseMode, s.Status, s.ClosedAt,
                s.ClosedByUserId is int cerro ? usuarios.GetValueOrDefault(cerro)?.Username : null,
                venta?.Cantidad ?? 0, venta?.Total ?? 0m,
                diferencia is null ? null : new CashDocumentRefDto(diferencia.PublicId, VistaDeDocumentos.NumeroVisible(diferencia.Prefix, diferencia.Number), diferencia.Status),
                s.LinkedSessionPublicId, venta?.Credito ?? 0m);
        }).ToList();
    }

    /// <summary>La referencia de un documento de caja (número visible y estado).</summary>
    public static CashDocumentRefDto Referencia(InventoryDocument documento, Guid? solicitud = null) =>
        new(documento.PublicId, VistaDeDocumentos.NumeroVisible(documento.Prefix, documento.Number), documento.Status, solicitud);
}
