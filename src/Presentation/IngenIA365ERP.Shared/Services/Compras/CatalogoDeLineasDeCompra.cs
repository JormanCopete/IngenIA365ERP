using IngenIA365ERP.Shared.Models.Compras;
using IngenIA365ERP.Shared.Services.Inventario;

namespace IngenIA365ERP.Shared.Services.Compras;

/// <summary>
/// 2026-12-10: lo que una línea de compra necesita saber de su producto —la clase, si pide lote, vencimiento o serie, y las unidades en que
/// se compra con su código DIAN— leído una vez por producto mientras la pantalla está abierta. Lo usan las pantallas al abrir un borrador y
/// <c>LineasDeCompra</c> al agregar. (nuevo)
/// </summary>
public sealed class CatalogoDeLineasDeCompra(InventarioClient inventario)
{
    /// <summary><c>ProductUnit.Usage</c> 2: la unidad es sólo de venta y no sirve para comprar.</summary>
    private const int UsoSoloVenta = 2;

    private readonly Dictionary<Guid, ProductoDto> _productos = [];
    private Dictionary<Guid, UnidadDeMedidaDto>? _unidades;

    /// <summary>El producto (nulo si no se pudo leer; el error queda en <see cref="UltimoError"/>).</summary>
    public async Task<ProductoDto?> ProductoAsync(Guid id)
    {
        if (_productos.TryGetValue(id, out var guardado)) return guardado;
        var r = await inventario.ObtenerProductoAsync(id);
        if (!r.IsSuccess || r.Value is null)
        {
            UltimoError = r.ErrorMessage ?? "No se pudo leer el producto.";
            return null;
        }
        await CargarUnidadesAsync();
        return _productos[id] = r.Value;
    }

    public string? UltimoError { get; private set; }

    /// <summary>La base y las alternas que no son sólo de venta, sin repetir la base.</summary>
    public List<UnidadDeLineaDeCompra> UnidadesDeCompra(ProductoDto p) =>
        [new UnidadDeLineaDeCompra(p.BaseUnit.PublicId, p.BaseUnit.Code, Dian(p.BaseUnit.PublicId)),
            .. p.Units.Where(u => u.Usage != UsoSoloVenta && u.Unit.PublicId != p.BaseUnit.PublicId)
                .Select(u => new UnidadDeLineaDeCompra(u.Unit.PublicId, u.Unit.Code, Dian(u.Unit.PublicId)))];

    /// <summary>La unidad de compra por defecto del producto, o la base.</summary>
    public static Guid UnidadPorDefecto(ProductoDto p) =>
        p.Units.FirstOrDefault(u => u.IsDefaultPurchase && u.Usage != UsoSoloVenta)?.Unit.PublicId ?? p.BaseUnit.PublicId;

    /// <summary>Pone en la línea lo que sale del producto: la clase, el seguimiento y las unidades (conserva la unidad que ya tiene).</summary>
    public void Completar(LineaDeCompraEnPantalla linea, ProductoDto p)
    {
        linea.Kind = p.Kind;
        (linea.ControlaLote, linea.ControlaVencimiento, linea.ControlaSerie) = (p.TracksLot, p.TracksExpiry, p.TracksSerial);
        linea.Unidades = UnidadesDeCompra(p);
        if (linea.UnitPublicId is { } unidad && linea.Unidades.All(u => u.PublicId != unidad))
            linea.Unidades.Add(new UnidadDeLineaDeCompra(unidad, linea.Unidad, Dian(unidad)));
    }

    /// <summary>Completa las líneas que se leyeron de un borrador guardado.</summary>
    public async Task CompletarAsync(IEnumerable<LineaDeCompraEnPantalla> lineas)
    {
        foreach (var l in lineas.ToList())
            if (l.ProductPublicId is { } id && await ProductoAsync(id) is { } p) Completar(l, p);
    }

    /// <summary>Una línea del XML del proveedor, con el producto que sugirió el servidor si lo hay (sin él, la línea espera que lo elijan).</summary>
    public async Task<LineaDeCompraEnPantalla> DesdeXmlAsync(LineaDelXmlDto l)
    {
        var linea = new LineaDeCompraEnPantalla
        {
            DelXml = true,
            CodigoProveedor = string.IsNullOrWhiteSpace(l.SupplierItemCode) ? null : l.SupplierItemCode.Trim(),
            DescripcionXml = l.Description,
            UnidadXml = string.IsNullOrWhiteSpace(l.UnitCode) ? null : l.UnitCode.Trim(),
            Cantidad = l.Quantity,
            Precio = l.UnitPrice,
            Descuento = l.Discount,
            PrecioConocido = true,
            Emparejado = l.MatchedBy,
        };
        // Recordar se propone en lo que hay que confirmar (referencia o código interno); lo de la equivalencia o el código de barras ya se reconoce
        // solo. 2026-12-11: sin código del proveedor, se recuerda por la descripción.
        if (l.SuggestedProductPublicId is { } producto) await AsignarProductoAsync(linea, producto, l.SuggestedUnitPublicId, l.UnitMatched);
        linea.Recordar = ReglasDeLineasDeCompra.EsPorConfirmar(l.MatchedBy) && linea.PuedeRecordar;
        return linea;
    }

    /// <summary>
    /// Pone el producto en la línea con sus unidades de compra. La unidad: la que sugirió el servidor; si no, la del código DIAN del XML; si el
    /// producto no la tiene, la de compra por defecto o la base, y la línea queda «sin la unidad del proveedor» (pide la nota aclaratoria).
    /// Falso si el producto no se pudo leer (<see cref="UltimoError"/>).
    /// </summary>
    public async Task<bool> AsignarProductoAsync(LineaDeCompraEnPantalla linea, Guid productoPublicId, Guid? unidadSugerida, bool? unidadCoincide)
    {
        if (await ProductoAsync(productoPublicId) is not { } p) return false;
        linea.ProductPublicId = p.PublicId;
        linea.Producto = $"{p.Code} · {p.Name}";
        linea.UnitPublicId = null;
        Completar(linea, p);
        var porDefecto = UnidadPorDefecto(p);

        Guid unidad;
        if (unidadSugerida is { } sugerida && linea.Unidades.Any(u => u.PublicId == sugerida))
        {
            unidad = sugerida;
            linea.SinUnidad = unidadCoincide == false;
        }
        else if (linea.UnidadXml is not { } codigo)
        {
            unidad = porDefecto;
            linea.SinUnidad = false;
        }
        else
        {
            var coincide = linea.Unidades.FirstOrDefault(u => string.Equals(u.Dian, codigo, StringComparison.OrdinalIgnoreCase));
            unidad = coincide?.PublicId ?? porDefecto;
            linea.SinUnidad = coincide is null;
        }
        FijarUnidad(linea, unidad, null);
        return true;
    }

    /// <summary>Elige la unidad de la línea (la agrega a sus unidades si no estaba).</summary>
    public static void FijarUnidad(LineaDeCompraEnPantalla linea, Guid unidad, string? codigo)
    {
        if (linea.Unidades.All(u => u.PublicId != unidad)) linea.Unidades.Add(new UnidadDeLineaDeCompra(unidad, codigo ?? "", null));
        linea.UnitPublicId = unidad;
        linea.Unidad = linea.Unidades.First(u => u.PublicId == unidad).Code;
    }

    public string? Dian(Guid unidad) => _unidades is not null && _unidades.TryGetValue(unidad, out var u) ? u.DianUnitCode : null;

    private async Task CargarUnidadesAsync()
    {
        if (_unidades is not null) return;
        var r = await inventario.ListarUnidadesAsync(incluirInactivas: true);
        _unidades = r.IsSuccess ? (r.Value ?? []).ToDictionary(u => u.PublicId) : [];
    }
}
