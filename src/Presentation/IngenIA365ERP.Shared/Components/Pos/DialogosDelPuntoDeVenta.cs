using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Http;
using IngenIA365ERP.Shared.Services.Inventario;
using IngenIA365ERP.Shared.Services.Ventas;

namespace IngenIA365ERP.Shared.Components.Pos;

/// <summary>Las ventanas que se abren sobre la venta: buscar, cantidad, cliente, vendedor, descuento, cotización y reimprimir. Pieza de <see cref="EstadoDelPuntoDeVenta"/> (feature 036, T450).</summary>
public sealed class DialogosDelPuntoDeVenta(EstadoDelPuntoDeVenta estado, VentasClient ventas, InventarioClient inventario, INotificationService notification, System.Action redibujar)
{
    private readonly ClaveDeOperacion _claveCotizacion = new();

    public DialogoDelPuntoDeVenta Abierto { get; private set; } = DialogoDelPuntoDeVenta.Ninguno;
    public bool Visible { get; set; }

    /// <summary>Feature 022 (FR-031): lo que se escribió o el código desconocido, para abrir la búsqueda F2 con eso.</summary>
    public string? TextoBuscado { get; set; }
    public bool DescuentoDeLinea { get; set; } = true;
    public bool VolverAlPrecioDeLista { get; set; }
    public decimal? Cantidad { get; set; }
    public string? CantidadSinEntender { get; set; }
    public decimal? Precio { get; set; }

    /// <summary>2026-11-13: el porcentaje o el valor del diálogo de descuento; el último que se escribe borra el otro.</summary>
    public DescuentoDigitado Descuento { get; } = new();
    public List<VendedorDto> Vendedores { get; private set; } = [];
    public int AperturaDeVentas { get; private set; }

    /// <summary>Cada apertura de «Cargar cotización» es un buscador nuevo (@key).</summary>
    public int AperturaDeCotizaciones { get; private set; }

    public string Titulo => Abierto switch
    {
        DialogoDelPuntoDeVenta.Buscar => "Buscar producto (F2)",
        DialogoDelPuntoDeVenta.Cantidad => "Cantidad (F3)",
        DialogoDelPuntoDeVenta.Cliente => "Cliente (F4)",
        DialogoDelPuntoDeVenta.Vendedor => "Vendedor (F6)",
        DialogoDelPuntoDeVenta.Descuento => "Descuento (F7)",
        DialogoDelPuntoDeVenta.Suspender => estado.Suspendidas.LuegoRecuperar ? "Suspender y ver las suspendidas (F9)" : "Suspender la venta (F8)",
        DialogoDelPuntoDeVenta.Recuperar => "Recuperar una venta (F9)",
        DialogoDelPuntoDeVenta.Descartar => "Descartar la venta",
        DialogoDelPuntoDeVenta.Reimprimir => "Reimprimir la última venta (Ctrl+Alt+R)",
        DialogoDelPuntoDeVenta.Ventas => "Ventas para reimprimir (Ctrl+Alt+H)",
        DialogoDelPuntoDeVenta.Cotizacion => "Cargar cotización (Ctrl+Alt+O)",
        _ => "",
    };

    // --------------------------------------------------------------------------------- diálogos --

    public async Task AbrirAsync(DialogoDelPuntoDeVenta dialogo)
    {
        (Abierto, Visible) = (dialogo, true);
        redibujar();
        await Task.Delay(50);
        await estado.Equipo.EnfocarAsync("pos-dialogo");
    }

    /// <summary>036 (2026-12-15): al terminar de abrir (unos 400 ms) Syncfusion vuelve a poner el cursor en el primer campo, y a quien ya
    /// había pasado a «Aplicar» con Enter lo devolvía. Aquí lo pone AbrirAsync; esto sólo lo repone si no alcanzó a quedar.</summary>
    public Task AlAbrirAsync(Syncfusion.Blazor.Popups.OpenEventArgs e)
    {
        if (!Visible || Abierto is not (DialogoDelPuntoDeVenta.Cantidad or DialogoDelPuntoDeVenta.Descuento or DialogoDelPuntoDeVenta.Suspender or DialogoDelPuntoDeVenta.Recuperar or DialogoDelPuntoDeVenta.Descartar or DialogoDelPuntoDeVenta.Cotizacion)) return Task.CompletedTask;
        e.PreventFocus = true;
        return estado.Equipo.EnfocarAsync("pos-dialogo", soloSiFalta: true);
    }

    public void Cerrar() => Visible = false;

    public async Task BuscarAsync()
    {
        if (estado.Modo == ModoDelPuntoDeVenta.Entregada) estado.NuevaVenta(enfocar: false);
        // 2026-11-12 (S1): en «EnElCampo» F2 sólo trae el foco al campo de lectura (la lista sale ahí mismo); en «VentanaF2», la búsqueda.
        if (estado.Lectura.BuscaEnElCampo) { await estado.Equipo.EnfocarLecturaAsync(); return; }
        TextoBuscado = string.IsNullOrWhiteSpace(estado.Lectura.Texto) ? null : estado.Lectura.Texto.Trim();
        estado.Lectura.Texto = null;
        await AbrirAsync(DialogoDelPuntoDeVenta.Buscar);
    }

    public async Task CantidadAsync()
    {
        if (estado.LineaElegida is not { } linea) return;
        (Cantidad, CantidadSinEntender) = (linea.Quantity, null);
        await AbrirAsync(DialogoDelPuntoDeVenta.Cantidad);
    }

    public async Task CambiarCantidadAsync()
    {
        if (CantidadSinEntender is { } motivo) await notification.WarningAsync(motivo);
        else if (estado.Venta is not null && estado.LineaElegida is { } linea && Cantidad is > 0) await estado.CambiarLineaAsync(linea.LinePublicId, new LineaRequest(Quantity: Cantidad));
    }

    public async Task VendedorAsync()
    {
        await VendedoresAsync();
        await AbrirAsync(DialogoDelPuntoDeVenta.Vendedor);
    }

    private async Task VendedoresAsync()
    {
        if (Vendedores.Count > 0) return;
        var r = await inventario.VendedoresAsync(null, conRetirados: false, 1, 200);
        Vendedores = r.IsSuccess ? [.. r.Value!.Items.Where(v => v.IsActive)] : [];
        if (!r.IsSuccess) await notification.WarningAsync(r.ErrorMessage ?? "No se pudieron consultar los vendedores.");
    }

    public async Task DescuentoAsync()
    {
        Descuento.Limpiar();
        Precio = null;
        VolverAlPrecioDeLista = false;
        DescuentoDeLinea = estado.LineaElegida is not null;
        await AbrirAsync(DialogoDelPuntoDeVenta.Descuento);
    }

    public async Task AplicarDescuentoAsync()
    {
        if (estado.Venta is null) return;
        // 2026-11-13: sólo el último que se escribió (el diálogo ya borró el otro); antes, con los dos, se mandaba el porcentaje.
        var descuento = Descuento.Pedido();
        if (DescuentoDeLinea && estado.LineaElegida is { } linea)
        {
            await estado.CambiarLineaAsync(linea.LinePublicId, new LineaRequest(UnitPrice: VolverAlPrecioDeLista ? null : Precio, Discount: descuento,
                ClearUnitPrice: VolverAlPrecioDeLista ? true : null));
            return;
        }
        await estado.CambiarCabeceraAsync(new CabeceraDeVentaRequest(DocumentDiscount: descuento ?? new DescuentoRequest(Percent: 0m)));
    }

    public string? PorQueNoCotizacion() => !estado.Lista ? null
        : !estado.PuedeVerCotizaciones ? "Su rol no consulta las ventas: pida el permiso de ver ventas para cargar cotizaciones."
        : estado.Modo switch
        {
            ModoDelPuntoDeVenta.Cobrando => "Está cobrando: confirme la venta o vuelva a ella (Esc) antes de cargar una cotización.",
            ModoDelPuntoDeVenta.Esperando => "La venta espera una aprobación: termine con ella antes de cargar una cotización.",
            _ => null,
        };

    /// <summary>Ctrl+Alt+O: con la tirilla en pantalla empieza la venta siguiente; las líneas van a la venta en curso o a una nueva.</summary>
    public async Task AbrirCotizacionesAsync()
    {
        if (estado.Modo == ModoDelPuntoDeVenta.Entregada) estado.NuevaVenta(enfocar: false);
        AperturaDeCotizaciones++;
        await AbrirAsync(DialogoDelPuntoDeVenta.Cotizacion);
    }

    /// <summary>
    /// Carga la cotización en la venta en curso o, sin ella, en una venta nueva de esta sesión; relee la venta por su camino de siempre
    /// (GET /pos/drafts/{id}) y dice lo que pasó: vencida (precios de hoy), cliente cambiado, líneas con serie por leer.
    /// </summary>
    public async Task CargarCotizacionAsync(ResumenDeVentaDto cotizacion)
    {
        if (estado.Trabajo.Activa || estado.Sesion is null) return;
        ResultadoDeInventario<CotizacionCargadaDto> r;
        using (estado.Trabajo.Iniciar())
            r = await ventas.CargarCotizacionEnBorradorAsync(cotizacion.DocumentPublicId, estado.Venta?.DraftPublicId, estado.Venta is null ? estado.SesionId : null, _claveCotizacion);
        if (!r.IsSuccess || r.Value is not { } cargada)
        {
            switch (r.ErrorCode)
            {
                case "Inventory.Quote.CustomerMismatch":
                    await notification.WarningAsync(r.ErrorMessage ?? "La venta es de otro cliente: quite el cliente (F4) o cargue una cotización de ese cliente.");
                    break;
                case "Inventory.Quote.NotConfirmed":
                    await notification.WarningAsync("Sólo se carga una cotización confirmada.");
                    break;
                case "Inventory.Pos.NotEnabled":
                    Visible = false;
                    estado.SinPos = true;
                    break;
                default:
                    await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo cargar la cotización.");
                    break;
            }
            return;
        }
        Visible = false;
        using (estado.Trabajo.Iniciar())
            await estado.CargarVentaAsync(cargada.DraftPublicId);
        var numero = cargada.QuoteNumber ?? "";
        if (cargada.Repriced)
            await notification.WarningAsync($"La cotización {numero} venció: sus {cargada.LinesAdded} línea(s) quedaron con los precios de hoy. Revíselos antes de cobrar.");
        else
            await notification.SuccessAsync($"Se cargó la cotización {numero} con sus precios ({cargada.LinesAdded} línea(s)). La venta sigue: lea, cambie o cobre.");
        if (cargada.CustomerChanged && estado.Venta?.Customer is { } cliente)
            await notification.InfoAsync($"La venta quedó a nombre de {cliente.Name}, el cliente de la cotización.");
        foreach (var aviso in cargada.Warnings.Skip(cargada.Repriced ? 1 : 0)) await notification.WarningAsync(aviso);
        await estado.Equipo.EnfocarLecturaAsync();
    }

    public string? PorQueNoVentas() => !estado.Lista ? null
        : !estado.PuedeVerCotizaciones ? "Su rol no consulta las ventas: pida el permiso de ver ventas para buscar otras ventas." : null;

    /// <summary>2026-12-01: la ventana «Ventas para reimprimir» arranca de cero cada vez (filtros por defecto).</summary>
    public Task AbrirVentasParaReimprimirAsync()
    {
        AperturaDeVentas++;
        return AbrirAsync(DialogoDelPuntoDeVenta.Ventas);
    }
}
