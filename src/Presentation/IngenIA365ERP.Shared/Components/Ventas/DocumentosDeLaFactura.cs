using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Http;
using IngenIA365ERP.Shared.Services.Inventario;
using IngenIA365ERP.Shared.Services.Ventas;
using Microsoft.AspNetCore.Components;

namespace IngenIA365ERP.Shared.Components.Ventas;

/// <summary>
/// «Traer documento» (F8) de la factura de oficina: las remisiones por facturar del cliente o una cotización confirmada (2026-11-23, pedido del dueño).
/// Pieza de <see cref="EstadoDeLaFacturaDeVenta"/> (feature 036, T445).
/// </summary>
public sealed class DocumentosDeLaFactura(EstadoDeLaFacturaDeVenta estado, VentasClient ventas, INotificationService notification, NavigationManager navigation)
{
    public const string PestanaRemisiones = "remisiones", PestanaCotizaciones = "cotizaciones";

    private ClaveDeOperacion _claveCotizacion = new();

    public bool Visible { get; set; }
    public string Pestana { get; set; } = PestanaRemisiones;

    /// <summary>Cada apertura del diálogo es un buscador nuevo (@key): sin número, busca las del cliente.</summary>
    public int Apertura { get; private set; }

    /// <summary>
    /// 2026-11-23: «Traer documento» (F8): las remisiones por facturar (del cliente, si lo hay) o, en la otra pestaña, las cotizaciones confirmadas.
    /// Desde remisiones sólo se traen más remisiones.
    /// </summary>
    public Task AbrirAsync(string? pestana = null)
    {
        if (estado.Confirmada is not null) return Task.CompletedTask;
        Apertura++;
        Pestana = estado.DesdeRemisiones ? PestanaRemisiones : pestana ?? Pestana;
        Visible = true;
        if (Pestana == PestanaCotizaciones) estado.PorEnfocar = "#factura-cotizacion-numero";
        return Task.CompletedTask;
    }

    /// <summary>
    /// 2026-11-23 (pedido del dueño): factura las remisiones elegidas en una factura desde remisiones nueva —la que estaba queda guardada como
    /// borrador—: guarda de una vez para que el servidor proponga lo pendiente de cada línea, que después se baja si se factura en parte.
    /// </summary>
    public async Task TraerRemisionesAsync(IReadOnlyList<ResumenDeVentaDto> remisiones)
    {
        if (remisiones.Count == 0) return;
        var tipo = estado.Tipos.FirstOrDefault(t => t.Class == TextosDeVentas.ClaseFacturaDesdeRemisiones);
        if (tipo is null) { await notification.WarningAsync("No hay un tipo de documento activo para facturar remisiones: créelo en Inventario › Tipos de documento."); return; }
        estado.Guardado.Detener();
        if (estado.Documento is not null && estado.Guardado.HayCambiosSinGuardar && !await estado.Guardado.GuardarAsync(avisar: false)) return;
        Visible = false;
        estado.EmpezarDesdeRemisiones(remisiones, tipo.PublicId);
        navigation.NavigateTo($"/ventas/facturas/nueva?remisiones={string.Join(",", remisiones.Select(r => r.DocumentPublicId))}", replace: true);
        await estado.Guardado.GuardarAsync();
        estado.PorEnfocar = "#linea-0-cantidad";
    }

    public Task CargarCotizacionAsync(ResumenDeVentaDto cotizacion) => CargarCotizacionAsync(cotizacion.DocumentPublicId);

    /// <summary>
    /// Carga la cotización en esta factura: guarda antes lo pendiente (el servidor agrega las líneas al borrador guardado), la carga por el
    /// servidor —vigente, con sus precios y descuentos; vencida, con los de hoy, y lo avisa— y relee la factura, que sigue siendo un
    /// borrador normal.
    /// </summary>
    public async Task CargarCotizacionAsync(Guid cotizacion)
    {
        if (estado.Tipo is null) { await notification.WarningAsync("Elija el tipo de la factura."); return; }
        estado.Guardado.Detener();
        if (estado.Documento is not null && estado.Guardado.HayCambiosSinGuardar && !await estado.Guardado.GuardarAsync()) return;
        ResultadoDeInventario<CotizacionCargadaDto> r;
        using (estado.Guardado.Trabajando.Iniciar())
            r = await ventas.CargarCotizacionEnFacturaAsync(cotizacion, estado.Documento?.DocumentPublicId, estado.Tipo, estado.Bodega, _claveCotizacion);
        _claveCotizacion = new ClaveDeOperacion();
        if (!r.IsSuccess || r.Value is not { } cargada)
        {
            await notification.ErrorAsync(r.ErrorCode switch
            {
                "Inventory.Quote.CustomerMismatch" => r.ErrorMessage ?? "La factura es de otro cliente.",
                "Inventory.Quote.NotConfirmed" => "Sólo se carga una cotización confirmada.",
                _ => r.ErrorMessage ?? "No se pudo cargar la cotización.",
            });
            return;
        }
        Visible = false;
        var nueva = estado.Documento is null;
        await estado.CargarAsync(cargada.DraftPublicId);
        estado.Guardado.DarPorGuardado();
        if (nueva) navigation.NavigateTo($"/ventas/facturas/nueva?documento={cargada.DraftPublicId}", replace: true);
        var numero = cargada.QuoteNumber ?? "";
        if (cargada.Repriced) await notification.WarningAsync($"La cotización {numero} venció: sus {cargada.LinesAdded} línea(s) quedaron con los precios de hoy. Revíselos antes de cobrar.");
        else await notification.SuccessAsync($"Se cargó la cotización {numero} con sus precios ({cargada.LinesAdded} línea(s)). Puede cambiar lo que necesite.");
        foreach (var aviso in cargada.Warnings.Skip(cargada.Repriced ? 1 : 0)) await notification.WarningAsync(aviso);
        estado.PorEnfocar = "#factura-producto";
    }
}
