using IngenIA365ERP.Shared.Components.Inventario;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Inventario;
using IngenIA365ERP.Shared.Services.Ventas;

namespace IngenIA365ERP.Shared.Components.Ventas;

/// <summary>Los productos de la factura de oficina. Pieza de <see cref="EstadoDeLaFacturaDeVenta"/> (feature 036, T445).</summary>
public sealed class LineasDeLaFactura(EstadoDeLaFacturaDeVenta estado, VentasClient ventas, InventarioClient inventario, INotificationService notification,
    System.Action redibujar)
{
    /// <summary>
    /// 2026-11-23 (decisión del dueño): en la factura desde remisiones, lo pendiente que el servidor propuso para cada línea; la cantidad se baja
    /// (factura en parte, al precio de la remisión) pero no se sube.
    /// </summary>
    private readonly Dictionary<Guid, decimal> _maximos = [];

    /// <summary>2026-11-18 (feature 020): los productos que piden la placa o el lateral del vehículo en la línea (los servicios de Transporte).</summary>
    private Dictionary<Guid, string> _conReferencia = [];

    /// <summary>2026-11-26: el rótulo del segundo dato por producto («Placa del vehículo externo»).</summary>
    private Dictionary<Guid, string> _rotulosDeComplemento = [];

    public List<LineaDelCiclo> Todas { get; private set; } = [];

    /// <summary>2026-11-23: la línea donde está el foco (Ctrl+Supr la quita); -1 sin línea.</summary>
    public int Activa { get; set; } = -1;

    public bool HayActiva => Activa >= 0 && Activa < Todas.Count;
    public bool HayConReferencia => Todas.Any(x => PideReferencia(x.ProductPublicId));
    public bool HayConSeguimiento => Todas.Any(x => x.ControlaLote || x.ControlaSerie);

    public bool PideReferencia(Guid producto) => _conReferencia.ContainsKey(producto);

    public string RotuloDelComplemento(LineaDelCiclo l) =>
        l.FaltaComplemento ?? _rotulosDeComplemento.GetValueOrDefault(l.ProductPublicId) ?? "Complemento";

    /// <summary>La línea como quedó guardada: su total, su precio de lista y sus descuentos.</summary>
    public LineaDeVentaDto? Guardada(LineaDelCiclo l) => estado.Documento?.Lines.FirstOrDefault(x => x.LinePublicId == l.LinePublicId);

    public void TomarConReferencia(ResultadoDeInventario<IReadOnlyList<ProductoConReferenciaDto>> leidos)
    {
        _conReferencia = leidos.IsSuccess ? (leidos.Value ?? []).ToDictionary(p => p.ProductPublicId, p => p.Rotulo) : [];
        _rotulosDeComplemento = leidos.IsSuccess
            ? (leidos.Value ?? []).Where(p => p.RotuloDelComplemento is not null).ToDictionary(p => p.ProductPublicId, p => p.RotuloDelComplemento!)
            : [];
    }

    /// <summary>Las del documento guardado, con el seguimiento que ya se conocía.</summary>
    public void Tomar(DocumentoDeVentaDto d)
    {
        var antes = Todas;
        Todas = FormularioDelCiclo.Lineas(d);
        FormularioDelCiclo.ConservarSeguimiento(antes, Todas);
        // 2026-11-23: lo pendiente que el servidor propuso para cada línea de la remisión es el tope de su cantidad.
        if (estado.DesdeRemisiones)
            foreach (var x in Todas.Where(x => x.LinePublicId is not null)) _maximos.TryAdd(x.LinePublicId!.Value, x.Cantidad);
    }

    public void Limpiar()
    {
        Todas = [];
        _maximos.Clear();
        Activa = -1;
    }

    public async Task AgregarAsync(ProductoElegido elegido)
    {
        var producto = await inventario.ObtenerProductoAsync(elegido.Producto.PublicId);
        if (!producto.IsSuccess || producto.Value is null) { await notification.ErrorAsync(producto.ErrorMessage ?? "No se pudo leer el producto."); return; }
        var p = producto.Value;
        var empaque = elegido.Empaque is { } e ? p.Units.FirstOrDefault(u => u.ProductUnitPublicId == e.ProductUnitPublicId) : null;
        // 2026-11-23 (decisión del dueño): el mismo producto, unidad y precio, sin lote ni placa, suma su cantidad a la línea que ya lo tiene.
        var indice = FormularioDelCiclo.AgregarOSumar(Todas, new LineaDelCiclo
        {
            ProductPublicId = p.PublicId, Producto = $"{p.Code} · {p.Name}", UnitPublicId = empaque?.Unit.PublicId ?? p.BaseUnit.PublicId, Unidad = empaque?.Unit.Code ?? p.BaseUnit.Code,
            ControlaLote = p.TracksLot, ControlaSerie = p.TracksSerial,
            // 2026-11-12: «3*código» trae la cantidad; el precio de lista se ve desde ya (lo trae la búsqueda con el contexto de precio).
            Cantidad = elegido.Cantidad ?? 1m, PrecioDeLista = FormularioDelCiclo.PrecioDeLista(elegido),
        }, pideReferencia: PideReferencia(p.PublicId));
        Activa = indice;
        // 2026-11-23 (pedido del dueño): elegido el producto (FlujoDeLinea), el foco va a la cantidad de su línea; con «3*» se queda en el producto.
        // Una ráfaga del lector que cae en la cantidad vuelve sola al producto (data-lector).
        if (elegido.PideCantidad) estado.PorEnfocar = $"#linea-{indice}-cantidad";
        // 2026-11-18 (feature 020): un servicio de vehículo pide primero la placa o el lateral.
        if (PideReferencia(p.PublicId)) estado.PorEnfocar = $"#linea-{indice}-referencia";
        estado.Guardado.Cambio();
    }

    public void Cambiar(System.Action cambio)
    {
        cambio();
        estado.Guardado.Cambio();
    }

    /// <summary>
    /// 2026-11-23 (decisión del dueño): la cantidad de una línea. En la factura desde remisiones sólo se baja —factura en parte, al precio de la
    /// remisión—; subirla sobre lo pendiente se rechaza aquí, antes de que el servidor lo diga al confirmar.
    /// </summary>
    public void CambiarCantidad(LineaDelCiclo l, decimal? valor)
    {
        var cantidad = valor ?? 0m;
        if (estado.DesdeRemisiones && l.LinePublicId is { } id && _maximos.TryGetValue(id, out var maximo) && cantidad > maximo)
        {
            _ = notification.WarningAsync($"De esta línea quedan {maximo:0.####} por facturar: la cantidad se puede bajar, no subir.");
            redibujar();
            return;
        }
        if (cantidad <= 0m)
        {
            _ = notification.WarningAsync(estado.DesdeRemisiones
                ? "La cantidad tiene que ser mayor que cero: para no facturar la línea, facture las remisiones en otra factura."
                : "La cantidad tiene que ser mayor que cero.");
            redibujar();
            return;
        }
        Cambiar(() => l.Cantidad = cantidad);
    }

    /// <summary>Quita la línea. Si era la última, el borrador también se guarda sin líneas (antes se quedaba con las suyas en el servidor).</summary>
    public void Quitar(int indice)
    {
        if (indice < 0 || indice >= Todas.Count) return;
        Todas.RemoveAt(indice);
        estado.Guardado.Cambio();
    }

    public Task QuitarActivaAsync()
    {
        Quitar(Activa);
        Activa = -1;
        estado.PorEnfocar = "#factura-producto";
        return Task.CompletedTask;
    }

    /// <summary>
    /// A dónde lleva Enter (o Tab) desde el último campo de la línea: al campo de producto; en la factura desde remisiones, a la cantidad de la
    /// línea siguiente y, en la última, a «Confirmar».
    /// </summary>
    public string SiguienteDe(int indice) => !estado.DesdeRemisiones ? "#factura-producto"
        : indice + 1 < Todas.Count ? $"#linea-{indice + 1}-cantidad" : "#factura-confirmar";

    // --------------------------------------------------------------------------------- la placa o el lateral --

    /// <summary>Resuelve la placa o el lateral digitado; guarda la placa y muestra el vehículo, o avisa por qué no sirve.</summary>
    public async Task ResolverReferenciaAsync(LineaDelCiclo l, string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            Cambiar(() => (l.Referencia, l.EtiquetaDeReferencia, l.FaltaComplemento) = (null, null, null));
            return;
        }
        var r = await ventas.ResolverReferenciaAsync(l.ProductPublicId, texto.Trim());
        if (!r.IsSuccess || r.Value is null)
        {
            (l.Referencia, l.EtiquetaDeReferencia, l.FaltaComplemento) = (texto.Trim().ToUpperInvariant(), null, null);
            await notification.ErrorAsync(r.ErrorMessage ?? "No se encontró el vehículo.");
            estado.Guardado.Cambio();
            return;
        }
        Cambiar(() => (l.Referencia, l.EtiquetaDeReferencia, l.FaltaComplemento) = (r.Value.Valor, r.Value.Etiqueta, r.Value.FaltaComplemento));
        // 2026-11-26: el vehículo externo pide su placa: el foco va a ese campo.
        if (r.Value.FaltaComplemento is not null && Todas.IndexOf(l) is var indice and >= 0) estado.PorEnfocar = $"#linea-{indice}-complemento";
    }

    /// <summary>
    /// 2026-11-26: el segundo dato de la referencia (la placa del vehículo externo): se resuelve junto con la primera parte; vacío, vuelve a
    /// faltar.
    /// </summary>
    public async Task ResolverComplementoAsync(LineaDelCiclo l, string? texto)
    {
        var parte = ReferenciaConComplemento.Parte(l.Referencia);
        if (string.IsNullOrWhiteSpace(parte)) return;
        if (string.IsNullOrWhiteSpace(texto))
        {
            Cambiar(() => (l.Referencia, l.FaltaComplemento) = (parte, RotuloDelComplemento(l)));
            return;
        }
        var r = await ventas.ResolverReferenciaAsync(l.ProductPublicId, ReferenciaConComplemento.Unir(parte, texto.Trim()));
        if (!r.IsSuccess || r.Value is null)
        {
            await notification.ErrorAsync(r.ErrorMessage ?? "La placa no sirve.");
            return;
        }
        Cambiar(() => (l.Referencia, l.EtiquetaDeReferencia, l.FaltaComplemento) = (r.Value.Valor, r.Value.Etiqueta, r.Value.FaltaComplemento));
    }
}
