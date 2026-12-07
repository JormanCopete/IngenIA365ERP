using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Domain.Enums.Receipts;
using IngenIA365ERP.Domain.Receipts.Parameters;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Receipts.Common;

/// <summary>Qué hace Recaudo con las cajas del punto de venta (<see cref="PuntoDeVentaEnRecaudo"/>). (nuevo)</summary>
public enum ModoDelPuntoDeVentaEnRecaudo
{
    /// <summary>Cada uno con lo suyo, como hasta el 2026-12-04.</summary>
    No,

    /// <summary>Las cajas del punto de venta salen en las Cajas del día de Recaudo con su estado y su efectivo.</summary>
    Ver,

    /// <summary>Además todo el efectivo del punto de venta llega a la caja principal.</summary>
    Concentrar,
}

/// <summary>
/// 2026-12-04 (pedido del dueño, fase 2 de las cajas): el punto de venta dentro de Recaudo (<c>Caja.PuntoDeVentaEnRecaudo</c>, «No» por defecto). Lo leen
/// las Cajas del día de Recaudo, la caja única al entregar, el movimiento y el cierre de la caja del punto de venta y el cierre de la caja principal. Se
/// lee al momento de cada operación. (nuevo)
/// </summary>
public static class PuntoDeVentaEnRecaudo
{
    public const string SinCajaPrincipal =
        "Ninguna oficina trabaja con caja principal: en Recaudo → Configuración → Bóvedas ponga la bóveda de la oficina en modo «Caja principal» y elija la caja.";

    public static async Task<ModoDelPuntoDeVentaEnRecaudo> ModoAsync(ParametrosDeCaja parametros, DateOnly fecha, CancellationToken ct) =>
        Interpretar(await parametros.TextoAsync(ParametrosDeRecaudoYTesoreria.CajaPuntoDeVentaEnRecaudo, fecha, ct));

    /// <summary>Si las cajas del punto de venta se ven en Recaudo («Ver» o «Concentrar»).</summary>
    public static async Task<bool> SeVeAsync(ParametrosDeCaja parametros, DateOnly fecha, CancellationToken ct) =>
        await ModoAsync(parametros, fecha, ct) != ModoDelPuntoDeVentaEnRecaudo.No;

    /// <summary>Si todo el efectivo del punto de venta llega a la caja principal («Concentrar»).</summary>
    public static async Task<bool> ConcentraAsync(ParametrosDeCaja parametros, DateOnly fecha, CancellationToken ct) =>
        await ModoAsync(parametros, fecha, ct) == ModoDelPuntoDeVentaEnRecaudo.Concentrar;

    /// <summary>Desde cuándo rige «Concentrar» a la fecha (el inicio de su vigencia guardada), o nulo si no rige.</summary>
    public static Task<DateOnly?> ConcentraDesdeAsync(ParametrosDeCaja parametros, DateOnly fecha, CancellationToken ct) =>
        parametros.ConValorDesdeAsync(ParametrosDeRecaudoYTesoreria.CajaPuntoDeVentaEnRecaudo, ParametrosDeRecaudoYTesoreria.PuntoDeVentaEnRecaudoConcentrar,
            fecha, ct);

    /// <summary>
    /// Si la oficina <paramref name="oficina"/> concentra el efectivo de su punto de venta en la caja principal: «Concentrar» vigente y la oficina trabaja
    /// con caja principal (su bóveda en modo caja principal, activa y con la caja elegida). Sin caja principal, el punto de venta de esa oficina sigue como
    /// siempre: el efectivo no tendría a quién llegar.
    /// </summary>
    public static async Task<bool> OficinaConcentraAsync(IApplicationDbContext db, ParametrosDeCaja parametros, int oficina, DateOnly fecha,
        CancellationToken ct) =>
        await ConcentraAsync(parametros, fecha, ct)
        && await db.Vaults.AsNoTracking().AnyAsync(v => v.BranchId == oficina && v.Mode == VaultMode.MainCashBox && v.MainCashBoxId != null
                                                        && v.Status == ReceiptsCatalogStatus.Active, ct);

    /// <summary>
    /// 2026-12-07 (pedido del dueño: el movimiento de efectivo del punto de venta igual al de Recaudo): si las cajas sueltas del punto de venta de la
    /// oficina <paramref name="oficina"/> entregan su efectivo a la caja principal —<c>Caja.PuntoDeVentaEntregaALaCajaPrincipal</c> en «Sí» o
    /// «Concentrar»— y la oficina trabaja con caja principal. Es lo mismo que le da a la caja principal sus entregas por recibir
    /// (<c>EntregasDelPuntoDeVenta.AlcanceAsync</c>), visto desde el punto de venta. (nuevo)
    /// </summary>
    public static async Task<bool> OficinaEntregaALaPrincipalAsync(IApplicationDbContext db, ParametrosDeCaja parametros, int oficina, DateOnly fecha,
        CancellationToken ct) =>
        (await parametros.SiNoAsync(ParametrosDeRecaudoYTesoreria.CajaPuntoDeVentaEntregaALaCajaPrincipal, fecha, ct) || await ConcentraAsync(parametros, fecha, ct))
        && await db.Vaults.AsNoTracking().AnyAsync(v => v.BranchId == oficina && v.Mode == VaultMode.MainCashBox && v.MainCashBoxId != null
                                                        && v.Status == ReceiptsCatalogStatus.Active, ct);

    /// <summary>El valor guardado; cualquier otro, «No».</summary>
    public static ModoDelPuntoDeVentaEnRecaudo Interpretar(string? valor) => valor?.Trim() switch
    {
        ParametrosDeRecaudoYTesoreria.PuntoDeVentaEnRecaudoVer => ModoDelPuntoDeVentaEnRecaudo.Ver,
        ParametrosDeRecaudoYTesoreria.PuntoDeVentaEnRecaudoConcentrar => ModoDelPuntoDeVentaEnRecaudo.Concentrar,
        _ => ModoDelPuntoDeVentaEnRecaudo.No,
    };

    /// <summary>Lo que falta para poner «Concentrar»: una oficina con caja principal activa. Vacío si se puede.</summary>
    public static async Task<IReadOnlyList<string>> FaltantesParaConcentrarAsync(IApplicationDbContext db, CancellationToken ct) =>
        await db.Vaults.AsNoTracking().AnyAsync(v => v.Mode == VaultMode.MainCashBox && v.MainCashBoxId != null
                                                     && v.Status == ReceiptsCatalogStatus.Active, ct)
            ? []
            : [SinCajaPrincipal];
}

/// <summary>
/// 2026-12-04 (pedido del dueño, fase 2 de las cajas): un solo cierre del día por oficina desde Recaudo (<c>Caja.CierreDelDiaUnico</c>, apagado por defecto).
/// Rige sólo si además el punto de venta se concentra en Recaudo. (nuevo)
/// </summary>
public static class CierreDelDiaUnico
{
    public const string SinConcentrar =
        "El cierre del día único exige que todo el efectivo del punto de venta llegue a la caja principal: ponga primero Caja.PuntoDeVentaEnRecaudo en «Concentrar».";

    public static async Task<bool> RigeAsync(ParametrosDeCaja parametros, DateOnly fecha, CancellationToken ct) =>
        await parametros.SiNoAsync(ParametrosDeRecaudoYTesoreria.CajaCierreDelDiaUnico, fecha, ct)
        && await PuntoDeVentaEnRecaudo.ConcentraAsync(parametros, fecha, ct);

    /// <summary>
    /// Si el día <paramref name="fecha"/> de la oficina <paramref name="oficina"/> lo cierra Recaudo, también el de sus puntos de venta: rige el cierre único
    /// ese día y la oficina concentra en su caja principal. Lo leen el cierre del día de Recaudo y el del punto de venta, con la misma fecha (la del día que
    /// se cierra).
    /// </summary>
    public static async Task<bool> LoCierraRecaudoAsync(IApplicationDbContext db, ParametrosDeCaja? parametros, int oficina, DateOnly fecha,
        CancellationToken ct) =>
        parametros is not null
        && await RigeAsync(parametros, fecha, ct)
        && await PuntoDeVentaEnRecaudo.OficinaConcentraAsync(db, parametros, oficina, fecha, ct);
}
