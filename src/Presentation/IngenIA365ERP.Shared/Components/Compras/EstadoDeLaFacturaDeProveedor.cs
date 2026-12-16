using IngenIA365ERP.Shared.Components.Comunes;
using IngenIA365ERP.Shared.Components.Inventario;
using IngenIA365ERP.Shared.Components.Shared;
using IngenIA365ERP.Shared.Models.Compras;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Compras;
using IngenIA365ERP.Shared.Services.Http;
using IngenIA365ERP.Shared.Services.Inventario;
using IngenIA365ERP.Shared.Services.Teclado;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;

namespace IngenIA365ERP.Shared.Components.Compras;

/// <summary>
/// La lógica de la factura del proveedor: el documento, el XML, las líneas, guardar, confirmar, recibir y confirmar, descartar y anular. La
/// pantalla (<c>Pages/Compras/FacturaProveedor.razor</c>) sólo dibuja (feature 036, etapa 4: «partir sin cambiar nada»). La recepción de cada línea
/// y los eventos RADIAN van en <see cref="Recepciones"/> y <see cref="Eventos"/>.
/// </summary>
public sealed class EstadoDeLaFacturaDeProveedor : IDisposable
{
    /// <summary>Las teclas que la pantalla registra; las atiende <see cref="Comandos"/>.</summary>
    public static readonly string[] TeclasRegistradas = ["F2", "F4", "F9", "F10", "Ctrl+Delete", "Escape"];

    /// <summary><c>DocumentLinkKind.InvoiceOfReceipt</c>.</summary>
    private const int VinculoFacturaDeRecepcion = 6;

    private const string MercanciaSinRecepcion = "Inventory.Purchase.GoodsWithoutReceipt";
    private const string ProveedorNoResponsableDeIva = "Inventory.Purchase.SupplierNotVatResponsible";
    private const string RequiereNotaAclaratoria = "Inventory.Purchase.XmlClarificationRequired";

    private readonly ComprasClient compras;
    private readonly InventarioClient inventario;
    private readonly INotificationService notification;
    private readonly NavigationManager nav;
    private readonly ClaveDeOperacion _claveGuardar = new(), _claveConfirmar = new(), _claveMotivo = new(), _claveRecibir = new();
    private bool _cargado;

    // 2026-12-10: lo escrito y lo guardado se cuentan; lo calculado en vivo vale mientras sea de un cambio posterior a lo guardado.
    private int _cambiosLocales, _cambiosGuardados;
    private IReadOnlyList<AvisoDeInventarioDto> _avisosDelGuardado = [];
    private string? _sinIvaAlConfirmar;

    /// <param name="invocar">El <c>InvokeAsync</c> de la pantalla: el cálculo en vivo vuelve por él.</param>
    /// <param name="redibujar">Vuelve a pintar la pantalla cuando el cálculo en vivo cambia.</param>
    public EstadoDeLaFacturaDeProveedor(ComprasClient compras, InventarioClient inventario, INotificationService notification, NavigationManager nav,
        Func<Func<Task>, Task> invocar, Action redibujar)
    {
        (this.compras, this.inventario, this.notification, this.nav) = (compras, inventario, notification, nav);
        Catalogo = new CatalogoDeLineasDeCompra(inventario);
        Calculo = new CalculoEnVivoDeCompra(compras, invocar, redibujar);
        Recepciones = new RecepcionesDeLaFactura(this, compras, notification);
        Eventos = new EventosRadianDeLaFactura(this, compras, notification);
        Comandos = ArmarComandos();
    }

    public EstadoDeCarga Carga { get; } = new();
    public EstadoDeCarga Guardado { get; } = new();
    public EstadoDeCarga Leyendo { get; } = new();
    public CatalogoDeLineasDeCompra Catalogo { get; }
    public CalculoEnVivoDeCompra Calculo { get; }
    public TablaDeComandos Comandos { get; }

    /// <summary>La recepción de cada línea y lo pendiente de facturar.</summary>
    public RecepcionesDeLaFactura Recepciones { get; }

    /// <summary>Los eventos RADIAN de la factura confirmada.</summary>
    public EventosRadianDeLaFactura Eventos { get; }

    public DocumentoDeCompraDto? Doc { get; private set; }
    public List<TipoDeDocumentoDto> Tipos { get; private set; } = [];
    public List<TipoDeDocumentoDto> TiposDeRecepcion { get; private set; } = [];
    public List<BodegaDto> Bodegas { get; private set; } = [];
    public List<LineaDeCompraEnPantalla> Lineas { get; private set; } = [];

    public Guid? Tipo { get; set; }
    public PersonSearchPicker.PersonSearchItem? Proveedor { get; private set; }
    public DateOnly? Fecha { get; set; }
    public DateOnly? Emision { get; set; }
    public DateOnly? Vence { get; set; }
    public string? Prefijo { get; set; }
    public string? Numero { get; set; }
    public string? Cufe { get; set; }
    public string? Municipio { get; set; }
    public string? Notas { get; set; }
    public string FormaDePago { get; set; } = "Cash";
    public bool Electronica { get; set; }
    public bool AceptaSinIva { get; set; }

    /// <summary>La pestaña a la vista: 0, la factura; 1, el cruce a tres vías.</summary>
    public int Pestana { get; set; }

    /// <summary>El último XML leído (sus totales, avisos y si la factura ya estaba registrada); sus líneas van a la grilla.</summary>
    public PrellenadoDeFacturaDto? Xml { get; private set; }
    public string? NitDesconocido { get; private set; }
    public string? Nota { get; set; }
    public List<string>? MotivosDelXml { get; private set; }

    /// <summary>La línea del XML que espera su producto («Elegir producto»).</summary>
    public LineaDeCompraEnPantalla? Asignando { get; set; }

    /// <summary>La ventana de F4.</summary>
    public bool BuscarProveedor { get; set; }

    /// <summary>2026-12-11: «Recibir y confirmar»: dónde y con qué tipo se recibe la mercancía sin recepción.</summary>
    public bool MostrarRecibir { get; set; }
    public Guid? BodegaQueRecibe { get; set; }
    public Guid? TipoDeRecepcion { get; set; }

    /// <summary>La ventana del motivo: descartar el borrador o, con <see cref="Anular"/>, anular el registro.</summary>
    public bool MostrarMotivo { get; set; }
    public bool Anular { get; private set; }
    public string? Motivo { get; set; }

    // Las piezas de la pantalla que la lógica usa; las pone la pantalla al dibujarlas.
    public LineasDeCompra? Grilla { get; set; }
    public SelectorDeProducto? Selector { get; set; }
    public ResultadoDeValidacionPrevia? Validacion { get; set; }
    public AvisoDeCambiosSinGuardar? AvisoDeSalida { get; set; }

    public bool HayCambios => _cambiosLocales != _cambiosGuardados;

    private bool HayVentanaAbierta => Selector?.VentanaAbierta == true || BuscarProveedor || Eventos.Mostrar || MostrarMotivo || MostrarRecibir;

    public string Titulo => Doc is null ? "Registrar factura de proveedor" : $"Factura de proveedor {Doc.Document.DisplayNumber ?? "(borrador)"} · {TextosDeInventario.Estado(Doc.Document.Status)}";
    public bool Editable => Doc is null || Puede("Edit");
    public bool Puede(string accion) => Doc?.Document.AllowedActions.Contains(accion) == true;
    public bool PuedeConfirmar => Puede("Confirm") || Doc is null;

    private bool EnVivo => Editable && Calculo.EsMasNuevoQue(_cambiosGuardados);
    public IReadOnlyList<RenglonDeImpuestoDto> Renglones => EnVivo ? Calculo.Ultimo!.TaxLines : Doc?.Document.TaxLines ?? [];
    public TotalesDeDocumentoDto? Totales => EnVivo ? Calculo.Ultimo!.Totals : Doc?.Document.Totals;

    private IReadOnlyList<AvisoDeInventarioDto> Avisos => EnVivo
        ? Calculo.Ultimo!.Warnings
        : [.. (Doc?.Document.Warnings ?? []).Concat(_avisosDelGuardado).DistinctBy(a => (a.Code, a.Message))];

    /// <summary>2026-12-11: la mercancía sin recepción no impide: la pantalla la explica y F10 la recibe.</summary>
    public IReadOnlyList<AvisoDeInventarioDto> AvisosQueImpiden => [.. Avisos.Where(a => a.Code is not (ProveedorNoResponsableDeIva or MercanciaSinRecepcion))];

    public string? AvisoSinIva => Avisos.FirstOrDefault(a => a.Code == ProveedorNoResponsableDeIva)?.Message ?? _sinIvaAlConfirmar;

    /// <summary>2026-12-11: la mercancía de la factura que no tiene recepción (F10 la recibe).</summary>
    public List<LineaDeCompraEnPantalla> SinRecepcion =>
        [.. Lineas.Where(l => l.ProductPublicId is not null && !l.EsServicio && l.ReceiptLinePublicId is null)];

    /// <summary>Lo que pide la nota aclaratoria antes de confirmar: un descuento o cargo de la cabecera, una unidad que el producto no tiene o lo que respondió el servidor.</summary>
    public bool RequiereNota => Xml is { } x && (x.Totals.HeaderDiscount > 0m || x.Totals.HeaderCharges > 0m || Lineas.Any(l => l.DelXml && l.SinUnidad) || MotivosDelXml is not null);

    public string MotivoLocal() => ReglasDelXmlDeCompra.MotivoLocal(Xml, Lineas.Count(l => l.DelXml && l.SinUnidad));

    private TablaDeComandos ArmarComandos() => new(
    [
        new("F2", "producto", () => Selector?.TeclaF2Async() ?? Task.CompletedTask, () => Editable && Pestana == 0 && Selector is not null && !HayVentanaAbierta),
        new("F4", "proveedor", () => { BuscarProveedor = true; return Task.CompletedTask; }, () => Editable && !HayVentanaAbierta),
        new("F9", "guardar", () => GuardarAsync(false), () => Editable && !Guardado.Activa && !HayVentanaAbierta),
        new("F10", "confirmar", ConfirmarAsync, () => PuedeConfirmar && Lineas.Count > 0 && !Guardado.Activa && !HayVentanaAbierta,
            PorQueNo: () => PuedeConfirmar && Lineas.Count == 0 ? "Lea el XML, traiga lo pendiente de una recepción o agregue un producto." : null),
        new("Ctrl+Delete", "quitar línea", () => Grilla?.QuitarActivaAsync() ?? Task.CompletedTask, () => Editable && Grilla?.LineaActiva is >= 0,
            TeclaVisible: "Ctrl+Supr", PorQueNo: () => Editable ? "Elija primero una línea." : null),
        new("Escape", "volver a la lista", () => { nav.NavigateTo("/compras/facturas-proveedor"); return Task.CompletedTask; }, () => !HayVentanaAbierta, TeclaVisible: "Esc"),
    ]);

    /// <summary>Abre la factura de la ruta, o una nueva; no hace nada si ya es la que está en pantalla.</summary>
    public async Task AbrirAsync(Guid? abrir)
    {
        if (_cargado && Doc?.Document.PublicId == abrir) return;
        using var carga = Carga.Iniciar();
        if (!_cargado)
        {
            var tipos = await inventario.ListarTiposAsync(grupo: 1);
            Tipos = tipos.IsSuccess ? [.. (tipos.Value ?? []).Where(t => t.IsActive && t.Class == ClasesDeCompra.Factura)] : [];
            TiposDeRecepcion = tipos.IsSuccess ? [.. (tipos.Value ?? []).Where(t => t.IsActive && t.Class == ClasesDeCompra.Recepcion)] : [];
            var bodegas = await inventario.ListarBodegasAsync();
            Bodegas = bodegas.IsSuccess ? [.. (bodegas.Value ?? []).Where(b => !b.IsTransit && b.IsActive)] : [];
            _cargado = true;
        }
        if (abrir is { } id) await CargarAsync(id);
        else
        {
            Doc = null;
            Tipo = Tipos.FirstOrDefault()?.PublicId;
            Fecha = Emision = DateOnly.FromDateTime(DateTime.Today);
            Calculo.Limpiar();
            _cambiosGuardados = _cambiosLocales;
        }
    }

    /// <summary>2026-12-10: cualquier cambio de la pantalla. Cuenta y programa el cálculo de los impuestos.</summary>
    public void MarcarCambio()
    {
        _cambiosLocales++;
        Calculo.Programar(_cambiosLocales, () =>
            Tipo is null || Proveedor is null || string.IsNullOrWhiteSpace(Numero) || Lineas.Count == 0
            || Lineas.Any(l => l.ProductPublicId is null || l.UnitPublicId is null)
                ? (null, null)
                : (Doc?.Document.PublicId, Pedido()));
    }

    public async Task CargarAsync(Guid id)
    {
        var r = await compras.ObtenerFacturaAsync(id);
        if (!r.IsSuccess || r.Value is null) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo consultar la factura."); return; }
        var doc = r.Value;
        if (Doc?.Document.PublicId != id)
        {
            _avisosDelGuardado = [];
            _sinIvaAlConfirmar = null;
            AceptaSinIva = false;
        }
        // 2026-12-11: lo que se acaba de guardar vuelve en el mismo orden; lo del XML y lo que la persona dejó sin recepción se conserva.
        var anteriores = Doc is null || Doc.Document.PublicId == id ? Lineas : [];
        Doc = doc;
        var d = doc.Document;
        Tipo = d.DocumentType.PublicId;
        Fecha = d.OperationDate;
        Proveedor = SelectorDeProveedor.Desde(d.Counterparty);
        Municipio = doc.OperationMunicipalityDaneCode;
        (Notas, Nota) = ReglasDeLineasDeCompra.SepararNotas(d.Notes);
        if (doc.SupplierInvoice is { } s)
        {
            Prefijo = s.Prefix; Numero = s.Number; Cufe = s.Cufe; Emision = s.IssueDate; Vence = s.DueDate; FormaDePago = s.PaymentForm; Electronica = s.IsElectronic;
        }
        Lineas = d.Lines.OrderBy(l => l.LineNumber).Select(l => new LineaDeCompraEnPantalla
        {
            LinePublicId = l.LinePublicId, ProductPublicId = l.Product.PublicId, Producto = $"{l.Product.Code} · {l.Product.Name}",
            UnitPublicId = l.Unit.PublicId, Unidad = l.Unit.Code, Cantidad = l.Quantity, Precio = l.UnitPrice ?? 0m, Descuento = l.DiscountAmount ?? 0m,
            PrecioConocido = true,
            ReceiptLinePublicId = l.Links.FirstOrDefault(v => v.Kind == VinculoFacturaDeRecepcion)?.LinePublicId,
            Origen = l.Links.FirstOrDefault(v => v.Kind == VinculoFacturaDeRecepcion)?.DisplayNumber,
        }).ToList();
        ReglasDeLineasDeCompra.ConservarDelXml(anteriores, Lineas);
        Recepciones.ConservarSinRecepcion(anteriores, Lineas);
        if (Editable) await Catalogo.CompletarAsync(Lineas);
        Calculo.Limpiar();
        _cambiosGuardados = _cambiosLocales;
        await Recepciones.CargarAsync();
        // La mercancía guardada sin recepción que el almacén ya recibió queda enlazada (se guarda con F9 o al confirmar).
        if (Editable && Recepciones.EnlazarPendientes() is > 0 and var enlazadas)
        {
            MarcarCambio();
            await notification.InfoAsync(enlazadas == 1
                ? "Un producto quedó enlazado con su recepción: revíselo y guarde (F9)."
                : $"{enlazadas} productos quedaron enlazados con su recepción: revíselos y guarde (F9).");
        }
    }

    public async Task CambiarProveedorAsync(PersonSearchPicker.PersonSearchItem? proveedor)
    {
        var otro = proveedor?.PublicId != Proveedor?.PublicId;
        Proveedor = proveedor;
        NitDesconocido = null;
        _sinIvaAlConfirmar = null;
        AceptaSinIva = false;
        // Las recepciones del proveedor anterior no son de esta factura: lo no guardado se desenlaza y se vuelve a enlazar con las del nuevo.
        if (otro)
            foreach (var l in Lineas.Where(l => l.LinePublicId is null && l.ReceiptLinePublicId is not null))
                (l.ReceiptLinePublicId, l.Origen) = (null, null);
        await Recepciones.CargarAsync();
        Recepciones.EnlazarPendientes();
        MarcarCambio();
    }

    /// <summary>
    /// 2026-12-11: lo elegido en el selector (mercancía o servicio). Con una línea del XML esperando su producto, va a esa línea; si no, una línea
    /// nueva (el mismo producto leído otra vez suma su cantidad). La mercancía se enlaza sola con lo pendiente de sus recepciones.
    /// </summary>
    public async Task AgregarLineaAsync(ProductoElegido elegido)
    {
        if (Grilla is null) return;
        if (Asignando is { } destino && Lineas.Contains(destino))
        {
            Asignando = null;
            await Grilla.AsignarAManoAsync(destino, elegido);
        }
        else
        {
            Asignando = null;
            await Grilla.AgregarAsync(elegido);
        }
        if (Recepciones.EnlazarPendientes() > 0) MarcarCambio();
    }

    public void ElegirProductoPara(LineaDeCompraEnPantalla linea)
    {
        Asignando = linea;
        Grilla?.Enfocar("#factura-producto");
    }

    /// <summary>
    /// El XML se lee en el servidor y se descarta: sólo vuelve lo que se puede prellenar. Con el proveedor elegido usa sus equivalencias.
    /// 2026-12-11 (decisión del dueño): sus líneas van a la grilla como en la compra directa; la que ya estaba (traída de una recepción o leída
    /// antes) toma los valores del XML, y la mercancía se enlaza sola con lo pendiente de las recepciones del proveedor.
    /// </summary>
    public async Task PrellenarAsync(InputFileChangeEventArgs e)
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
        var x = r.Value;
        Xml = x;
        MotivosDelXml = null;
        Asignando = null;
        Prefijo = x.Prefix; Numero = x.Number; Cufe = x.Cufe; Emision = x.IssueDate; Vence = x.DueDate; FormaDePago = x.PaymentForm == "Credit" ? "Credit" : "Cash";
        Electronica = x.Cufe is not null;
        if (x.Supplier.PersonPublicId is { } persona)
        {
            if (Proveedor?.PublicId != persona)
                await CambiarProveedorAsync(new PersonSearchPicker.PersonSearchItem { PublicId = persona, IdentificationNumber = x.Supplier.DocumentNumber, FullName = x.Supplier.Name });
            NitDesconocido = null;
        }
        else NitDesconocido = x.Supplier.DocumentNumber;

        // Las líneas de un XML leído antes y sin guardar se retiran; las demás pueden tomar los valores de este.
        Lineas.RemoveAll(l => l.DelXml && l.LinePublicId is null);
        var tomadas = new HashSet<LineaDeCompraEnPantalla>(ReferenceEqualityComparer.Instance);
        var nuevas = 0;
        foreach (var l in x.Lines)
        {
            var leida = await Catalogo.DesdeXmlAsync(l);
            var existente = leida.ProductPublicId is { } producto
                ? Lineas.FirstOrDefault(o => o.ProductPublicId == producto && !tomadas.Contains(o))
                : null;
            if (existente is null)
            {
                Lineas.Add(leida);
                tomadas.Add(leida);
                nuevas++;
                continue;
            }
            // La línea que ya estaba conserva su unidad y su recepción y toma la cantidad, el precio y lo leído del XML.
            (existente.Cantidad, existente.Precio, existente.Descuento, existente.PrecioConocido) = (leida.Cantidad, leida.Precio, leida.Descuento, true);
            (existente.DelXml, existente.CodigoProveedor, existente.DescripcionXml, existente.UnidadXml) = (true, leida.CodigoProveedor, leida.DescripcionXml, leida.UnidadXml);
            (existente.Emparejado, existente.Recordar, existente.SinUnidad) = (leida.Emparejado, leida.Recordar, leida.SinUnidad);
            tomadas.Add(existente);
        }
        var enlazadas = Recepciones.EnlazarPendientes();
        MarcarCambio();
        var sinProducto = Lineas.Count(l => l.ProductPublicId is null);
        var sinRecepcion = SinRecepcion.Count;
        await notification.InfoAsync($"Factura {x.Prefix}{x.Number} leída: {x.Lines.Count} línea(s), total {x.Totals.Payable:N2}"
            + $"{(enlazadas > 0 ? $"; {enlazadas} enlazada(s) con su recepción" : "")}"
            + $"{(sinProducto > 0 ? $"; {sinProducto} sin reconocer: use «Elegir producto»" : "")}"
            + $"{(sinRecepcion > 0 ? $"; {sinRecepcion} producto(s) sin recepción: F10 los recibe" : "")}.");
        if (x.AlreadyRegistered is { } registrada) await notification.WarningAsync(registrada);
    }

    private BorradorDeCompraRequest Pedido() => new(Tipo!.Value, Fecha, null, Proveedor?.PublicId, null, null,
        ReglasDeLineasDeCompra.UnirNotas(Notas, Nota), Doc?.Document.RowVersion,
        Lineas.Select(l => new LineaDeCompraRequest(l.LinePublicId, l.ReceiptLinePublicId is null ? l.ProductPublicId!.Value : Guid.Empty,
            l.ReceiptLinePublicId is null ? l.UnitPublicId!.Value : Guid.Empty, l.Cantidad, l.Precio, DiscountAmount: l.Descuento > 0m ? l.Descuento : null,
            ReceiptLinePublicId: l.ReceiptLinePublicId)).ToList(),
        OperationMunicipalityDaneCode: string.IsNullOrWhiteSpace(Municipio) ? null : Municipio.Trim(),
        Supplier: new DocumentoDelProveedorRequest(string.IsNullOrWhiteSpace(Prefijo) ? null : Prefijo.Trim(), Numero?.Trim() ?? "",
            string.IsNullOrWhiteSpace(Cufe) ? null : Cufe.Trim(), Emision ?? DateOnly.FromDateTime(DateTime.Today), Vence, FormaDePago, Electronica));

    /// <summary>Lo leído del XML para el control al confirmar (las líneas del XML que quedaron en la factura, con su producto).</summary>
    private XmlDeCompraRequest? XmlParaConfirmar() => Xml is { } x
        ? new XmlDeCompraRequest(x.Totals.TaxInclusive, x.Lines.Sum(l => l.Taxes.Sum(t => t.Amount)), x.Totals.HeaderDiscount, x.Totals.HeaderCharges,
            string.IsNullOrWhiteSpace(Nota) ? null : Nota.Trim(),
            [.. Lineas.Where(l => l.DelXml && l.ProductPublicId is not null && l.UnitPublicId is not null).Select(ReglasDeLineasDeCompra.LineaDelXml)])
        : null;

    public async Task<bool> GuardarAsync(bool silencioso)
    {
        if (Tipo is null) { await notification.WarningAsync("Elija el tipo de factura."); return false; }
        if (Lineas.FirstOrDefault(l => l.ProductPublicId is null || l.UnitPublicId is null) is { } sinProducto)
        {
            await notification.WarningAsync($"La línea del XML «{sinProducto.DescripcionXml}» no tiene producto: use «Elegir producto» o quítela.");
            return false;
        }
        var version = _cambiosLocales;
        using var guardado = Guardado.Iniciar();
        var r = await compras.GuardarAsync(ComprasClient.Rutas.Facturas, Doc?.Document.PublicId, Pedido(), _claveGuardar);
        if (!r.IsSuccess || r.Value is null) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo guardar el borrador."); return false; }
        var nueva = Doc is null;
        await CargarAsync(r.Value.PublicId);
        _avisosDelGuardado = r.Value.Warnings;
        _cambiosGuardados = version;
        if (!silencioso) await notification.SuccessAsync("Borrador guardado.");
        if (nueva)
        {
            AvisoDeSalida?.PermitirSalida();
            nav.NavigateTo($"/compras/facturas-proveedor/{r.Value.PublicId}", replace: true);
        }
        return true;
    }

    /// <summary>
    /// 2026-12-10: F10 guarda lo que falte —también una factura nueva— y confirma, con lo mismo que pide la compra directa: a crédito, el
    /// vencimiento; lo que no cuadra con el XML, la nota aclaratoria; y si el proveedor no es responsable de IVA, la aceptación.
    /// 2026-12-11: con mercancía sin recepción, pregunta dónde recibirla y lo hace todo en una operación (<see cref="RecibirYConfirmarAsync"/>).
    /// </summary>
    public async Task ConfirmarAsync()
    {
        if (Lineas.Count == 0) { await notification.WarningAsync("Lea el XML, traiga lo pendiente de una recepción o agregue un producto."); return; }
        if (!await ListaParaConfirmarAsync()) return;
        if (Editable && SinRecepcion.Count > 0)
        {
            BodegaQueRecibe ??= Bodegas.FirstOrDefault(b => b.IsDefault)?.PublicId ?? Bodegas.FirstOrDefault()?.PublicId;
            TipoDeRecepcion ??= TiposDeRecepcion.FirstOrDefault()?.PublicId;
            MostrarRecibir = true;
            return;
        }
        if (Editable && (Doc is null || HayCambios) && !await GuardarAsync(true)) return;
        if (Doc is null) return;
        if (!Puede("Confirm")) { await notification.WarningAsync("La factura no se puede confirmar en su estado."); return; }
        if (Validacion is not null && !await Validacion.ValidarAsync(Doc.Document.PublicId)) return;
        using var guardado = Guardado.Iniciar();
        var r = await compras.ConfirmarCompraAsync(ComprasClient.Rutas.Facturas, Doc.Document.PublicId, Doc.Document.RowVersion,
            AvisoSinIva is not null && AceptaSinIva, XmlParaConfirmar(), _claveConfirmar);
        if (!r.IsSuccess || r.Value is null)
        {
            if (await AtenderRechazoAsync(r.ErrorCode, r.ErrorMessage, r.Data)) return;
            if (Validacion?.MostrarRechazo(r) != true) await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo confirmar la factura.");
            return;
        }
        Validacion?.Limpiar();
        await notification.SuccessAsync(r.Value.Status == 1 ? "Quedó en aprobación." : $"Factura {r.Value.DisplayNumber} registrada.");
        _avisosDelGuardado = [];
        _sinIvaAlConfirmar = null;
        MotivosDelXml = null;
        Xml = null;
        await CargarAsync(Doc.Document.PublicId);
    }

    /// <summary>Lo que se revisa en pantalla antes de confirmar (con o sin recibir): el vencimiento, los productos y la nota aclaratoria.</summary>
    private async Task<bool> ListaParaConfirmarAsync()
    {
        if (!Editable) return true;
        if (FormaDePago == "Credit" && Vence is null) { await notification.WarningAsync("La factura es a crédito: indique su vencimiento."); return false; }
        if (Lineas.FirstOrDefault(l => l.ProductPublicId is null || l.UnitPublicId is null) is { } sinProducto)
        {
            await notification.WarningAsync($"La línea del XML «{sinProducto.DescripcionXml}» no tiene producto: use «Elegir producto» o quítela.");
            return false;
        }
        if (RequiereNota && string.IsNullOrWhiteSpace(Nota))
        {
            await notification.WarningAsync("Escriba la nota aclaratoria: lo que no cuadra con el XML del proveedor se confirma con ella.");
            return false;
        }
        return true;
    }

    /// <summary>
    /// El proveedor sin IVA y lo que no cuadra con el XML no confirman nada: la pantalla los muestra para aceptar o escribir la nota y volver a
    /// confirmar. Verdadero si lo atendió.
    /// </summary>
    private async Task<bool> AtenderRechazoAsync(string? codigo, string? mensaje, System.Text.Json.JsonElement? data)
    {
        if (codigo == ProveedorNoResponsableDeIva)
        {
            _sinIvaAlConfirmar = mensaje;
            AceptaSinIva = false;
            await notification.WarningAsync("El proveedor no es responsable de IVA: acepte que la factura va sin IVA para confirmarla.");
            return true;
        }
        if (codigo == RequiereNotaAclaratoria)
        {
            MotivosDelXml = ReglasDelXmlDeCompra.Motivos(data) ?? [mensaje ?? "La factura no cuadra con el XML del proveedor."];
            await notification.WarningAsync("La factura no cuadra con el XML del proveedor: escriba la nota aclaratoria y vuelva a confirmar.");
            return true;
        }
        return false;
    }

    /// <summary>
    /// 2026-12-11 (decisión del dueño): recibe la mercancía sin recepción en la bodega elegida, la enlaza y confirma la factura, en una sola
    /// operación del servidor (un error no deja nada guardado). Lo ya guardado de la factura se reemplaza con lo de la pantalla.
    /// </summary>
    public async Task RecibirYConfirmarAsync()
    {
        if (Tipo is null || BodegaQueRecibe is not { } bodega || TipoDeRecepcion is not { } tipoDeRecepcion) return;
        if (!await ListaParaConfirmarAsync()) return;
        using var guardado = Guardado.Iniciar();
        var version = _cambiosLocales;
        var r = await compras.RecibirYConfirmarFacturaAsync(new RecibirYConfirmarFacturaRequest(Doc?.Document.PublicId, Pedido(), tipoDeRecepcion, bodega,
            AvisoSinIva is not null && AceptaSinIva, XmlParaConfirmar()), _claveRecibir);
        if (!r.IsSuccess || r.Value is null)
        {
            MostrarRecibir = false;
            if (await AtenderRechazoAsync(r.ErrorCode, r.ErrorMessage, r.Data)) return;
            if (Validacion?.MostrarRechazo(r) != true) await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo recibir y confirmar la factura.");
            return;
        }
        MostrarRecibir = false;
        Validacion?.Limpiar();
        var v = r.Value;
        await notification.SuccessAsync(v.Status == 1
            ? $"La recepción {v.Receipt.DisplayNumber ?? ""} quedó en aprobación; la factura se confirma con la última aprobación."
            : $"Recepción {v.Receipt.DisplayNumber} y factura {v.SupplierInvoice.DisplayNumber} confirmadas.");
        _avisosDelGuardado = [];
        _sinIvaAlConfirmar = null;
        MotivosDelXml = null;
        Xml = null;
        _cambiosGuardados = version;
        if (Doc is null)
        {
            AvisoDeSalida?.PermitirSalida();
            nav.NavigateTo($"/compras/facturas-proveedor/{v.SupplierInvoice.PublicId}", replace: true);
        }
        else await CargarAsync(v.SupplierInvoice.PublicId);
    }

    public void AbrirMotivo(bool anular)
    {
        Anular = anular;
        Motivo = null;
        MostrarMotivo = true;
    }

    public async Task AplicarMotivoAsync()
    {
        if (Doc is null || string.IsNullOrWhiteSpace(Motivo)) return;
        using var guardado = Guardado.Iniciar();
        if (Anular)
        {
            var r = await compras.AnularAsync(ComprasClient.Rutas.Facturas, Doc.Document.PublicId, Motivo, _claveMotivo);
            if (!r.IsSuccess) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo anular."); return; }
            await notification.SuccessAsync($"Registro anulado con {r.Value?.DisplayNumber}.");
        }
        else
        {
            var r = await compras.DescartarAsync(ComprasClient.Rutas.Facturas, Doc.Document.PublicId, Motivo, _claveMotivo);
            if (!r.IsSuccess) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo descartar."); return; }
            await notification.SuccessAsync("Borrador descartado.");
        }
        MostrarMotivo = false;
        await CargarAsync(Doc.Document.PublicId);
    }

    public void Dispose() => Calculo.Dispose();
}
