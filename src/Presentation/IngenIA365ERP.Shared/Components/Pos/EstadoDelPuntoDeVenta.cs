using IngenIA365ERP.Shared.Components.Inventario;
using IngenIA365ERP.Shared.Components.Shared;
using IngenIA365ERP.Shared.Components.Ventas;
using IngenIA365ERP.Shared.Layout;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Core;
using IngenIA365ERP.Shared.Services.Http;
using IngenIA365ERP.Shared.Services.Inventario;
using IngenIA365ERP.Shared.Services.Security;
using IngenIA365ERP.Shared.Services.Ventas;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace IngenIA365ERP.Shared.Components.Pos;

/// <summary>Los pasos de la venta en el punto de venta.</summary>
public enum ModoDelPuntoDeVenta { Vendiendo, Cobrando, Esperando, Entregada }

/// <summary>Las ventanas que se abren sobre la venta.</summary>
public enum DialogoDelPuntoDeVenta { Ninguno, Buscar, Cantidad, Cliente, Vendedor, Descuento, Suspender, Recuperar, Descartar, Reimprimir, Cotizacion, Ventas }

/// <summary>Los servicios que usa el punto de venta, juntos.</summary>
public sealed record ServiciosDelPuntoDeVenta(VentasClient Ventas, InventarioClient Inventario, MediosDePagoClient Medios, HttpClient Http, IImpresionDeDocumentos Impresion,
    INotificationService Notificaciones, NavigationManager Navegacion, IJSRuntime JS, BusquedaDeProductosDeLaCooperativa Busqueda, PermisosDelUsuario Permisos);

/// <summary>
/// La lógica del punto de venta: la venta en curso, su modo y lo que la cambia. La pantalla (<c>Pages/Pos/PuntoDeVenta.razor</c>) sólo dibuja (feature
/// 036, etapa 4, T450: «partir sin cambiar nada»). Sus piezas: <see cref="Lectura"/> (el campo de lectura), <see cref="Referencias"/> (la placa de la
/// línea), <see cref="Dialogos"/> (las ventanas), <see cref="Suspendidas"/>, <see cref="Cobro"/> y <see cref="Equipo"/> (el teclado, el cursor y lo
/// que recuerda el equipo).
/// </summary>
/// <remarks>
/// Feature 012, I3 (T640, T645; FR-019, FR-054, FR-058, FR-059, SC-004, SC-008; contracts/api.md §20.2–§20.3): la venta en el punto de
/// venta, sin ratón. El campo de lectura está siempre enfocado: Enter lee el código exacto (de barras, de empaque o de producto), «3*»
/// multiplica y un código desconocido abre la búsqueda. Cada lectura es UNA petición y la venta vive en el servidor desde la primera,
/// ligada a la sesión abierta del usuario, que se busca al arrancar. La caja del equipo se recuerda en localStorage (con try/catch; decide
/// el servidor). Tres pasos: cobrar (F10 abre el panel), confirmar (F10 otra vez) y entregar la tirilla. Un descuento sobre el tope o una
/// política dejan la venta esperando: se consulta cada 2 s o decide el aprobador presente. Un punto sin POS cobra en oficina (FR-058).
/// I6 (T941; FR-026, US15-2, US15-4, US15-5): cada línea muestra su lote asignado (el que vence primero, cambiable con SelectorDeLote en la
/// línea elegida) y si está vencido; un producto con serie deja la lectura esperando la serie (Inventory.Serial.Required): la siguiente
/// lectura del lector —por el campo o por la ráfaga de pos.js— es la serie de la unidad, y Esc la cancela; un lote vencido con Bloquear lo
/// rechaza el servidor (Inventory.Lot.Expired) y con Advertir sale con aviso; un combo es una sola línea que al confirmar descuenta sus
/// componentes.
/// 2026-11-12 (revisión comercial, pedido del dueño): (1) cerrada la venta, la tirilla queda a la derecha con «Nueva venta» enfocado
/// (después de imprimir el foco vuelve de la impresión); Enter o Esc desde cualquier parte —salvo otro botón o un diálogo— dejan la
/// pantalla limpia para la siguiente, y una lectura del lector con la tirilla en pantalla empieza la venta siguiente con ese producto.
/// (2) La pantalla cabe en la ventana: las líneas y la columna derecha (con la tirilla) se desplazan por dentro y la barra de atajos
/// queda siempre abajo; bajo 900 px, una sola columna que se desplaza con el campo de lectura fijo arriba. (3) Los atajos son botones
/// de una sola tabla de comandos (_comandos: tecla, rótulo, acción y cuándo aplica) que usan por igual pos.js y la barra: no pueden
/// decir cosas distintas, y el botón se deshabilita cuando el comando no aplica. (4) La campana cuenta las suspendidas de esta caja y
/// abre la lista como F9; con una venta en curso, F9 ofrece suspenderla y abrir la lista en vez de no hacer nada. (5) El botón de menú
/// abre el menú lateral de PosLayout sobre la venta: mientras está abierto la venta queda inerte, Esc cierra el menú primero y ninguna
/// otra tecla llega a la venta; al cerrarlo el foco vuelve a donde trabaja la caja.
/// 2026-11-12 (decisión del dueño, la cotización es una base de venta): Ctrl+Alt+O carga una cotización confirmada en la venta en curso o,
/// sin venta, en una venta nueva de esta sesión (POST /sales/quotes/{id}/to-pos), con el mismo buscador de la factura de oficina
/// (BuscadorDeCotizaciones). Vigente respeta sus precios; vencida toma los de hoy y lo avisa; si el cliente de la venta cambió al de la
/// cotización o hay líneas con serie por leer, también lo dice. La venta sigue normal y el foco vuelve al campo de lectura.
/// 2026-11-17 (pedido del dueño): (1) el tamaño de la pantalla lo elige cada usuario en la barra (Normal, Grande, Muy grande; se
/// recuerda en el equipo para ese usuario) y agranda botones de comando, líneas y totales; el Normal ya es algo más grande que antes.
/// (2) La línea elegida se ve de lejos y sigue a la vista al moverla con ↑ ↓ o al leer un producto. (3) Las pendientes de entrega son
/// un panel propio, plegable, al pie de la columna: ya no comparten el desplazamiento con las líneas. (4) Barra, venta, total y atajos
/// son paneles con borde. (5) Las columnas se reparten según el ancho y el tamaño elegido, y sin productos nada se desplaza.
/// </remarks>
public sealed class EstadoDelPuntoDeVenta
{
    private readonly ClaveDeOperacion _claveLinea = new(), _claveCabecera = new();

    public EstadoDeCarga Arranque { get; } = new();
    public EstadoDeCarga Trabajo { get; } = new();
    public SesionDeCajaDto? Sesion { get; private set; }
    public CajaDto? Caja { get; private set; }
    public VentaDelPosDto? Venta { get; set; }
    public ResultadoDeCobroDto? Resultado { get; set; }
    public TirillaDto? Tirilla { get; set; }
    public ModoDelPuntoDeVenta Modo { get; set; } = ModoDelPuntoDeVenta.Vendiendo;

    /// <summary>El punto de la sesión no vende en el POS: cobra en oficina (FR-058).</summary>
    public bool SinPos { get; set; }
    public string? AvisoCaja { get; set; }

    /// <summary>La línea elegida, sobre la que actúan F3, F7 y Supr.</summary>
    public Guid? Elegida { get; set; }
    public Guid? UltimoDocumento { get; set; }
    public PersonSearchPicker.PersonSearchItem? Cliente { get; private set; }

    /// <summary>2026-11-12: cargar una cotización pide además ver las ventas (Inventory.Sales.View); sin él el comando se apaga.</summary>
    public bool PuedeVerCotizaciones { get; private set; }
    public ClaveDeOperacion ClaveDeDescartar { get; } = new();

    private readonly VentasClient ventas;
    private readonly MediosDePagoClient medios;
    private readonly INotificationService notification;
    private readonly NavigationManager navigation;
    private readonly BusquedaDeProductosDeLaCooperativa busqueda;
    private readonly PermisosDelUsuario permisos;
    private readonly System.Action redibujar;

    public EstadoDelPuntoDeVenta(ServiciosDelPuntoDeVenta s, MenuLateralDelPos? menu, Func<Task<string?>> usuario, Func<Func<Task>, Task> invocar, System.Action redibujar,
        Func<string, Task> ejecutar)
    {
        (ventas, medios, notification, navigation, busqueda, permisos, this.redibujar) = (s.Ventas, s.Medios, s.Notificaciones, s.Navegacion, s.Busqueda, s.Permisos, redibujar);
        Menu = menu;
        Equipo = new EquipoDelPuntoDeVenta(this, s.JS, s.Notificaciones, usuario, invocar, redibujar, ejecutar);
        Referencias = new ReferenciasDelPuntoDeVenta(this, s.Ventas, s.Notificaciones);
        Lectura = new LecturaDelPuntoDeVenta(this, s.Ventas, s.Inventario, s.Notificaciones, redibujar);
        Dialogos = new DialogosDelPuntoDeVenta(this, s.Ventas, s.Inventario, s.Notificaciones, redibujar);
        Suspendidas = new SuspendidasDelPuntoDeVenta(this, s.Ventas, s.Notificaciones);
        Cobro = new CobroDelPuntoDeVenta(this, s.Ventas, s.Http, s.Impresion, s.Notificaciones, redibujar);
    }

    public EquipoDelPuntoDeVenta Equipo { get; }
    public ReferenciasDelPuntoDeVenta Referencias { get; }
    public LecturaDelPuntoDeVenta Lectura { get; }
    public DialogosDelPuntoDeVenta Dialogos { get; }
    public SuspendidasDelPuntoDeVenta Suspendidas { get; }
    public CobroDelPuntoDeVenta Cobro { get; }

    /// <summary>2026-11-12: el menú lateral de PosLayout; abierto, tapa la venta y ninguna tecla llega a ella.</summary>
    public MenuLateralDelPos? Menu { get; }

    public async Task IniciarAsync()
    {
        using var carga = Arranque.Iniciar();
        var sesion = await ventas.MiSesionAbiertaAsync();
        if (!sesion.IsSuccess) { await notification.ErrorAsync(sesion.ErrorMessage ?? "No se pudo consultar su sesión de caja."); return; }
        Sesion = sesion.Value;
        if (Sesion is null) return;
        if (!Sesion.PointOfSale.PosEnabled) { SinPos = true; return; }
        // Con la sesión en la mano, las seis lecturas que siguen no dependen entre sí: salen a la vez (2026-11-24).
        var tModo = busqueda.ModoAsync();
        var tPuedeVerCotizaciones = permisos.TieneAsync("Inventory.Sales.View");
        var tConReferencia = ventas.ProductosConReferenciaAsync();
        var tPunto = ventas.ObtenerPuntoAsync(Sesion.PointOfSale.PointOfSalePublicId);
        var tBilletes = medios.DenominacionesAsync(Sesion.OperatingDate);
        var tBorradores = ventas.VentasDelPosAsync(sesion: SesionId);
        await Task.WhenAll(tModo, tPuedeVerCotizaciones, tConReferencia, tPunto, tBilletes, tBorradores);

        Lectura.ModoDeBusqueda = await tModo;
        PuedeVerCotizaciones = await tPuedeVerCotizaciones;
        Referencias.Tomar(await tConReferencia);

        var punto = await tPunto;
        Caja = punto.IsSuccess ? punto.Value?.CashRegisters?.FirstOrDefault(c => c.CashRegisterPublicId == Sesion.CashRegister.PublicId) : null;

        // Feature 022 (FR-043): los billetes del catálogo para el efectivo del panel (Alt+1…); sin ellos queda «Exacto» y «Recibido».
        var billetes = await tBilletes;
        if (billetes.IsSuccess && billetes.Value is not null)
            Cobro.Billetes = billetes.Value.Where(b => b.Kind == 1 && b.IsActive).Select(b => b.Value).Distinct().OrderBy(v => v).ToList();

        var borradores = await tBorradores;
        if (borradores.IsSuccess && borradores.Value?.FirstOrDefault(b => b.Suspended is null) is { } abierta)
            await CargarVentaAsync(abierta.DraftPublicId);
    }

    public Guid SesionId => Sesion?.CashSessionPublicId ?? Guid.Empty;

    public LineaDelPosDto? LineaElegida => Venta?.Lines.FirstOrDefault(l => l.LinePublicId == Elegida);

    // ------------------------------------------------------------------- cargar cotización (2026-11-12) --

    /// <summary>El cliente identificado de la venta en curso: sin número, se buscan sus cotizaciones.</summary>
    public Guid? ClienteDeLaVenta => Venta?.Customer is { IsFinalConsumer: false, PersonPublicId: { } persona } ? persona : null;

    public int FormatoDeTirilla => Caja?.PrintFormat is 58 ? 58 : 80;

    public bool MenuAbierto => Menu?.Abierto == true;

    // --------------------------------------------------------------------------------- el teclado --

    // El POS está listo para vender (hay sesión y su punto vende en el POS), y los modos en que aplica cada comando.
    public bool Lista => Sesion is not null && !SinPos;

    public bool Vendiendo => Lista && Modo == ModoDelPuntoDeVenta.Vendiendo;

    public bool ConVenta => Vendiendo && Venta is not null;

    public bool PuedeEmpezar => Lista && (Modo is ModoDelPuntoDeVenta.Vendiendo or ModoDelPuntoDeVenta.Entregada);

    public async Task CargarVentaAsync(Guid id)
    {
        var r = await ventas.ObtenerVentaAsync(id);
        if (r.IsSuccess && r.Value is { } venta) Mostrar(venta);
    }

    public void Mostrar(VentaDelPosDto venta)
    {
        Venta = venta;
        Elegida = venta.LastLine?.LinePublicId ?? venta.Lines.OrderBy(l => l.LineNumber).LastOrDefault()?.LinePublicId;
        Cliente = venta.Customer is { IsFinalConsumer: false, PersonPublicId: { } p }
            ? new PersonSearchPicker.PersonSearchItem { PublicId = p, FullName = venta.Customer.Name }
            : null;
    }

    /// <summary>
    /// Deja la pantalla lista para la venta siguiente. 2026-11-12: también limpia lo escrito en el campo, el multiplicador, la serie que se
    /// esperaba, el texto de la búsqueda y la lista bajo el campo: antes quedaban de la venta anterior.
    /// </summary>
    public void NuevaVenta(bool enfocar = true)
    {
        Venta = null;
        Resultado = null;
        Tirilla = null;
        Cliente = null;
        Cobro.Vaciar();
        Elegida = null;
        Modo = ModoDelPuntoDeVenta.Vendiendo;
        Lectura.Limpiar();
        if (enfocar) _ = Equipo.EnfocarLecturaAsync();
    }

    public Task NuevaVentaAsync()
    {
        NuevaVenta();
        return Task.CompletedTask;
    }

    public async Task EscapeAsync()
    {
        if (Lectura.ListaAbierta) { Lectura.CerrarLaLista(); return; }
        if (Dialogos.Visible) { Dialogos.Visible = false; Suspendidas.LuegoRecuperar = false; return; }
        if (Modo == ModoDelPuntoDeVenta.Cobrando) { Cobro.VolverAVender(); return; }
        if (Modo == ModoDelPuntoDeVenta.Entregada) { NuevaVenta(); return; }
        if (Lectura.PideSerie is not null) { Lectura.PideSerie = null; Lectura.Texto = null; return; }
        (Lectura.Multiplicador, Lectura.Texto) = (null, null);
        await Equipo.EnfocarLecturaAsync();
    }

    public Task IrAsync(string ruta)
    {
        navigation.NavigateTo(ruta);
        return Task.CompletedTask;
    }

    public async Task CambiarLineaAsync(Guid linea, LineaRequest request)
    {
        if (Venta is null) return;
        using var trabajo = Trabajo.Iniciar();
        var r = await ventas.CambiarLineaAsync(Venta.DraftPublicId, linea, request, _claveLinea);
        if (!r.IsSuccess || r.Value is null) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo cambiar la línea."); return; }
        Mostrar(r.Value);
        Elegida = linea;
        Dialogos.Visible = false;
    }

    public async Task QuitarLineaAsync()
    {
        if (Venta is null || LineaElegida is not { } linea) return;
        using var trabajo = Trabajo.Iniciar();
        var r = await ventas.QuitarLineaAsync(Venta.DraftPublicId, linea.LinePublicId, _claveLinea);
        if (!r.IsSuccess || r.Value is null) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo quitar la línea."); return; }
        if (r.Value.Lines.Count == 0)
        {
            // 2026-11-12 (pedido del dueño): quitar el último producto termina la venta. Antes el borrador vacío seguía abierto: F9 pedía
            // suspenderlo, la caja no cerraba (Inventory.CashSession.HasOpenDrafts) y la sesión lo contaba «en borrador».
            var descartada = await ventas.DescartarVentaAsync(r.Value.DraftPublicId, "Venta sin productos: se quitaron todas las líneas.", ClaveDeDescartar);
            if (descartada.IsSuccess)
            {
                NuevaVenta();
                if (Suspendidas.Campana is not null) await Suspendidas.Campana.ActualizarAsync();
                return;
            }
        }
        Mostrar(r.Value);
    }

    public async Task<bool> CambiarCabeceraAsync(CabeceraDeVentaRequest request)
    {
        if (Venta is null) return false;
        using var trabajo = Trabajo.Iniciar();
        var r = await ventas.CambiarCabeceraAsync(Venta.DraftPublicId, request, _claveCabecera);
        if (!r.IsSuccess || r.Value is null) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo cambiar la venta."); return false; }
        Mostrar(r.Value);
        Dialogos.Visible = false;
        return true;
    }

    public Task CambiarClienteAsync(PersonSearchPicker.PersonSearchItem? persona) =>
        CambiarCabeceraAsync(persona is null ? new CabeceraDeVentaRequest(ClearCustomer: true) : new CabeceraDeVentaRequest(CustomerPersonPublicId: persona.PublicId));

    public Task CambiarRolAsync(bool factura) =>
        CambiarCabeceraAsync(new CabeceraDeVentaRequest(Role: TextosDeVentas.NombreDeRolDeCaja(factura ? TextosDeVentas.RolFacturaAPedido : TextosDeVentas.RolVentaPos)));

    public Task CambiarVendedorAsync(string? valor) =>
        CambiarCabeceraAsync(Guid.TryParse(valor, out var v) ? new CabeceraDeVentaRequest(SalespersonPublicId: v) : new CabeceraDeVentaRequest(ClearSalesperson: true));

    public async Task AprobacionResueltaAsync(VentaDelPosDto venta)
    {
        Mostrar(venta);
        await notification.InfoAsync("Los descuentos pendientes ya se decidieron.");
        redibujar();
    }
}
