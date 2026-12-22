using IngenIA365ERP.Shared.Components.Comunes;
using IngenIA365ERP.Shared.Configuration;
using IngenIA365ERP.Shared.Models.Contabilidad;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Contabilidad;
using IngenIA365ERP.Shared.Services.Nomina;
using IngenIA365ERP.Shared.Services.Recaudo;
using IngenIA365ERP.Shared.Services.Security;
using IngenIA365ERP.Shared.Services.Teclado;
using Microsoft.AspNetCore.Components;

namespace IngenIA365ERP.Shared.Components.Contabilidad;

/// <summary>
/// La lógica de la ventana del comprobante contable: el documento, los catálogos, la fecha y las teclas. La pantalla
/// (<c>Pages/Contabilidad/Comprobante.razor</c>) sólo dibuja (feature 036, etapa 4, T435: «partir sin cambiar nada»). Sus piezas:
/// <see cref="Guardado"/> (el borrador que se guarda solo), <see cref="Acciones"/> (contabilizar, anular, descartar, imprimir) y
/// <see cref="Equipo"/> (lo que el equipo recuerda). Las líneas llevan la suya, <see cref="EstadoDeLasLineas"/>.
/// </summary>
public sealed class EstadoDelComprobante : IDisposable
{
    /// <summary>Las teclas que la pantalla registra; las atiende <see cref="Comandos"/>.</summary>
    public static readonly string[] TeclasRegistradas =
        ["F2", "F3", "F4", "Ctrl+D", "F6", "F7", "F8", "F9", "F10", "Ctrl+E", "Ctrl+Delete", "Ctrl+P", "Ctrl+Alt+N", "Ctrl+Alt+D", "Ctrl+Alt+B"];

    private readonly ContabilidadClient contabilidad;
    private readonly SesionesClient recaudo;
    private readonly HttpClient http;
    private readonly INotificationService notification;
    private readonly NavigationManager navigation;
    private readonly PermisosDelUsuario permisos;
    private readonly Func<Guid?> _idDeLaRuta;
    private readonly TablaDeComandos _comandosDeEdicion, _comandosDeLectura;
    private Guid? _cargado;
    private bool _enfocarDescripcion, _tipoRecordado;

    /// <param name="idDeLaRuta">El comprobante de la ruta en ese momento: cambia al guardar el borrador por primera vez.</param>
    /// <param name="redibujar">Vuelve a pintar la pantalla, desde cualquier hilo.</param>
    public EstadoDelComprobante(ContabilidadClient contabilidad, SesionesClient recaudo, HttpClient http, INotificationService notification, NavigationManager navigation,
        DescargaDeArchivos descargas, PermisosDelUsuario permisos, MemoriaDelComprobante equipo, PreferenciasClient preferencias, Func<Guid?> idDeLaRuta, Func<Task> redibujar)
    {
        (this.contabilidad, this.recaudo, this.http, this.notification, this.navigation, this.permisos) = (contabilidad, recaudo, http, notification, navigation, permisos);
        _idDeLaRuta = idDeLaRuta;
        Equipo = equipo;
        Vista = new VistaDelComprobante(preferencias, notification);
        Guardado = new GuardadoDelBorrador(this, contabilidad, notification, navigation, redibujar);
        Acciones = new AccionesDelComprobante(this, contabilidad, notification, navigation, descargas);
        _comandosDeEdicion = ArmarComandosDeEdicion();
        _comandosDeLectura = new TablaDeComandos([new("Ctrl+P", "imprimir", Acciones.ImprimirAsync, () => Id is not null)]);
    }

    public EstadoDeCarga Carga { get; } = new();
    public GuardadoDelBorrador Guardado { get; }
    public AccionesDelComprobante Acciones { get; }
    public MemoriaDelComprobante Equipo { get; }
    public VistaDelComprobante Vista { get; }

    public Guid? Id => _idDeLaRuta();
    public ComprobanteModelo Modelo { get; private set; } = new();
    public ComprobanteDto? Documento { get; private set; }
    public AjustesDeDigitacionDto Ajustes { get; private set; } = AjustesDeDigitacionDto.PorDefecto;
    public List<ErrorDeLineaDto> Errores { get; set; } = [];
    public List<TipoComprobanteDto> Tipos { get; private set; } = [];
    public List<ItemDeCatalogo> Sucursales { get; private set; } = [];
    public List<ItemDeCatalogo> Centros { get; private set; } = [];
    public List<TipoCruceDto> TiposDeCruce { get; private set; } = [];
    public bool PuedeCrear { get; private set; }
    public bool PuedeContabilizar { get; private set; }

    /// <summary>Se está guardando, contabilizando o reversando.</summary>
    public bool Trabajando { get; set; }

    /// <summary>El campo donde está el cursor: para F2 y el panel de ayuda.</summary>
    public string Campo { get; set; } = "VoucherType";
    public bool VerErrores { get; set; }
    public bool VentanaDeTipos { get; set; }

    /// <summary>La grilla de líneas; la pone la pantalla al dibujarla.</summary>
    public IGrillaDelComprobante? Lineas { get; set; }

    public bool EsBorrador => Documento is null || Documento.Status == "Draft";
    public bool EsApertura => Documento?.Kind == "Opening";
    public bool SoloLectura => !EsBorrador || (Documento is not null && Documento.Origin.Module != "CNT");
    public DateTime TopeDeApertura { get; private set; } = DateTime.Today.AddYears(1);
    public TablaDeComandos Comandos => SoloLectura ? _comandosDeLectura : _comandosDeEdicion;

    public string Titulo => Documento is not null && !EsBorrador ? $"Comprobante {Documento.Referencia}" : Id is not null ? "Borrador de comprobante" : "Nuevo comprobante";
    public int Paso => string.IsNullOrEmpty(Modelo.TipoCode) || string.IsNullOrWhiteSpace(Modelo.Descripcion) ? 1 : Modelo.LineasAGuardar.Count < 2 ? 2 : Errores.Any(x => x.Bloquea) || Id is null ? 3 : 4;

    /// <summary>Mientras se carga o se guarda no se pulsa nada que escriba (dos contabilizaciones, guardar a medio cargar).</summary>
    public bool Ocupado => Trabajando || Carga.Activa;

    public bool FaltaDescripcion => !SoloLectura && !EsApertura && string.IsNullOrWhiteSpace(Modelo.Descripcion)
        && (Id is not null || Modelo.LineasAGuardar.Count > 0 || Errores.Any(e => e.LineNumber == 0 && e.Field == "Description"));

    /// <summary>
    /// 2026-12-02 (pedido del dueño): la fecha se dice antes de guardar. Futura, o fuera de los períodos contables abiertos que mandó el servidor,
    /// no se contabiliza (el servidor lo rechaza igual: aquí sólo se adelanta). La apertura tiene su propio rango y no pasa por aquí.
    /// </summary>
    public string? AvisoDeFecha
    {
        get
        {
            if (SoloLectura || EsApertura) return null;
            var fecha = DateOnly.FromDateTime(Modelo.Fecha);
            var hoy = Ajustes.Today ?? DateOnly.FromDateTime(DateTime.Today);
            if (fecha > hoy) return $"La fecha {fecha:yyyy-MM-dd} es futura: un comprobante se fecha hasta hoy ({hoy:yyyy-MM-dd}).";
            if (Ajustes.EnPeriodoAbierto(fecha) != false) return null;
            var abiertos = Ajustes.OpenPeriods!;
            if (abiertos.Count == 0) return "No hay ningún período contable abierto: ábralo en Contabilidad › Períodos para poder contabilizar.";
            var lista = string.Join(", ", abiertos.TakeLast(6).Select(p => p.From.Day == 1 && p.To == p.From.AddMonths(1).AddDays(-1)
                ? p.From.ToString("MMM yyyy", CulturaDelProducto.Cultura)
                : $"{p.From:yyyy-MM-dd} a {p.To:yyyy-MM-dd}"));
            return $"La fecha {fecha:yyyy-MM-dd} no cae en un período contable abierto, así que no se puede contabilizar. Abiertos: {lista}{(abiertos.Count > 6 ? " y otros" : "")}.";
        }
    }

    // ------------------------------------------------------------------------------ avisos y columnas --

    /// <summary>La línea en la que se pidió guardar o contabilizar: ahí sí se dice que falta el valor aunque siga activa.</summary>
    public Guid? LineaRevisada { get; set; }

    /// <summary>
    /// 2026-12-21 (pedido del dueño): lo que se señala. Que a la línea le falte el débito o el crédito no se dice mientras se está digitando en
    /// ella, sólo al salir, al guardar o al contabilizar.
    /// </summary>
    public IReadOnlyList<ErrorDeLineaDto> ErroresALaVista => Lineas?.Activa is { Debito: 0m, Credito: 0m } activa && activa.Clave != LineaRevisada
        ? [.. Errores.Where(e => e.LineNumber != Lineas.NumeroActivo || e.Code != "Accounting.Line.AmountInvalid")]
        : Errores;

    /// <summary>Un renglón de la franja de avisos: a qué línea (0 = al comprobante) y campo lleva, y qué dice.</summary>
    public sealed record Aviso(int Linea, string Campo, string Texto, bool Bloquea)
    {
        public string Lugar => Linea == 0 ? "Comprobante" : AyudaDelComprobante.Columna(Campo) is { } columna ? $"Línea {Linea} · {columna}" : $"Línea {Linea}";
    }

    /// <summary>Todo lo que hay que decir, en un solo sitio: la fecha, lo del comprobante y lo de cada línea.</summary>
    public IReadOnlyList<Aviso> Avisos
    {
        get
        {
            var avisos = new List<Aviso>();
            var fecha = AvisoDeFecha;
            if (fecha is not null) avisos.Add(new(0, "Date", fecha, true));
            avisos.AddRange(ErroresALaVista.Where(e => fecha is null || e.LineNumber > 0 || e.Field != "Date").OrderBy(e => e.LineNumber)
                .Select(e => new Aviso(e.LineNumber, e.Field, e.Message, e.Bloquea)));
            return avisos;
        }
    }

    /// <summary>El aviso del campo donde está el cursor, si lo tiene; si no, el primero.</summary>
    public Aviso? AvisoQueSeLee
    {
        get
        {
            var avisos = Avisos;
            var linea = Campo is "VoucherType" or "Date" or "Description" ? 0 : Lineas?.NumeroActivo ?? 0;
            return avisos.FirstOrDefault(a => a.Linea == linea && (a.Campo == Campo || (Campo == "Amount" && a.Campo is "Debit" or "Credit"))) ?? avisos.FirstOrDefault();
        }
    }

    /// <summary>Lleva el cursor al campo del aviso.</summary>
    public Task IrAlAvisoAsync(Aviso aviso) => aviso switch
    {
        { Linea: > 0 } => Lineas?.IrAlCampoAsync(aviso.Linea, aviso.Campo) ?? Task.CompletedTask,
        { Campo: "Date" } => Equipo.LlamarAsync("ingeniaTeclado.enfocarPrimero", ".encabezado-comprobante .e-date-wrapper"),
        { Campo: "Description" } => Equipo.LlamarAsync("ingeniaTeclado.enfocar", "#comprobante-descripcion"),
        _ => Lineas?.EnfocarPrimeraAsync() ?? Task.CompletedTask,
    };

    private VistaDeDigitacion.Contenido LoQueHay => new(Modelo.Lineas, ErroresALaVista, [.. Sucursales.Select(s => s.PublicId)], [.. Centros.Select(c => c.PublicId)],
        Ajustes.ProposedBranchPublicId);

    public IReadOnlySet<string> ColumnasALaVista => VistaDeDigitacion.Visibles(Vista.Elegidas, LoQueHay);

    /// <summary>Las columnas y el detalle (en la línea, con botón u oculto) como se dibujan.</summary>
    public ColumnasDeLaGrilla Columnas => ColumnasDeLaGrilla.De(ColumnasALaVista, VistaDeDigitacion.DetalleQueSeVe(Vista.Detalle, LoQueHay));

    private TablaDeComandos ArmarComandosDeEdicion() => new(
    [
        new("F2", "buscar", BuscarAsync),
        new("F3", "línea nueva", () => Lineas?.NuevaLineaAsync() ?? Task.CompletedTask),
        // 2026-11-23 (decisión del dueño): F4 es «tercero» en todas las ventanas transaccionales; duplicar pasa a Ctrl+D.
        new("F4", "tercero", () => Lineas?.BuscarTerceroAsync() ?? Task.CompletedTask, () => Lineas is not null),
        new("Ctrl+D", "duplicar", () => Lineas?.DuplicarAsync() ?? Task.CompletedTask, () => Lineas?.HayActiva == true, PorQueNo: () => "Elija primero una línea."),
        new("F6", "balancear", () => Lineas?.BalancearAsync() ?? Task.CompletedTask, () => Lineas?.HayActiva == true, PorQueNo: () => "Elija primero la línea que cuadra."),
        new("Ctrl+Delete", "quitar líneas", () => Lineas?.QuitarSeleccionAsync() ?? Task.CompletedTask, () => Lineas?.HayActiva == true || Lineas?.Seleccionadas > 0,
            TeclaVisible: "Ctrl+Supr", PorQueNo: () => "Elija primero las líneas: clic, Shift+clic o Ctrl+clic en el número."),
        // 2026-12-02: F7 y F8 abren las ventanas con saldo de la línea activa.
        new("F7", "terceros con saldo", () => Lineas?.TercerosConSaldoAsync() ?? Task.CompletedTask,
            () => Lineas?.Activa?.Cuenta is { RequiresThirdParty: true }, PorQueNo: () => "Elija una línea cuya cuenta exija tercero."),
        new("F8", "documentos cruce", () => Lineas?.DocumentosCruceAsync() ?? Task.CompletedTask,
            () => Lineas?.Activa is { Cuenta.RequiresCrossDocument: true, Tercero: not null },
            PorQueNo: () => "Elija una línea cuya cuenta exija documento cruce y ya tenga tercero."),
        new("Ctrl+E", "detalle", () => Lineas?.DetalleAsync() ?? Task.CompletedTask, () => Lineas?.HayActiva == true, PorQueNo: () => "Elija primero una línea."),
        // F9 y F10 son los botones principales del pie: siguen como teclas pero no se repiten en la barra (2026-12-02, pedido del dueño).
        new("F9", "guardar borrador", Guardado.GuardarAsync, () => PuedeCrear && !Ocupado, PorQueNo: () => PuedeCrear ? null : "No tiene el permiso de digitar comprobantes.",
            EnBarra: false),
        new("F10", "contabilizar", Acciones.ContabilizarAsync, () => PuedeContabilizar && !Ocupado && AvisoDeFecha is null,
            PorQueNo: () => !PuedeContabilizar ? "No tiene el permiso de contabilizar: guarde el borrador (F9) y otra persona lo contabiliza." : AvisoDeFecha,
            EnBarra: false),
        new("Ctrl+P", "imprimir", Acciones.ImprimirAsync, () => Id is not null || Acciones.Ultimo is not null, PorQueNo: () => "Guarde primero el borrador (F9)."),
    ]);

    // ------------------------------------------------------------------------------------------ abrir --

    /// <summary>Una vez, al entrar: los catálogos, los permisos y los ajustes. Sin comprobante en la ruta deja uno en blanco, o el que legaliza un egreso.</summary>
    public async Task IniciarAsync(Guid? legalizar)
    {
        using var carga = Carga.Iniciar();
        var tipos = contabilidad.ListarTiposDeComprobanteAsync();
        var cruces = contabilidad.ListarTiposDeCruceAsync();
        var sucursales = http.TryGetListAsync<ItemDeCatalogo>("/api/core/branches?PageNumber=1&PageSize=500&SortBy=name");
        var centros = http.TryGetListAsync<ItemDeCatalogo>("/api/core/cost-centers?PageNumber=1&PageSize=500");
        var crear = permisos.TieneAsync("Accounting.Vouchers.Create");
        var contabilizar = permisos.TieneAsync("Accounting.Vouchers.Post");
        await Task.WhenAll(tipos, cruces, sucursales, centros, crear, contabilizar, Vista.LeerAsync());
        PuedeCrear = crear.Result;
        PuedeContabilizar = contabilizar.Result;
        if (PuedeCrear)
        {
            var ajustes = await contabilidad.AjustesDeDigitacionAsync();
            if (ajustes.IsSuccess) Ajustes = ajustes.Value!;
        }
        Tipos = tipos.Result.IsSuccess ? tipos.Result.Value!.Where(t => t.Usage == "Manual").ToList() : [];
        TiposDeCruce = cruces.Result.IsSuccess ? [.. cruces.Result.Value!] : [];
        // Quien tiene el alcance restringido sólo ve sus sucursales; con una sola, queda puesta (pedido del dueño del 2026-11-16).
        var todas = sucursales.Result;
        Sucursales = Ajustes.AllowedBranchPublicIds is { Count: > 0 } permitidas && todas.Any(s => permitidas.Contains(s.PublicId))
            ? todas.Where(s => permitidas.Contains(s.PublicId)).ToList()
            : todas;
        if (Ajustes.ProposedBranchPublicId is null && Sucursales.Count == 1) Ajustes = Ajustes with { ProposedBranchPublicId = Sucursales[0].PublicId };
        Centros = centros.Result;
        if (Id is null) { Nuevo(); _enfocarDescripcion = true; }
        if (Id is null && legalizar is { } egreso && PuedeCrear)
            await LegalizacionDeEgreso.ProponerAsync(egreso, Modelo, Ajustes.ProposedBranchPublicId, recaudo, contabilidad, notification);
    }

    /// <summary>Un comprobante en blanco: el tipo y la fecha del anterior (o el primero y hoy) y una línea con la sucursal propuesta.</summary>
    private void Nuevo()
    {
        var tipo = Acciones.Siguiente?.Tipo is { } t && Tipos.Any(x => x.Code == t) ? t : Tipos.FirstOrDefault()?.Code ?? "";
        Modelo = new ComprobanteModelo { TipoCode = tipo, Fecha = Acciones.Siguiente?.Fecha ?? DateTime.Today };
        Modelo.Lineas.Add(new LineaDeComprobanteModelo { SucursalPublicId = Ajustes.ProposedBranchPublicId });
        Errores = [];
        Guardado.Reiniciar();
        VerErrores = false;
    }

    /// <summary>El comprobante de la ruta ya es éste: no se vuelve a leer al navegar a él, y «nuevo» limpia la ventana.</summary>
    public void DarPorCargado(Guid id) => _cargado = id;

    /// <summary>Abre el comprobante de la ruta, o uno en blanco si se venía de otro; no hace nada si ya está en pantalla.</summary>
    public async Task AbrirAsync()
    {
        if (Id is not { } id)
        {
            if (_cargado is not null) { _cargado = null; Documento = null; Nuevo(); _enfocarDescripcion = true; }
            return;
        }
        if (_cargado == id) return;
        _cargado = id;
        using var carga = Carga.Iniciar();
        var r = await contabilidad.ObtenerComprobanteAsync(id);
        if (!r.IsSuccess) { await notification.ErrorAsync(r.ErrorMessage ?? "No se encontró el comprobante."); navigation.NavigateTo("/contabilidad/comprobantes"); return; }
        Documento = r.Value!;
        // Las reglas de cada cuenta vienen del buscador: sin ellas la grilla no sabría qué exigir.
        var cuentas = new Dictionary<string, CuentaBuscadaDto>();
        foreach (var codigo in Documento.Lines.Select(l => l.AccountCode).Distinct())
        {
            var b = await contabilidad.BuscarCuentasAsync(codigo, "CNT", onlyMovement: false);
            if (b.IsSuccess && b.Value!.FirstOrDefault(c => c.Code == codigo) is { } c) cuentas[codigo] = c;
        }
        Modelo = ComprobanteModelo.Desde(Documento, cuentas);
        Errores = [.. Documento.Errors];
        Guardado.Reiniciar();
        if (EsApertura)
        {
            var apertura = await contabilidad.EstadoDeAperturaAsync();
            if (apertura.IsSuccess) TopeDeApertura = apertura.Value!.MaxDate.ToDateTime(TimeOnly.MinValue);
        }
    }

    // ------------------------------------------------------------------------------ después de pintar --

    /// <summary>
    /// El último tipo digitado en este equipo, si sigue siendo manual: cuando ya llegaron los tipos y sólo en uno nuevo sin digitar. Dice si
    /// cambió algo que pintar.
    /// </summary>
    public async Task<bool> TomarElTipoRecordadoAsync()
    {
        if (_tipoRecordado || Carga.Activa || Tipos.Count == 0) return false;
        _tipoRecordado = true;
        if (Id is not null || Acciones.Siguiente is not null || Modelo.LineasAGuardar.Count > 0) return false;
        if (await Equipo.TipoAsync() is not { } tipo || Tipos.All(t => t.Code != tipo) || tipo == Modelo.TipoCode) return false;
        Modelo.TipoCode = tipo;
        return true;
    }

    /// <summary>Dice una sola vez que el cursor va a la descripción (un comprobante nuevo, ya cargado).</summary>
    public bool TocaLaDescripcion()
    {
        if (!_enfocarDescripcion || Carga.Activa) return false;
        _enfocarDescripcion = false;
        return true;
    }

    // ------------------------------------------------------------------------------- cambios y teclas --

    /// <summary>Lo que avisa teclado.js.</summary>
    public async Task TeclaAsync(string tecla)
    {
        // Los atajos de antes siguen sirviendo (Ctrl+Alt+Supr nunca llegó al navegador: Windows lo toma).
        tecla = tecla switch { "Ctrl+Alt+N" => "F3", "Ctrl+Alt+D" => "Ctrl+D", "Ctrl+Alt+B" => "F6", _ => tecla };
        var r = await Comandos.EjecutarAsync(tecla);
        if (r.Aviso is { } aviso) await notification.WarningAsync(aviso);
    }

    public void CambiarTipo(string? tipo)
    {
        Modelo.TipoCode = tipo ?? "";
        _ = Equipo.RecordarTipoAsync(Modelo.TipoCode);
        Guardado.Cambio();
    }

    public void CambiarDescripcion(string? texto)
    {
        Modelo.Descripcion = texto ?? "";
        Guardado.Cambio();
    }

    /// <summary>F2: en el tipo, su lista o su ventana; en la fecha y la descripción, va a la primera línea; en las líneas, lo del campo.</summary>
    private async Task BuscarAsync()
    {
        if (SoloLectura) return;
        switch (Campo)
        {
            case "VoucherType" when !EsApertura:
                if (Ajustes.BuscaEnVentana) VentanaDeTipos = true;
                else await Equipo.LlamarAsync("ingeniaTeclado.desplegar", "#comprobante-tipo");
                break;
            case "VoucherType" or "Date" or "Description":
                if (Lineas is not null) await Lineas.EnfocarPrimeraAsync();
                break;
            default:
                if (Lineas is not null) await Lineas.BuscarAsync();
                break;
        }
    }

    public async Task TipoDeVentanaAsync(string codigo)
    {
        CambiarTipo(codigo);
        await Equipo.LlamarAsync("ingeniaTeclado.enfocarDespuesDe", "#comprobante-tipo");
    }

    public void Dispose() => Guardado.Dispose();
}
