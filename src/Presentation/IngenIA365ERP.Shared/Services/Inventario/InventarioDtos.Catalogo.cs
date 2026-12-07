namespace IngenIA365ERP.Shared.Services.Inventario;

// DTO espejo del catálogo y de las bodegas (feature 012, T232; contracts/api.md §3 y §4). Mismos nombres de propiedad que la
// API; los enums llegan como número (`ProductKind`, `ProductStatus`, `VatSaleTreatment`, `ProductUnitUsage`,
// `WarehouseBehavior`, `WarehouseActivationStatus`) y se traducen en `TextosDeInventario`. (nuevo)

// ------------------------------------------------------------------------------------------ catálogos simples --

/// <summary>Unidad de medida (§3.1).</summary>
public sealed record UnidadDeMedidaDto(Guid PublicId, string Code, string Name, string? Symbol, int AllowedDecimals, string? DianUnitCode,
    bool IsSeeded, bool IsActive, int ProductsUsing);

/// <summary>Categoría (§3.2): <c>Path</c> legible («ABARROTES › GRANOS»).</summary>
public sealed record CategoriaDto(Guid PublicId, string Code, string Name, Guid? ParentPublicId, int Level, string Path, bool IsActive, int Products);

/// <summary>Feature 016: a qué productos aplica la actualización masiva por formulario.</summary>
public sealed record FiltroDeProductosRequest(string? Search, Guid? CategoryPublicId, Guid? BrandPublicId, Guid? AccountingGroupPublicId);

/// <summary>Feature 016: el mismo valor para todos, por código; nulo = no cambia.</summary>
public sealed record CambiosMasivosRequest(string? Category, string? Brand, string? BaseUnit, string? AccountingGroup, string? Status,
    string? VatTreatment, string? VatRate, string? WithholdingConcept);

/// <summary>Feature 016: un precio igual para todos o el actual más un porcentaje.</summary>
public sealed record PrecioMasivoRequest(string PriceList, decimal? Price, decimal? Percentage, int RoundTo);

/// <summary>Feature 016: el cuerpo de <c>POST /api/inventory/products/bulk-update</c>.</summary>
public sealed record ActualizacionMasivaRequest(FiltroDeProductosRequest Filter, CambiosMasivosRequest Changes, PrecioMasivoRequest? Price,
    IReadOnlyList<string> ExcludedCodes, string? Reason);

/// <summary>Marca (§3.3).</summary>
public sealed record MarcaDto(Guid PublicId, string Code, string Name, bool IsActive, int Products);

/// <summary>Grupo contable (§3.4).</summary>
public sealed record GrupoContableDto(Guid PublicId, string Code, string Name, string? Description, bool IsActive, int Products);

/// <summary>Canal de venta (§3.8).</summary>
public sealed record CanalDeVentaDto(Guid PublicId, string Code, string Name, bool IsActive);

/// <summary>Causa de ajuste (§3.7).</summary>
public sealed record CausaDeAjusteDto(Guid PublicId, string Code, string Name, bool AllowsPositive, bool AllowsNegative, bool AllowsTransitWriteOff,
    bool RequiresAttachment, bool IsSeeded, bool IsRequiredBySystem, bool IsActive);

public sealed record UnidadRequest(string? Code, string Name, string? Symbol, int AllowedDecimals, string? DianUnitCode);

public sealed record CategoriaRequest(string? Code, string Name, Guid? ParentPublicId);

public sealed record CodigoYNombreRequest(string? Code, string Name);

public sealed record GrupoContableRequest(string? Code, string Name, string? Description);

public sealed record CausaDeAjusteRequest(string? Code, string Name, bool AllowsPositive, bool AllowsNegative, bool AllowsTransitWriteOff, bool RequiresAttachment);

// -------------------------------------------------------------------------------------------------- productos --

/// <summary>Una referencia de catálogo con su ruta (la categoría del producto).</summary>
public sealed record CategoriaDelProductoDto(Guid PublicId, string Code, string Name, string Path);

/// <summary>Una unidad dentro del producto.</summary>
public sealed record UnidadDelProductoDto(Guid PublicId, string Code, string Name, int AllowedDecimals);

/// <summary><c>ProductListItemDto</c> (§3.5).</summary>
public sealed record ProductoDeListaDto(Guid PublicId, string Code, string Name, int Kind, int Status, ReferenciaDeInventarioDto Category,
    ReferenciaDeInventarioDto? Brand, string BaseUnitCode, string? AccountingGroupCode, string? PrimaryBarcode, bool HasMovements, string? Reference = null);

/// <summary>Una unidad alterna (§3.6.1).</summary>
public sealed record UnidadAlternaDto(Guid ProductUnitPublicId, UnidadDelProductoDto Unit, decimal Factor, int Usage, bool IsDefaultPurchase, bool IsDefaultSale);

/// <summary>Un código de barras (§3.6.2).</summary>
public sealed record CodigoDeBarrasDto(Guid BarcodePublicId, string Barcode, Guid? ProductUnitPublicId, string UnitCode, bool IsPrimary);

public sealed record DefinicionDeImpuestoRefDto(Guid PublicId, string Code, string Name, int Kind);

public sealed record TarifaRefDto(Guid PublicId, string Code, decimal? Rate, decimal? AmountPerUnit, DateOnly ValidFrom, DateOnly? ValidTo);

/// <summary>Un impuesto del producto (§3.6.3).</summary>
public sealed record ImpuestoDelProductoDto(DefinicionDeImpuestoRefDto TaxDefinition, TarifaRefDto? TaxRate, decimal? TaxableUnitsPerBaseUnit);

/// <summary><c>ProductTaxesDto</c> (§3.6.3).</summary>
public sealed record ImpuestosDelProductoDto(int VatSaleTreatment, ReferenciaDeInventarioDto? WithholdingConcept, IReadOnlyList<ImpuestoDelProductoDto> Taxes);

public sealed record ImagenDelProductoDto(Guid AttachmentPublicId, string FileName);

/// <summary><c>ProductDto</c> (§3.5).</summary>
public sealed record ProductoDto
{
    public Guid PublicId { get; init; }
    public string Code { get; init; } = "";
    public string Name { get; init; } = "";
    public string? ShortName { get; init; }
    public string? Description { get; init; }
    public int Kind { get; init; }
    public int Status { get; init; }
    public CategoriaDelProductoDto Category { get; init; } = new(Guid.Empty, "", "", "");
    public ReferenciaDeInventarioDto? Brand { get; init; }
    public UnidadDelProductoDto BaseUnit { get; init; } = new(Guid.Empty, "", "", 0);
    public ReferenciaDeInventarioDto? AccountingGroup { get; init; }
    public int VatSaleTreatment { get; init; }
    public ReferenciaDeInventarioDto? WithholdingConcept { get; init; }
    public string? Reference { get; init; }
    public decimal? Weight { get; init; }
    public decimal? Volume { get; init; }
    public bool TracksLot { get; init; }
    public bool TracksSerial { get; init; }
    public bool TracksExpiry { get; init; }
    public bool IsPurchasable { get; init; } = true;
    public bool IsSellable { get; init; } = true;

    /// <summary>2026-11-16: el precio se digita en cada venta (servicio de valor variable).</summary>
    public bool PriceEnteredAtSale { get; init; }
    public IReadOnlyList<UnidadAlternaDto> Units { get; init; } = [];
    public IReadOnlyList<CodigoDeBarrasDto> Barcodes { get; init; } = [];
    public IReadOnlyList<ImpuestoDelProductoDto> Taxes { get; init; } = [];
    public IReadOnlyList<ImagenDelProductoDto> Images { get; init; } = [];
    public bool HasMovements { get; init; }
    public DateTime CreatedAt { get; init; }
    public string? CreatedBy { get; init; }
    public DateTime? UpdatedAt { get; init; }
    /// <summary>I6 (T934): la plantilla de una variante.</summary>
    public ReferenciaDeInventarioDto? Parent { get; init; }
    /// <summary>I6 (T934): los pares atributo–valor de una variante.</summary>
    public IReadOnlyList<ValorDeVarianteDto> VariantValues { get; init; } = [];
    /// <summary>I6 (T934): los componentes vigentes de un combo o kit.</summary>
    public IReadOnlyList<ComponenteDelProductoDto> Components { get; init; } = [];
}

/// <summary>
/// El empaque que identifica el código leído (US1-5). 2026-11-15: <see cref="UnitPublicId"/> lo pone el selector cuando la unidad se
/// eligió en su ventana (no por un código de barras): la pantalla registra la línea por producto y unidad.
/// </summary>
public sealed record EmpaqueDto(Guid ProductUnitPublicId, string UnitCode, decimal Factor, Guid? UnitPublicId = null);

/// <summary>
/// <c>ProductSearchItemDto</c> (§3.5, búsqueda). Feature 022 (T020): con un <see cref="ContextoDePrecioDeBusqueda"/>, <see cref="Units"/>
/// (la base y los empaques de venta); con <c>Inventory.Prices.View</c>, el precio de la base en la lista que gana
/// (<see cref="Price"/>, tal cual: con <see cref="PriceIncludesTaxes"/> lleva impuestos), su código y el precio de cada unidad que esa lista trae.
/// </summary>
public sealed record ProductoEncontradoDto(Guid PublicId, string Code, string Name, string? Reference, string? BrandName, string BaseUnitCode, int Status,
    string? MatchedBarcode, EmpaqueDto? PackUnit, decimal? Available,
    decimal? Price = null, bool? PriceIncludesTaxes = null, string? PriceListCode = null, IReadOnlyList<UnidadDelProductoEncontradoDto>? Units = null);

/// <summary>Feature 022 (T020): una unidad en que se vende el producto encontrado; <see cref="ProductUnitPublicId"/> nulo en la base.</summary>
public sealed record UnidadDelProductoEncontradoDto(Guid UnitPublicId, Guid? ProductUnitPublicId, string UnitCode, decimal Factor, bool IsBase, decimal? Price);

/// <summary>
/// Feature 022 (T020): el contexto del precio en la búsqueda de productos, uno a la vez: el borrador de venta (POS u oficina), la
/// sesión de caja del POS sin borrador, o explícito (cliente, tipo de documento, bodega y fecha; cualquiera puede faltar).
/// </summary>
public sealed record ContextoDePrecioDeBusqueda(
    Guid? Borrador = null, Guid? SesionDeCaja = null, Guid? Cliente = null, Guid? TipoDeDocumento = null, Guid? Bodega = null, DateOnly? Fecha = null)
{
    /// <summary>
    /// El contexto de una venta de oficina (factura, cotización, pedido, remisión, nota débito): con borrador guardado, sólo el borrador
    /// (el servidor saca de él cliente, canal, sucursal y fecha); sin él, los explícitos de la pantalla. Hasta el 2026-11-12 la factura
    /// mandaba las dos cosas una vez guardado el borrador y el servidor la rechazaba con 400 «Indique un solo contexto de precio».
    /// </summary>
    public static ContextoDePrecioDeBusqueda DeLaVenta(Guid? borrador, Guid? cliente, Guid? tipoDeDocumento, Guid? bodega, DateOnly? fecha) =>
        borrador is { } b ? new(Borrador: b) : new(Cliente: cliente, TipoDeDocumento: tipoDeDocumento, Bodega: bodega, Fecha: fecha);

    /// <summary>El contexto como lo admite el servidor, uno solo: el borrador manda; sin él, la sesión de caja; sin ninguno, los explícitos.</summary>
    public ContextoDePrecioDeBusqueda UnSolo() =>
        Borrador is { } b ? new(Borrador: b)
        : SesionDeCaja is { } s ? new(SesionDeCaja: s)
        : this;
}

/// <summary>La respuesta de la búsqueda: la lectura exacta y los resultados mientras se escribe.</summary>
public sealed record BusquedaDeProductosDto(ProductoEncontradoDto? Exact, IReadOnlyList<ProductoEncontradoDto> Items);

public sealed record UnidadDelAltaRequest(Guid UnitPublicId, decimal Factor, int Usage);

public sealed record CodigoDelAltaRequest(string Barcode, Guid? UnitPublicId);

public sealed record ImpuestoRequest(Guid TaxDefinitionPublicId, Guid? TaxRatePublicId, decimal? TaxableUnitsPerBaseUnit);

/// <summary><c>CreateProductRequest</c> (§3.5).</summary>
public sealed record CrearProductoRequest(
    string Code, string Name, string? ShortName, string? Description, int Kind, Guid CategoryPublicId, Guid? BrandPublicId, Guid BaseUnitPublicId,
    Guid? AccountingGroupPublicId, int VatSaleTreatment, Guid? WithholdingConceptPublicId, string? Reference, decimal? Weight, decimal? Volume,
    bool TracksLot, bool TracksSerial, bool TracksExpiry, IReadOnlyList<UnidadDelAltaRequest>? Units, IReadOnlyList<CodigoDelAltaRequest>? Barcodes,
    IReadOnlyList<ImpuestoRequest>? Taxes, bool IsPurchasable = true, bool IsSellable = true, bool PriceEnteredAtSale = false);

/// <summary><c>UpdateProductRequest</c> (§3.5). <see cref="Kind"/> (I6): nula no cambia la clase.</summary>
public sealed record EditarProductoRequest(
    string Name, string? ShortName, string? Description, Guid CategoryPublicId, Guid? BrandPublicId, Guid BaseUnitPublicId,
    Guid? AccountingGroupPublicId, int VatSaleTreatment, Guid? WithholdingConceptPublicId, string? Reference, decimal? Weight, decimal? Volume,
    bool TracksLot, bool TracksSerial, bool TracksExpiry, bool IsPurchasable = true, bool IsSellable = true, int? Kind = null,
    bool? PriceEnteredAtSale = null);

public sealed record EstadoDeProductoRequest(int Status, string Reason);

public sealed record UnidadAlternaRequest(Guid UnitPublicId, decimal Factor, int Usage, bool? IsDefaultPurchase = null, bool? IsDefaultSale = null);

public sealed record CodigoDeBarrasRequest(string Barcode, Guid? ProductUnitPublicId);

public sealed record ImpuestosDelProductoRequest(int VatSaleTreatment, Guid? WithholdingConceptPublicId, IReadOnlyList<ImpuestoRequest> Taxes);

// ---------------------------------------------------------------------------------------------------- bodegas --

/// <summary>Tipo de bodega (§4.1). <c>Behavior</c>: 1 operativa, 2 tránsito.</summary>
public sealed record TipoDeBodegaDto(Guid PublicId, string Code, string Name, int Behavior, bool IsSeeded, bool IsActive);

public sealed record SucursalDeBodegaDto(Guid PublicId, string? Code, string Name);

public sealed record TipoDeLaBodegaDto(Guid PublicId, string Code, string Name, int Behavior);

/// <summary>Una ubicación (§4.3).</summary>
public sealed record UbicacionDto(Guid PublicId, string Code, string Name, bool IsDefault, bool IsActive);

public sealed record SaldoInicialDeBodegaDto(Guid DocumentPublicId, string? Number, int Status, DateOnly? CutoffDate);

/// <summary><c>WarehouseDto</c> (§4.2). <c>ActivationStatus</c>: 0 no activa, 1 activa.</summary>
public sealed record BodegaDto
{
    public Guid PublicId { get; init; }
    public string Code { get; init; } = "";
    public string Name { get; init; } = "";
    public SucursalDeBodegaDto Branch { get; init; } = new(Guid.Empty, null, "");
    public TipoDeLaBodegaDto Type { get; init; } = new(Guid.Empty, "", "", 1);
    public bool IsTransit { get; init; }
    public ReferenciaDeInventarioDto? TransitWarehouse { get; init; }
    public int ActivationStatus { get; init; }
    public DateOnly? CutoffDate { get; init; }
    public DateTime? ActivatedAt { get; init; }
    public string? ActivatedBy { get; init; }
    public string? Address { get; init; }
    public bool IsActive { get; init; }
    public bool IsDefault { get; init; }
    public bool NegativeStockAllowed { get; init; }
    public IReadOnlyList<UbicacionDto>? Locations { get; init; }
    public SaldoInicialDeBodegaDto? OpeningBalance { get; init; }
}

/// <summary>La respuesta del alta (§4.2).</summary>
public sealed record AltaDeBodegaDto(BodegaDto Warehouse, ReferenciaDeInventarioDto? TransitWarehouseCreated, IReadOnlyList<AvisoDeInventarioDto> Warnings);

public sealed record TransitoRequest(string Code, string? Name);

public sealed record CrearBodegaRequest(string Code, string Name, Guid BranchPublicId, Guid WarehouseTypePublicId, string? Notes, TransitoRequest? TransitWarehouse);

public sealed record EditarBodegaRequest(string Name, Guid WarehouseTypePublicId, string? Notes);

public sealed record TipoDeBodegaRequest(string? Code, string Name, int? Behavior);

public sealed record UbicacionRequest(string? Code, string Name, bool IsDefault);

/// <summary>Una política de reorden (§4.4): posición y disponible sólo con <c>Inventory.Stock.View</c>.</summary>
public sealed record PoliticaDeReordenDto(Guid PublicId, ReferenciaDeInventarioDto Product, ReferenciaDeInventarioDto Warehouse, decimal Minimum, decimal Maximum,
    decimal ReorderPoint, decimal? Position, decimal? Available);

public sealed record PoliticaDeReordenRequest(Guid ProductPublicId, Guid WarehousePublicId, decimal Minimum, decimal Maximum, decimal ReorderPoint);

/// <summary>Una sucursal contable para elegir la de una bodega (<c>GET /api/core/branches</c>).</summary>
public sealed record SucursalContableDto(Guid PublicId, string? Code, string Name);

/// <summary>
/// Lo que devuelve <c>SelectorDeProducto</c>: el producto y, si se leyó el código de un empaque, su unidad y factor. 2026-11-12:
/// <see cref="Cantidad"/> es la de «3*código» (nula: la de siempre) y <see cref="PideCantidad"/> dice que se eligió de la lista en el modo
/// «EnElCampo», donde la pantalla lleva el foco a la cantidad de la línea nueva; si no, el foco se queda en el campo de producto para la
/// lectura siguiente.
/// </summary>
public sealed record ProductoElegido(ProductoEncontradoDto Producto, EmpaqueDto? Empaque, decimal? Cantidad = null, bool PideCantidad = false);

/// <summary>2026-11-12: el modo de búsqueda de productos de la cooperativa (<c>GET /api/inventory/products/search-mode</c>).</summary>
public sealed record ModoDeBusquedaDto(string Mode);

/// <summary>
/// 2026-11-12: el código propuesto para un producto nuevo (<c>GET /api/inventory/products/code-proposal</c>). <c>Mode</c> es
/// <c>Manual</c> o <c>Automatica</c>; <c>Code</c> nulo si no se puede armar (entonces <c>Message</c> dice por qué).
/// </summary>
/// <summary>2026-11-15: cómo trabaja la cooperativa las unidades (<c>unit-settings</c>): alternas permitidas y unidad base por defecto.</summary>
public sealed record AjustesDeUnidadesDto(bool MultipleUnitsAllowed, Guid? DefaultBaseUnitPublicId, string? DefaultBaseUnitCode);

public sealed record PropuestaDeCodigoDto(string Mode, string? Code, string? Segment, bool SegmentIsNew, string? Message, bool NeedsBrand = true)
{
    public bool EsAutomatica => string.Equals(Mode, "Automatica", StringComparison.Ordinal);
}
