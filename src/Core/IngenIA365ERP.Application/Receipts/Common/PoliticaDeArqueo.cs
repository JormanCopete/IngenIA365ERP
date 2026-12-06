using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Domain.Receipts.Parameters;
using MediatR;

namespace IngenIA365ERP.Application.Receipts.Common;

/// <summary>
/// 2026-11-24 (pedido del dueño): si el arqueo es estricto (<c>Caja.ArqueoEstricto</c>, apagado por defecto). Lo leen la caja de Recaudo y la del punto de
/// venta: apagado, el arqueo es sencillo —sin arqueo ciego, motivo sólo fuera de la tolerancia, la diferencia resuelta al cerrar con el faltante al gasto,
/// sin testigo, sin segundo custodio y con los adjuntos opcionales—. Se lee al momento de cada operación (no se sella al abrir), así una sesión abierta
/// antes del cambio arquea con la regla vigente. (nuevo)
/// </summary>
public static class ArqueoEstricto
{
    public static Task<bool> EsAsync(ParametrosDeCaja parametros, DateOnly fecha, CancellationToken ct) =>
        parametros.SiNoAsync(ParametrosDeRecaudoYTesoreria.CajaArqueoEstricto, fecha, ct);
}

/// <summary>Qué medios cuenta el cajero sin ver lo esperado (<see cref="CierreCiego"/>). (nuevo)</summary>
public enum AlcanceDelCierreCiego
{
    /// <summary>Se ve lo esperado de todos los medios.</summary>
    Ninguno,

    /// <summary>Sólo el efectivo se cuenta sin ver lo esperado; los demás medios lo muestran.</summary>
    SoloEfectivo,

    /// <summary>Ningún medio muestra lo esperado.</summary>
    TodosLosMedios,
}

/// <summary>
/// 2026-12-02 (pedido del dueño): si el cajero cuenta sin ver lo esperado. Con el arqueo estricto, lo sellado en la sesión al abrir (<c>Caja.ArqueoCiego</c>
/// en Recaudo, el del punto de venta en su caja), que oculta todos los medios; con el sencillo, <c>Caja.CierreCiego</c> («No» por defecto), que se lee al
/// momento de cada operación. 2026-12-03 (pedido del dueño): con el sencillo puede ocultar sólo el efectivo (<see cref="AlcanceDelCierreCiego.SoloEfectivo"/>):
/// contar a ciegas tarjetas y transferencias era demorado. Lo leen la caja de Recaudo, la del punto de venta y la caja única. (nuevo)
/// </summary>
public static class CierreCiego
{
    public static async Task<AlcanceDelCierreCiego> AlcanceAsync(ParametrosDeCaja parametros, bool selladoEnLaSesion, DateOnly fecha, CancellationToken ct) =>
        await ArqueoEstricto.EsAsync(parametros, fecha, ct)
            ? selladoEnLaSesion ? AlcanceDelCierreCiego.TodosLosMedios : AlcanceDelCierreCiego.Ninguno
            : Interpretar(await parametros.TextoAsync(ParametrosDeRecaudoYTesoreria.CajaCierreCiego, fecha, ct));

    /// <summary>Si el conteo es ciego en algún medio (el arqueo queda marcado como ciego).</summary>
    public static async Task<bool> RigeAsync(ParametrosDeCaja parametros, bool selladoEnLaSesion, DateOnly fecha, CancellationToken ct) =>
        await AlcanceAsync(parametros, selladoEnLaSesion, fecha, ct) != AlcanceDelCierreCiego.Ninguno;

    /// <summary>El valor guardado de <c>Caja.CierreCiego</c>; cualquier otro, «No».</summary>
    public static AlcanceDelCierreCiego Interpretar(string? valor) => valor?.Trim() switch
    {
        ParametrosDeRecaudoYTesoreria.CierreCiegoSoloEfectivo => AlcanceDelCierreCiego.SoloEfectivo,
        ParametrosDeRecaudoYTesoreria.CierreCiegoTodosLosMedios => AlcanceDelCierreCiego.TodosLosMedios,
        _ => AlcanceDelCierreCiego.Ninguno,
    };

    /// <summary>Si lo esperado de un medio se oculta: todos con <see cref="AlcanceDelCierreCiego.TodosLosMedios"/>, sólo el efectivo con <see cref="AlcanceDelCierreCiego.SoloEfectivo"/>.</summary>
    public static bool Oculta(AlcanceDelCierreCiego alcance, bool esEfectivo) =>
        alcance == AlcanceDelCierreCiego.TodosLosMedios || (alcance == AlcanceDelCierreCiego.SoloEfectivo && esEfectivo);
}

/// <summary>
/// 2026-11-28 (pedido del dueño): si con el arqueo sencillo el faltante va a la cuenta por cobrar al cajero (<c>Caja.FaltanteDelArqueoSencillo</c> =
/// «Cajero») en vez del gasto. Lo leen la caja de Recaudo y la del punto de venta. (nuevo)
/// </summary>
public static class FaltanteDelArqueoSencillo
{
    public static async Task<bool> AlCajeroAsync(ParametrosDeCaja parametros, DateOnly fecha, CancellationToken ct) =>
        await parametros.TextoAsync(ParametrosDeRecaudoYTesoreria.CajaFaltanteDelArqueoSencillo, fecha, ct) == ParametrosDeRecaudoYTesoreria.FaltanteAlCajero;
}

/// <summary>2026-11-25 (pedido del dueño): si sólo los cajeros asignados abren la caja, en Recaudo, en el punto de venta y en la caja única. (nuevo)</summary>
public static class SoloCajerosAsignados
{
    public static Task<bool> EsAsync(ParametrosDeCaja parametros, DateOnly fecha, CancellationToken ct) =>
        parametros.SiNoAsync(ParametrosDeRecaudoYTesoreria.CajaSoloCajerosAsignados, fecha, ct);
}

/// <summary>La forma de contar el efectivo y si el arqueo es estricto, para que las pantallas de abrir y arquear pidan sólo lo que corresponde. (nuevo)</summary>
public sealed record CashCountPolicyDto(string CashCountMode, bool Strict);

/// <summary><c>GET /api/receipts/sessions/count-policy</c>: la política vigente del arqueo (2026-11-24). (nuevo)</summary>
public sealed record GetCashCountPolicyQuery : IRequest<Result<CashCountPolicyDto>>;

public sealed class GetCashCountPolicyQueryHandler(ParametrosDeCaja parametros, IDateTimeService reloj) : IRequestHandler<GetCashCountPolicyQuery, Result<CashCountPolicyDto>>
{
    public async Task<Result<CashCountPolicyDto>> Handle(GetCashCountPolicyQuery request, CancellationToken ct)
    {
        var hoy = reloj.HoyLocal;
        return Result.Success(new CashCountPolicyDto(await FormaDeConteoDelEfectivo.LeerAsync(parametros, hoy, ct), await ArqueoEstricto.EsAsync(parametros, hoy, ct)));
    }
}

/// <summary>
/// 2026-12-04 (pedido del dueño): cómo se corrige el cuadre de una caja de Recaudo cerrada mientras el día sigue abierto (<c>Caja.CorreccionDelCuadre</c>,
/// «SoloSupervisor» por defecto). Se lee al momento de cada operación. (nuevo)
/// </summary>
public static class CorreccionDelCuadre
{
    /// <summary>Qué permite el valor vigente: que el cajero corrija su arqueo y que pida reabrir su caja.</summary>
    public static async Task<(bool Corregir, bool Reabrir)> PermiteAsync(ParametrosDeCaja parametros, DateOnly fecha, CancellationToken ct) =>
        Interpretar(await parametros.TextoAsync(ParametrosDeRecaudoYTesoreria.CajaCorreccionDelCuadre, fecha, ct));

    /// <summary>El valor guardado; cualquier otro, «SoloSupervisor».</summary>
    public static (bool Corregir, bool Reabrir) Interpretar(string? valor) => valor?.Trim() switch
    {
        ParametrosDeRecaudoYTesoreria.CorreccionElCajeroCorrige => (true, false),
        ParametrosDeRecaudoYTesoreria.CorreccionReaperturaConAprobacion => (false, true),
        ParametrosDeRecaudoYTesoreria.CorreccionAmbas => (true, true),
        _ => (false, false),
    };
}
