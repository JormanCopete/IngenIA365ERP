using IngenIA365ERP.Shared.Components.Inventario;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Http;
using IngenIA365ERP.Shared.Services.Inventario;
using IngenIA365ERP.Shared.Services.Ventas;
using Microsoft.AspNetCore.Components.Web;

namespace IngenIA365ERP.Shared.Components.Pos;

/// <summary>El campo de lectura: el lector, «3*», la serie que se espera y la lista por nombre bajo el campo. Pieza de <see cref="EstadoDelPuntoDeVenta"/> (feature 036, T450).</summary>
public sealed class LecturaDelPuntoDeVenta(EstadoDelPuntoDeVenta estado, VentasClient ventas, InventarioClient inventario, INotificationService notification, System.Action redibujar)
{
    private readonly ClaveDeOperacion _claveAbrir = new(), _claveLectura = new();
    private CancellationTokenSource? _esperaEnLinea;

    /// <summary>Lo escrito en el campo de lectura.</summary>
    public string? Texto { get; set; }
    public decimal? Multiplicador { get; set; }

    /// <summary>I6 (T941): el código del producto que controla serie y espera que se lea la serie de la unidad.</summary>
    public string? PideSerie { get; set; }

    /// <summary>Comercial.BusquedaDeProductos: «VentanaF2» (F2 o un código desconocido abren la búsqueda) o «EnElCampo» (la lista bajo el campo).</summary>
    public ModoDeBusquedaDeProductos ModoDeBusqueda { get; set; } = ModoDeBusquedaDeProductos.VentanaF2;
    public EstadoDeCarga Buscando { get; } = new();
    public List<ProductoEncontradoDto> Resultados { get; private set; } = [];
    public int Marcado { get; private set; } = -1;
    public bool ListaAbierta { get; private set; }
    public string? Mensaje { get; private set; }

    /// <summary>Al salir de la pantalla: la búsqueda que esperaba ya no sale.</summary>
    public void Soltar() => _esperaEnLinea?.Cancel();

    public bool BuscaEnElCampo => ModoDeBusqueda == ModoDeBusquedaDeProductos.EnElCampo;

    public string Placeholder => BuscaEnElCampo ? "Lea el código, escriba 3* y lea, o escriba el nombre" : "Lea el código o escriba 3* y lea";

    public string Ayuda => BuscaEnElCampo
        ? "Lea el código de barras con el lector o escriba el código y Enter. «3*» antes de leer multiplica la cantidad. Si escribe parte del nombre, los productos salen bajo el campo: ↑ ↓ los recorren, Enter elige y Esc cierra la lista."
        : "Lea el código de barras con el lector o escriba el código y Enter. «3*» antes de leer multiplica la cantidad. F2 busca por nombre con lo que haya escrito aquí.";

    /// <summary>En «EnElCampo», 200 ms después de la última tecla busca lo escrito (sin el «3*») y muestra la lista bajo el campo.</summary>
    public async Task AlEscribirAsync()
    {
        _esperaEnLinea?.Cancel();
        // Lo marcado era de lo escrito antes: el Enter del lector que llegue antes de la búsqueda nueva es una lectura exacta.
        Marcado = -1;
        if (!BuscaEnElCampo || estado.Modo != ModoDelPuntoDeVenta.Vendiendo || PideSerie is not null) { CerrarLaLista(); return; }
        var q = LecturaDelPos.Interpretar(Texto).Codigo;
        if (q is not { Length: >= 2 }) { CerrarLaLista(); return; }
        _esperaEnLinea = new CancellationTokenSource();
        var token = _esperaEnLinea.Token;
        try
        {
            await Task.Delay(SelectorDeProducto.EsperaEnMilisegundos, token);
            ListaAbierta = true;
            Mensaje = null;
            using var carga = Buscando.Iniciar();
            redibujar();
            var r = await inventario.BuscarProductosAsync(q, estado.Venta?.Warehouse.PublicId, false, null, null, token, paraVenta: true,
                precio: new ContextoDePrecioDeBusqueda(Borrador: estado.Venta?.DraftPublicId, SesionDeCaja: estado.Venta is null ? estado.SesionId : null));
            token.ThrowIfCancellationRequested();
            Resultados = r.IsSuccess ? [.. r.Value?.Items ?? []] : [];
            Marcado = Resultados.Count > 0 ? 0 : -1;
            Mensaje = !r.IsSuccess ? r.ErrorMessage ?? "No se pudo buscar." : Resultados.Count == 0 ? $"Ningún producto coincide con «{q}»." : null;
        }
        catch (OperationCanceledException)
        {
            // Llegó otra tecla, o el Enter del lector: lo nuevo reemplaza a esta búsqueda.
            return;
        }
    }

    public void CerrarLaLista()
    {
        _esperaEnLinea?.Cancel();
        ListaAbierta = false;
        Resultados = [];
        Marcado = -1;
        Mensaje = null;
    }

    /// <summary>Elegir de la lista es como leer su código, con el multiplicador de lo escrito («3*arroz») o el pendiente.</summary>
    public async Task ElegirDeLaListaAsync(ProductoEncontradoDto producto)
    {
        var lectura = LecturaDelPos.Interpretar(Texto).ConMultiplicador(Multiplicador);
        CerrarLaLista();
        Texto = null;
        Multiplicador = null;
        await LeerCodigoAsync(producto.Code, lectura.Error is null ? lectura.Cantidad : null);
        await estado.Equipo.EnfocarLecturaAsync();
    }

    public async Task AlPulsarAsync(KeyboardEventArgs e)
    {
        if (ListaAbierta && Resultados.Count > 0 && (e.Key == "ArrowUp" || e.Key == "ArrowDown"))
        {
            Marcado = Math.Clamp(Marcado + (e.Key == "ArrowUp" ? -1 : 1), 0, Resultados.Count - 1);
            return;
        }
        if (e.Key == "ArrowUp" || e.Key == "ArrowDown") { MoverEleccion(e.Key == "ArrowUp" ? -1 : 1); return; }
        if (e.Key != "Enter") return;
        if (ListaAbierta && estado.Modo == ModoDelPuntoDeVenta.Vendiendo && Marcado >= 0 && Marcado < Resultados.Count)
        {
            await ElegirDeLaListaAsync(Resultados[Marcado]);
            return;
        }
        // El Enter del lector llega antes que la búsqueda por nombre: la lectura exacta manda.
        CerrarLaLista();
        if (estado.Modo == ModoDelPuntoDeVenta.Entregada)
        {
            // 2026-11-12: lo que se escribió o leyó en el campo con la tirilla en pantalla es el primer producto de la venta siguiente.
            var escrito = Texto;
            estado.NuevaVenta();
            if (string.IsNullOrWhiteSpace(escrito)) return;
            Texto = escrito;
            await LeerLoEscritoAsync();
            return;
        }
        if (estado.Modo == ModoDelPuntoDeVenta.Cobrando)
        {
            // Feature 022: las teclas de los medios se pulsan en la barra de medios del panel.
            Texto = null;
            if (estado.Cobro.Panel is not null) await estado.Cobro.Panel.EnfocarAsync();
            return;
        }
        await LeerLoEscritoAsync();
    }

    private void MoverEleccion(int paso)
    {
        if (estado.Venta is not { Lines.Count: > 0 } v) return;
        var lineas = v.Lines.OrderBy(l => l.LineNumber).ToList();
        var i = lineas.FindIndex(l => l.LinePublicId == estado.Elegida);
        estado.Elegida = lineas[Math.Clamp(i < 0 ? lineas.Count - 1 : i + paso, 0, lineas.Count - 1)].LinePublicId;
    }

    // ------------------------------------------------------------------------------------ vender --

    public async Task LeerLoEscritoAsync()
    {
        // I6 (T941): si el último producto leído controla serie, esta lectura es su serie.
        if (PideSerie is { } producto && !string.IsNullOrWhiteSpace(Texto))
        {
            var serie = Texto.Trim();
            Texto = null;
            await LeerCodigoAsync(serie, null);
            if (PideSerie == producto) PideSerie = null;
            return;
        }
        var lectura = LecturaDelPos.Interpretar(Texto).ConMultiplicador(Multiplicador);
        Texto = null;
        if (lectura.Error is { } error) { await notification.WarningAsync(error); return; }
        if (lectura.EsSoloMultiplicador) { Multiplicador = lectura.Cantidad; return; }
        if (lectura.Codigo is not { } codigo) return;
        Multiplicador = null;
        await LeerCodigoAsync(codigo, lectura.Cantidad);
    }

    private async Task LeerCodigoAsync(string codigo, decimal? cantidad)
    {
        using var trabajo = estado.Trabajo.Iniciar();
        // I6 (T941): la serie leída viaja como código: el servidor reconoce una serie en existencia y agrega su unidad.
        var r = estado.Venta is null
            ? await ventas.AbrirVentaAsync(new AbrirVentaRequest(estado.SesionId, new PrimeraLecturaRequest(codigo, cantidad)), _claveAbrir)
            : await ventas.LeerAsync(estado.Venta.DraftPublicId, new LecturaRequest(codigo, Quantity: cantidad), _claveLectura);
        if (r.IsSuccess && r.Value is { } venta) { PideSerie = null; estado.Mostrar(venta); return; }
        switch (r.ErrorCode)
        {
            case "Inventory.Serial.Required":
                // I6 (T941): pedir la serie sin ratón: la siguiente lectura va como serie de este producto.
                PideSerie = codigo;
                break;
            case "Inventory.Product.NotFound" when BuscaEnElCampo:
                // «EnElCampo»: el código desconocido queda en el campo y la lista busca con él.
                await notification.WarningAsync($"«{codigo}» no es un código conocido: elíjalo de la lista o escriba el nombre.");
                Texto = codigo;
                _ = AlEscribirAsync();
                break;
            case "Inventory.Product.NotFound":
                await notification.WarningAsync($"«{codigo}» no es un código conocido: búsquelo.");
                estado.Dialogos.TextoBuscado = codigo;
                await estado.Dialogos.AbrirAsync(DialogoDelPuntoDeVenta.Buscar);
                break;
            case "Inventory.Pos.NotEnabled":
                estado.SinPos = true;
                break;
            default:
                await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo leer el producto.");
                break;
        }
    }

    public async Task ProductoElegidoAsync(ProductoElegido elegido)
    {
        estado.Dialogos.Visible = false;
        var cantidad = Multiplicador;
        Multiplicador = null;
        // 2026-11-15: la unidad elegida en la ventana del selector (un producto con varias unidades de venta) va por producto y unidad.
        if (elegido.Empaque is { UnitPublicId: { } unidad } && elegido.Producto.MatchedBarcode is null)
        {
            await LeerEnUnidadAsync(elegido.Producto.PublicId, unidad, cantidad);
            return;
        }
        var codigo = elegido.Empaque is not null ? elegido.Producto.MatchedBarcode ?? elegido.Producto.Code : elegido.Producto.Code;
        await LeerCodigoAsync(codigo, cantidad);
    }

    /// <summary>Agrega el producto en una unidad alterna elegida: sin venta abierta, primero la abre sin línea.</summary>
    private async Task LeerEnUnidadAsync(Guid producto, Guid unidad, decimal? cantidad)
    {
        using var trabajo = estado.Trabajo.Iniciar();
        if (estado.Venta is null)
        {
            var abierta = await ventas.AbrirVentaAsync(new AbrirVentaRequest(estado.SesionId), _claveAbrir);
            if (!abierta.IsSuccess || abierta.Value is not { } nueva) { await notification.ErrorAsync(abierta.ErrorMessage ?? "No se pudo abrir la venta."); return; }
            estado.Mostrar(nueva);
        }
        var r = await ventas.LeerAsync(estado.Venta!.DraftPublicId, new LecturaRequest(null, producto, unidad, cantidad), _claveLectura);
        if (r.IsSuccess && r.Value is { } venta) { estado.Mostrar(venta); return; }
        await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo agregar el producto.");
    }

    public void Limpiar()
    {
        CerrarLaLista();
        Texto = null;
        Multiplicador = null;
        PideSerie = null;
        estado.Dialogos.TextoBuscado = null;
    }
}
