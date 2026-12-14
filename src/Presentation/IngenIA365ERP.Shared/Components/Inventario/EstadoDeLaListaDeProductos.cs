using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Core;
using IngenIA365ERP.Shared.Services.Http;
using IngenIA365ERP.Shared.Services.Inventario;
using Microsoft.AspNetCore.Components;

namespace IngenIA365ERP.Shared.Components.Inventario;

/// <summary>
/// La lógica de Inventario › Productos: el buscador, los filtros, la página de la lista, el alta (con la codificación automática), el
/// cambio de estado y el borrado. La pantalla (<c>Pages/Inventario/Productos.razor</c>) sólo dibuja (feature 036, etapa 4: «partir sin
/// cambiar nada»); la versión con el kit dibujará sobre esta misma clase.
/// </summary>
public sealed class EstadoDeLaListaDeProductos(
    InventarioClient inventario,
    ImpuestosClient impuestos,
    INotificationService notification,
    NavigationManager nav) : IDisposable
{
    public const int TamanoDePagina = 50;

    /// <summary>Desde cuántos caracteres filtra el buscador (como en las ventas).</summary>
    public const int MinimoDeCaracteres = 3;

    private CancellationTokenSource? _espera;
    private ClaveDeOperacion _clave = new();
    private Guid? _unidadPorDefecto;
    private Guid _impuestoIva;

    public EstadoDeCarga Carga { get; } = new();
    public EstadoDeCarga CargaDeCatalogos { get; } = new();
    public EstadoDeCarga Guardado { get; } = new();
    public EstadoDeCarga Propuesta { get; } = new();

    public PropuestaDeCodigoDto? Codificacion { get; private set; }

    /// <summary>La cooperativa arma el código de los productos nuevos (Productos.Codificacion = Automatica).</summary>
    public bool Automatica => Codificacion?.EsAutomatica == true;

    /// <summary>2026-12-07: con la codificación automática la marca es obligatoria, salvo en una subcategoría (su código no la lleva).</summary>
    public bool MarcaObligatoria => Automatica && Codificacion?.NeedsBrand != false;

    public List<ProductoDeListaDto> Productos { get; private set; } = [];
    public List<CategoriaDto> Categorias { get; private set; } = [];
    public List<MarcaDto> Marcas { get; private set; } = [];
    public List<UnidadDeMedidaDto> Unidades { get; private set; } = [];
    public List<GrupoContableDto> Grupos { get; private set; } = [];
    public List<ConceptoDeRetencionDto> Conceptos { get; private set; } = [];
    public List<TarifaTributariaDto> TarifasIva { get; private set; } = [];

    // Los catálogos de los filtros (el alta carga los suyos aparte, con lo que necesita).
    public List<MarcaDto> FiltroMarcas { get; private set; } = [];
    public List<UnidadDeMedidaDto> FiltroUnidades { get; private set; } = [];
    public List<GrupoContableDto> FiltroGrupos { get; private set; } = [];

    public string Buscar { get; private set; } = string.Empty;
    public Guid? Categoria { get; set; }
    public Guid? Marca { get; set; }
    public Guid? Unidad { get; set; }
    public Guid? Grupo { get; set; }
    public int? FiltroDeEstado { get; set; }
    public int? Clase { get; set; }

    /// <summary>Lo que se está buscando de verdad (desde tres caracteres): lo que se marca en la tabla.</summary>
    public string? BusquedaActiva => Buscar.Trim().Length >= MinimoDeCaracteres ? Buscar.Trim() : null;

    public bool HayFiltros => BusquedaActiva is not null || Categoria is not null || Marca is not null || Unidad is not null || Grupo is not null
        || FiltroDeEstado is not null || Clase is not null;

    public int Pagina { get; private set; } = 1;
    public long Total { get; private set; }

    public bool MostrarAlta { get; set; }
    public bool MostrarEstado { get; set; }
    public bool MostrarPlantilla { get; set; }
    public bool CodigoRepetido { get; set; }
    public bool ConHistoria { get; private set; }
    public FormularioDeProductoNuevo Formulario { get; private set; } = new();
    public ProductoDeListaDto? Cambio { get; private set; }
    public int NuevoEstado { get; set; } = 2;
    public string? Motivo { get; set; }

    /// <summary>El seguimiento por lote o serie aplica al inventariable, al kit y a la plantilla (que lo hereda a sus variantes).</summary>
    public bool Seguimiento => Formulario.Kind is 1 or TextosDeInventario.ClaseKit or TextosDeInventario.ClasePlantilla;

    public async Task IniciarAsync()
    {
        var categorias = await inventario.ListarCategoriasAsync();
        var marcas = await inventario.ListarMarcasAsync();
        var unidades = await inventario.ListarUnidadesAsync();
        var grupos = await inventario.ListarGruposContablesAsync();
        if (categorias.IsSuccess) Categorias = [.. categorias.Value ?? []];
        FiltroMarcas = [.. (marcas.Value ?? []).OrderBy(m => m.Name)];
        FiltroUnidades = [.. (unidades.Value ?? []).OrderBy(u => u.Code)];
        FiltroGrupos = [.. (grupos.Value ?? []).OrderBy(g => g.Code)];
        await CargarAsync();
    }

    /// <summary>Mientras se escribe: espera 300 ms desde la última tecla; con menos de tres caracteres no filtra por texto.</summary>
    public async Task EscribirAsync(ChangeEventArgs e)
    {
        var antes = BusquedaActiva;
        Buscar = e.Value?.ToString() ?? string.Empty;
        _espera?.Cancel();
        if (BusquedaActiva == antes) return;
        var espera = _espera = new CancellationTokenSource();
        try { await Task.Delay(300, espera.Token); }
        catch (TaskCanceledException) { return; }
        await FiltrarAsync();
    }

    public Task FiltroAsync(Action fijar)
    {
        fijar();
        return FiltrarAsync();
    }

    public Task LimpiarAsync()
    {
        Buscar = string.Empty;
        Categoria = Marca = Unidad = Grupo = null;
        FiltroDeEstado = Clase = null;
        return FiltrarAsync();
    }

    public static Guid? Id(object? valor) => Guid.TryParse(valor?.ToString(), out var g) ? g : null;

    public static int? Numero(object? valor) => int.TryParse(valor?.ToString(), out var n) ? n : null;

    public void Dispose() => _espera?.Cancel();

    public async Task CargarAsync()
    {
        using var carga = Carga.Iniciar();
        var r = await inventario.ListarProductosAsync(BusquedaActiva, Categoria, Marca, Grupo, Clase, FiltroDeEstado, Pagina, TamanoDePagina, unidad: Unidad);
        if (!r.IsSuccess)
        {
            Productos = [];
            await notification.ErrorAsync(r.ErrorMessage ?? "No se pudieron consultar los productos.");
            return;
        }
        Productos = [.. r.Value?.Items ?? []];
        Total = r.Value?.TotalCount ?? 0;
    }

    private Task FiltrarAsync()
    {
        Pagina = 1;
        return CargarAsync();
    }

    public Task IrAAsync(int pagina)
    {
        Pagina = pagina;
        return CargarAsync();
    }

    // ------------------------------------------------------------------------------------------------ alta --

    public async Task AbrirAlta()
    {
        Formulario = new FormularioDeProductoNuevo();
        CodigoRepetido = false;
        _clave = new ClaveDeOperacion();
        MostrarAlta = true;
        await ProponerCodigoAsync();
        if (Unidades.Count > 0)
        {
            Formulario.BaseUnitPublicId = _unidadPorDefecto;
            return;
        }

        using var carga = CargaDeCatalogos.Iniciar();
        var marcas = await inventario.ListarMarcasAsync();
        var unidades = await inventario.ListarUnidadesAsync();
        var grupos = await inventario.ListarGruposContablesAsync();
        var conceptos = await impuestos.ListarConceptosAsync(activos: true);
        var listaDeImpuestos = await impuestos.ListarImpuestosAsync(activos: true);
        Marcas = [.. marcas.Value ?? []];
        Unidades = [.. unidades.Value ?? []];
        Grupos = [.. grupos.Value ?? []];
        Conceptos = [.. conceptos.Value ?? []];
        // El IVA (TaxKind.Iva = 1) y sus tarifas: la que se elija viaja con su definición.
        var iva = (listaDeImpuestos.Value ?? []).FirstOrDefault(i => i.Kind == 1);
        if (iva is not null)
        {
            _impuestoIva = iva.TaxPublicId;
            var tarifas = await impuestos.ListarTarifasAsync(iva.TaxPublicId);
            TarifasIva = [.. tarifas.Value ?? []];
        }
        // 2026-11-15: la unidad base llega con la de la empresa (Productos.UnidadBasePorDefecto); la persona la puede cambiar.
        var ajustes = await inventario.AjustesDeUnidadesAsync();
        _unidadPorDefecto = ajustes.Value?.DefaultBaseUnitPublicId is { } porDefecto && Unidades.Any(u => u.PublicId == porDefecto) ? porDefecto : null;
        Formulario.BaseUnitPublicId ??= _unidadPorDefecto;
        if (!marcas.IsSuccess || !unidades.IsSuccess || !grupos.IsSuccess || !conceptos.IsSuccess)
            await notification.WarningAsync("No se pudieron cargar todos los catálogos del alta.");
    }

    /// <summary>
    /// 2026-11-12: el modo de codificación y, si es automática, el código que tendría el producto con la categoría y la marca elegidas.
    /// Si la consulta falla, el alta queda como la manual: el servidor decide al guardar.
    /// </summary>
    public async Task ProponerCodigoAsync()
    {
        using var carga = Propuesta.Iniciar();
        var r = await inventario.ProponerCodigoDeProductoAsync(Formulario.CategoryPublicId, Formulario.BrandPublicId);
        Codificacion = r.IsSuccess ? r.Value : null;
    }

    public async Task CrearAsync()
    {
        var f = Formulario;
        var faltaCodigo = !Automatica && string.IsNullOrWhiteSpace(f.Code);
        if (faltaCodigo || string.IsNullOrWhiteSpace(f.Name) || f.CategoryPublicId is null || f.BaseUnitPublicId is null)
        {
            await notification.WarningAsync(Automatica
                ? "Escriba el nombre y elija la categoría, la marca y la unidad base."
                : "Escriba código y nombre y elija la categoría y la unidad base.");
            return;
        }
        if (MarcaObligatoria && f.BrandPublicId is null)
        {
            await notification.WarningAsync("El código se arma con la categoría y la marca: elija la marca.");
            return;
        }
        if (f.VatSaleTreatment == TextosDeInventario.TratamientoGravado && f.VatRatePublicId is null)
        {
            await notification.WarningAsync("Un producto gravado lleva su tarifa de IVA.");
            return;
        }

        using var guardado = Guardado.Iniciar();
        IReadOnlyList<ImpuestoRequest>? impuestosDelAlta = f.VatRatePublicId is { } tarifa && f.VatSaleTreatment == TextosDeInventario.TratamientoGravado
            ? [new ImpuestoRequest(_impuestoIva, tarifa, null)]
            : null;
        IReadOnlyList<CodigoDelAltaRequest>? codigos = string.IsNullOrWhiteSpace(f.Barcode) ? null : [new CodigoDelAltaRequest(f.Barcode.Trim(), null)];
        var r = await inventario.CrearProductoAsync(new CrearProductoRequest(
            Automatica ? null : f.Code!.Trim().ToUpperInvariant(), f.Name.Trim(), null, null, f.Kind, f.CategoryPublicId.Value, f.BrandPublicId,
            f.BaseUnitPublicId.Value, f.AccountingGroupPublicId, f.VatSaleTreatment, f.WithholdingConceptPublicId, f.Reference, null, null,
            Seguimiento && f.TracksLot, Seguimiento && f.TracksSerial, Seguimiento && f.TracksLot && f.TracksExpiry,
            null, codigos, impuestosDelAlta, PriceEnteredAtSale: f.PriceEnteredAtSale), _clave);
        if (!r.IsSuccess) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo crear el producto."); return; }
        MostrarAlta = false;
        // Con la codificación automática el código lo asigna el servidor al guardar: si otro usuario tomó el propuesto, es el siguiente.
        await notification.SuccessAsync(Automatica ? $"Producto {r.Value!.Code} creado." : "Producto creado.");
        nav.NavigateTo($"/inventario/productos/{r.Value!.PublicId}");
    }

    // ------------------------------------------------------------------------------------- estado y borrar --

    public void AbrirEstado(ProductoDeListaDto producto, bool? conHistoria)
    {
        Cambio = producto;
        ConHistoria = conHistoria == true;
        NuevoEstado = producto.Status == 1 ? 2 : 1;
        Motivo = null;
        _clave = new ClaveDeOperacion();
        MostrarEstado = true;
    }

    public async Task CambiarEstadoAsync()
    {
        if (Cambio is null) return;
        if (string.IsNullOrWhiteSpace(Motivo)) { await notification.WarningAsync("Escriba el motivo."); return; }
        using var guardado = Guardado.Iniciar();
        var r = await inventario.CambiarEstadoDeProductoAsync(Cambio.PublicId, new EstadoDeProductoRequest(NuevoEstado, Motivo.Trim()), _clave);
        if (!r.IsSuccess) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo cambiar el estado."); return; }
        MostrarEstado = false;
        await notification.SuccessAsync("Estado cambiado.");
        await CargarAsync();
    }

    public async Task BorrarAsync(ProductoDeListaDto producto)
    {
        using var guardado = Guardado.Iniciar();
        var r = await inventario.BorrarProductoAsync(producto.PublicId, new ClaveDeOperacion());
        if (r.IsSuccess)
        {
            await notification.SuccessAsync($"Producto {producto.Code} borrado.");
            await CargarAsync();
            return;
        }
        if (r.ErrorCode == "Inventory.Product.HasHistory")
        {
            // US1-3: con historia no se borra; se ofrece inactivar o bloquear.
            AbrirEstado(producto, conHistoria: true);
            return;
        }
        await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo borrar el producto.");
    }
}

/// <summary>Lo que se digita en el alta de un producto.</summary>
public sealed class FormularioDeProductoNuevo
{
    public string? Code { get; set; }
    public string Name { get; set; } = "";
    public int Kind { get; set; } = 1;
    public Guid? CategoryPublicId { get; set; }
    public Guid? BrandPublicId { get; set; }
    public Guid? BaseUnitPublicId { get; set; }
    public Guid? AccountingGroupPublicId { get; set; }
    public Guid? WithholdingConceptPublicId { get; set; }
    public int VatSaleTreatment { get; set; } = 3;
    public Guid? VatRatePublicId { get; set; }
    public string? Reference { get; set; }
    public string? Barcode { get; set; }
    public bool TracksLot { get; set; }
    public bool TracksSerial { get; set; }
    public bool TracksExpiry { get; set; }
    public bool PriceEnteredAtSale { get; set; }
}
