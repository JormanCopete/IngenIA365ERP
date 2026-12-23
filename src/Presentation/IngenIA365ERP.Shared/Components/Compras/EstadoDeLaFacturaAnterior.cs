using IngenIA365ERP.Shared.Components.Kit;
using IngenIA365ERP.Shared.Components.Shared;
using IngenIA365ERP.Shared.Models.Compras;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Compras;
using IngenIA365ERP.Shared.Services.Http;
using IngenIA365ERP.Shared.Services.Inventario;
using Microsoft.AspNetCore.Components.Forms;

namespace IngenIA365ERP.Shared.Components.Compras;

/// <summary>
/// Feature 039: digitar o corregir una factura anterior del proveedor (la que se registró en el sistema anterior), a mano o desde su XML. No es una compra: el
/// servidor la guarda como referencia para devolver contra ella y acreditarla. La ventana (<c>FacturaAnterior.razor</c>) sólo dibuja. (nuevo)
/// </summary>
public sealed class EstadoDeLaFacturaAnterior(ComprasClient compras, InventarioClient inventario, INotificationService notification)
{
    /// <summary>La tarifa de IVA y de retención de una línea; nula, no lleva.</summary>
    public sealed class Tarifas
    {
        public Guid? Iva { get; set; }
        public Guid? Retencion { get; set; }
    }

    /// <summary>Código DIAN del IVA en el XML.</summary>
    private const string IvaEnElXml = "01";

    private readonly Dictionary<LineaDeCompraEnPantalla, Tarifas> _tarifas = new(ReferenceEqualityComparer.Instance);
    private ClaveDeOperacion _clave = new();
    private byte[]? _version;
    private TarifasDeFacturaAnteriorDto? _catalogo;

    public CatalogoDeLineasDeCompra Catalogo { get; } = new(inventario);
    public EstadoDeCarga Guardado { get; } = new();
    public IGrillaDeCompra? Grilla { get; set; }

    public bool Visible { get; set; }
    public Guid? PublicId { get; private set; }
    public string? Error { get; private set; }
    public PersonSearchPicker.PersonSearchItem? Proveedor { get; set; }
    public string? Prefijo { get; set; }
    public string? Numero { get; set; }
    public DateOnly? Emision { get; set; }
    public string? Cufe { get; set; }

    /// <summary>El documento cruce con que la factura quedó en la contabilidad; vacío, el número de la factura.</summary>
    public string? Cruce { get; set; }
    public string? Notas { get; set; }
    public bool IvaAlCosto { get; set; }

    /// <summary>El mismo descuento para todas las líneas; nulo, el que se escriba en cada una.</summary>
    public decimal? PorcentajeDeDescuento { get; private set; }

    /// <summary>La tarifa con que nace una línea nueva.</summary>
    public Guid? IvaPorDefecto { get; private set; }
    public Guid? RetencionPorDefecto { get; private set; }

    public List<LineaDeCompraEnPantalla> Lineas { get; private set; } = [];
    public List<OpcionDeLista<Guid?>> OpcionesDeIva { get; private set; } = [];
    public List<OpcionDeLista<Guid?>> OpcionesDeRetencion { get; private set; } = [];

    /// <summary>La línea del XML que espera que le elijan el producto.</summary>
    public LineaDeCompraEnPantalla? Asignando { get; set; }
    public IReadOnlyList<string> AvisosDelXml { get; private set; } = [];

    public string Titulo => PublicId is null ? "Factura anterior del proveedor" : $"Corregir la factura anterior {Prefijo}{Numero}";

    public bool PuedeGuardar => Proveedor is not null && !string.IsNullOrWhiteSpace(Numero) && Emision is not null && Lineas.Count > 0
                                && Lineas.All(l => l.ProductPublicId is not null && l.UnitPublicId is not null && l.Cantidad > 0m) && !Guardado.Activa;

    public Tarifas De(LineaDeCompraEnPantalla linea)
    {
        if (_tarifas.TryGetValue(linea, out var t)) return t;
        return _tarifas[linea] = new Tarifas { Iva = IvaPorDefecto, Retencion = RetencionPorDefecto };
    }

    // Lo que se ve mientras se digita, para comparar con el papel; lo que vale es lo que calcula el servidor al guardar.
    public decimal Base(LineaDeCompraEnPantalla l) => Redondear(l.Cantidad * l.Precio) - l.Descuento;
    public decimal Iva(LineaDeCompraEnPantalla l) => Redondear(Base(l) * Tasa(_catalogo?.VatRates, De(l).Iva));
    public decimal Retencion(LineaDeCompraEnPantalla l) => Redondear(Base(l) * Tasa(_catalogo?.WithholdingRates, De(l).Retencion));
    public decimal TotalBase => Lineas.Sum(Base);
    public decimal TotalIva => Lineas.Sum(Iva);
    public decimal TotalRetencion => Lineas.Sum(Retencion);
    public decimal NetoPorPagar => TotalBase + TotalIva - TotalRetencion;

    private static decimal Redondear(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);
    private static decimal Tasa(IReadOnlyList<TarifaDeFacturaAnteriorDto>? tarifas, Guid? id) => id is null ? 0m : tarifas?.FirstOrDefault(t => t.PublicId == id)?.Rate ?? 0m;

    public async Task AbrirNuevaAsync(PersonSearchPicker.PersonSearchItem? proveedor)
    {
        Limpiar();
        Proveedor = proveedor;
        Visible = true;
        using var carga = Guardado.Iniciar();
        await CargarTarifasAsync();
        IvaAlCosto = _catalogo?.VatAddedToCostByDefault ?? false;
    }

    public async Task AbrirAsync(Guid id)
    {
        Limpiar();
        Visible = true;
        using var carga = Guardado.Iniciar();
        var r = await compras.ObtenerFacturaAnteriorAsync(id);
        if (!r.IsSuccess || r.Value is not { } f) { Error = r.ErrorMessage ?? "No se pudo leer la factura anterior."; return; }
        PublicId = f.PublicId;
        _version = f.RowVersion;
        Proveedor = SelectorDeProveedor.Desde(f.Supplier);
        (Prefijo, Numero, Emision, Cufe, Notas) = (f.Prefix, f.Number, f.IssueDate, f.Cufe, f.Notes);
        Cruce = f.CrossDocumentNumber == f.DisplayNumber ? null : f.CrossDocumentNumber;
        IvaAlCosto = f.Lines.Any(l => l.VatAddedToCost);
        await CargarTarifasAsync();
        foreach (var l in f.Lines.OrderBy(l => l.LineNumber))
        {
            var linea = new LineaDeCompraEnPantalla
            {
                LinePublicId = l.PublicId, ProductPublicId = l.Product.PublicId, Producto = $"{l.Product.Code} · {l.Product.Name}", UnitPublicId = l.Unit.PublicId,
                Unidad = l.Unit.Code, Cantidad = l.Quantity, Precio = l.UnitPrice, Descuento = l.DiscountAmount, PrecioConocido = true,
            };
            Lineas.Add(linea);
            _tarifas[linea] = new Tarifas { Iva = l.VatTaxRatePublicId, Retencion = l.WithholdingTaxRatePublicId };
        }
        await Catalogo.CompletarAsync(Lineas);
        if (Lineas.Count > 0) (IvaPorDefecto, RetencionPorDefecto) = (De(Lineas[0]).Iva, De(Lineas[0]).Retencion);
    }

    private void Limpiar()
    {
        (PublicId, _version, Error, Asignando, AvisosDelXml) = (null, null, null, null, []);
        (Proveedor, Prefijo, Numero, Emision, Cufe, Cruce, Notas) = (null, null, null, null, null, null, null);
        (IvaAlCosto, PorcentajeDeDescuento, IvaPorDefecto, RetencionPorDefecto) = (false, null, null, null);
        Lineas = [];
        _tarifas.Clear();
        _clave = new();
    }

    /// <summary>Las tarifas del catálogo tributario que regían a la fecha de la factura.</summary>
    private async Task CargarTarifasAsync()
    {
        var r = await compras.TarifasDeFacturaAnteriorAsync(Emision);
        if (!r.IsSuccess || r.Value is null) { Error = r.ErrorMessage ?? "No se pudieron leer las tarifas de IVA y de retención."; return; }
        // Al cambiar la fecha puede cambiar la vigencia: lo elegido se conserva por su código.
        var anterior = _catalogo;
        _catalogo = r.Value;
        OpcionesDeIva = Opciones(r.Value.VatRates, "Sin IVA");
        OpcionesDeRetencion = Opciones(r.Value.WithholdingRates, "Sin retención");
        if (anterior is null) return;
        foreach (var t in _tarifas.Values) (t.Iva, t.Retencion) = (Vigente(anterior.VatRates, r.Value.VatRates, t.Iva), Vigente(anterior.WithholdingRates, r.Value.WithholdingRates, t.Retencion));
        (IvaPorDefecto, RetencionPorDefecto) = (Vigente(anterior.VatRates, r.Value.VatRates, IvaPorDefecto), Vigente(anterior.WithholdingRates, r.Value.WithholdingRates, RetencionPorDefecto));
    }

    private static Guid? Vigente(IReadOnlyList<TarifaDeFacturaAnteriorDto> antes, IReadOnlyList<TarifaDeFacturaAnteriorDto> ahora, Guid? elegida) =>
        elegida is null || ahora.Any(t => t.PublicId == elegida)
            ? elegida
            : antes.FirstOrDefault(t => t.PublicId == elegida) is { } t ? ahora.FirstOrDefault(x => x.Code == t.Code)?.PublicId ?? elegida : elegida;

    private static List<OpcionDeLista<Guid?>> Opciones(IReadOnlyList<TarifaDeFacturaAnteriorDto> tarifas, string ninguna) =>
        [new(null, ninguna), .. tarifas.Select(t => new OpcionDeLista<Guid?>(t.PublicId, $"{t.Code} · {t.Rate * 100m:0.####} %"))];

    public async Task CambiarEmisionAsync(DateOnly? fecha)
    {
        if (fecha == Emision) return;
        Emision = fecha;
        if (fecha is not null) await CargarTarifasAsync();
    }

    /// <summary>La tarifa de las líneas nuevas; las que tenían la anterior pasan a la nueva.</summary>
    public void CambiarIvaPorDefecto(Guid? iva)
    {
        foreach (var l in Lineas) if (De(l).Iva == IvaPorDefecto) De(l).Iva = iva;
        IvaPorDefecto = iva;
    }

    public void CambiarRetencionPorDefecto(Guid? retencion)
    {
        foreach (var l in Lineas) if (De(l).Retencion == RetencionPorDefecto) De(l).Retencion = retencion;
        RetencionPorDefecto = retencion;
    }

    public void CambiarPorcentaje(decimal? porcentaje)
    {
        PorcentajeDeDescuento = porcentaje;
        AlCambiarLasLineas();
    }

    /// <summary>Con un descuento para todas, cada cambio de cantidad o precio lo recalcula en pesos.</summary>
    public void AlCambiarLasLineas()
    {
        if (PorcentajeDeDescuento is not { } p) return;
        foreach (var l in Lineas) l.Descuento = Redondear(l.Cantidad * l.Precio * p / 100m);
    }

    public async Task AgregarAsync(ProductoElegido elegido)
    {
        if (Grilla is null) return;
        if (Asignando is { } destino && Lineas.Contains(destino))
        {
            Asignando = null;
            await Grilla.AsignarAManoAsync(destino, elegido);
            return;
        }
        Asignando = null;
        await Grilla.AgregarAsync(elegido);
    }

    /// <summary>Lee la factura del XML del proveedor: el número, la fecha, el CUFE y las líneas con su IVA. Las retenciones no vienen en el XML.</summary>
    public async Task LeerXmlAsync(InputFileChangeEventArgs e)
    {
        using var carga = Guardado.Iniciar();
        if (await ArchivoDeCompra.LeerAsync(e, notification) is not { } contenido) return;
        var r = await compras.PrellenarAsync(e.File.Name, contenido, proveedor: Proveedor?.PublicId);
        if (!r.IsSuccess || r.Value is not { } x) { Error = r.ErrorMessage ?? "No se pudo leer el archivo."; return; }
        Error = null;
        (Prefijo, Numero, Cufe, Emision) = (x.Prefix, x.Number, x.Cufe, x.IssueDate);
        var avisos = new List<string>(x.Warnings ?? []);
        if (x.AlreadyRegistered is { } registrada) avisos.Add(registrada);
        if (Proveedor is null && x.Supplier.PersonPublicId is { } persona)
            Proveedor = new PersonSearchPicker.PersonSearchItem { PublicId = persona, IdentificationNumber = x.Supplier.DocumentNumber, FullName = x.Supplier.Name };
        else if (x.Supplier.PersonPublicId is null) avisos.Add($"El NIT {x.Supplier.DocumentNumber} del XML no está registrado: elija o cree el proveedor.");
        else if (x.Supplier.PersonPublicId != Proveedor?.PublicId) avisos.Add($"El XML es de {x.Supplier.Name}, que no es el proveedor elegido.");
        AvisosDelXml = avisos;
        await CargarTarifasAsync();
        PorcentajeDeDescuento = null;
        Lineas = [];
        _tarifas.Clear();
        foreach (var l in x.Lines)
        {
            var linea = await Catalogo.DesdeXmlAsync(l);
            linea.Recordar = false; // Las equivalencias las recuerda la compra; aquí sólo se registra la referencia.
            Lineas.Add(linea);
            var iva = l.Taxes.FirstOrDefault(t => t.Code == IvaEnElXml)?.Rate;
            _tarifas[linea] = new Tarifas { Iva = TarifaDelXml(iva), Retencion = RetencionPorDefecto };
        }
        IvaPorDefecto = Lineas.Count > 0 ? De(Lineas[0]).Iva : IvaPorDefecto;
    }

    /// <summary>El XML trae la tarifa en porcentaje («19.00»); el catálogo, en fracción.</summary>
    private Guid? TarifaDelXml(decimal? porcentaje) =>
        porcentaje is not > 0m ? null : _catalogo?.VatRates.FirstOrDefault(t => t.Rate == porcentaje / 100m || t.Rate == porcentaje)?.PublicId;

    /// <summary>Guarda la factura anterior; nula si no se pudo, con el motivo en <see cref="Error"/>.</summary>
    public async Task<FacturaAnteriorDto?> GuardarAsync()
    {
        if (!PuedeGuardar) return null;
        using var guardado = Guardado.Iniciar();
        Error = null;
        var pedido = new FacturaAnteriorRequest(Proveedor!.PublicId, Texto(Prefijo), Numero!.Trim(), Emision!.Value, Texto(Cufe), Texto(Cruce), Texto(Notas),
            [.. Lineas.Select(l => new LineaDeFacturaAnteriorRequest(l.LinePublicId, l.ProductPublicId!.Value, l.UnitPublicId!.Value, l.Cantidad, l.Precio,
                DiscountAmount: l.Descuento > 0m ? l.Descuento : null, VatTaxRatePublicId: De(l).Iva, VatAddedToCost: IvaAlCosto && De(l).Iva is not null,
                WithholdingTaxRatePublicId: De(l).Retencion))], _version);
        var r = await compras.GuardarFacturaAnteriorAsync(PublicId, pedido, _clave);
        if (!r.IsSuccess || r.Value is null) { Error = r.ErrorMessage ?? "No se pudo guardar la factura anterior."; return null; }
        Visible = false;
        await notification.SuccessAsync($"Factura anterior {r.Value.DisplayNumber} guardada.");
        return r.Value;
    }

    private static string? Texto(string? t) => string.IsNullOrWhiteSpace(t) ? null : t.Trim();
}
