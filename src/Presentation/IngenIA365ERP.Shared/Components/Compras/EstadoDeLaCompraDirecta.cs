using IngenIA365ERP.Shared.Components.Comunes;
using IngenIA365ERP.Shared.Components.Inventario;
using IngenIA365ERP.Shared.Components.Shared;
using IngenIA365ERP.Shared.Models.Compras;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Compras;
using IngenIA365ERP.Shared.Services.Http;
using IngenIA365ERP.Shared.Services.Inventario;
using Microsoft.AspNetCore.Components.Forms;

namespace IngenIA365ERP.Shared.Components.Compras;

/// <summary>
/// La lógica de la compra directa: los tres pasos, el XML del proveedor, el cálculo en vivo y la confirmación en una sola operación. La pantalla
/// (<c>Pages/Compras/CompraDirecta.razor</c>) sólo dibuja y atiende las teclas (feature 036, etapa 4: «partir sin cambiar nada»).
/// </summary>
/// <param name="invocar">El <c>InvokeAsync</c> de la pantalla: el cálculo en vivo vuelve por él.</param>
/// <param name="redibujar">Vuelve a pintar la pantalla cuando el cálculo en vivo cambia.</param>
public sealed class EstadoDeLaCompraDirecta(
    ComprasClient compras,
    InventarioClient inventario,
    INotificationService notification,
    BusquedaDeProductosDeLaCooperativa busqueda,
    Func<Func<Task>, Task> invocar,
    Action redibujar) : IDisposable
{
    private const string RequiereNotaAclaratoria = "Inventory.Purchase.XmlClarificationRequired";
    private const string ProveedorNoResponsableDeIva = "Inventory.Purchase.SupplierNotVatResponsible";

    private ClaveDeOperacion _clave = new();
    private string? _sinIvaAlConfirmar;
    private int _cambios;

    public EstadoDeCarga Carga { get; } = new();
    public EstadoDeCarga Guardado { get; } = new();
    public EstadoDeCarga Leyendo { get; } = new();
    public CatalogoDeLineasDeCompra Catalogo { get; } = new(inventario);
    public CalculoEnVivoDeCompra Calculo { get; } = new(compras, invocar, redibujar);
    public List<TipoDeDocumentoDto> Tipos { get; private set; } = [];
    public List<BodegaDto> Bodegas { get; private set; } = [];
    public List<LineaDeCompraEnPantalla> Lineas { get; private set; } = [];
    public ModoDeBusquedaDeProductos ModoDeBusqueda { get; private set; } = ModoDeBusquedaDeProductos.VentanaF2;

    public int Paso { get; set; } = 1;
    public PersonSearchPicker.PersonSearchItem? Proveedor { get; set; }
    public Guid? Bodega { get; set; }
    public Guid? TipoDeRecepcion { get; set; }
    public Guid? TipoDeFactura { get; set; }
    public DateOnly? Fecha { get; set; }
    public DateOnly? Emision { get; set; }
    public DateOnly? Vence { get; set; }
    public string? Prefijo { get; set; }
    public string? Numero { get; set; }
    public string? Cufe { get; set; }
    public string? Remision { get; set; }
    public string FormaDePago { get; set; } = "Cash";
    public bool Electronica { get; set; }
    public bool AceptaSinIva { get; set; }
    public ResultadoDeCompraDirectaDto? Resultado { get; private set; }

    // 2026-11-14: la compra desde el XML.
    public PrellenadoDeFacturaDto? Xml { get; private set; }
    public string? NitDesconocido { get; private set; }
    public string? Nota { get; set; }
    public List<string>? MotivosDelXml { get; private set; }

    /// <summary>La línea del XML que espera su producto («Elegir producto»).</summary>
    public LineaDeCompraEnPantalla? Asignando { get; set; }

    /// <summary>A dónde va el cursor en el próximo dibujo; la pantalla lo lleva y lo borra.</summary>
    public string? PorEnfocar { get; set; }

    // Las piezas de la pantalla que la lógica usa; las pone la pantalla al dibujarlas.
    public IGrillaDeCompra? Grilla { get; set; }
    public SelectorDeProducto? Selector { get; set; }
    public ResultadoDeValidacionPrevia? Validacion { get; set; }

    /// <summary>2026-12-10: el proveedor no responsable de IVA, por el cálculo en vivo o por la respuesta de confirmar.</summary>
    public string? AvisoSinIva => Calculo.Ultimo?.Warnings.FirstOrDefault(a => a.Code == ProveedorNoResponsableDeIva)?.Message ?? _sinIvaAlConfirmar;

    public static decimal IvaDelXml(PrellenadoDeFacturaDto x) => x.Lines.Sum(l => l.Taxes.Sum(t => t.Amount));

    public bool PuedeAbrir => Proveedor is not null && Bodega is not null && TipoDeRecepcion is not null && TipoDeFactura is not null
                               && !string.IsNullOrWhiteSpace(Numero) && Emision is not null && (FormaDePago == "Cash" || Vence is not null)
                               && Xml?.AlreadyRegistered is null;

    /// <summary>Lo que pide la nota aclaratoria antes de confirmar: un descuento o cargo de la cabecera, una unidad que el producto no tiene o lo que respondió el servidor.</summary>
    public bool RequiereNota => Xml is { } x && (x.Totals.HeaderDiscount > 0m || x.Totals.HeaderCharges > 0m || Lineas.Any(l => l.SinUnidad) || MotivosDelXml is not null);

    public async Task IniciarAsync()
    {
        using var carga = Carga.Iniciar();
        ModoDeBusqueda = await busqueda.ModoAsync();
        var tipos = await inventario.ListarTiposAsync(grupo: 1);
        Tipos = tipos.IsSuccess ? [.. (tipos.Value ?? []).Where(t => t.IsActive)] : [];
        var bodegas = await inventario.ListarBodegasAsync();
        Bodegas = bodegas.IsSuccess ? [.. (bodegas.Value ?? []).Where(b => !b.IsTransit && b.IsActive)] : [];
        NuevaCompra();
    }

    public void NuevaCompra()
    {
        _clave = new ClaveDeOperacion();
        Paso = 1;
        Resultado = null;
        _sinIvaAlConfirmar = null;
        AceptaSinIva = false;
        Lineas = [];
        Calculo.Limpiar();
        Numero = Prefijo = Cufe = Remision = null;
        Fecha = Emision = DateOnly.FromDateTime(DateTime.Today);
        Vence = null;
        FormaDePago = "Cash";
        Electronica = false;
        Xml = null;
        NitDesconocido = Nota = null;
        MotivosDelXml = null;
        Asignando = null;
        Bodega ??= Bodegas.FirstOrDefault(b => b.IsDefault)?.PublicId ?? Bodegas.FirstOrDefault()?.PublicId;
        TipoDeRecepcion ??= Tipos.FirstOrDefault(t => t.Class == ClasesDeCompra.Recepcion)?.PublicId;
        TipoDeFactura ??= Tipos.FirstOrDefault(t => t.Class == ClasesDeCompra.Factura)?.PublicId;
    }

    // ------------------------------------------------------------------------------------------------ el XML (2026-11-14) --

    /// <summary>
    /// Lee el XML (el servidor lo lee y lo descarta) y llena el proveedor, la factura y las líneas. Con el proveedor ya elegido, el servidor usa sus
    /// equivalencias; si el NIT del XML no está registrado, lo avisa para crearlo.
    /// </summary>
    public async Task LeerXmlAsync(InputFileChangeEventArgs e)
    {
        using var carga = Leyendo.Iniciar();
        using var memoria = new MemoryStream();
        try
        {
            await e.File.OpenReadStream(maxAllowedSize: 10 * 1024 * 1024).CopyToAsync(memoria);
        }
        catch (IOException ex)
        {
            await notification.ErrorAsync($"No se pudo leer el archivo: {ex.Message}");
            return;
        }
        var r = await compras.PrellenarAsync(e.File.Name, memoria.ToArray(), proveedor: Proveedor?.PublicId);
        if (!r.IsSuccess || r.Value is null) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo leer el archivo."); return; }

        await AplicarXmlAsync(r.Value);
    }

    /// <summary>Llena el proveedor, la factura y las líneas con lo leído del XML (aquí o en la factura del proveedor que la mandó).</summary>
    private async Task AplicarXmlAsync(PrellenadoDeFacturaDto x)
    {
        Xml = x;
        MotivosDelXml = null;
        Nota = null;
        _clave = new ClaveDeOperacion();
        Prefijo = x.Prefix; Numero = x.Number; Cufe = x.Cufe; Emision = x.IssueDate; Vence = x.DueDate;
        FormaDePago = x.PaymentForm == "Credit" ? "Credit" : "Cash";
        Electronica = x.Cufe is not null;
        if (Proveedor is null && x.Supplier.PersonPublicId is { } persona)
            Proveedor = new PersonSearchPicker.PersonSearchItem { PublicId = persona, IdentificationNumber = x.Supplier.DocumentNumber, FullName = x.Supplier.Name };
        NitDesconocido = Proveedor is null ? $"{x.Supplier.DocumentNumber} · {x.Supplier.Name}" : null;

        var lineas = new List<LineaDeCompraEnPantalla>();
        foreach (var l in x.Lines) lineas.Add(await Catalogo.DesdeXmlAsync(l));
        Lineas = lineas;
        MarcarCambio();

        var sinProducto = Lineas.Count(l => l.ProductPublicId is null);
        await notification.InfoAsync($"Factura {x.Prefix}{x.Number} leída: {x.Lines.Count} línea(s), a pagar {x.Totals.Payable:N2}"
            + (sinProducto > 0 ? $"; {sinProducto} sin producto: elíjalo en el paso de los productos." : "."));
    }

    /// <summary>
    /// 2026-12-10: cualquier cambio de las líneas. Programa la vista previa de los impuestos: la recepción con todas las líneas —los servicios
    /// también, que la recepción admite con aviso—, sin guardar nada.
    /// </summary>
    public void MarcarCambio()
    {
        _cambios++;
        Calculo.Programar(_cambios, () =>
            TipoDeRecepcion is null || Proveedor is null || Bodega is null || Lineas.Count == 0
            || Lineas.Any(l => l.ProductPublicId is null || l.UnitPublicId is null)
                ? (null, null)
                : (null, new BorradorDeCompraRequest(TipoDeRecepcion.Value, Fecha, Bodega, Proveedor.PublicId,
                    string.IsNullOrWhiteSpace(Remision) ? null : Remision, null, null, null, Lineas.Select(Linea).ToList())));
    }

    private static LineaDeCompraRequest Linea(LineaDeCompraEnPantalla l) =>
        new(null, l.ProductPublicId!.Value, l.UnitPublicId!.Value, l.Cantidad, l.Precio, DiscountAmount: l.Descuento > 0m ? l.Descuento : null);

    public void ElegirProductoPara(LineaDeCompraEnPantalla linea)
    {
        Asignando = linea;
        PorEnfocar = "#compra-producto";
    }

    public string MotivoLocal() => ReglasDelXmlDeCompra.MotivoLocal(Xml, Lineas.Count(l => l.SinUnidad));

    // ------------------------------------------------------------------------------------------------------ líneas --

    public async Task AgregarLineaAsync(ProductoElegido elegido)
    {
        if (Grilla is null) return;
        // 2026-11-14: con una línea del XML esperando su producto, lo elegido va a esa línea.
        if (Asignando is { } destino && Lineas.Contains(destino))
        {
            Asignando = null;
            await Grilla.AsignarAManoAsync(destino, elegido);
            return;
        }
        Asignando = null;
        // C3 (2026-11-12): el selector se vacía solo y conserva el foco para la lectura siguiente; sólo lo elegido de la lista en «EnElCampo»
        // lleva a la cantidad (lo resuelve la grilla con PideCantidad).
        await Grilla.AgregarAsync(elegido);
    }

    public void IrALosProductos()
    {
        Paso = 2;
        PorEnfocar = "#compra-producto";
        MarcarCambio();
    }

    public async Task ComprarAsync()
    {
        if (Lineas.Any(l => l.ProductPublicId is null || l.UnitPublicId is null))
        {
            await notification.WarningAsync("Elija el producto de las líneas del XML que no se reconocieron, o quítelas.");
            return;
        }
        var bienes = Lineas.Where(l => !l.EsServicio).ToList();
        var servicios = Lineas.Where(l => l.EsServicio).ToList();
        if (bienes.Count == 0)
        {
            await notification.WarningAsync("La compra sólo trae servicios, que no se reciben en bodega: regístrela en Compras → Facturas de proveedor.");
            return;
        }
        if (RequiereNota && string.IsNullOrWhiteSpace(Nota))
        {
            await notification.WarningAsync("Escriba la nota aclaratoria: lo que no cuadra con el XML del proveedor se confirma con ella.");
            return;
        }

        using var guardado = Guardado.Iniciar();
        var recepcion = new BorradorDeCompraRequest(TipoDeRecepcion!.Value, Fecha, Bodega, Proveedor!.PublicId,
            string.IsNullOrWhiteSpace(Remision) ? null : Remision, null, null, null, bienes.Select(Linea).ToList());
        var factura = new FacturaDeCompraDirectaRequest(TipoDeFactura!.Value, new DocumentoDelProveedorRequest(
            string.IsNullOrWhiteSpace(Prefijo) ? null : Prefijo.Trim(), Numero!.Trim(), string.IsNullOrWhiteSpace(Cufe) ? null : Cufe.Trim(),
            Emision!.Value, FormaDePago == "Credit" ? Vence : null, FormaDePago, Electronica));
        var xml = Xml is { } x
            ? new XmlDeCompraRequest(x.Totals.TaxInclusive, x.Lines.Sum(l => l.Taxes.Sum(t => t.Amount)), x.Totals.HeaderDiscount, x.Totals.HeaderCharges,
                string.IsNullOrWhiteSpace(Nota) ? null : Nota.Trim(),
                // 2026-12-11: sin código del proveedor, la equivalencia se recuerda por la descripción del XML.
                Lineas.Where(l => l.DelXml).Select(ReglasDeLineasDeCompra.LineaDelXml).ToList())
            : null;
        var r = await compras.CompraDirectaAsync(new CompraDirectaRequest(recepcion, factura, AvisoSinIva is not null && AceptaSinIva, xml,
            servicios.Count == 0 ? null : servicios.Select(Linea).ToList()), _clave);
        if (!r.IsSuccess || r.Value is null)
        {
            if (r.ErrorCode == ProveedorNoResponsableDeIva)
            {
                // No se guardó nada: se puede corregir el perfil del proveedor y volver a confirmar, o aceptar que va sin IVA.
                _sinIvaAlConfirmar = r.ErrorMessage;
                AceptaSinIva = false;
                _clave = new ClaveDeOperacion();
                return;
            }
            if (r.ErrorCode == RequiereNotaAclaratoria)
            {
                // No se guardó nada: lo que no cuadra con el XML se confirma con la nota aclaratoria.
                MotivosDelXml = ReglasDelXmlDeCompra.Motivos(r.Data) ?? [r.ErrorMessage ?? "La compra no cuadra con el XML del proveedor."];
                _clave = new ClaveDeOperacion();
                return;
            }
            if (Validacion?.MostrarRechazo(r) != true) await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo confirmar la compra.");
            return;
        }
        _sinIvaAlConfirmar = null;
        MotivosDelXml = null;
        Resultado = r.Value;
        Paso = 3;
    }

    public void Dispose() => Calculo.Dispose();
}
