using IngenIA365ERP.Shared.Components.Comunes;
using IngenIA365ERP.Shared.Components.Pagos;
using IngenIA365ERP.Shared.Components.Personas;
using IngenIA365ERP.Shared.Components.Shared;
using IngenIA365ERP.Shared.Layout;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Core;
using IngenIA365ERP.Shared.Services.Http;
using IngenIA365ERP.Shared.Services.Inventario;
using IngenIA365ERP.Shared.Services.Nomina;
using IngenIA365ERP.Shared.Services.Pagos;
using IngenIA365ERP.Shared.Services.Recaudo;
using IngenIA365ERP.Shared.Services.Security;
using IngenIA365ERP.Shared.Services.Teclado;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace IngenIA365ERP.Shared.Components.Recaudo;

/// <summary>Los servicios que usa la caja, juntos.</summary>
public sealed record ServiciosDeLaCaja(CajaClient Caja, SesionesClient Sesiones, INotificationService Notificaciones, DescargaDeArchivos Descargas, HttpClient Http,
    CumplimientoClient Cumplimiento, MediosDePagoClient Medios, PreferenciasClient Preferencias, IJSRuntime JS, IImpresionDeDocumentos Impresora);

/// <summary>Un ítem que el servidor rechazó, con su porqué.</summary>
public sealed record RechazoDeItem(Guid ItemId, string Code, string Message);

/// <summary>
/// La lógica de la caja de Recaudo: la sesión, la persona, la operación y el recibo. La pantalla (<c>Pages/Recaudo/Caja.razor</c>) sólo dibuja (feature
/// 036, etapa 4, T455: «partir sin cambiar nada»). Sus piezas: <see cref="Pagables"/> (lo que puede pagar), <see cref="Items"/> («Qué paga» y su
/// simulación), <see cref="Reglas"/> (lo que se revisa antes de cobrar), <see cref="Cuotas"/> (las cuotas de una cuenta), <see cref="Cobro"/> (los medios y
/// la confirmación), <see cref="Entrega"/> (imprimir y avisar) y <see cref="Equipo"/> (el teclado, el cursor y lo que recuerda el equipo).
/// </summary>
/// <remarks>
/// Feature 015, US3 (T0120; R-35; FR-018, FR-037 a FR-045, FR-188 a FR-191; SC-003): la caja —la persona, qué paga (cada ítem simulado con su
/// módulo) y los medios con su imputación— y la confirmación todo o nada. Los rechazos se leen por su código, nunca por el texto. La misma
/// clave de operación se repite al reconfirmar tras «la distribución cambió» o tras la aprobación presente.
/// Feature 022 (T070; FR-050 a FR-056, Q11, Q12): a pantalla completa (PosLayout) y sin ratón. Un solo buscador (documento, nombre o número
/// del crédito o de la cuenta); lo que puede pagar es una lista que se recorre con ↑ ↓ y se agrega con Espacio o Enter; la simulación se
/// actualiza sola; el panel único de medios; F10 lleva a los medios y, completos, imputa y confirma en un paso. Esc nunca cancela: cancelar
/// es Ctrl+Alt+X y pide confirmación. Tras el recibo, Enter abre la siguiente; Ctrl+P la tirilla y Ctrl+Shift+P la carta.
/// 2026-11-16 (pedido del dueño): lo que puede pagar sale agrupado (Cartera, aportes y ahorros, Contabilidad y Comercial, conceptos) y cada
/// obligación se mira por dentro antes de cobrar (F3: saldos por concepto, cuotas y lo que cuesta anticipar cada una). Al elegir la persona entra solo
/// lo exigible. Con cuotas vencidas sólo se paga lo exigible o se cancela (Caja.ConMoraSoloExigible); sin nada exigible se paga al menos una cuota
/// (Caja.AnticipoMinimoUnaCuota) o se anticipan cuotas elegidas por número. El valor que entrega la persona se reparte (F6) respetando la prelación
/// por clase de la cooperativa (Caja.PrelacionPorClase); el servidor vuelve a validar todo. Un concepto vario pide su tercero según cómo funciona
/// (quien paga, el tercero fijo del concepto o el que elija el cajero), su documento cruce y su valor sugerido.
/// 2026-11-17 (pedido del dueño): ver el comentario de la pantalla abajo (disposición, desplazamiento, validaciones y desglose) y, en el código, el
/// reemplazo de ítems por su identificador y una sola simulación a la vez (causas del «error inesperado» y del 500 por concurrencia).
/// 2026-11-17 (pedido del dueño): la caja cabe en la ventana (como el POS) y se reparte de dos formas que se cambian con los botones de la barra y se
/// recuerdan en este navegador: «apilada» (por defecto) —la persona con lo que puede pagar arriba y «Qué paga» abajo, ocupando la izquierda y el
/// centro; los medios de pago y los comandos a la derecha— o «columnas» (las tres columnas de antes). Cada zona se desplaza por dentro: «Qué paga» no
/// crece sin fin y su total y la barra de atajos quedan siempre a la vista. Antes de cobrar, la columna de los medios dice qué falta o qué se va a
/// corregir (valores, modalidades, mora, cuota mínima, elección del deudor, aviso del anticipo, terceros, documentos) y cada ítem muestra lo que
/// paga de cada rubro y cómo queda el producto.
/// </remarks>
public sealed class EstadoDeLaCaja
{
    // Feature 015, R1 (T0358): tarjetas y bonos; US15 (T0219): cheques; D-f: cuentas propias.
    private const int ClaseConsignacion = 6, ClaseTransferencia = 7, ClaseCheque = 9;
    private sealed record BancoDeCheque(Guid PublicId, string Name);
    private ClaveDeOperacion _claveDeCreacion = new();

    public EstadoDeCarga Carga { get; } = new();
    public EstadoDeCarga CargaDePagables { get; } = new();
    public SesionDeCajaDto? Sesion { get; private set; }
    public string? ErrorDeSesion { get; private set; }
    public PersonSearchPicker.PersonSearchItem? Persona { get; private set; }
    public LoQuePuedePagarDto? LoQuePuedePagar { get; private set; }
    public IReadOnlyList<CuentaPorCobrarComercialDto> CuentasPorCobrar { get; private set; } = [];
    public OperacionDeCajaDto? Operacion { get; set; }
    public ReciboDto? Recibo { get; set; }
    public bool ComoCodeudor { get; private set; }
    public string? DocumentoNuevo { get; private set; }
    /// <summary>La ventana de crear la persona está abierta.</summary>
    public bool CrearPersona { get; set; }
    public bool ConfirmarCancelar { get; set; }
    public string Tamano { get; private set; } = "normal";
    public bool Decimales { get; private set; }
    /// <summary>La del recibo: se conserva hasta que se registra o la operación cambia de persona.</summary>
    public ClaveDeOperacion ClaveDeConfirmacion { get; private set; } = new();
    /// <summary>El buscador de la persona; lo pone la pantalla al dibujarlo.</summary>
    public PersonSearchPicker? Buscador { get; set; }

    private readonly CajaClient cliente;
    private readonly SesionesClient sesiones;
    private readonly INotificationService notification;
    private readonly HttpClient http;
    private readonly MediosDePagoClient catalogoDeMedios;
    private readonly PreferenciasClient preferencias;
    private readonly System.Action redibujar;

    public EstadoDeLaCaja(ServiciosDeLaCaja s, MenuLateralDelPos? menu, Func<Func<Task>, Task> invocar, System.Action redibujar, Func<string, Task<EjecucionDeComando>> ejecutar)
    {
        (cliente, sesiones, notification, http, catalogoDeMedios, preferencias, this.redibujar) = (s.Caja, s.Sesiones, s.Notificaciones, s.Http, s.Medios, s.Preferencias, redibujar);
        Menu = menu;
        Equipo = new EquipoDeLaCaja(this, s.JS, s.Notificaciones, invocar, redibujar, ejecutar);
        Reglas = new ReglasDeLaCajaEnPantalla(this);
        Cuotas = new CuotasDeCuentaEnLaCaja(this);
        Pagables = new PagablesDeLaCaja(this, s.Notificaciones);
        Items = new ItemsDeLaCaja(this, s.Caja, s.Notificaciones, invocar, redibujar);
        Entrega = new EntregaDelReciboDeCaja(this, s.Caja, s.Preferencias, s.Impresora, s.Descargas, s.JS, s.Notificaciones);
        Cobro = new CobroDeLaCaja(this, s.Caja, s.Cumplimiento, s.Notificaciones, redibujar);
    }

    public PagablesDeLaCaja Pagables { get; }
    public ItemsDeLaCaja Items { get; }
    public ReglasDeLaCajaEnPantalla Reglas { get; }
    public CuotasDeCuentaEnLaCaja Cuotas { get; }
    public CobroDeLaCaja Cobro { get; }
    public EntregaDelReciboDeCaja Entrega { get; }
    public EquipoDeLaCaja Equipo { get; }

    /// <summary>El menú lateral de PosLayout; abierto, tapa la caja y ninguna tecla llega a ella.</summary>
    public MenuLateralDelPos? Menu { get; }

    public async Task IniciarAsync()
    {
        using var carga = Carga.Iniciar();
        var r = await sesiones.ActualAsync();
        Sesion = r.IsSuccess ? r.Value : null;
        // 2026-11-17: si la consulta falló por otra cosa (la sesión del usuario venció, sin conexión), se dice eso y no «no tiene caja abierta».
        ErrorDeSesion = r.IsSuccess || r.ErrorCode is null || r.ErrorCode.EndsWith("NotFound", StringComparison.Ordinal) ? null : r.ErrorMessage;
        if (Sesion is not { } s) return;
        // Las preferencias no dependen de lo que sigue: salen ya, en paralelo con cuentas y bancos (2026-11-24).
        var tPreferencias = preferencias.LeerDelServidorAsync();

        IReadOnlyList<OpcionDeCuentaDto> cuentas = [];
        if (s.Means.Any(x => x.Class is ClaseConsignacion or ClaseTransferencia))
        {
            var c = await cliente.CuentasDeTransferenciaAsync(s.PublicId);
            if (c.IsSuccess && c.Value is not null) cuentas = c.Value;
        }
        if (s.Means.Any(x => x.Class == ClaseCheque))
        {
            var bancos = await http.TryGetListAsync<BancoDeCheque>("/api/core/banks?PageNumber=1&PageSize=500&SortBy=name");
            Cobro.Bancos = bancos.Select(b => new OpcionDeMedio(b.PublicId, b.Name)).ToList();
        }
        // Feature 022 (T032): la sesión trae tecla, vueltas, referencia, orden y datáfonos de cada medio (la cajera no lee el catálogo).
        Cobro.Medios = s.Means.OrderBy(m => m.DisplayOrder).ThenBy(m => m.Code, StringComparer.Ordinal).Select(m => AdaptadoresDeCobro.DesdeRecaudo(m, cuentas)).ToList();

        // 2026-11-16: el detalle de una obligación se ve con el tamaño de texto y los centavos que el usuario eligió para el estado de cuenta.
        var leidas = await tPreferencias;
        if (leidas.IsSuccess && leidas.Value is { } pref)
        {
            Tamano = pref.TamanoTextoEstadoDeCuenta;
            Decimales = pref.DecimalesEstadoDeCuenta;
            Entrega.Impresion = pref.ImpresionReciboCaja is "tirilla" or "carta" ? pref.ImpresionReciboCaja : "preguntar";
        }

        var billetes = await catalogoDeMedios.DenominacionesAsync(DateOnly.FromDateTime(DateTime.Today));
        if (billetes.IsSuccess && billetes.Value is not null)
            Cobro.Billetes = billetes.Value.Where(b => b.Kind == 1 && b.IsActive).Select(b => b.Value).Distinct().OrderBy(v => v).ToList();
    }

    public static DateOnly Hoy => DateOnly.FromDateTime(DateTime.Today);

    public string V(decimal valor) => IngenIA365ERP.Shared.Services.Cartera.FormatoDelEstadoDeCuenta.Valor(valor, Decimales);

    public bool MenuAbierto => Menu?.Abierto == true;

    // ------------------------------------------------------------------------------------- la persona --
    public void PedirPersonaNueva(string documento)
    {
        DocumentoNuevo = documento;
        CrearPersona = true;
    }

    public async Task PersonaCreadaAsync(Guid persona)
    {
        CrearPersona = false;
        await CargarPagablesAsync(persona);
    }

    public async Task PersonaElegidaAsync(PersonSearchPicker.PersonSearchItem? persona)
    {
        Persona = persona;
        if (persona is null) { LoQuePuedePagar = null; Pagables.Filas = []; return; }
        await CargarPagablesAsync(persona.PublicId);
    }

    /// <summary>Decisión del dueño del 2026-10-24 (T0113): también por el número del crédito o de la cuenta, que Cartera y Captaciones resuelven.</summary>
    public async Task BuscarPorNumeroAsync(string numero)
    {
        Persona = null;
        await CargarPagablesAsync(null, numero.Trim());
    }

    public async Task CambiarCodeudorAsync(bool incluir)
    {
        ComoCodeudor = incluir;
        if (LoQuePuedePagar is not null) await CargarPagablesAsync(LoQuePuedePagar.PersonPublicId);
    }

    private async Task CargarPagablesAsync(Guid? persona, string? numero = null)
    {
        // 2026-11-16: la operación sin confirmar de la persona anterior se abandona (antes quedaba abierta al cambiar de persona).
        if (Operacion is not null && Recibo is null) _ = cliente.AbandonarAsync(Operacion.PublicId, new ClaveDeOperacion());
        Items.ValorRecibido = null;
        using var carga = CargaDePagables.Iniciar();
        var r = await cliente.LoQuePuedePagarAsync(persona, null, ComoCodeudor, numero: numero);
        if (!r.IsSuccess) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo consultar lo que puede pagar."); return; }
        LoQuePuedePagar = r.Value;
        CuentasPorCobrar = [];
        if (r.Value?.PersonPublicId is { } quien)
        {
            var cxc = await cliente.CuentasPorCobrarAsync(quien);
            if (cxc.IsSuccess) CuentasPorCobrar = cxc.Value ?? [];
        }
        Items.Lista.Clear();
        Items.Rotulos.Clear();
        Cobro.Pagos = new CobroMultiple(0m);
        Operacion = null;
        Recibo = null;
        _claveDeCreacion = new ClaveDeOperacion();
        ClaveDeConfirmacion = new ClaveDeOperacion();
        Pagables.Armar();
        redibujar();
        if (Pagables.Filas.Count > 0) await Equipo.EnfocarAsync("#lista-pagable");
        // 2026-11-16 (pedido del dueño): al entrar, lo exigible (lo causado y vencido) quedaba ya en «Qué paga». 2026-11-23: sólo si la cooperativa
        // lo pide (Caja.CargarExigibleAlElegir, de fábrica «No»); si no, entra con «Lo exigible» (F4) o «Todo para cancelar» (F7).
        if (Pagables.TieneExigible && LoQuePuedePagar?.PreselectDueOnSelect == true) await Items.PreseleccionarAsync();
    }

    public async Task<bool> AsegurarOperacionAsync()
    {
        if (Operacion is not null) return true;
        if (Sesion is null || LoQuePuedePagar is null) return false;
        var r = await cliente.CrearAsync(new CrearOperacionRequest(Sesion.PublicId, LoQuePuedePagar.PersonPublicId, null, null, null, null, null), _claveDeCreacion);
        if (!r.IsSuccess) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo empezar la operación."); return false; }
        Operacion = r.Value;
        return true;
    }

    public void PedirCancelar() => ConfirmarCancelar = true;

    /// <summary>2026-12-20 (pedido del dueño): el cuadro de «Observaciones (F8)» está abierto.</summary>
    public bool ObservacionesVisibles { get; set; }

    /// <summary>Lo que va escrito en el cuadro de observaciones (hasta <see cref="CajaClient.LargoDeObservaciones"/>).</summary>
    public string? ObservacionesEnEdicion { get; set; }

    public EstadoDeCarga GuardandoObservaciones { get; } = new();

    /// <summary>Las observaciones se escriben mientras haya operación y el recibo no esté terminado.</summary>
    public bool PuedeAnotar => Operacion is not null && Recibo is null && !Cobro.Procesando.Activa;

    /// <summary>Por qué «Observaciones (F8)» no se puede usar ahora.</summary>
    public string? PorQueNoAnotar => Recibo is not null ? "El recibo ya quedó registrado." : Operacion is null ? "Elija primero lo que se va a pagar." : null;

    public void AbrirObservaciones()
    {
        if (!PuedeAnotar) return;
        ObservacionesEnEdicion = Operacion?.Notes;
        ObservacionesVisibles = true;
    }

    /// <summary>Guarda las observaciones en la operación en preparación; se copian al recibo al confirmar y se imprimen al final.</summary>
    public async Task GuardarObservacionesAsync()
    {
        if (Operacion is null || Recibo is not null) { ObservacionesVisibles = false; return; }
        var texto = ObservacionesEnEdicion?.Trim();
        if (texto is { Length: > CajaClient.LargoDeObservaciones })
        {
            await notification.WarningAsync($"Las observaciones admiten hasta {CajaClient.LargoDeObservaciones} caracteres.");
            return;
        }
        using var carga = GuardandoObservaciones.Iniciar();
        var r = await cliente.ObservacionesAsync(Operacion.PublicId, texto, new ClaveDeOperacion());
        if (!r.IsSuccess || r.Value is null) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudieron guardar las observaciones."); return; }
        Operacion = r.Value;
        ObservacionesVisibles = false;
        redibujar();
    }

    /// <summary>FR-054: cancelar es un acto propio y confirmado; Esc nunca lo hace.</summary>
    public async Task CancelarAsync()
    {
        Cobro.Visible = false;
        ConfirmarCancelar = false;
        if (Operacion is not null && Recibo is null) await cliente.AbandonarAsync(Operacion.PublicId, new ClaveDeOperacion());
        await NuevaAsync();
    }

    public async Task NuevaAsync()
    {
        Cobro.Visible = false;
        Entrega.Visible = false;
        Items.ValorRecibido = null;
        Pagables.DetalleDe = null;
        Cuotas.De = null;
        Items.Terceros.Clear();
        Items.SoltarSimulacion();
        Persona = null;
        LoQuePuedePagar = null;
        Pagables.Filas = [];
        Operacion = null;
        Recibo = null;
        Items.Lista.Clear();
        Cobro.Pagos = new CobroMultiple(0m);
        Items.Rechazados.Clear();
        Cobro.Aprobacion = null;
        Cobro.PideDeclaracion = false;
        Cobro.PideQuienEfectua = false;
        ObservacionesVisibles = false;
        ObservacionesEnEdicion = null;
        _claveDeCreacion = new ClaveDeOperacion();
        ClaveDeConfirmacion = new ClaveDeOperacion();
        redibujar();
        if (Buscador is not null) await Buscador.EnfocarAsync();
    }

    public async Task EnfocarBuscadorAsync()
    {
        if (Recibo is not null) await NuevaAsync();
        if (Buscador is not null) await Buscador.EnfocarAsync(limpiar: true);
    }
}
