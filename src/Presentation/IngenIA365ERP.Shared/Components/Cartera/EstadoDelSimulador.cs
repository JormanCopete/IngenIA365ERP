using IngenIA365ERP.Shared.Components.Comunes;
using IngenIA365ERP.Shared.Components.Shared;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Cartera;
using IngenIA365ERP.Shared.Services.Http;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace IngenIA365ERP.Shared.Components.Cartera;

/// <summary>
/// La lógica del simulador de crédito: las condiciones de la línea, el monto que sale de un descuento condicionado, la fecha del primer pago, simular,
/// imprimir, enviar y entregar lo simulado. <c>SimuladorDeCredito.razor</c> y la versión con el kit sólo dibujan (feature 036, T441: «partir sin cambiar nada»).
/// </summary>
public sealed class EstadoDelSimulador(OriginacionClient originacion, LineasDeCreditoClient lineas, INotificationService notification, IJSRuntime js)
{
    /// <summary>La periodicidad o el sistema que tenga la línea, cuando no se han podido leer sus condiciones.</summary>
    public const int DeLaLinea = -1;

    private SimulacionRequest? _entrada;
    private ClaveDeOperacion _claveDeEnvio = new();

    public EstadoDeCarga Carga { get; } = new();
    public Guid? Linea { get; private set; }
    public VersionDeLineaDto? Condiciones { get; private set; }
    public decimal? ValorDelBien { get; set; }
    public string? Opcion { get; set; }
    public decimal Monto { get; set; } = 1_000_000m;
    public int Cuotas { get; set; } = 12;
    public int Periodicidad { get; set; } = DeLaLinea;
    public int Sistema { get; set; } = DeLaLinea;
    public DateOnly Desembolso { get; set; } = Hoy;
    public DateOnly? PrimerPago { get; set; }
    public PersonSearchPicker.PersonSearchItem? Persona { get; set; }
    public SimulacionDto? Simulacion { get; private set; }

    /// <summary>El plan que se ve es de datos que ya cambiaron.</summary>
    public bool Vieja { get; private set; }

    public string? Error { get; private set; }
    public string? AvisoDeDatos { get; private set; }

    public IReadOnlyList<OpcionDeDescuentoDto> Opciones => Condiciones?.DiscountOptions ?? [];

    /// <summary>Lo que paga el fondo con el valor y la opción elegidos (al peso, como el servidor).</summary>
    public decimal? Subsidio => ValorDelBien is { } v && Opciones.FirstOrDefault(o => o.Code == Opcion) is { } o
        ? o.Amount is > 0m and var fijo
            ? Math.Min(Math.Round(fijo, 0, MidpointRounding.AwayFromZero), Math.Max(v, 0m))
            : Math.Round(v * o.Fraction, 0, MidpointRounding.AwayFromZero)
        : null;

    public void Recalcular()
    {
        if (ValorDelBien is { } v && Subsidio is { } fondo) Monto = v - fondo;
        Cambio();
    }

    public static DateOnly Hoy => DateOnly.FromDateTime(DateTime.Now);

    public int PeriodicidadElegida => Periodicidad != DeLaLinea ? Periodicidad : Condiciones?.DefaultPeriodicity ?? 30;
    public bool EsPagoUnico => PeriodicidadElegida == 0;
    /// <summary>Las cuotas son pagos, no meses: el plazo en meses que dan y el rango de cuotas de la línea con la periodicidad elegida.</summary>
    public string EquivalenciaDeCuotas => TextosDeOriginacion.EquivalenciaDeCuotas(Cuotas, PeriodicidadElegida,
        Condiciones?.MinTermMonths, Condiciones?.MaxTermMonths, Condiciones?.MaxInstallments);
    public bool PideFechaDePrimerPago => (Condiciones?.AsksFirstDueDate ?? false) || EsPagoUnico;

    public IEnumerable<(int Valor, string Texto)> PeriodicidadesOfrecidas => Condiciones is { } c
        ? TextosDeOriginacion.Periodicidades.Where(p => c.Periodicities.Contains(p.Valor))
        : TextosDeOriginacion.Periodicidades;

    public IEnumerable<(int Valor, string Texto)> SistemasOfrecidos => Condiciones is { } c
        ? TextosDeOriginacion.SistemasDeAmortizacion.Where(s => c.AmortizationSystems.Contains(s.Valor))
        : TextosDeOriginacion.SistemasDeAmortizacion;

    public bool PuedeSimular => Linea is not null && Monto > 0 && (EsPagoUnico || Cuotas > 0) && (Opciones.Count == 0 || Subsidio is not null)
        && (!PideFechaDePrimerPago || PrimerPago is { } p && p > Desembolso);

    /// <summary>Abre en blanco, con los datos de la solicitud que se corrige o con la línea ya elegida.</summary>
    public async Task AbrirAsync(SimulacionRequest? inicial, (decimal Valor, string Opcion)? compraInicial, Guid? lineaInicial)
    {
        if (inicial is { } i)
        {
            Desembolso = i.DisbursementDate ?? Hoy;
            await ElegirLineaAsync(i.CreditLinePublicId);
            Monto = i.Amount;
            Cuotas = i.Installments;
            if (i.Periodicity is { } p) Periodicidad = p;
            if (i.AmortizationSystem is { } sis) Sistema = sis;
            if (i.FirstDueDate is { } f) PrimerPago = f;
            if (compraInicial is { } c) { ValorDelBien = c.Valor; Opcion = c.Opcion; }
            Cambio();
        }
        else if (lineaInicial is { } l) await ElegirLineaAsync(l);
    }

    /// <summary>Elegir la línea lee sus condiciones vigentes a la fecha de desembolso y propone sus valores por defecto.</summary>
    public async Task ElegirLineaAsync(Guid? linea)
    {
        Linea = linea;
        Condiciones = null;
        ValorDelBien = null;
        Opcion = null;
        Periodicidad = Sistema = DeLaLinea;
        Cambio();
        if (linea is not { } id) return;
        using var carga = Carga.Iniciar();
        var r = await lineas.LineaAsync(id, Desembolso);
        if (!r.IsSuccess || r.Value?.CurrentVersion is not { } v) return;    // sin las condiciones, el servidor sigue aplicando las de la línea
        Condiciones = v;
        Periodicidad = v.DefaultPeriodicity;
        Sistema = v.DefaultAmortizationSystem;
        Monto = Math.Clamp(Monto, v.MinAmount, v.MaxAmount);
        PrimerPago = v.AsksFirstDueDate || EsPagoUnico ? Propuesta() : null;
    }

    /// <summary>La fecha del primer pago que se propone: un período después del desembolso (en pago único, un mes), o el día de pago de la línea.</summary>
    private DateOnly Propuesta()
    {
        var p = PeriodicidadElegida;
        var fecha = p switch
        {
            0 => Desembolso.AddMonths(1),
            _ when p % 30 == 0 => Desembolso.AddMonths(p / 30),
            _ => Desembolso.AddDays(p),
        };
        if (Condiciones?.PaymentDay is { } dia && p >= 30)
            fecha = new DateOnly(fecha.Year, fecha.Month, Math.Min(dia, DateTime.DaysInMonth(fecha.Year, fecha.Month)));
        return fecha > Desembolso ? fecha : Desembolso.AddDays(1);
    }

    /// <summary>Un dato cambió: la simulación que se ve ya no corresponde, y la fecha del primer pago se ajusta si quedó antes del desembolso.</summary>
    public void Cambio()
    {
        if (Simulacion is not null) Vieja = true;
        Error = null;
        if (PideFechaDePrimerPago && (PrimerPago is null || PrimerPago <= Desembolso)) PrimerPago = Propuesta();
        AvisoDeDatos = Vieja ? "Cambió un dato: vuelva a simular para ver el plan con lo nuevo." : null;
    }

    private SimulacionRequest Entrada() => new(Linea!.Value, Monto, EsPagoUnico ? 1 : Cuotas,
        Periodicidad == DeLaLinea ? null : Periodicidad, Desembolso, PideFechaDePrimerPago ? PrimerPago : null,
        AmortizationSystem: Sistema == DeLaLinea || EsPagoUnico ? null : Sistema, PersonPublicId: Persona?.PublicId);

    public async Task SimularAsync()
    {
        if (Linea is null) return;
        using var carga = Carga.Iniciar();
        Error = null;
        AvisoDeDatos = null;
        _entrada = Entrada();
        var r = await originacion.SimularAsync(_entrada);
        if (!r.IsSuccess) { Simulacion = null; Error = string.Join(" ", LineasDeCreditoClient.Explicar(r)); return; }
        Simulacion = r.Value;
        Vieja = false;
        _claveDeEnvio = new ClaveDeOperacion();
    }

    public async Task ImprimirAsync()
    {
        if (_entrada is null) return;
        using var carga = Carga.Iniciar();
        var r = await originacion.SimulacionEnPdfAsync(_entrada);
        if (!r.IsSuccess || r.Value is null) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo generar el PDF."); return; }
        using var flujo = new DotNetStreamReference(new MemoryStream(r.Value.Contenido));
        await js.InvokeVoidAsync("descargas.downloadFromStream", r.Value.Nombre, r.Value.TipoContenido, flujo);
    }

    public async Task EnviarAsync()
    {
        if (_entrada is null || Persona is null) return;
        using var carga = Carga.Iniciar();
        var r = await originacion.EnviarSimulacionAsync(new EnviarSimulacionRequest(_entrada, Persona.PublicId), _claveDeEnvio);
        if (!r.IsSuccess) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo enviar la simulación."); return; }
        await notification.SuccessAsync("La simulación quedó en la cola de mensajes al deudor.");
    }

    /// <summary>Entrega a la solicitud lo simulado, la compra con descuento (si la línea la tiene) y la persona elegida.</summary>
    public async Task UsarAsync(EventCallback<(SimulacionRequest Entrada, SimulacionDto Resultado)> simulacionHecha,
        EventCallback<(decimal Valor, string Opcion)?> compraElegida, EventCallback<PersonSearchPicker.PersonSearchItem?> personaElegida)
    {
        if (_entrada is not { } e || Simulacion is not { } s) return;
        await simulacionHecha.InvokeAsync((e, s));
        await compraElegida.InvokeAsync(Opciones.Count > 0 && ValorDelBien is { } v && Opcion is { } o ? (v, o) : null);
        if (Persona is not null) await personaElegida.InvokeAsync(Persona);
    }
}
