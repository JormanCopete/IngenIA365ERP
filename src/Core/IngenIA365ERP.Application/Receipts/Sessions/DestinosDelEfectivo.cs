using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Interfaces.Security;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Scope;
using IngenIA365ERP.Application.Receipts.Common;
using IngenIA365ERP.Application.Receipts.Setup;
using IngenIA365ERP.Domain.Entities.Receipts.Sessions;
using IngenIA365ERP.Domain.Entities.Receipts.Vaults;
using IngenIA365ERP.Domain.Enums.Receipts;
using IngenIA365ERP.Domain.Receipts.Parameters;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Receipts.Sessions;

// 2026-12-01 (pedido del dueño): a dónde llevan los cajeros su efectivo. Cada oficina lo dice en su bóveda (RCD_Vaults): con «caja principal» los cajeros
// le entregan el efectivo a la caja principal de la oficina (un traslado entre cajas, a la sesión que esa caja tenga abierta hoy) y con «bóveda propia» lo
// llevan a la bóveda. En los dos modos la bóveda es también la caja fuerte de la oficina, donde el efectivo queda guardado y su saldo se ve como
// referencia: Caja.QuienUsaLaBoveda dice si la usan todas las cajas o sólo la principal, y Caja.BovedaConCustodio si quien la usa tiene que ser su
// custodio o nombrar al que recibe. Antes el modo «caja principal» sólo se guardaba en la configuración y sin bóveda el efectivo no tenía salida. (nuevo)

/// <summary>
/// La caja principal de la oficina y su sesión abierta del mismo día, si la tiene. <see cref="ClosingSessionPublicId"/> y <see cref="ClosingCashierName"/>
/// (2026-12-17): la sesión que recibe lo que esta caja entregue al cerrar, que también puede ser la olvidada de ese día o la abierta de un día posterior. (nuevo)
/// </summary>
public sealed record CajaPrincipalDestinoDto(Guid CashBoxPublicId, string CashBoxCode, Guid? SessionPublicId, string? CashierName, bool IsThisSession,
    Guid? ClosingSessionPublicId = null, string? ClosingCashierName = null);

/// <summary>La caja fuerte o bóveda de la oficina: su saldo de referencia, si esta caja la puede usar y si pide custodio. (nuevo)</summary>
public sealed record BovedaDestinoDto(Guid VaultPublicId, decimal Balance, bool Usable, string? NotUsableReason, bool RequiresCustodian,
    bool IsCustodian, IReadOnlyList<VaultCustodianDto> Custodians);

/// <summary>
/// <c>GET /api/receipts/sessions/{id}/cash-destinations</c>: a dónde puede llevar o de dónde puede traer efectivo esta caja. <see cref="Mode"/> nulo = la oficina
/// no tiene bóveda configurada (<see cref="Message"/> dice qué falta). (nuevo)
/// </summary>
public sealed record CashDestinationsDto(VaultMode? Mode, CajaPrincipalDestinoDto? MainCashBox, BovedaDestinoDto? Vault, string? Message);

public sealed record GetCashDestinationsQuery(Guid SessionPublicId) : IRequest<Result<CashDestinationsDto>>;

public sealed class GetCashDestinationsQueryHandler(
    IApplicationDbContext db, IAlcanceDeRecaudo alcance, IActorActual actorActual, ParametrosDeCaja parametros, IDateTimeService reloj)
    : IRequestHandler<GetCashDestinationsQuery, Result<CashDestinationsDto>>
{
    public async Task<Result<CashDestinationsDto>> Handle(GetCashDestinationsQuery request, CancellationToken ct)
    {
        var sesion = await SesionesDeCaja.VisibleAsync(db, alcance, request.SessionPublicId, seguir: false, ct);
        if (sesion is null) return Result.Failure<CashDestinationsDto>(ErroresDeRecaudo.NoEncontrado("La sesión"));
        var actor = await actorActual.ObtenerAsync(ct);
        return Result.Success(await DestinosDelEfectivo.LeerAsync(db, parametros, sesion, actor.UserId, reloj.HoyLocal, ct));
    }
}

/// <summary>Un movimiento de efectivo de la sesión, visto desde ella: con signo (positivo entra) y con quién se movió. (nuevo)</summary>
public sealed record MovimientoDeEfectivoDto(Guid PublicId, string Number, CashMovementKindR Kind, string Description, decimal Amount, string? Counterpart,
    string Reason, DateTime MovedAt);

/// <summary>
/// <c>GET /api/receipts/sessions/{id}/cash-moves</c>: los movimientos de efectivo de la sesión para el arqueo —lo que entregó a la caja principal o a otra
/// caja, lo que recibió de ellas, lo que llevó a la caja fuerte o sacó de ella y lo que entró del punto de venta—. Informativo: lo esperado ya los cuenta. (nuevo)
/// </summary>
public sealed record ListSessionCashMovesQuery(Guid SessionPublicId) : IRequest<Result<IReadOnlyList<MovimientoDeEfectivoDto>>>;

public sealed class ListSessionCashMovesQueryHandler(IApplicationDbContext db, IAlcanceDeRecaudo alcance)
    : IRequestHandler<ListSessionCashMovesQuery, Result<IReadOnlyList<MovimientoDeEfectivoDto>>>
{
    public async Task<Result<IReadOnlyList<MovimientoDeEfectivoDto>>> Handle(ListSessionCashMovesQuery request, CancellationToken ct)
    {
        var sesion = await SesionesDeCaja.VisibleAsync(db, alcance, request.SessionPublicId, seguir: false, ct);
        if (sesion is null) return Result.Failure<IReadOnlyList<MovimientoDeEfectivoDto>>(ErroresDeRecaudo.NoEncontrado("La sesión"));
        return Result.Success(await DestinosDelEfectivo.MovimientosAsync(db, sesion, ct));
    }
}

/// <summary>Las reglas de a dónde va el efectivo de una caja. (nuevo)</summary>
public static class DestinosDelEfectivo
{
    public const string SinBoveda =
        "Esta oficina no tiene configurado a dónde llevar el efectivo. Configúrelo en Recaudo → Configuración → Bóvedas: «Caja principal» si los cajeros le entregan a una cajera principal, o «Bóveda propia».";

    public static async Task<CashDestinationsDto> LeerAsync(IApplicationDbContext db, ParametrosDeCaja parametros, CashSession sesion, int? usuario,
        DateOnly hoy, CancellationToken ct)
    {
        var (oficina, _) = await SesionesDeCaja.OficinaYPuntoAsync(db, sesion, ct);
        var boveda = await db.Vaults.AsNoTracking().FirstOrDefaultAsync(v => v.BranchId == oficina, ct);
        if (boveda is null || boveda.Status != ReceiptsCatalogStatus.Active)
            return new CashDestinationsDto(null, null, null, boveda is null ? SinBoveda : "La bóveda de la oficina está inactiva.");

        CajaPrincipalDestinoDto? principal = null;
        if (boveda.Mode == VaultMode.MainCashBox && boveda.MainCashBoxId is { } cajaPrincipal)
        {
            var caja = await db.CashBoxes.AsNoTracking().Where(c => c.Id == cajaPrincipal).Select(c => new { c.PublicId, c.Code }).FirstAsync(ct);
            var abierta = await SesionDeLaCajaPrincipalAsync(db, sesion, cajaPrincipal, ct);
            var cajero = abierta is null ? null : await SesionesDeCaja.NombreAsync(db, abierta.CashierUserId, ct);
            var alCerrar = abierta ?? await SesionQueRecibeElCierreAsync(db, sesion, cajaPrincipal, ct);
            var cajeroAlCerrar = alCerrar is null ? null : cajero ?? await SesionesDeCaja.NombreAsync(db, alCerrar.CashierUserId, ct);
            principal = new CajaPrincipalDestinoDto(caja.PublicId, caja.Code, abierta?.PublicId, cajero, sesion.CashBoxId == cajaPrincipal,
                alCerrar?.PublicId, cajeroAlCerrar);
        }

        var uso = await PuedeUsarLaBovedaAsync(parametros, boveda, sesion, hoy, ct);
        var conCustodio = await parametros.SiNoAsync(ParametrosDeRecaudoYTesoreria.CajaBovedaConCustodio, hoy, ct);
        var custodios = await (from c in db.VaultCustodians.AsNoTracking()
                               join u in db.Users.AsNoTracking().IgnoreQueryFilters() on c.UserId equals u.Id
                               where c.VaultId == boveda.Id && c.ValidFrom <= hoy && (c.ValidTo == null || c.ValidTo >= hoy)
                               orderby u.Username
                               select new { c.UserId, Dto = new VaultCustodianDto(u.PublicId, u.Username, c.ValidFrom, c.ValidTo) }).ToListAsync(ct);
        var saldo = await db.VaultDenominationBalances.AsNoTracking().Where(b => b.VaultId == boveda.Id).SumAsync(b => (decimal?)b.Amount, ct) ?? 0m;
        return new CashDestinationsDto(boveda.Mode, principal,
            new BovedaDestinoDto(boveda.PublicId, saldo, uso.IsSuccess, uso.IsFailure ? uso.Error.Message : null, conCustodio,
                usuario is { } yo && custodios.Any(c => c.UserId == yo), custodios.Select(c => c.Dto).ToList()),
            null);
    }

    /// <summary>La sesión viva de la caja principal en el mismo día de la sesión, o nula.</summary>
    public static async Task<CashSession?> SesionDeLaCajaPrincipalAsync(IApplicationDbContext db, CashSession sesion, int cajaPrincipal, CancellationToken ct)
    {
        var dia = await DiaAsync(db, sesion, ct);
        return await (from s in db.ReceiptsCashSessions.AsNoTracking()
                      join d in db.CollectionPointDays.AsNoTracking() on s.CollectionPointDayId equals d.Id
                      where s.CashBoxId == cajaPrincipal && s.Status == CashSessionState.Open && d.BusinessDate == dia
                      orderby s.Id descending
                      select s).FirstOrDefaultAsync(ct);
    }

    /// <summary>
    /// 2026-12-17 (pedido del dueño): la sesión de la caja principal que recibe lo que otra caja entrega al cerrar. Es la de su mismo día, abierta u olvidada
    /// (un cierre que se hace al día siguiente encuentra las dos cajas olvidadas); si esa ya cerró, la que la principal tenga abierta de un día posterior. Hasta
    /// ese día sólo servía la abierta del mismo día, y en un cierre atrasado el efectivo se quedaba en la caja sin entregar.
    /// </summary>
    public static async Task<CashSession?> SesionQueRecibeElCierreAsync(IApplicationDbContext db, CashSession sesion, int cajaPrincipal, CancellationToken ct)
    {
        var dia = await DiaAsync(db, sesion, ct);
        return await (from s in db.ReceiptsCashSessions.AsNoTracking()
                      join d in db.CollectionPointDays.AsNoTracking() on s.CollectionPointDayId equals d.Id
                      where s.CashBoxId == cajaPrincipal && d.BusinessDate >= dia
                            && (s.Status == CashSessionState.Open || s.Status == CashSessionState.ForgottenOpen)
                      orderby d.BusinessDate, s.Id descending
                      select s).FirstOrDefaultAsync(ct);
    }

    public static Task<DateOnly> DiaAsync(IApplicationDbContext db, CashSession sesion, CancellationToken ct) =>
        db.CollectionPointDays.AsNoTracking().Where(d => d.Id == sesion.CollectionPointDayId).Select(d => d.BusinessDate).FirstAsync(ct);

    /// <summary>Si la caja de la sesión puede llevar o sacar efectivo de la bóveda (Caja.QuienUsaLaBoveda con caja principal).</summary>
    public static async Task<Result> PuedeUsarLaBovedaAsync(ParametrosDeCaja parametros, Vault boveda, CashSession sesion, DateOnly hoy, CancellationToken ct)
    {
        if (boveda.Mode != VaultMode.MainCashBox || boveda.MainCashBoxId == sesion.CashBoxId) return Result.Success();
        var quien = await parametros.TextoAsync(ParametrosDeRecaudoYTesoreria.CajaQuienUsaLaBoveda, hoy, ct);
        return quien == ParametrosDeRecaudoYTesoreria.BovedaSoloCajaPrincipal
            ? Result.Failure(ErroresDeRecaudo.MovimientoInvalido("En esta oficina sólo la caja principal lleva y saca efectivo de la caja fuerte: entréguele el efectivo a la caja principal."))
            : Result.Success();
    }

    /// <summary>
    /// Con Caja.BovedaConCustodio: quien registra es custodio vigente, o nombra a un custodio vigente que es otra persona (el que recibe o entrega).
    /// Devuelve el custodio nombrado (para <c>SecondCustodianUserId</c>), o nulo si el que registra ya es custodio.
    /// </summary>
    public static async Task<Result<int?>> CustodioAsync(IApplicationDbContext db, SegregacionDeRecaudo segregacion, Vault boveda, int registra,
        Guid? custodioPublicId, DateOnly hoy, CancellationToken ct)
    {
        var vigentes = (await db.VaultCustodians.AsNoTracking().Where(c => c.VaultId == boveda.Id).ToListAsync(ct)).Where(c => c.VigenteEn(hoy)).ToList();
        if (vigentes.Count == 0)
            return Result.Failure<int?>(ErroresDeRecaudo.MovimientoInvalido(
                "La caja fuerte pide custodio y no tiene ninguno vigente: asígnelos en Recaudo → Configuración → Bóvedas → Custodios."));
        if (custodioPublicId is null)
            return vigentes.Any(c => c.UserId == registra)
                ? Result.Success<int?>(null)
                : Result.Failure<int?>(ErroresDeRecaudo.MovimientoInvalido("La caja fuerte pide custodio: indique el custodio que recibe o entrega el efectivo."));
        var id = await db.Users.AsNoTracking().Where(u => u.PublicId == custodioPublicId).Select(u => (int?)u.Id).FirstOrDefaultAsync(ct);
        if (id is not { } custodio || vigentes.All(c => c.UserId != custodio))
            return Result.Failure<int?>(ErroresDeRecaudo.MovimientoInvalido("La persona indicada no es custodio vigente de la caja fuerte."));
        if (custodio == registra) return Result.Success<int?>(null);
        if (await segregacion.ImpideAsync(registra, custodio, ct))
            return Result.Failure<int?>(ErroresDeRecaudo.MovimientoInvalido("El custodio que recibe tiene que ser otra persona."));
        return Result.Success<int?>(custodio);
    }

    public static async Task<IReadOnlyList<MovimientoDeEfectivoDto>> MovimientosAsync(IApplicationDbContext db, CashSession sesion, CancellationToken ct)
    {
        var movimientos = await db.CashMovements.AsNoTracking()
            .Where(m => (m.CashSessionId == sesion.Id && m.Kind != CashMovementKindR.Opening && m.Kind != CashMovementKindR.MeansReclassification)
                        || (m.CounterpartSessionId == sesion.Id
                            && (m.Kind == CashMovementKindR.TransferBetweenBoxes || m.Kind == CashMovementKindR.DeliveryReceived)))
            .OrderBy(m => m.MovedAt).ThenBy(m => m.Id).ToListAsync(ct);
        // 2026-12-01, Caja.EntregaConConfirmacion: las entregas de esta sesión y lo que la otra caja contó de cada una.
        var entregasIds = movimientos.Where(m => m.Kind == CashMovementKindR.DeliveryReceived && m.DeliveryMovementId != null)
            .Select(m => m.DeliveryMovementId!.Value).ToList();
        var entregas = await db.CashMovements.AsNoTracking().Where(m => entregasIds.Contains(m.Id)).ToDictionaryAsync(m => m.Id, ct);
        var otras = movimientos.Select(m => m.CashSessionId == sesion.Id ? m.CounterpartSessionId : m.CashSessionId).OfType<int>().Distinct().ToList();
        var cajas = await (from s in db.ReceiptsCashSessions.AsNoTracking()
                           join c in db.CashBoxes.AsNoTracking() on s.CashBoxId equals c.Id
                           join u in db.Users.AsNoTracking().IgnoreQueryFilters() on s.CashierUserId equals u.Id
                           where otras.Contains(s.Id)
                           select new { SesionId = s.Id, Rotulo = c.Code + " · " + u.Username, CajaId = c.Id }).ToListAsync(ct);
        var rotulos = cajas.ToDictionary(c => c.SesionId, c => c.Rotulo);
        var principales = await db.Vaults.AsNoTracking().Where(v => v.Mode == VaultMode.MainCashBox && v.MainCashBoxId != null)
            .Select(v => v.MainCashBoxId!.Value).ToListAsync(ct);
        var cajaDeSesion = cajas.ToDictionary(c => c.SesionId, c => c.CajaId);
        var medioIds = movimientos.Select(m => m.FromMeansId).OfType<int>().Distinct().ToList();
        var medios = await db.PaymentMeans.AsNoTracking().IgnoreQueryFilters().Where(p => medioIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Name, ct);
        bool EsPrincipal(int? s) => s is { } x && cajaDeSesion.TryGetValue(x, out var caja) && principales.Contains(caja);

        var recibidas = movimientos.Where(m => m.Kind == CashMovementKindR.DeliveryReceived).Select(m => m.DeliveryMovementId).OfType<int>().ToHashSet();
        string Hacia(int? otra) => EsPrincipal(otra) ? "la caja principal" : "otra caja";

        return movimientos.Select(m =>
        {
            var propio = m.CashSessionId == sesion.Id;
            var otra = propio ? m.CounterpartSessionId : m.CashSessionId;
            if (m.Kind == CashMovementKindR.DeliveryReceived && !propio)
            {
                // La recepción de una entrega de esta sesión: sólo cuenta la diferencia, que vuelve aquí.
                var original = m.DeliveryMovementId is { } e ? entregas.GetValueOrDefault(e) : null;
                var dado = original?.Amount ?? 0m;
                if (m.Amount == dado) return (MovimientoDeEfectivoDto?)null;
                // 2026-12-03: la de la entrega con que la caja cerró no vuelve a la caja: queda a cargo del cajero (se ve, pero no entra a lo esperado).
                // 2026-12-04: la devuelta al corregir el arqueo (Caja.CorreccionDelCuadre) vuelve a la caja como cualquier entrega devuelta.
                if (original is not null && m.Amount != 0m && SalidaDelEfectivoAlCerrar.EsEntregaDeCierre(original, sesion))
                    return new MovimientoDeEfectivoDto(m.PublicId, m.Number, m.Kind,
                        $"Diferencia en la entrega del cierre ({Hacia(otra)} contó {m.Amount:N0}): a cargo de quien entregó", 0m,
                        otra is { } o0 ? rotulos.GetValueOrDefault(o0) : null, m.Reason, m.MovedAt);
                return new MovimientoDeEfectivoDto(m.PublicId, m.Number, m.Kind,
                    m.Amount == 0m ? EntregasEntreCajas.RotuloDeLaDevolucion(m.Reason) : $"Diferencia en la entrega ({Hacia(otra)} contó {m.Amount:N0})",
                    dado - m.Amount, otra is { } o1 ? rotulos.GetValueOrDefault(o1) : null, m.Reason, m.MovedAt);
            }
            var (texto, signo) = m.Kind switch
            {
                CashMovementKindR.DeliveryToBox when SesionesDeCaja.EsSalidaDelCierre(m, sesion) =>
                    ($"Entregado al cerrar a {Hacia(otra)}{(recibidas.Contains(m.Id) ? string.Empty : " (por recibir)")}", -1m),
                CashMovementKindR.DeliveryToBox => ($"Entregado a {Hacia(otra)}{(recibidas.Contains(m.Id) ? string.Empty : " (por recibir)")}", -1m),
                CashMovementKindR.WithdrawToVault when SesionesDeCaja.EsSalidaDelCierre(m, sesion) => ("Llevado a la caja fuerte al cerrar", -1m),
                CashMovementKindR.DeliveryReceived when m.Amount == 0m => ($"Entrega de {Hacia(otra)}: {EntregasEntreCajas.RotuloDeLaDevolucion(m.Reason)}", 1m),
                CashMovementKindR.DeliveryReceived => ($"Recibido de {Hacia(otra)}", 1m),
                CashMovementKindR.TransferBetweenBoxes when propio => (EsPrincipal(otra) ? "Entregado a la caja principal" : "Pasado a otra caja", -1m),
                CashMovementKindR.TransferBetweenBoxes => (EsPrincipal(otra) ? "Recibido de la caja principal" : "Recibido de otra caja", 1m),
                CashMovementKindR.WithdrawToVault => ("Llevado a la caja fuerte", -1m),
                CashMovementKindR.SupplyFromVault => ("Sacado de la caja fuerte", 1m),
                CashMovementKindR.FromPointOfSaleDelivery => ("Recibido del punto de venta", 1m),
                CashMovementKindR.FromPointOfSale => ($"Del punto de venta ({(m.FromMeansId is { } f ? medios.GetValueOrDefault(f) : null) ?? "efectivo"})", 1m),
                CashMovementKindR.ToPointOfSale => ("Pasado al punto de venta para una devolución", -1m),
                CashMovementKindR.Custody => ("Recibido en custodia", 1m),
                CashMovementKindR.CustodyRelease => ("Entregado de custodia", -1m),
                _ => (m.Kind.ToString(), 1m),
            };
            return new MovimientoDeEfectivoDto(m.PublicId, m.Number, m.Kind, texto, signo * m.Amount,
                otra is { } o ? rotulos.GetValueOrDefault(o) : null, m.Reason, m.MovedAt);
        }).OfType<MovimientoDeEfectivoDto>().Concat(await ConsignacionesAsync(db, sesion, ct)).OrderBy(m => m.MovedAt).ToList();
    }

    /// <summary>
    /// 2026-12-04 (Caja.ConsignacionDesdeLaCaja): las consignaciones al banco de la sesión —también la anulada, que sale y vuelve— para el cuadro del arqueo. (nuevo)
    /// </summary>
    private static async Task<IReadOnlyList<MovimientoDeEfectivoDto>> ConsignacionesAsync(IApplicationDbContext db, CashSession sesion, CancellationToken ct)
    {
        var consignaciones = await db.CashDisbursements.AsNoTracking()
            .Where(e => e.CashSessionId == sesion.Id && e.Kind == CashDisbursementKind.BankDeposit).ToListAsync(ct);
        if (consignaciones.Count == 0) return [];
        var ids = consignaciones.Select(e => e.Id).ToList();
        var anulaciones = await db.CashDisbursementVoidings.AsNoTracking().Where(v => ids.Contains(v.CashDisbursementId)).ToListAsync(ct);
        var lista = new List<MovimientoDeEfectivoDto>();
        foreach (var e in consignaciones)
        {
            lista.Add(new MovimientoDeEfectivoDto(e.PublicId, e.Number, CashMovementKindR.CashDisbursement,
                $"Consignado al banco (cuenta {e.ProductNumber}, remesa {e.ModuleAuthorizationNumber})", -e.Amount, null, e.Reason ?? string.Empty, e.RegisteredAt));
            foreach (var v in anulaciones.Where(v => v.CashDisbursementId == e.Id && v.CashSessionId == sesion.Id))
                lista.Add(new MovimientoDeEfectivoDto(v.PublicId, v.Number, CashMovementKindR.CashDisbursementReturn,
                    $"Consignación {e.Number} anulada: el efectivo volvió", e.Amount, null, v.Reason, v.VoidedAt));
        }
        return lista;
    }
}
