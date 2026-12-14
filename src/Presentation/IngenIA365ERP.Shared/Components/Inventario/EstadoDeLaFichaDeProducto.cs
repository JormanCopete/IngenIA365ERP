using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Core;
using IngenIA365ERP.Shared.Services.Http;
using IngenIA365ERP.Shared.Services.Inventario;
using Microsoft.AspNetCore.Components;

namespace IngenIA365ERP.Shared.Components.Inventario;

/// <summary>
/// La lógica de la ficha de un producto (<c>Pages/Inventario/ProductoDetalle.razor</c>): los catálogos, los datos, las variantes de una
/// plantilla, los componentes de un combo o kit, las unidades alternas, los códigos de barras, los impuestos y el cambio de grupo contable.
/// La ficha sólo dibuja (feature 036, etapa 4: «partir sin cambiar nada»); la versión con el kit dibujará sobre esta misma clase.
/// </summary>
public sealed class EstadoDeLaFichaDeProducto(InventarioClient inventario, ImpuestosClient impuestos, INotificationService notification)
{
    // I6 (T937): las clases que pueden ser componente de un combo o un kit.
    public static readonly IReadOnlyList<int> ClasesDeComponente = [1, TextosDeInventario.ClaseVariante];

    private Guid _id;
    private Guid _impuestoIva;
    private ClaveDeOperacion _clave = new();
    private readonly Dictionary<Guid, List<Guid>> _elegidos = [];
    private readonly Dictionary<string, AjusteDeVariante> _ajustes = new(StringComparer.Ordinal);

    public EstadoDeCarga Carga { get; } = new();
    public EstadoDeCarga Guardado { get; } = new();
    public EstadoDeCarga Historial { get; } = new();
    public EstadoDeCarga Variantes { get; } = new();

    public ProductoDto? Producto { get; private set; }
    public DatosDelProducto Formulario { get; private set; } = new();
    public List<CategoriaDto> Categorias { get; private set; } = [];
    public List<MarcaDto> Marcas { get; private set; } = [];
    public List<UnidadDeMedidaDto> Unidades { get; private set; } = [];
    public List<GrupoContableDto> Grupos { get; private set; } = [];
    public List<ConceptoDeRetencionDto> Conceptos { get; private set; } = [];
    public List<TarifaTributariaDto> TarifasIva { get; private set; } = [];
    public List<CambioDeGrupoDto> Cambios { get; private set; } = [];

    public Guid? GrupoNuevo { get; set; }
    public DateOnly? FechaEfectiva { get; set; }
    public string? MotivoDeGrupo { get; set; }
    public Guid? UnidadNueva { get; set; }
    public Guid? EmpaqueNuevo { get; set; }
    public Guid? TarifaIvaNueva { get; set; }
    public Guid? ConceptoNuevo { get; set; }
    public decimal FactorNuevo { get; set; } = 1m;
    public int UsoNuevo { get; set; } = 3;
    public int IvaNuevo { get; set; } = 3;
    public string? CodigoNuevo { get; set; }

    /// <summary>2026-11-15: la empresa permite unidades alternas (Productos.VariasUnidades) y este producto las usa.</summary>
    public bool PermiteVarias { get; private set; }
    public bool ConVarias { get; set; }
    public bool ConfirmarQuitarVarias { get; set; }

    // I6 (T937): variantes y componentes.
    public List<VarianteDto> ListaDeVariantes { get; private set; } = [];
    public List<AtributoDeVarianteDto> Atributos { get; private set; } = [];
    public IReadOnlyDictionary<Guid, List<Guid>> Elegidos => _elegidos;
    public IReadOnlyList<VistaPreviaDeVariantes.Combinacion> VistaPrevia { get; private set; } = [];
    public List<ComponenteDelProducto> Componentes { get; private set; } = [];
    public bool MostrarAtributos { get; set; }

    public async Task CargarAsync(Guid id)
    {
        _id = id;
        using var carga = Carga.Iniciar();
        // Los siete catálogos de la ficha no dependen entre sí: salen a la vez (2026-11-24).
        var tCategorias = inventario.ListarCategoriasAsync();
        var tMarcas = inventario.ListarMarcasAsync();
        var tUnidades = inventario.ListarUnidadesAsync();
        var tGrupos = inventario.ListarGruposContablesAsync();
        var tConceptos = impuestos.ListarConceptosAsync(activos: true);
        var tImpuestos = impuestos.ListarImpuestosAsync(activos: true);
        var tAjustes = inventario.AjustesDeUnidadesAsync();
        await Task.WhenAll(tCategorias, tMarcas, tUnidades, tGrupos, tConceptos, tImpuestos, tAjustes);
        var categorias = await tCategorias;
        var marcas = await tMarcas;
        var unidades = await tUnidades;
        var grupos = await tGrupos;
        var conceptos = await tConceptos;
        var listaDeImpuestos = await tImpuestos;
        var ajustes = await tAjustes;
        PermiteVarias = ajustes.Value?.MultipleUnitsAllowed == true;
        Categorias = [.. categorias.Value ?? []];
        Marcas = [.. marcas.Value ?? []];
        Unidades = [.. unidades.Value ?? []];
        Grupos = [.. grupos.Value ?? []];
        Conceptos = [.. conceptos.Value ?? []];
        if ((listaDeImpuestos.Value ?? []).FirstOrDefault(i => i.Kind == 1) is { } iva)
        {
            _impuestoIva = iva.TaxPublicId;
            TarifasIva = [.. (await impuestos.ListarTarifasAsync(iva.TaxPublicId)).Value ?? []];
        }
        await RecargarAsync();
    }

    private async Task RecargarAsync()
    {
        var r = await inventario.ObtenerProductoAsync(_id);
        if (!r.IsSuccess || r.Value is null)
        {
            Producto = null;
            await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo consultar el producto.");
            return;
        }
        var p = Producto = r.Value;
        ConVarias = ConVarias || p.Units.Count > 0;
        Formulario = new DatosDelProducto
        {
            Name = p.Name, ShortName = p.ShortName, Reference = p.Reference, CategoryPublicId = p.Category.PublicId, BrandPublicId = p.Brand?.PublicId,
            BaseUnitPublicId = p.BaseUnit.PublicId, AccountingGroupPublicId = p.AccountingGroup?.PublicId, Weight = p.Weight, Volume = p.Volume,
            IsPurchasable = p.IsPurchasable, IsSellable = p.IsSellable, PriceEnteredAtSale = p.PriceEnteredAtSale,
        };
        IvaNuevo = p.VatSaleTreatment;
        ConceptoNuevo = p.WithholdingConcept?.PublicId;
        TarifaIvaNueva = TarifasIva.FirstOrDefault(t => p.Taxes.Any(x => x.TaxRate?.Code == t.Code))?.TaxRatePublicId;
        Formulario.Kind = p.Kind;
        Formulario.TracksLot = p.TracksLot;
        Formulario.TracksSerial = p.TracksSerial;
        Formulario.TracksExpiry = p.TracksExpiry;
        Componentes = p.Components.Select(c => new ComponenteDelProducto
        {
            ProductPublicId = c.Component.PublicId, Producto = $"{c.Component.Code} · {c.Component.Name}", Unidad = c.BaseUnit.Code, Cantidad = c.Quantity,
        }).ToList();
        await CargarHistorialAsync();
        if (p.Kind == TextosDeInventario.ClasePlantilla) await CargarVariantesAsync();
    }

    public static IEnumerable<int> ClasesElegibles(ProductoDto p) =>
        p.Kind == TextosDeInventario.ClaseVariante ? [p.Kind] : TextosDeInventario.ClasesDeProductoAlCrear;

    /// <summary>El seguimiento aplica a lo que tiene existencia propia: inventariable, kit y variante (las plantillas lo heredan a sus variantes).</summary>
    public static bool AdmiteSeguimiento(int clase) => clase is 1 or TextosDeInventario.ClaseKit or TextosDeInventario.ClaseVariante or TextosDeInventario.ClasePlantilla;

    private async Task CargarVariantesAsync()
    {
        using var carga = Variantes.Iniciar();
        var variantes = await inventario.ListarVariantesAsync(_id);
        ListaDeVariantes = variantes.IsSuccess ? [.. variantes.Value ?? []] : [];
        await CargarAtributosAsync();
    }

    public async Task CargarAtributosAsync()
    {
        var r = await inventario.ListarAtributosDeVarianteAsync();
        Atributos = r.IsSuccess ? [.. r.Value ?? []] : [];
        foreach (var fuera in _elegidos.Keys.Where(k => Atributos.All(a => a.PublicId != k)).ToList()) _elegidos.Remove(fuera);
        ArmarVistaPrevia();
    }

    public void ElegirAtributo(AtributoDeVarianteDto atributo, bool elegido)
    {
        if (elegido) _elegidos[atributo.PublicId] = atributo.Values.Select(v => v.PublicId).ToList();
        else _elegidos.Remove(atributo.PublicId);
        ArmarVistaPrevia();
    }

    public void ElegirValor(AtributoDeVarianteDto atributo, ValorDeAtributoDto valor, bool elegido)
    {
        if (!_elegidos.TryGetValue(atributo.PublicId, out var valores)) return;
        if (elegido && !valores.Contains(valor.PublicId)) valores.Add(valor.PublicId);
        if (!elegido) valores.Remove(valor.PublicId);
        ArmarVistaPrevia();
    }

    private void ArmarVistaPrevia()
    {
        if (Producto is null) { VistaPrevia = []; return; }
        var atributos = Atributos.Where(a => _elegidos.ContainsKey(a.PublicId))
            .Select(a => new VistaPreviaDeVariantes.Atributo(a.Code, a.Values.OrderBy(v => v.SortOrder)
                .Where(v => _elegidos[a.PublicId].Contains(v.PublicId)).Select(v => new VistaPreviaDeVariantes.Valor(v.Code, v.Name)).ToList()))
            .ToList();
        VistaPrevia = VistaPreviaDeVariantes.Combinaciones(Producto.Code, atributos, ListaDeVariantes.Select(v => v.VariantKey), Producto.Name);
    }

    public AjusteDeVariante Ajuste(string clave)
    {
        if (!_ajustes.TryGetValue(clave, out var a)) _ajustes[clave] = a = new AjusteDeVariante();
        return a;
    }

    public async Task GenerarVariantesAsync()
    {
        if (Producto is null) return;
        var ajustes = VistaPrevia.Where(c => !c.Existe && _ajustes.TryGetValue(c.VariantKey, out var a)
                && (!string.IsNullOrWhiteSpace(a.Codigo) || !string.IsNullOrWhiteSpace(a.Nombre) || !string.IsNullOrWhiteSpace(a.CodigoDeBarras)))
            .Select(c =>
            {
                var a = _ajustes[c.VariantKey];
                return new VarianteAjustadaRequest(c.VariantKey, Vacio(a.Codigo)?.ToUpperInvariant(), Vacio(a.Nombre), Vacio(a.CodigoDeBarras));
            })
            .ToList();
        var pedido = new GenerarVariantesRequest(_elegidos.Select(e => new AtributoElegidoRequest(e.Key, e.Value)).ToList(), ajustes);
        using var guardado = Guardado.Iniciar();
        var r = await inventario.GenerarVariantesAsync(Producto.PublicId, pedido, _clave);
        if (!r.IsSuccess || r.Value is null)
        {
            await notification.ErrorAsync(r.ErrorMessage ?? "No se pudieron generar las variantes.");
            return;
        }
        _clave = new ClaveDeOperacion();
        _elegidos.Clear();
        _ajustes.Clear();
        await notification.SuccessAsync($"{r.Value.Created.Count} variante(s) creada(s)."
            + (r.Value.AlreadyExisting.Count > 0 ? $" Ya existían: {string.Join(", ", r.Value.AlreadyExisting)}." : ""));
        await CargarVariantesAsync();
    }

    private static string? Vacio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    public async Task AgregarComponenteAsync(ProductoElegido elegido)
    {
        if (Componentes.Any(c => c.ProductPublicId == elegido.Producto.PublicId))
        {
            await notification.WarningAsync("Ese componente ya está en la lista: cambie su cantidad.");
            return;
        }
        Componentes.Add(new ComponenteDelProducto
        {
            ProductPublicId = elegido.Producto.PublicId, Producto = $"{elegido.Producto.Code} · {elegido.Producto.Name}", Unidad = elegido.Producto.BaseUnitCode,
        });
    }

    public Task GuardarComponentesAsync() =>
        Producto is null ? Task.CompletedTask
            : ResultadoAsync(inventario.FijarComponentesAsync(Producto.PublicId,
                new ComponentesRequest(Componentes.Select(c => new ComponentePedidoRequest(c.ProductPublicId, c.Cantidad)).ToList()), _clave),
                "Componentes guardados.");

    private async Task CargarHistorialAsync()
    {
        using var carga = Historial.Iniciar();
        var r = await inventario.HistorialDeGrupoAsync(_id);
        Cambios = r.IsSuccess ? [.. r.Value ?? []] : [];
    }

    public async Task CambiarGrupoAsync()
    {
        if (Producto is null || GrupoNuevo is not { } grupo || string.IsNullOrWhiteSpace(MotivoDeGrupo)) return;
        if (await ResultadoAsync(inventario.CambiarGrupoContableAsync(Producto.PublicId, new CambiarGrupoContableRequest(grupo, FechaEfectiva, MotivoDeGrupo), _clave),
                "Grupo contable cambiado."))
        {
            GrupoNuevo = null;
            FechaEfectiva = null;
            MotivoDeGrupo = null;
        }
    }

    private async Task<bool> ResultadoAsync<T>(Task<ResultadoDeInventario<T>> envio, string exito)
    {
        using var guardado = Guardado.Iniciar();
        var r = await envio;
        if (!r.IsSuccess) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo guardar."); return false; }
        _clave = new ClaveDeOperacion();
        await notification.SuccessAsync(exito);
        await RecargarAsync();
        return true;
    }

    public Task GuardarDatosAsync()
    {
        if (Producto is null) return Task.CompletedTask;
        var (p, f) = (Producto, Formulario);
        return ResultadoAsync(inventario.EditarProductoAsync(p.PublicId, new EditarProductoRequest(
            f.Name.Trim(), f.ShortName, null, f.CategoryPublicId, f.BrandPublicId, f.BaseUnitPublicId, f.AccountingGroupPublicId,
            p.VatSaleTreatment, p.WithholdingConcept?.PublicId, f.Reference, f.Weight, f.Volume,
            AdmiteSeguimiento(f.Kind) && f.TracksLot, AdmiteSeguimiento(f.Kind) && f.TracksSerial, AdmiteSeguimiento(f.Kind) && f.TracksLot && f.TracksExpiry,
            f.IsPurchasable, f.IsSellable, f.Kind == p.Kind ? null : f.Kind, f.PriceEnteredAtSale), _clave), "Datos guardados.");
    }

    public async Task AgregarUnidadAsync()
    {
        if (Producto is null || UnidadNueva is null) { await notification.WarningAsync("Elija la unidad."); return; }
        if (await ResultadoAsync(inventario.AgregarUnidadAlternaAsync(Producto.PublicId, new UnidadAlternaRequest(UnidadNueva.Value, FactorNuevo, UsoNuevo), _clave), "Unidad agregada."))
            UnidadNueva = null;
    }

    public Task RetirarUnidadAsync(UnidadAlternaDto unidad) =>
        Producto is null ? Task.CompletedTask
            : ResultadoAsync(inventario.RetirarUnidadAlternaAsync(Producto.PublicId, unidad.ProductUnitPublicId, new ClaveDeOperacion()), "Unidad retirada.");

    /// <summary>
    /// La casilla «Se vende o compra en varias unidades»: marcarla abre las alternas; quitarla, con alternas, pide confirmar y las
    /// retira todas (el servidor retira también sus precios de todas las listas).
    /// </summary>
    public void CambiarVarias(ChangeEventArgs e)
    {
        var marcada = e.Value is true;
        if (marcada || Producto is null || Producto.Units.Count == 0) { ConVarias = marcada; return; }
        ConVarias = true;
        ConfirmarQuitarVarias = true;
    }

    public async Task QuitarVariasAsync()
    {
        if (Producto is null) return;
        using (Guardado.Iniciar())
        {
            foreach (var unidad in Producto.Units.ToList())
            {
                var r = await inventario.RetirarUnidadAlternaAsync(Producto.PublicId, unidad.ProductUnitPublicId, new ClaveDeOperacion());
                if (!r.IsSuccess) { await notification.ErrorAsync(r.ErrorMessage ?? $"No se pudo retirar {unidad.Unit.Code}."); break; }
            }
        }
        ConVarias = false;
        await RecargarAsync();
        if (!ConVarias) await notification.SuccessAsync("El producto queda sólo con su unidad base.");
    }

    public async Task AgregarCodigoAsync()
    {
        if (Producto is null || string.IsNullOrWhiteSpace(CodigoNuevo)) { await notification.WarningAsync("Escriba el código."); return; }
        if (await ResultadoAsync(inventario.AgregarCodigoDeBarrasAsync(Producto.PublicId, new CodigoDeBarrasRequest(CodigoNuevo.Trim(), EmpaqueNuevo), _clave), "Código agregado."))
            CodigoNuevo = null;
    }

    public Task RetirarCodigoAsync(CodigoDeBarrasDto codigo) =>
        Producto is null ? Task.CompletedTask
            : ResultadoAsync(inventario.RetirarCodigoDeBarrasAsync(Producto.PublicId, codigo.BarcodePublicId, new ClaveDeOperacion()), "Código retirado: queda libre para otro producto.");

    public async Task GuardarImpuestosAsync()
    {
        if (Producto is null) return;
        if (IvaNuevo == TextosDeInventario.TratamientoGravado && TarifaIvaNueva is null) { await notification.WarningAsync("Un producto gravado lleva su tarifa de IVA."); return; }
        // Se conservan los impuestos que no son IVA (Kind 1); el IVA es el de la tarifa elegida.
        var otros = Producto.Taxes.Where(t => t.TaxDefinition.Kind != 1)
            .Select(t => new ImpuestoRequest(t.TaxDefinition.PublicId, t.TaxRate?.PublicId, t.TaxableUnitsPerBaseUnit));
        var iva = IvaNuevo == TextosDeInventario.TratamientoGravado && TarifaIvaNueva is { } tarifa
            ? new[] { new ImpuestoRequest(_impuestoIva, tarifa, null) }
            : [];
        await ResultadoAsync(inventario.FijarImpuestosDelProductoAsync(Producto.PublicId,
            new ImpuestosDelProductoRequest(IvaNuevo, ConceptoNuevo, [.. otros, .. iva]), _clave), "Impuestos guardados.");
    }
}

/// <summary>Lo que se ajusta de una variante antes de generarla.</summary>
public sealed class AjusteDeVariante
{
    public string? Codigo { get; set; }
    public string? Nombre { get; set; }
    public string? CodigoDeBarras { get; set; }
}

/// <summary>Un componente de un combo o un kit, con la cantidad que se está digitando.</summary>
public sealed class ComponenteDelProducto
{
    public Guid ProductPublicId { get; set; }
    public string Producto { get; set; } = "";
    public string Unidad { get; set; } = "";
    public decimal Cantidad { get; set; } = 1m;
}

/// <summary>Los datos del producto que se editan en la pestaña «Datos».</summary>
public sealed class DatosDelProducto
{
    public string Name { get; set; } = "";
    public string? ShortName { get; set; }
    public string? Reference { get; set; }
    public Guid CategoryPublicId { get; set; }
    public Guid? BrandPublicId { get; set; }
    public Guid BaseUnitPublicId { get; set; }
    public Guid? AccountingGroupPublicId { get; set; }
    public decimal? Weight { get; set; }
    public decimal? Volume { get; set; }
    public bool IsPurchasable { get; set; } = true;
    public bool IsSellable { get; set; } = true;
    public bool PriceEnteredAtSale { get; set; }
    public int Kind { get; set; } = 1;
    public bool TracksLot { get; set; }
    public bool TracksSerial { get; set; }
    public bool TracksExpiry { get; set; }
}
