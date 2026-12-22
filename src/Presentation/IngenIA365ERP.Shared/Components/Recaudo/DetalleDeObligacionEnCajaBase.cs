using IngenIA365ERP.Shared.Components.Comunes;
using IngenIA365ERP.Shared.Components.Shared;
using IngenIA365ERP.Shared.Configuration;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Cartera;
using IngenIA365ERP.Shared.Services.Recaudo;
using Microsoft.AspNetCore.Components;

namespace IngenIA365ERP.Shared.Components.Recaudo;

/// <summary>
/// Lo que el cajero ve de una obligación antes de cobrar y las cuotas que marca: la lógica que comparten la versión de hoy
/// (<c>DetalleDeObligacionEnCaja</c>) y la del kit (<c>CajaConElKit/DetalleDeLaObligacion</c>) (feature 036, T456).
/// </summary>
public abstract class DetalleDeObligacionEnCajaBase : ComponentBase
{
    [Inject] protected CajaClient Cliente { get; set; } = default!;
    [Inject] protected INotificationService Notification { get; set; } = default!;

    [Parameter] public bool Visible { get; set; }
    [Parameter] public EventCallback<bool> VisibleChanged { get; set; }
    [Parameter, EditorRequired] public Guid Obligacion { get; set; }
    [Parameter] public string? Numero { get; set; }
    [Parameter] public DateOnly? Fecha { get; set; }
    [Parameter] public string Tamano { get; set; } = "normal";
    [Parameter] public bool Decimales { get; set; }

    /// <summary>La cooperativa no admite anticipos con cuotas vencidas (<c>Caja.ConMoraSoloExigible</c>).</summary>
    [Parameter] public bool ConMoraSoloExigible { get; set; } = true;

    /// <summary>
    /// 2026-11-26 (pedido del dueño): con cuotas vencidas, el mismo recibo paga lo vencido y además anticipa (<c>Caja.ConMoraPermiteAnticipar</c>): la caja pone
    /// antes «Lo exigible».
    /// </summary>
    [Parameter] public bool ConMoraPermiteAnticipar { get; set; }

    /// <summary>
    /// Las cuotas elegidas para anticipar, en orden: la caja agrega un ítem «cuota específica» por cada una. 2026-11-26: con si el cajero aplica el descuento por
    /// pago anticipado.
    /// </summary>
    [Parameter] public EventCallback<AnticipoElegido> Anticipar { get; set; }

    protected bool _conDescuento;

    /// <summary>2026-11-26 (pedido del dueño): la fracción del interés que la línea descuenta por pago anticipado (<c>Pagos.DescuentoPorPagoAnticipado</c>).</summary>
    protected decimal Fraccion => _detalle?.AdvanceDiscountFraction ?? 0m;

    protected bool ConDescuentoDisponible => Fraccion > 0m;

    protected string PorcentajeDelDescuento => (Fraccion * 100m).ToString("0.##", CulturaDelProducto.Cultura) + " %";

    /// <summary>
    /// La vista previa del descuento de una cuota: su interés del plan por la fracción, al peso (lo mismo que calcula el servidor, que es quien decide). Cero si
    /// la cuota no lo admite.
    /// </summary>
    protected decimal DescuentoDe(CuotaDeObligacionDto q) =>
        ConDescuentoDisponible && q.AdmiteDescuentoPorAnticipo ? Math.Round(q.Interest * Fraccion, 0, MidpointRounding.AwayFromZero) : 0m;

    protected decimal DescuentoDeLasElegidas => ElegidasParaAnticipar.Sum(DescuentoDe);

    protected readonly EstadoDeCarga _carga = new();
    protected DetalleDeObligacionDto? _detalle;
    protected Guid _leida;
    protected int? _hasta;

    protected string V(decimal valor) => FormatoDelEstadoDeCuenta.Valor(valor, Decimales);

    protected string V(decimal? valor) => FormatoDelEstadoDeCuenta.Valor(valor, Decimales);

    /// <summary>
    /// Se anticipa si la línea admite la cuota específica y, con lo exigible pendiente, sólo si la cooperativa lo permite. 2026-11-26 (pedido del dueño): lo que
    /// cuenta es lo vencido (el interés ya causado del mes en curso no); con cuotas vencidas, la cuota específica entra detrás de «Lo exigible» aunque la línea
    /// no deje pagar fuera de orden.
    /// </summary>
    protected bool PuedeAnticipar => _detalle is { } d && d.AdmittedModalities.Count > 0
        && (d.Vencido <= 0m ? d.AdmittedModalities.Contains(6) : !ConMoraSoloExigible || ConMoraPermiteAnticipar);

    /// <summary>
    /// Lo que entra a «Qué paga» por las cuotas elegidas: con cuotas vencidas, menos lo que de cada una ya paga «Lo exigible» (su interés causado del período en
    /// curso).
    /// </summary>
    protected decimal ValorDeLasElegidas => ElegidasParaAnticipar.Sum(q => _detalle is { Vencido: > 0m } ? Math.Max(0m, q.ValueToAnticipate - q.DueInPeriod) : q.ValueToAnticipate);

    /// <summary>Las cuotas futuras que todavía tienen algo por anticipar, en orden.</summary>
    protected IReadOnlyList<CuotaDeObligacionDto> Anticipables => _detalle?.Installments
        .Where(q => q.Status is "Upcoming" && q.ValueToAnticipate > 0m).OrderBy(q => q.Number).ToList() ?? [];

    /// <summary>2026-11-16 (feature 024, fase 2): la columna de administración, sólo si alguna cuota la lleva.</summary>
    protected bool ConAdministracion => _detalle?.Installments.Any(q => q.Administration != 0m) ?? false;

    /// <summary>2026-11-16 (feature 024, fase 4): alguna cuota está reconocida al inicio de su ciclo (la columna sólo cuando la hay).</summary>
    protected bool ConReconocido => _detalle?.Installments.Any(q => q.Recognized > 0m) ?? false;

    /// <summary>
    /// 2026-12-03 (pedido del dueño): las cuotas vencidas (o que vencen hoy) que todavía deben, en orden: el cajero marca hasta cuál abona a lo vencido. Sólo si el
    /// crédito admite «Lo exigible».
    /// </summary>
    protected IReadOnlyList<CuotaDeObligacionDto> Vencidas => _detalle is { } d && d.AdmittedModalities.Contains(2)
        ? d.Installments.Where(q => q.Status is "PastDue" or "DueToday" && q.Owed > 0m).OrderBy(q => q.Number).ToList()
        : [];

    protected int? _hastaVencida;

    protected IReadOnlyList<CuotaDeObligacionDto> VencidasElegidas => _hastaVencida is { } h ? Vencidas.Where(q => q.Number <= h).ToList() : [];

    protected decimal ValorDeLasVencidas => VencidasElegidas.Sum(q => q.Owed);

    /// <summary>
    /// 2026-12-03 (pedido del dueño): marca las vencidas hasta <paramref name="numero"/>. Desmarcar una vencida desmarca también las por vencer: para anticipar,
    /// primero va todo lo vencido.
    /// </summary>
    protected void MarcarVencidaHasta(int numero, bool marcada)
    {
        _hastaVencida = marcada ? numero : Vencidas.Where(q => q.Number < numero).Select(q => (int?)q.Number).LastOrDefault();
        if (!marcada) _hasta = null;
    }

    protected IReadOnlyList<CuotaDeObligacionDto> ElegidasParaAnticipar => _hasta is { } h ? Anticipables.Where(q => q.Number <= h).ToList() : [];

    protected override async Task OnParametersSetAsync()
    {
        if (!Visible || Obligacion == _leida) return;
        _leida = Obligacion;
        _hasta = null;
        _hastaVencida = null;
        using var carga = _carga.Iniciar();
        var r = await Cliente.DetalleDeObligacionAsync(Obligacion, Fecha);
        if (!r.IsSuccess) { _detalle = null; await Notification.ErrorAsync(r.ErrorMessage ?? "No se pudo leer la obligación."); return; }
        _detalle = r.Value;
    }

    protected void MarcarHasta(int numero, bool marcada)
    {
        _hasta = marcada ? numero : Anticipables.Where(q => q.Number < numero).Select(q => (int?)q.Number).LastOrDefault();
        // 2026-12-03: anticipar exige todo lo vencido antes (la caja pone «Lo exigible» completo): se marcan todas las vencidas.
        if (_hasta is not null && Vencidas.Count > 0) _hastaVencida = Vencidas[^1].Number;
    }

    protected async Task AgregarAnticipoAsync()
    {
        var cuotas = ElegidasParaAnticipar;
        if (cuotas.Count == 0 && VencidasElegidas.Count == 0) return;
        await Anticipar.InvokeAsync(new AnticipoElegido(cuotas, _conDescuento && ConDescuentoDisponible,
            cuotas.Count == 0 ? ValorDeLasVencidas : null));
        await CambioDeVisible(false);
    }

    protected async Task CambioDeVisible(bool visible)
    {
        if (!visible) _leida = Guid.Empty;
        await VisibleChanged.InvokeAsync(visible);
    }

    protected static string EstadoDeCuota(string estado) => estado switch
    {
        "PastDue" => "Vencida",
        "DueToday" => "Vence hoy",
        "Upcoming" => "Por vencer",
        "Covered" => "Cubierta por anticipo",
        "Paid" => "Pagada",
        _ => estado,
    };
}
