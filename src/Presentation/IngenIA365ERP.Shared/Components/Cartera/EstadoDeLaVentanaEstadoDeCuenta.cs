using System.Text.Json;
using IngenIA365ERP.Shared.Components.Kit;
using IngenIA365ERP.Shared.Components.Shared;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Cartera;
using IngenIA365ERP.Shared.Services.Contabilidad;
using IngenIA365ERP.Shared.Services.Http;
using IngenIA365ERP.Shared.Services.Nomina;
using IngenIA365ERP.Shared.Services.Reportes;
using IngenIA365ERP.Shared.Services.Security;
using IngenIA365ERP.Shared.Services.Teclado;

namespace IngenIA365ERP.Shared.Components.Cartera;

/// <summary>
/// La lógica de Cartera › Estado de cuenta: la persona, lo que tiene, la vista que cada usuario elige, las secciones por persona, las teclas
/// y lo que se imprime, exporta o envía. La pantalla (<c>Pages/Cartera/EstadoDeCuentaDeLaPersona.razor</c>) sólo dibuja (feature 036,
/// etapa 4: «partir sin cambiar nada»); la versión con el kit (<c>EstadoDeCuentaConElKit/</c>) dibuja sobre esta misma clase. El detalle del
/// producto elegido y la simulación de cancelación van en <see cref="Detalle"/> y <see cref="Simulacion"/>.
/// </summary>
public sealed class EstadoDeLaVentanaEstadoDeCuenta
{
    /// <summary>Las teclas que la pantalla registra; las atiende <see cref="TeclaAsync"/>.</summary>
    public static readonly string[] TeclasRegistradas =
        ["F2", "F3", "Shift+F3", "F4", "F6", "F7", "F8", "F9", "Escape", "Ctrl+ArrowDown", "Ctrl+ArrowUp", "Ctrl+P", "Ctrl+Alt+D", "Ctrl+Alt+E", "Ctrl+Alt+W",
         "Ctrl+Alt+M", "Ctrl+Alt+C", "Ctrl+Alt+S", "Ctrl+Alt+K", "Ctrl+Alt+G", "Ctrl+Alt+O", "Ctrl+Alt+N", "Ctrl+Alt+U"];

    private readonly EstadoDeCuentaDeLaPersonaClient _api;
    private readonly PreferenciasClient _preferencias;
    private readonly PermisosDelUsuario _permisos;
    private readonly DescargaDeArchivos _descargas;
    private readonly IImpresionDeDocumentos _impresion;
    private readonly INotificationService _notification;
    private readonly HashSet<string> _permisosDeSeccion = [];
    private ClaveDeOperacion _claveDeEnvio = new();

    /// <param name="buscarPersona">Lleva el cursor al buscador de personas, que es de la pantalla (F2).</param>
    public EstadoDeLaVentanaEstadoDeCuenta(EstadoDeCuentaDeLaPersonaClient api, CreditosClient creditos, CaptacionesClient captaciones,
        InformesDeCarteraClient informes, IntegracionContableDeCarteraClient contabilidad, PreferenciasClient preferencias, PermisosDelUsuario permisos, DescargaDeArchivos descargas,
        IImpresionDeDocumentos impresion, INotificationService notification, Func<Task> buscarPersona)
    {
        _api = api;
        _preferencias = preferencias;
        _permisos = permisos;
        _descargas = descargas;
        _impresion = impresion;
        _notification = notification;
        Detalle = new(this, creditos, captaciones, informes, contabilidad, permisos, descargas, impresion, notification);
        Simulacion = new(this, api, descargas, impresion, notification);
        Comandos = new TablaDeComandos(
        [
            new("F2", "buscar persona", buscarPersona),
            new("F3", "cuotas pendientes", () => Detalle.AbrirAsync(VistaDelDetalle.Pendientes), () => ConCuotas, PorQueNo: PorQueNoCuotas),
            new("Shift+F3", "cuotas de todas", () => AbrirSeccionAsync("installments"), () => ConEstado && Puede("installments"),
                PorQueNo: () => PorQueNoSeccion("installments")),
            new("F4", "anticipadas / pagadas", () => Detalle.AbrirAsync(VistaDelDetalle.Anticipadas), () => ConCuotas, PorQueNo: PorQueNoCuotas),
            new("F6", "extras", () => Detalle.AbrirAsync(VistaDelDetalle.Extras), () => ConCredito, PorQueNo: PorQueNoCredito),
            new("F7", "plan de pagos", () => Detalle.AbrirAsync(VistaDelDetalle.Plan), () => ConCredito, PorQueNo: PorQueNoCredito),
            new("F8", "movimientos", () => Detalle.AbrirAsync(VistaDelDetalle.Movimientos), () => ConProducto, PorQueNo: PorQueNoProducto),
            new("F9", "abrir el producto", AbrirProducto, () => ConProducto, PorQueNo: PorQueNoProducto),
            new("Ctrl+Alt+S", "simular cancelación", Simulacion.Abrir, () => Simulacion.Simulables.Count > 0,
                PorQueNo: () => Cuenta is null ? "Consulte primero a una persona." : "La persona no tiene créditos vigentes como deudora."),
            new("Ctrl+Alt+K", "circulares de cobro", () => AbrirSeccionAsync("messages"), () => ConEstado && Puede("messages"), PorQueNo: () => PorQueNoSeccion("messages")),
            new("Ctrl+Alt+G", "gestiones de cobranza", () => AbrirSeccionAsync("collection-actions"), () => ConEstado && Puede("collection-actions"),
                PorQueNo: () => PorQueNoSeccion("collection-actions")),
            new("Ctrl+Alt+O", "solicitudes", () => AbrirSeccionAsync("applications"), () => ConEstado && Puede("applications"), PorQueNo: () => PorQueNoSeccion("applications")),
            new("Ctrl+Alt+N", "novedades", () => AbrirSeccionAsync("novelties"), () => ConEstado && Puede("novelties"), PorQueNo: () => PorQueNoSeccion("novelties")),
            new("Ctrl+Alt+U", "cupo", () => AbrirSeccionAsync("credit-limits"), () => ConEstado && Puede("credit-limits"), PorQueNo: () => PorQueNoSeccion("credit-limits")),
            new("Ctrl+P", "imprimir", ImprimirAsync, () => ConEstado, TeclaVisible: "Ctrl+P"),
            new("Ctrl+Alt+D", "PDF", () => DescargarAsync("pdf"), () => ConEstado),
            new("Ctrl+Alt+E", "Excel", () => DescargarAsync("xlsx"), () => ConEstado),
            new("Ctrl+Alt+W", "Word", () => DescargarAsync("docx"), () => ConEstado),
            new("Ctrl+Alt+M", "enviar por correo", EnviarPorCorreoAsync, () => ConEstado && PuedeEnviar,
                PorQueNo: () => Cuenta is null ? "Consulte primero a una persona." : PuedeEnviar ? null : "No tiene el permiso de emitir documentos de Cartera."),
            new("Ctrl+Alt+C", "vista", () => { AbrirVista(); return Task.CompletedTask; }),
            ComandoDeTeclado.Pista("Ctrl+↓↑", "elegir producto"),
        ]);
    }

    public EstadoDeCarga Carga { get; } = new();
    public EstadoDeCarga Guardando { get; } = new();
    public EstadoDeCarga CargaDeSeccion { get; } = new();

    /// <summary>El detalle del producto elegido: sus cuotas, su plan y sus movimientos (F3, F4, F6, F7 y F8).</summary>
    public DetalleDelProductoElegido Detalle { get; }

    /// <summary>Cuánto paga para cancelar sus créditos en una fecha (Ctrl+Alt+S).</summary>
    public SimulacionDeCancelacion Simulacion { get; }

    public TablaDeComandos Comandos { get; }

    public PersonSearchPicker.PersonSearchItem? Persona { get; private set; }
    public EstadoDeCuentaDeLaPersonaDto? Cuenta { get; private set; }
    public ProductoDelEstadoDeCuentaDto? Elegido { get; private set; }

    /// <summary>El producto que F9 abrió por dentro.</summary>
    public ProductoDelEstadoDeCuentaDto? ProductoAbierto { get; set; }

    public DateOnly? Fecha { get; set; }
    public bool IncluirCerrados { get; set; }
    public bool PuedeEnviar { get; private set; }

    public bool MostrarVista { get; set; }
    public List<string> Columnas { get; private set; } = [.. ColumnasDelEstadoDeCuenta.PorDefecto];
    public List<string> ColumnasEnEdicion { get; set; } = [];
    public string Tamano { get; private set; } = "normal";
    public string TamanoEnEdicion { get; set; } = "normal";
    public bool Decimales { get; private set; }
    public bool DecimalesEnEdicion { get; set; }

    // 2026-12-17 (pedido del dueño): el PDF y el Word llevan sus propias columnas, las que caben en la hoja; el Excel y Ctrl+P, las de la pantalla.
    public List<string> ColumnasDeLaHoja { get; private set; } = [.. HojaDelEstadoDeCuenta.PorDefecto];
    public List<string> ColumnasDeLaHojaEnEdicion { get; private set; } = [];
    public string Hoja { get; private set; } = HojaDelEstadoDeCuenta.Vertical;
    public string HojaEnEdicion { get; private set; } = HojaDelEstadoDeCuenta.Vertical;

    /// <summary>2026-12-17 (pedido del dueño): el texto que cierra lo que se imprime, descarga o envía. Es de esta persona: al cambiarla se borra, y no se guarda.</summary>
    public string? Texto { get; set; }

    public string? Seccion { get; set; }
    public TablaReporteDto? TablaDeSeccion { get; private set; }

    /// <summary>Un valor en pesos como lo quiere ver el usuario: sin símbolo, con o sin centavos.</summary>
    public string V(decimal valor) => FormatoDelEstadoDeCuenta.Valor(valor, Decimales);

    public string V(decimal? valor) => FormatoDelEstadoDeCuenta.Valor(valor, Decimales);

    /// <summary>Lo mismo que <see cref="V"/> para una columna del kit: con o sin centavos, como lo eligió el usuario.</summary>
    public FormatoDeColumna Pesos => Decimales ? FormatoDeColumna.Dinero : FormatoDeColumna.Entero;

    public IReadOnlyList<ColumnasDelEstadoDeCuenta.Columna> Visibles => ColumnasDelEstadoDeCuenta.Elegidas(Columnas);

    public IReadOnlyList<ProductoDelEstadoDeCuentaDto> Productos => Cuenta?.Productos
        .OrderBy(p => p.EsCredito ? 0 : 1).ThenBy(p => p.Rol).ThenBy(p => p.Numero, StringComparer.Ordinal).ToList() ?? [];

    public bool ConProducto => Elegido is not null;
    public bool ConCredito => Elegido is { EsCredito: true };

    /// <summary>2026-11-17: el elegido tiene cuotas: un crédito o una cuenta de aportes, de ahorro permanente o contractual.</summary>
    public bool ConCuotas => Elegido is { } p && (p.EsCredito || TieneCuotas(p));

    public static bool TieneCuotas(ProductoDelEstadoDeCuentaDto p) =>
        !p.EsCredito && p.Naturaleza is "Aportes" or "Ahorro permanente" or "Ahorro contractual";

    public string? PorQueNoCuotas() => Elegido is { } p && !ConCuotas
        ? $"{p.Naturaleza} no tiene cuotas: se ven sus movimientos (F8)." : PorQueNoProducto();
    public bool ConEstado => Cuenta is not null;

    public string TituloDeSeccion => EstadoDeCuentaDeLaPersonaClient.Secciones.FirstOrDefault(s => s.Codigo == Seccion).Titulo ?? "";

    /// <summary>Los permisos del usuario y la vista que guardó.</summary>
    public async Task IniciarAsync()
    {
        PuedeEnviar = await _permisos.TieneAsync("Lending.Documents.Issue");
        foreach (var (codigo, _, permiso) in EstadoDeCuentaDeLaPersonaClient.Secciones)
            if (await _permisos.TieneAsync(permiso)) _permisosDeSeccion.Add(codigo);
        var preferencias = await _preferencias.LeerDelServidorAsync();
        if (preferencias.IsSuccess && preferencias.Value is { } p)
        {
            if (p.ColumnasEstadoDeCuenta is { Count: > 0 } guardadas) Columnas = [.. ColumnasDelEstadoDeCuenta.Elegidas(guardadas).Select(c => c.Codigo)];
            Tamano = p.TamanoTextoEstadoDeCuenta;
            Decimales = p.DecimalesEstadoDeCuenta;
            Hoja = p.HojaEstadoDeCuenta;
            ColumnasDeLaHoja = [.. HojaDelEstadoDeCuenta.QueCaben(p.ColumnasHojaEstadoDeCuenta, Hoja)];
        }
    }

    public bool Puede(string seccion) => _permisosDeSeccion.Contains(seccion);

    public string? PorQueNoProducto() => Cuenta is null ? "Consulte primero a una persona." : "Elija un producto de la lista.";

    public string? PorQueNoCredito() => Elegido is { EsCredito: false } ? "Aplica a los créditos; de una cuenta se ven sus movimientos (F8)." : PorQueNoProducto();

    public string? PorQueNoSeccion(string seccion) => Cuenta is null ? "Consulte primero a una persona." : Puede(seccion) ? null : "No tiene el permiso para ver esta información.";

    /// <summary>Una tecla de la pantalla, o su botón en la barra de atajos.</summary>
    public async Task TeclaAsync(string tecla)
    {
        switch (tecla)
        {
            case "Escape" when Detalle.Comprobantes.Abierto is not null: Detalle.Comprobantes.Cerrar(); break;
            case "Escape" when Detalle.Ver != VistaDelDetalle.Ninguno: Detalle.Cerrar(); break;
            case "Escape" when Seccion is not null: Seccion = null; break;
            case "Escape" when MostrarVista: MostrarVista = false; break;
            case "Ctrl+ArrowDown": MoverSeleccion(1); break;
            case "Ctrl+ArrowUp": MoverSeleccion(-1); break;
            default:
                var r = await Comandos.EjecutarAsync(tecla);
                if (r.Aviso is { } aviso) await _notification.WarningAsync(aviso);
                break;
        }
    }

    public async Task ElegirPersonaAsync(PersonSearchPicker.PersonSearchItem? persona)
    {
        if (persona?.PublicId != Persona?.PublicId) Texto = null;
        Persona = persona;
        Cuenta = null;
        Elegido = null;
        Simulacion.Olvidar();
        Detalle.Cerrar();
        if (persona is not null) await ConsultarAsync();
    }

    public async Task ConsultarAsync()
    {
        if (Persona is null) return;
        using var carga = Carga.Iniciar();
        var r = await _api.ConsultarAsync(Persona.PublicId, Fecha, IncluirCerrados);
        if (!r.IsSuccess || r.Value is null) { Cuenta = null; await _notification.ErrorAsync(r.ErrorMessage ?? "No se pudo leer el estado de cuenta."); return; }
        Cuenta = r.Value;
        Elegido = Productos.FirstOrDefault(p => p.PublicId == Elegido?.PublicId) ?? Productos.FirstOrDefault();
        if (Detalle.Ver != VistaDelDetalle.Ninguno) await Detalle.CargarAsync();
    }

    public void Elegir(ProductoDelEstadoDeCuentaDto producto) => Elegido = producto;

    public void MoverSeleccion(int paso)
    {
        var lista = Productos;
        if (lista.Count == 0) return;
        var i = Elegido is null ? -1 : lista.ToList().FindIndex(p => p.PublicId == Elegido.PublicId);
        Elegir(lista[Math.Clamp(i + paso, 0, lista.Count - 1)]);
    }

    // ------------------------------------------------------------------------------------- la vista --

    public void AbrirVista()
    {
        ColumnasEnEdicion = [.. Visibles.Select(c => c.Codigo)];
        TamanoEnEdicion = Tamano;
        DecimalesEnEdicion = Decimales;
        ColumnasDeLaHojaEnEdicion = [.. ColumnasDeLaHoja];
        HojaEnEdicion = Hoja;
        MostrarVista = true;
    }

    /// <summary>Marca una columna para la hoja si cabe; la que no cabe no entra.</summary>
    public void MarcarColumnaDeLaHoja(string codigo, bool marcada)
    {
        ColumnasDeLaHojaEnEdicion.Remove(codigo);
        if (marcada && HojaDelEstadoDeCuenta.Cabe(codigo, ColumnasDeLaHojaEnEdicion, HojaEnEdicion)) ColumnasDeLaHojaEnEdicion.Add(codigo);
    }

    /// <summary>Al pasar a una hoja más angosta salen las columnas que ya no caben.</summary>
    public void CambiarHoja(string hoja)
    {
        HojaEnEdicion = hoja;
        if (ColumnasDeLaHojaEnEdicion.Count > 0) ColumnasDeLaHojaEnEdicion = [.. HojaDelEstadoDeCuenta.QueCaben(ColumnasDeLaHojaEnEdicion, hoja)];
    }

    /// <summary>Las columnas de fábrica, en la pantalla y en la hoja.</summary>
    public void ColumnasDeFabrica()
    {
        ColumnasEnEdicion = [.. ColumnasDelEstadoDeCuenta.PorDefecto];
        ColumnasDeLaHojaEnEdicion = [.. HojaDelEstadoDeCuenta.PorDefecto];
    }

    public void MarcarColumna(string codigo, bool marcada)
    {
        if (marcada && !ColumnasEnEdicion.Contains(codigo)) ColumnasEnEdicion.Add(codigo);
        if (!marcada) ColumnasEnEdicion.Remove(codigo);
    }

    public async Task GuardarVistaAsync()
    {
        using var guardando = Guardando.Iniciar();
        var codigos = ColumnasDelEstadoDeCuenta.Elegidas(ColumnasEnEdicion).Select(c => c.Codigo).ToList();
        var deLaHoja = HojaDelEstadoDeCuenta.QueCaben(ColumnasDeLaHojaEnEdicion, HojaEnEdicion).ToList();
        var r = await _preferencias.EstablecerAsync(new Dictionary<string, string?>
        {
            ["cartera.estado-de-cuenta.columnas"] = JsonSerializer.Serialize(codigos),
            ["cartera.estado-de-cuenta.tamano-texto"] = TamanoEnEdicion,
            ["cartera.estado-de-cuenta.decimales"] = DecimalesEnEdicion ? "si" : "no",
            ["cartera.estado-de-cuenta.columnas-hoja"] = JsonSerializer.Serialize(deLaHoja),
            ["cartera.estado-de-cuenta.hoja"] = HojaEnEdicion,
        });
        if (!r.IsSuccess) { await _notification.ErrorAsync(r.ErrorMessage ?? "No se pudo guardar la vista."); return; }
        Columnas = codigos;
        Tamano = TamanoEnEdicion;
        Decimales = DecimalesEnEdicion;
        ColumnasDeLaHoja = deLaHoja;
        Hoja = HojaEnEdicion;
        MostrarVista = false;
        await _notification.SuccessAsync("Vista guardada.");
    }

    /// <summary>F9: el producto completo en un popup, con sus pestañas y acciones; el estado de cuenta queda detrás.</summary>
    public Task AbrirProducto()
    {
        ProductoAbierto = Elegido;
        return Task.CompletedTask;
    }

    // ------------------------------------------------------------------------------------- secciones por persona --

    public async Task AbrirSeccionAsync(string seccion)
    {
        if (Cuenta is not { } e) return;
        Seccion = seccion;
        TablaDeSeccion = null;
        using var carga = CargaDeSeccion.Iniciar();
        var r = await _api.SeccionAsync(seccion, e.Persona.PublicId, Fecha);
        if (!r.IsSuccess) { await _notification.ErrorAsync(r.ErrorMessage ?? "No se pudo leer la información."); return; }
        TablaDeSeccion = r.Value;
    }

    public async Task ImprimirSeccionAsync()
    {
        if (Cuenta is not { } e || TablaDeSeccion is not { } t) return;
        if (!await _impresion.ImprimirAsync(ImpresosDelEstadoDeCuenta.Seccion(e, TituloDeSeccion, t), $"{TituloDeSeccion} {e.Persona.Documento}"))
            await _notification.WarningAsync("No se pudo abrir la impresión en este equipo.");
    }

    // ------------------------------------------------------------------------- imprimir, exportar, enviar --

    public async Task ImprimirAsync()
    {
        if (Cuenta is not { } e) return;
        if (!await _impresion.ImprimirAsync(ImpresosDelEstadoDeCuenta.EstadoDeCuenta(e, Visibles, Productos, Decimales, Texto), $"Estado de cuenta {e.Persona.Documento}"))
            await _notification.WarningAsync("No se pudo abrir la impresión en este equipo: use el PDF (Ctrl+Alt+D).");
    }

    /// <summary>El archivo en <c>pdf</c>, <c>docx</c> o <c>xlsx</c>: el Excel con las columnas de la pantalla; los otros, con las de la hoja.</summary>
    public async Task DescargarAsync(string formato)
    {
        if (Cuenta is not { } e) return;
        using var carga = Carga.Iniciar();
        var r = await _api.DescargarAsync(new ExportacionDelEstadoDeCuentaRequest(e.Persona.PublicId, formato, Fecha,
            formato == "xlsx" ? Visibles.Select(c => c.Codigo).ToList() : ColumnasDeLaHoja, IncluirCerrados, Decimales, Hoja == HojaDelEstadoDeCuenta.Horizontal, Texto));
        if (!r.IsSuccess || r.Value is null) { await _notification.ErrorAsync(r.ErrorMessage ?? "No se pudo exportar el estado de cuenta."); return; }
        await _descargas.GuardarAsync(r.Value.Nombre, r.Value.TipoContenido, r.Value.Contenido);
    }

    public async Task EnviarPorCorreoAsync()
    {
        if (Cuenta is not { } e) return;
        if (string.IsNullOrWhiteSpace(e.Persona.Correo))
        {
            await _notification.WarningAsync($"{e.Persona.Nombre} no tiene correo registrado: regístrelo en su ficha antes de enviar el estado de cuenta.");
            return;
        }
        using var carga = Carga.Iniciar();
        var r = await _api.EnviarPorCorreoAsync(new EnvioDelEstadoDeCuentaRequest(e.Persona.PublicId, Fecha, ColumnasDeLaHoja, IncluirCerrados, Decimales,
            Hoja == HojaDelEstadoDeCuenta.Horizontal, Texto), _claveDeEnvio);
        if (!r.IsSuccess || r.Value is null) { await _notification.ErrorAsync(r.ErrorMessage ?? "No se pudo enviar el estado de cuenta."); return; }
        _claveDeEnvio = new();
        await _notification.SuccessAsync($"Estado de cuenta enviado a {r.Value.SentTo}.");
    }
}
