using IngenIA365ERP.Shared.Components.Comunes;
using IngenIA365ERP.Shared.Components.Inventario;
using IngenIA365ERP.Shared.Components.Shared;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Pagos;
using IngenIA365ERP.Shared.Services.Core;
using IngenIA365ERP.Shared.Services.Http;
using IngenIA365ERP.Shared.Services.Inventario;
using IngenIA365ERP.Shared.Services.Nomina;
using IngenIA365ERP.Shared.Services.Teclado;
using IngenIA365ERP.Shared.Services.Ventas;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace IngenIA365ERP.Shared.Components.Ventas;

/// <summary>Con qué se abre la factura: un borrador, el pedido o las remisiones que factura, o la cotización que carga.</summary>
public sealed record AperturaDeLaFactura(Guid? Documento, Guid? Pedido, string? Remisiones, Guid? Cotizacion);

/// <summary>
/// La lógica de la factura de oficina: la cabecera, los catálogos, las teclas y lo que pasa al abrir y al terminar. La pantalla
/// (<c>Pages/Ventas/NuevaFactura.razor</c>) sólo dibuja (feature 036, etapa 4, T445: «partir sin cambiar nada»). Sus piezas:
/// <see cref="Lineas"/> (los productos), <see cref="Guardado"/> (el borrador que se guarda solo), <see cref="Cobro"/> (los pagos y confirmar) y
/// <see cref="Traer"/> (las remisiones y las cotizaciones).
/// </summary>
public sealed class EstadoDeLaFacturaDeVenta : IDisposable
{
    /// <summary>Las teclas que la pantalla registra; las atiende <see cref="Comandos"/>.</summary>
    public static readonly string[] TeclasRegistradas = ["F2", "F3", "F4", "F8", "F9", "F10", "Ctrl+Delete", "Ctrl+P", "Ctrl+Alt+T", "Enter"];

    private const string ClaveDeLaUltima = "ingenia.factura.ultima";

    private readonly VentasClient ventas;
    private readonly InventarioClient inventario;
    private readonly INotificationService notification;
    private readonly NavigationManager navigation;
    private readonly IJSRuntime js;
    private readonly BusquedaDeProductosDeLaCooperativa busqueda;
    private readonly HashSet<Guid> _productosRevisados = [];
    private ModoDeBusquedaDeProductos _modoDeBusqueda = ModoDeBusquedaDeProductos.VentanaF2;

    /// <summary>2026-11-23: abierta desde «Facturar» de una remisión, guarda al pintarse para traer lo pendiente de cada línea.</summary>
    private bool _traerAlAbrir;
    private bool _desdeRemisiones;

    /// <param name="invocar">El <c>InvokeAsync</c> de la pantalla: el guardado automático vuelve por él.</param>
    /// <param name="redibujar">El <c>StateHasChanged</c> de la pantalla.</param>
    public EstadoDeLaFacturaDeVenta(VentasClient ventas, InventarioClient inventario, MediosDePagoClient medios, HttpClient http, INotificationService notification,
        NavigationManager navigation, IJSRuntime js, BusquedaDeProductosDeLaCooperativa busqueda, Func<Func<Task>, Task> invocar, System.Action redibujar)
    {
        (this.ventas, this.inventario, this.notification, this.navigation, this.js, this.busqueda) = (ventas, inventario, notification, navigation, js, busqueda);
        Guardado = new GuardadoDeLaFactura(this, ventas, notification, navigation, invocar, redibujar);
        Lineas = new LineasDeLaFactura(this, ventas, inventario, notification, redibujar);
        Cobro = new CobroDeLaFactura(this, ventas, medios, http, notification, redibujar);
        Traer = new DocumentosDeLaFactura(this, ventas, notification, navigation);
    }

    public EstadoDeCarga Carga { get; } = new();
    public GuardadoDeLaFactura Guardado { get; }
    public LineasDeLaFactura Lineas { get; }
    public CobroDeLaFactura Cobro { get; }
    public DocumentosDeLaFactura Traer { get; }

    /// <summary>
    /// 2026-11-23 (pedido del dueño): los comandos de la factura. La misma tabla la despachan las teclas (teclado.js) y los botones de la barra
    /// (BarraDeAtajos), así un botón y su tecla no pueden hacer cosas distintas. Lo que hace F2 depende del modo de búsqueda de la cooperativa.
    /// </summary>
    public TablaDeComandos? Comandos { get; private set; }

    public DocumentoDeVentaDto? Documento { get; private set; }
    public SesionDeCajaDto? Sesion { get; private set; }
    public List<TipoDeDocumentoDto> Tipos { get; private set; } = [];
    public List<BodegaDto> Bodegas { get; private set; } = [];
    public List<VendedorDto> Vendedores { get; private set; } = [];
    public List<DocumentoReferidoDeInventarioDto> Origenes { get; private set; } = [];

    public Guid? Tipo { get; set; }
    public Guid? Bodega { get; set; }
    public Guid? Vendedor { get; set; }
    public DateOnly? Fecha { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public DateOnly? Vence { get; set; }
    public PersonSearchPicker.PersonSearchItem? Cliente { get; private set; }
    public string? Referencia { get; set; }
    public string? Notas { get; set; }
    public decimal? DescuentoTotal { get; set; }

    /// <summary>2026-11-23: F4 abre la búsqueda del cliente en una ventana.</summary>
    public bool BuscarCliente { get; set; }

    /// <summary>A dónde va el cursor en el próximo dibujo; la pantalla lo lleva y lo borra.</summary>
    public string? PorEnfocar { get; set; }

    /// <summary>Lleva el cursor a <see cref="PorEnfocar"/>. Lo llama lo que se acaba de dibujar: la página y, con el kit, su ventana (T446).</summary>
    public async Task LlevarElCursorAsync()
    {
        if (PorEnfocar is not { } selector) return;
        PorEnfocar = null;
        try { await js.InvokeVoidAsync("ingeniaTeclado.enfocar", selector); }
        catch (JSException ex) { InteropDeTeclado.Avisar(ex, "sin teclado.js el foco se pone a mano"); }
    }

    /// <summary>La factura confirmada; su tirilla, su carta y la espera de la DIAN están en <see cref="ResultadoDeFactura"/>.</summary>
    public FacturaConfirmada? Confirmada { get; private set; }

    // Las piezas de la pantalla que la lógica usa; las pone la pantalla al dibujarlas.
    public SelectorDeProducto? Selector { get; set; }
    public IResultadoDeFactura? Resultado { get; set; }

    /// <summary>La factura desde remisiones: sus líneas vienen de las remisiones y son de sólo lectura.</summary>
    public bool DesdeRemisiones => _desdeRemisiones || Documento?.Class == TextosDeVentas.ClaseFacturaDesdeRemisiones;

    /// <summary>Hay una ventana abierta (la búsqueda de producto o de cliente, «Traer documento» o los medios de pago).</summary>
    private bool HayVentanaAbierta => Selector?.VentanaAbierta == true || Traer.Visible || BuscarCliente || Cobro.Visible;

    /// <summary>Los tipos que se ofrecen: desde remisiones, sólo los suyos; si no, los de factura y comprobante.</summary>
    public IEnumerable<TipoDeDocumentoDto> TiposElegibles =>
        Tipos.Where(t => (t.Class == TextosDeVentas.ClaseFacturaDesdeRemisiones) == DesdeRemisiones || t.PublicId == Tipo);

    // ---------------------------------------------------------------------------------------------------- abrir --

    public async Task IniciarAsync(AperturaDeLaFactura apertura)
    {
        using var carga = Carga.Iniciar();
        // Las nueve lecturas que no dependen de otra salen a la vez (2026-11-24): en fila, abrir la factura sumaba
        // nueve idas y vueltas a la API antes de poder digitar.
        var tModo = busqueda.ModoAsync();
        var tConReferencia = ventas.ProductosConReferenciaAsync();
        var tTipos = inventario.ListarTiposAsync(grupo: TextosDeVentas.GrupoDeVentas);
        var tBodegas = inventario.ListarBodegasAsync();
        var tVendedores = inventario.VendedoresAsync(null, conRetirados: false, 1, 200);
        var tSesion = ventas.MiSesionAbiertaAsync();
        var tMedios = Cobro.PedirCatalogos();
        await Task.WhenAll(tModo, tConReferencia, tTipos, tBodegas, tVendedores, tSesion, tMedios.Todos);

        _modoDeBusqueda = await tModo;
        Comandos = ArmarComandos();
        Lineas.TomarConReferencia(await tConReferencia);
        var tipos = await tTipos;
        var remisiones = (apertura.Remisiones ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(x => Guid.TryParse(x, out var g) ? g : Guid.Empty).Where(g => g != Guid.Empty).Distinct().ToList();
        _desdeRemisiones = remisiones.Count > 0;
        int[] clases = _desdeRemisiones ? [TextosDeVentas.ClaseFacturaDesdeRemisiones]
            : apertura.Pedido is not null ? [TextosDeVentas.ClaseFactura, TextosDeVentas.ClaseComprobanteNoElectronico]
            : [TextosDeVentas.ClaseFactura, TextosDeVentas.ClaseComprobanteNoElectronico, TextosDeVentas.ClaseFacturaDesdeRemisiones];
        Tipos = tipos.IsSuccess ? [.. (tipos.Value ?? []).Where(t => t.IsActive && clases.Contains(t.Class))] : [];
        Origenes = _desdeRemisiones ? remisiones.Select(r => new DocumentoReferidoDeInventarioDto(r, null)).ToList()
            : apertura.Pedido is { } pedido ? [new DocumentoReferidoDeInventarioDto(pedido, null)] : [];
        var bodegas = await tBodegas;
        Bodegas = bodegas.IsSuccess ? [.. (bodegas.Value ?? []).Where(b => !b.IsTransit && b.IsActive)] : [];
        var vendedores = await tVendedores;
        Vendedores = vendedores.IsSuccess ? [.. vendedores.Value!.Items.Where(v => v.IsActive)] : [];
        var sesion = await tSesion;
        Sesion = sesion.IsSuccess ? sesion.Value : null;
        await Cobro.TomarCatalogosAsync(tMedios);
        Tipo = Tipos.FirstOrDefault(t => t.Class != TextosDeVentas.ClaseFacturaDesdeRemisiones || _desdeRemisiones)?.PublicId ?? Tipos.FirstOrDefault()?.PublicId;
        if (Origenes.Count == 0) Bodega = BodegaPropuesta();
        if (apertura.Documento is { } id) await CargarAsync(id);
        else if (_desdeRemisiones) _traerAlAbrir = true;
        else
        {
            // 036: el cursor va al producto ya cargada la factura (antes, al primer pintado, se perdía). 2026-11-12: desde la cotización, con sus líneas.
            await ProponerLoUltimoAsync();
            PorEnfocar = "#factura-producto";
            if (apertura.Cotizacion is { } cotizacion && !_desdeRemisiones && Tipo is not null) await Traer.CargarCotizacionAsync(cotizacion);
        }
    }

    private Guid? BodegaPropuesta() => Bodegas.FirstOrDefault(b => b.IsDefault)?.PublicId ?? Bodegas.FirstOrDefault()?.PublicId;

    /// <summary>Ya pintada la factura que viene de una remisión, la guarda una vez para traer lo pendiente. Dice si hay algo que pintar.</summary>
    public async Task<bool> TraerAlAbrirAsync()
    {
        if (!_traerAlAbrir || Carga.Activa) return false;
        _traerAlAbrir = false;
        if (await Guardado.GuardarAsync()) PorEnfocar = "#linea-0-cantidad";
        return true;
    }

    // ---------------------------------------------------------------------------------------------------- teclas --

    /// <summary>Lo que avisa teclado.js (o un botón de la barra): una tecla de la tabla de comandos de la factura.</summary>
    public async Task TeclaAsync(string tecla)
    {
        if (Comandos is null) return;
        try
        {
            var r = await Comandos.EjecutarAsync(tecla);
            if (r.Aviso is { } aviso) await notification.WarningAsync(aviso);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            await notification.ErrorAsync($"No se pudo completar la acción ({ex.Message}). Intente de nuevo.");
        }
    }

    /// <summary>
    /// 2026-11-23 (pedido del dueño): el mapa único de teclas de las ventanas transaccionales —F2 producto, F3 línea nueva, F4 cliente, F8 traer
    /// documento, F9 guardar, F10 pagos y confirmar, Ctrl+Supr quitar la línea, Ctrl+P imprimir— con su botón en la barra.
    /// </summary>
    private TablaDeComandos ArmarComandos() => new(
    [
        new("F2", TextosDeBusquedaDeProductos.AccionDeF2(_modoDeBusqueda), () => Selector?.TeclaF2Async() ?? Task.CompletedTask,
            () => Confirmada is null && !DesdeRemisiones && Selector is not null && !HayVentanaAbierta,
            PorQueNo: () => DesdeRemisiones && Confirmada is null ? "La factura desde remisiones sólo lleva las líneas de sus remisiones." : null),
        new("F3", "línea nueva", EnfocarProductoAsync, () => Confirmada is null && !DesdeRemisiones && !HayVentanaAbierta),
        new("F4", "cliente", AbrirClienteAsync, () => Confirmada is null && !DesdeRemisiones && !HayVentanaAbierta,
            PorQueNo: () => DesdeRemisiones && Confirmada is null ? "El cliente es el de las remisiones." : null),
        new("F8", "traer documento", () => Traer.AbrirAsync(), () => Confirmada is null && !HayVentanaAbierta && Tipo is not null),
        new("F9", "guardar borrador", async () => await Guardado.GuardarAsync(),
            () => Confirmada is null && !Guardado.Trabajando.Activa && (Documento is not null || Lineas.Todas.Count > 0 || Origenes.Count > 0),
            PorQueNo: () => Confirmada is not null ? null : "Agregue primero un producto."),
        new("F10", "pagos / confirmar", Cobro.F10Async, () => Confirmada is null && !BuscarCliente && !Traer.Visible && Selector?.VentanaAbierta != true),
        new("Ctrl+Delete", "quitar línea", Lineas.QuitarActivaAsync, () => Confirmada is null && !DesdeRemisiones && Lineas.HayActiva,
            TeclaVisible: "Ctrl+Supr",
            PorQueNo: () => Confirmada is not null ? null : DesdeRemisiones ? "Para no facturar una línea de la remisión, baje su cantidad." : "Elija primero una línea."),
        new("Ctrl+P", "imprimir", () => Resultado?.ImprimirCartaAsync() ?? Task.CompletedTask, () => Resultado?.CartaDisponible == true,
            PorQueNo: () => Confirmada is null ? "Primero confirme la factura." : "La carta sale cuando la DIAN valide la factura."),
        new("Ctrl+Alt+T", "imprimir tirilla", () => Resultado?.ImprimirTirillaAsync() ?? Task.CompletedTask, () => Resultado?.TirillaDisponible == true,
            PorQueNo: () => Confirmada is null ? "Primero confirme la factura." : Resultado?.PorQueNoTirilla),
        new("Enter", "nueva factura", () => { Nueva(); return Task.CompletedTask; }, () => Confirmada is not null),
    ]);

    private Task EnfocarProductoAsync()
    {
        PorEnfocar = "#factura-producto";
        return Task.CompletedTask;
    }

    // --------------------------------------------------------------------------------------------- la cabecera --

    private Task AbrirClienteAsync()
    {
        BuscarCliente = true;
        return Task.CompletedTask;
    }

    public Task ClienteDeLaVentanaAsync(PersonSearchPicker.PersonSearchItem persona)
    {
        PorEnfocar = "#factura-producto";
        return CambiarClienteAsync(persona);
    }

    public Task CambiarClienteAsync(PersonSearchPicker.PersonSearchItem? persona)
    {
        CambiarCabecera(() => Cliente = persona);
        return Task.CompletedTask;
    }

    public void CambiarCabecera(System.Action cambio)
    {
        cambio();
        Guardado.ContarCambio();
        if (Documento is not null || Lineas.Todas.Count > 0) Guardado.Programar();
    }

    // ----------------------------------------------------------------------------------- lo último del equipo --

    private async Task ProponerLoUltimoAsync()
    {
        try
        {
            var texto = await js.InvokeAsync<string?>("ingeniaTeclado.recordado", ClaveDeLaUltima);
            var partes = (texto ?? "").Split('|');
            if (partes.Length != 3) return;
            if (Guid.TryParse(partes[0], out var t) && Tipos.Any(x => x.PublicId == t) && Origenes.Count == 0) Tipo = t;
            if (Guid.TryParse(partes[1], out var b) && Bodegas.Any(x => x.PublicId == b) && Origenes.Count == 0) Bodega = b;
            if (Guid.TryParse(partes[2], out var v) && Vendedores.Any(x => x.SalespersonPublicId == v)) Vendedor = v;
        }
        catch (JSException ex) { InteropDeTeclado.Avisar(ex, "sin almacenamiento quedan los de la cooperativa"); }
    }

    public async Task RecordarLoUltimoAsync()
    {
        try { await js.InvokeAsync<bool>("ingeniaTeclado.recordar", ClaveDeLaUltima, $"{Tipo}|{Bodega}|{Vendedor}"); }
        catch (JSException ex) { InteropDeTeclado.Avisar(ex, "sin almacenamiento no se recuerda"); }
    }

    // ------------------------------------------------------------------------------------------ el documento --

    /// <param name="enviadas">
    /// 2026-11-12: las líneas que viajaron en el guardado que acaba de terminar, si la pantalla cambió mientras tanto. Entonces no se
    /// reemplazan las líneas ni la cabecera de la pantalla (se perdería lo cambiado): sólo se toman los identificadores de las líneas
    /// nuevas (<see cref="FormularioDelCiclo.TomarIdentificadores"/>), los totales y la versión de la fila.
    /// </param>
    public async Task CargarAsync(Guid id, IReadOnlyList<LineaDelCiclo>? enviadas = null)
    {
        var r = await ventas.ObtenerDocumentoAsync(id);
        if (!r.IsSuccess || r.Value is null) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo consultar la factura."); return; }
        var d = r.Value;
        if (d.Status != 0) { navigation.NavigateTo($"/ventas/documentos/{id}"); return; }
        Documento = d;
        if (enviadas is not null)
        {
            FormularioDelCiclo.TomarIdentificadores(enviadas, d);
            Origenes = [.. d.Origins ?? []];
            Cobro.Pagos.CambiarAPagar(d.Totals.AmountDue);
            return;
        }
        Tipo = d.DocumentType.PublicId;
        Bodega = d.Warehouse?.PublicId;
        Fecha = d.OperationDate;
        Vendedor = d.Salesperson?.PublicId;
        Cliente = d.Counterparty is { IsFinalConsumer: false } c
            ? new PersonSearchPicker.PersonSearchItem { PublicId = c.PersonPublicId, FullName = c.Name, IdentificationNumber = c.IdNumber ?? "" }
            : null;
        // 2026-11-13: el descuento al total guardado vuelve al campo; antes no se releía y el guardado automático siguiente lo borraba.
        DescuentoTotal = d.DescuentoAlTotalPorcentaje;
        Lineas.Tomar(d);
        // I6 (T938): las marcas de seguimiento de los productos que no las traen (un borrador recién abierto).
        foreach (var producto in Lineas.Todas.Where(x => !x.ControlaLote && !x.ControlaSerie).Select(x => x.ProductPublicId).Distinct()
                     .Where(_productosRevisados.Add).ToList())
        {
            var leido = await inventario.ObtenerProductoAsync(producto);
            if (leido.Value is not { } p || !(p.TracksLot || p.TracksSerial)) continue;
            foreach (var x in Lineas.Todas.Where(x => x.ProductPublicId == producto)) (x.ControlaLote, x.ControlaSerie) = (p.TracksLot, p.TracksSerial);
        }
        Origenes = [.. d.Origins ?? []];
        Cobro.Tomar(d);
    }

    /// <summary>Deja la ventana en una factura desde esas remisiones, sin guardar todavía (la que estaba queda como borrador).</summary>
    public void EmpezarDesdeRemisiones(IReadOnlyList<ResumenDeVentaDto> remisiones, Guid tipo)
    {
        Documento = null;
        Lineas.Limpiar();
        Cobro.Reiniciar();
        _desdeRemisiones = true;
        Origenes = remisiones.Select(r => new DocumentoReferidoDeInventarioDto(r.DocumentPublicId, r.Numero)).ToList();
        Tipo = tipo;
        Bodega = null;
        var primera = remisiones[0];
        Cliente = primera.CounterpartyPersonPublicId is { } c
            ? new PersonSearchPicker.PersonSearchItem { PublicId = c, FullName = primera.CounterpartyName ?? "" }
            : null;
        Guardado.Reiniciar();
    }

    /// <summary>Q14: la pantalla se queda con el resultado; Enter abre otra y Ctrl+P la imprime.</summary>
    public void Terminar(FacturaConfirmada confirmada) => Confirmada = confirmada;

    public void Nueva()
    {
        Confirmada = null;
        // 2026-11-23: la nueva es una factura sin origen (la desde remisiones se abre desde «Traer documento»).
        _desdeRemisiones = false;
        Origenes = [];
        if (Tipos.FirstOrDefault(t => t.PublicId == Tipo) is not { } actual || actual.Class == TextosDeVentas.ClaseFacturaDesdeRemisiones)
            Tipo = Tipos.FirstOrDefault(t => t.Class != TextosDeVentas.ClaseFacturaDesdeRemisiones)?.PublicId;
        Bodega ??= BodegaPropuesta();
        Documento = null;
        Lineas.Limpiar();
        Cobro.Reiniciar();
        Cobro.Visible = false;
        Cliente = null;
        Referencia = null;
        Notas = null;
        DescuentoTotal = null;
        Vence = null;
        Fecha = DateOnly.FromDateTime(DateTime.Today);
        Guardado.Reiniciar();
        navigation.NavigateTo("/ventas/facturas/nueva", replace: true);
        PorEnfocar = "#factura-producto";
    }

    public void Dispose() => Guardado.Dispose();
}

/// <summary>La factura que se acaba de confirmar.</summary>
public sealed record FacturaConfirmada(Guid DocumentoId, string DisplayNumber, string Mensaje, bool EsperarValidacion);
