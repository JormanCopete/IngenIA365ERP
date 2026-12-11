using IngenIA365ERP.Shared.Models.Compras;

namespace IngenIA365ERP.Shared.Services.Compras;

/// <summary>Una unidad que la línea puede usar: la base o una alterna de compra, con su código DIAN (el del XML del proveedor). (nuevo)</summary>
public sealed record UnidadDeLineaDeCompra(Guid PublicId, string Code, string? Dian);

/// <summary>
/// 2026-12-10 (pedido del dueño): una línea de compra mientras se digita, la misma en la recepción, la factura del proveedor y la compra
/// directa (antes cada pantalla tenía la suya y se fueron separando: la compra directa leía «15.680» como quince mil seiscientos ochenta y
/// las otras dos como quince con sesenta y ocho). La pinta <c>Components/Compras/LineasDeCompra</c>; lo que no depende de la pantalla vive
/// en <see cref="ReglasDeLineasDeCompra"/>, que se prueba sin navegador. (nuevo)
/// </summary>
public sealed class LineaDeCompraEnPantalla
{
    /// <summary><c>ProductKind.Service</c>: en la compra directa va sólo a la factura; en la factura entra sin recepción.</summary>
    public const int ClaseServicio = 2;

    /// <summary>La línea guardada del borrador (nula si es nueva).</summary>
    public Guid? LinePublicId { get; set; }

    public Guid? ProductPublicId { get; set; }
    public string Producto { get; set; } = "";

    /// <summary><c>ProductKind</c>: 1 inventariable, 2 servicio, …</summary>
    public int Kind { get; set; } = 1;

    public Guid? UnitPublicId { get; set; }
    public string Unidad { get; set; } = "";

    /// <summary>Las unidades que admite; con más de una y sin línea de origen, la línea deja elegirla.</summary>
    public List<UnidadDeLineaDeCompra> Unidades { get; set; } = [];

    public decimal Cantidad { get; set; } = 1m;
    public decimal Precio { get; set; }
    public decimal Descuento { get; set; }

    /// <summary>
    /// 2026-12-11 (decisión del dueño): el precio viene de un documento —el XML del proveedor, la orden, la factura del proveedor o lo ya
    /// guardado—. La recepción no muestra precios: lo que el almacén lee a mano va sin precio y el servidor pone el costo provisional.
    /// </summary>
    public bool PrecioConocido { get; set; }

    // ------------------------------------------------------------------------------------------------ origen --

    /// <summary>La línea de la orden que recibe (recepción).</summary>
    public Guid? OrderLinePublicId { get; set; }

    /// <summary>La línea de la recepción que factura (factura del proveedor).</summary>
    public Guid? ReceiptLinePublicId { get; set; }

    /// <summary>El número del documento de origen que se muestra (la orden o la recepción).</summary>
    public string? Origen { get; set; }

    /// <summary>
    /// 2026-11-13: la fracción de descuento de la línea de la orden y si el descuento de esta línea es el que el servidor deriva de ella (en
    /// proporción a lo que se recibe). Mientras lo sea no se manda: el servidor lo vuelve a derivar si cambia la cantidad o el precio. Lo que
    /// la persona escribe en «Descuento» —también un cero— se manda y gana.
    /// </summary>
    public decimal TasaDeLaOrden { get; set; }
    public bool DescuentoDeLaOrden { get; set; }

    // ------------------------------------------------------------------------------------------- seguimiento --

    public string? Lote { get; set; }
    public DateOnly? Vencimiento { get; set; }
    public string? Serie { get; set; }
    public bool ControlaLote { get; set; }
    public bool ControlaVencimiento { get; set; }
    public bool ControlaSerie { get; set; }

    // ------------------------------------------------------------------------------------ el XML del proveedor --

    public bool DelXml { get; set; }
    public string? CodigoProveedor { get; set; }
    public string DescripcionXml { get; set; } = "";
    public string? UnidadXml { get; set; }

    /// <summary>Cómo se reconoció: Equivalencia, CodigoDeBarras, Referencia, CodigoInterno (estos dos se confirman) o AMano.</summary>
    public string? Emparejado { get; set; }

    public bool Recordar { get; set; }

    /// <summary>El producto no tiene la unidad en que factura el proveedor (pide la nota aclaratoria).</summary>
    public bool SinUnidad { get; set; }

    // --------------------------------------------------------------------------------------------- derivados --

    public bool EsServicio => Kind == ClaseServicio;
    public bool TieneOrigen => OrderLinePublicId is not null || ReceiptLinePublicId is not null;
    public bool ConSeguimiento => ControlaLote || ControlaSerie || Lote is not null || Serie is not null;

    /// <summary>Cantidad × precio − descuento: lo que la línea suma antes de impuestos.</summary>
    public decimal Subtotal => Cantidad * Precio - Descuento;

    /// <summary>Una línea que viene de una orden o una recepción conserva su unidad.</summary>
    public bool PuedeCambiarUnidad => !TieneOrigen && Unidades.Count > 1;

    /// <summary>
    /// La línea del XML con su producto que no se reconoció por una equivalencia se puede recordar para el proveedor: por su código y, si el
    /// proveedor no manda código, por su descripción (2026-12-11, decisión del dueño).
    /// </summary>
    public bool PuedeRecordar => DelXml && ProductPublicId is not null && Emparejado != ReglasDeLineasDeCompra.PorEquivalencia
                                 && (!string.IsNullOrWhiteSpace(CodigoProveedor) || !string.IsNullOrWhiteSpace(DescripcionXml));
}

/// <summary>Lo que hacen las líneas de compra sin importar la pantalla. (nuevo)</summary>
public static class ReglasDeLineasDeCompra
{
    public const string PorEquivalencia = "Equivalencia";
    public const string AMano = "AMano";

    /// <summary>
    /// 2026-11-23 (decisión del dueño): el mismo producto y unidad leído otra vez suma su cantidad, salvo que controle lote o serie, que la
    /// línea venga de una orden o una recepción o que sea una línea del XML. −1 = va en una línea nueva.
    /// </summary>
    public static int IndiceParaSumar(IReadOnlyList<LineaDeCompraEnPantalla> lineas, Guid producto, Guid unidad, bool controlaLoteOSerie) =>
        controlaLoteOSerie
            ? -1
            : lineas.ToList().FindIndex(l => l.ProductPublicId == producto && l.UnitPublicId == unidad && !l.TieneOrigen && !l.DelXml
                                             && !l.ControlaLote && !l.ControlaSerie);

    public static void CambiarCantidad(LineaDeCompraEnPantalla l, decimal cantidad)
    {
        l.Cantidad = cantidad;
        Reestimar(l);
    }

    public static void CambiarPrecio(LineaDeCompraEnPantalla l, decimal precio)
    {
        l.Precio = precio;
        Reestimar(l);
    }

    /// <summary>Lo que la persona escribe en «Descuento» gana sobre el de la orden, también un cero.</summary>
    public static void CambiarDescuento(LineaDeCompraEnPantalla l, decimal descuento)
    {
        l.Descuento = descuento;
        l.DescuentoDeLaOrden = false;
    }

    /// <summary>Con el descuento de la orden, el que se ve sigue a la cantidad y al precio (el que vale lo devuelve el servidor).</summary>
    public static void Reestimar(LineaDeCompraEnPantalla l)
    {
        if (l.DescuentoDeLaOrden) l.Descuento = DescuentosDeCompra.EstimadoConLaOrden(l.Cantidad, l.Precio, l.TasaDeLaOrden);
    }

    /// <summary>
    /// 2026-11-13: el descuento que se manda. En una línea de orden, nada mientras sea el de la orden (lo deriva el servidor) y, si la persona
    /// lo cambió, su valor —también un cero, que quita el de la orden—. En las demás, el valor si lo hay.
    /// </summary>
    public static decimal? DescuentoAEnviar(LineaDeCompraEnPantalla l) =>
        l.OrderLinePublicId is not null ? (l.DescuentoDeLaOrden ? null : l.Descuento) : l.Descuento > 0m ? l.Descuento : null;

    /// <summary>
    /// 2026-12-11: el precio que manda la recepción: el del documento de donde vino la línea (el XML, la orden, la factura del proveedor o lo
    /// guardado); lo leído a mano va sin precio y el servidor pone el costo provisional (la factura lo corrige).
    /// </summary>
    public static decimal? PrecioDeRecepcion(LineaDeCompraEnPantalla l) => l.PrecioConocido || l.OrderLinePublicId is not null ? l.Precio : null;

    /// <summary>2026-12-11: lo que se manda de una línea del XML: el producto, el código y la descripción para recordarla, y la unidad.</summary>
    public static LineaXmlDeCompraRequest LineaDelXml(LineaDeCompraEnPantalla l) => new(l.ProductPublicId!.Value, l.UnitPublicId!.Value,
        string.IsNullOrWhiteSpace(l.CodigoProveedor) ? null : l.CodigoProveedor.Trim(), l.UnidadXml, l.Recordar && l.PuedeRecordar, l.SinUnidad,
        string.IsNullOrWhiteSpace(l.DescripcionXml) ? null : l.DescripcionXml.Trim());

    /// <summary>
    /// 2026-12-11: al volver a leer el borrador guardado, sus líneas —en el mismo orden— conservan lo que la pantalla sabía del XML y del
    /// origen que el servidor no guarda (el XML se lee y se descarta): así «Recordar» y la unidad del proveedor llegan a la confirmación.
    /// </summary>
    public static void ConservarDelXml(IReadOnlyList<LineaDeCompraEnPantalla> anteriores, IReadOnlyList<LineaDeCompraEnPantalla> nuevas)
    {
        for (var i = 0; i < nuevas.Count && i < anteriores.Count; i++)
        {
            var (a, n) = (anteriores[i], nuevas[i]);
            if (a.ProductPublicId != n.ProductPublicId) continue;
            n.Origen ??= a.Origen;
            if (!a.DelXml) continue;
            n.DelXml = true;
            n.CodigoProveedor = a.CodigoProveedor;
            n.DescripcionXml = a.DescripcionXml;
            n.UnidadXml = a.UnidadXml;
            n.Emparejado = a.Emparejado;
            n.Recordar = a.Recordar;
            n.SinUnidad = a.SinUnidad;
        }
    }

    public static decimal Subtotal(IEnumerable<LineaDeCompraEnPantalla> lineas) => lineas.Sum(l => l.Subtotal);

    public static decimal CantidadTotal(IEnumerable<LineaDeCompraEnPantalla> lineas) => lineas.Sum(l => l.Cantidad);

    /// <summary>Lo reconocido por la referencia o el código interno se confirma (en ámbar).</summary>
    public static bool EsPorConfirmar(string? forma) => forma is "Referencia" or "CodigoInterno";

    public static string TextoDeEmparejado(string? forma) => forma switch
    {
        PorEquivalencia => "Reconocido por la equivalencia de este proveedor",
        "CodigoDeBarras" => "Reconocido por el código de barras",
        "Referencia" => "Reconocido por la referencia del producto: confírmelo",
        "CodigoInterno" => "Reconocido por el código interno del producto: confírmelo",
        AMano => "Elegido a mano",
        _ => "No se reconoció: elija el producto",
    };

    /// <summary>
    /// Los renglones de impuestos de un cálculo hecho con parte de las líneas, numerados como en la pantalla: <paramref name="posiciones"/>[i]
    /// es el índice en pantalla de la línea enviada en la posición i (el servidor numera lo enviado 1, 2, …).
    /// </summary>
    public static IReadOnlyList<Inventario.RenglonDeImpuestoDto> Renumerar(IReadOnlyList<Inventario.RenglonDeImpuestoDto> renglones, IReadOnlyList<int> posiciones) =>
        renglones.Select(r => r.LineNumber is int n && n >= 1 && n <= posiciones.Count ? r with { LineNumber = posiciones[n - 1] + 1 } : r).ToList();

    /// <summary>Cómo la compra directa deja la nota aclaratoria en las notas del documento; la factura del proveedor la guarda igual.</summary>
    public const string MarcaDeNota = "Nota aclaratoria: ";

    /// <summary>Las notas del documento con la nota aclaratoria al final (<c>notas · Nota aclaratoria: …</c>), como la compra directa.</summary>
    public static string? UnirNotas(string? notas, string? nota)
    {
        var n = string.IsNullOrWhiteSpace(notas) ? null : notas.Trim();
        var a = string.IsNullOrWhiteSpace(nota) ? null : nota.Trim();
        return (n, a) switch
        {
            (null, null) => null,
            (_, null) => n,
            (null, _) => MarcaDeNota + a,
            _ => $"{n} · {MarcaDeNota}{a}",
        };
    }

    /// <summary>Lo contrario de <see cref="UnirNotas"/>: las notas y la nota aclaratoria de lo guardado.</summary>
    public static (string? Notas, string? Nota) SepararNotas(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return (null, null);
        var i = texto.IndexOf(MarcaDeNota, StringComparison.Ordinal);
        if (i < 0) return (texto.Trim(), null);
        var nota = texto[(i + MarcaDeNota.Length)..].Trim();
        var notas = texto[..i].Trim().TrimEnd('·').Trim();
        return (notas.Length == 0 ? null : notas, nota.Length == 0 ? null : nota);
    }
}
