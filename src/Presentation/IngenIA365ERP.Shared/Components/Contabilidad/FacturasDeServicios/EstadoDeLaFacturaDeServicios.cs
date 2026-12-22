using IngenIA365ERP.Shared.Components.Comunes;
using IngenIA365ERP.Shared.Components.Kit;
using IngenIA365ERP.Shared.Components.Shared;
using IngenIA365ERP.Shared.Models.Personas;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Contabilidad;
using IngenIA365ERP.Shared.Services.Http;
using IngenIA365ERP.Shared.Services.Teclado;
using Microsoft.AspNetCore.Components;

namespace IngenIA365ERP.Shared.Components.Contabilidad.FacturasDeServicios;

/// <summary>
/// La lógica de la factura de servicios (feature 039, frente D): leer el XML, las líneas con su cuenta y su centro, las retenciones, el asiento que
/// quedaría y guardar, confirmar, descartar o anular. La pantalla sólo dibuja. El asiento y las propuestas los calcula el servidor. (nuevo)
/// </summary>
public sealed class EstadoDeLaFacturaDeServicios : IDisposable
{
    public const string RutaDeLaLista = "/contabilidad/facturas-de-servicios";

    /// <summary>El tope del archivo que se lee: el del servidor.</summary>
    public const long MaximoDelArchivo = 10 * 1024 * 1024;

    private const int EsperaDelAsiento = 700;

    /// <summary>Las teclas que la pantalla registra; las atiende <see cref="Comandos"/>.</summary>
    public static readonly string[] TeclasRegistradas = ["F2", "F4", "F9", "F10", "Ctrl+Delete", "Escape"];

    private readonly FacturasDeServiciosClient facturas;
    private readonly HttpClient http;
    private readonly INotificationService notification;
    private readonly NavigationManager nav;
    private readonly Func<Func<Task>, Task> invocar;
    private readonly Action redibujar;
    private readonly ClaveDeOperacion _claveGuardar = new(), _claveConfirmar = new(), _claveAnular = new(), _claveDescartar = new();
    private CancellationTokenSource? _espera;
    private bool _cargado;
    private int _cambiosLocales, _cambiosGuardados;

    /// <param name="invocar">El <c>InvokeAsync</c> de la pantalla: el asiento en vivo vuelve por él.</param>
    /// <param name="redibujar">Vuelve a pintar la pantalla cuando el asiento cambia.</param>
    public EstadoDeLaFacturaDeServicios(FacturasDeServiciosClient facturas, HttpClient http, INotificationService notification, NavigationManager nav, Func<Func<Task>, Task> invocar, Action redibujar)
    {
        (this.facturas, this.http, this.notification, this.nav, this.invocar, this.redibujar) = (facturas, http, notification, nav, invocar, redibujar);
        Comandos = ArmarComandos();
        Radian = new RadianDeLaFactura(this, facturas, notification);
        Valores = new ValoresDelProveedor(this, facturas, notification);
    }

    public EstadoDeCarga Carga { get; } = new();
    public EstadoDeCarga Guardado { get; } = new();
    public EstadoDeCarga Leyendo { get; } = new();
    public EstadoDeCarga Proponiendo { get; } = new();
    public TablaDeComandos Comandos { get; }
    public RadianDeLaFactura Radian { get; }
    public ValoresDelProveedor Valores { get; }

    // ------------------------------------------------------------------------------------------------- lo que hay --
    public FacturaDeServiciosDto? Doc { get; private set; }
    public PreparacionDeFacturasDto? Preparacion { get; private set; }
    public IReadOnlyList<ItemDeCatalogo> Centros { get; private set; } = [];
    public IReadOnlyList<ItemDeCatalogo> Sucursales { get; private set; } = [];
    public List<LineaDeServicioEnPantalla> Lineas { get; private set; } = [];
    public List<RetencionEnPantalla> Retenciones { get; private set; } = [];
    public AsientoDeFacturaDto? Asiento { get; private set; }
    public string? ErrorDelAsiento { get; private set; }

    public int Clase { get; set; } = ClasesDeFacturaDeServicios.Factura;
    public PersonSearchPicker.PersonSearchItem? Proveedor { get; private set; }
    public string? Prefijo { get; set; }
    public string? Numero { get; set; }
    public string? Cufe { get; set; }
    public DateOnly? Emision { get; set; }
    public DateOnly? FechaContable { get; set; }
    public DateOnly? Vence { get; set; }
    public bool ACredito { get; set; }
    public bool Autorretenedor { get; set; }
    public Guid? Sucursal { get; set; }
    public string? Municipio { get; set; }
    public string? Descripcion { get; set; }
    public bool Agrupar { get; set; }
    public decimal? DescuentoDeCabecera { get; set; }
    public decimal? CargoDeCabecera { get; set; }
    public decimal? Anticipo { get; set; }

    /// <summary>El valor de la factura; vacío = el que dan las líneas.</summary>
    public decimal? Total { get; set; }
    public CuentaBuscadaDto? CuentaDeDescuento { get; set; }
    public CuentaBuscadaDto? CuentaDeCargo { get; set; }
    public CuentaBuscadaDto? CuentaDeAnticipo { get; set; }
    public FacturaRelacionadaDto? Corregida { get; private set; }

    /// <summary>Documento soporte acumulado de la semana.</summary>
    public bool Semanal { get; set; }

    /// <summary>El motivo de la nota de ajuste, de la lista de la DIAN.</summary>
    public string? MotivoDian { get; set; }

    /// <summary>Lo que se sabe del proveedor elegido: decide si va su factura o un documento soporte.</summary>
    public ProveedorDeFacturaDto? DelProveedor { get; private set; }

    public bool EsSoporte => Clase is ClasesDeFacturaDeServicios.DocumentoSoporte or ClasesDeFacturaDeServicios.NotaDeAjuste;
    public bool EsReemplazo => Doc is { IsReplacement: true };

    // ------------------------------------------------------------------------------------------------ el archivo --
    /// <summary>El XML o el ZIP leído y todavía sin dejar como soporte: se manda al guardar.</summary>
    public (string Nombre, byte[] Contenido)? Archivo { get; private set; }
    public IReadOnlyList<string> AvisosDelXml { get; private set; } = [];
    public string? YaRegistrada { get; private set; }
    public IReadOnlyList<string> NotasDeRetencion { get; private set; } = [];
    private bool _delXml;

    /// <summary>El emisor del XML que no existe: su diálogo se abre con lo que trae la factura.</summary>
    public EmisorDelXmlDto? PorCrear { get; private set; }
    public bool CrearProveedor { get; set; }
    public DatosInicialesDePersona? DatosDelProveedor => PorCrear is not { } e ? null : new()
    {
        DigitoDeVerificacion = e.CheckDigit, Nombre = e.Name, EsJuridica = e.IsCompany, Direccion = e.Address, CiudadPublicId = e.CityPublicId, Telefono = e.Phone, Correo = e.Email,
        ResponsableDeIva = e.ChargesVat, Autorretenedor = e.IsSelfWithholder, GranContribuyente = e.IsLargeContributor, AgenteRetenedorDeIva = e.IsVatWithholdingAgent,
        RegimenSimple = e.IsSimpleTaxRegime, ObligadoAFacturar = true,
    };

    // ----------------------------------------------------------------------------------------------- las ventanas --
    public bool BuscarProveedor { get; set; }
    public bool PedirMotivo { get; set; }
    public string? Motivo { get; set; }
    public DateOnly? FechaDeAnulacion { get; set; }
    public bool PedirDescarte { get; set; }
    public LineasDeDocumento<LineaDeServicioEnPantalla>? Grilla { get; set; }
    public AvisoDeCambiosSinGuardar? AvisoDeSalida { get; set; }

    /// <summary>La pone la pantalla: avisa y devuelve true si un valor escrito no se entendió.</summary>
    public Func<Task<bool>>? FaltaCorregir { get; set; }

    public bool Editable => Doc is null or { Status: "Draft" };
    public bool Confirmada => Doc is { Status: "Confirmed" };
    public bool EsNota => ClasesDeFacturaDeServicios.EsNota(Clase);
    public bool NumeraElProveedor => ClasesDeFacturaDeServicios.NumeraElProveedor(Clase);
    public bool HayCambios => _cambiosLocales != _cambiosGuardados;
    private bool HayVentanaAbierta => BuscarProveedor || PedirMotivo || PedirDescarte || CrearProveedor || Radian.Mostrar || Valores.Mostrar;

    public string Titulo => Doc is null
        ? Clase switch { ClasesDeFacturaDeServicios.NotaCredito => "Nota crédito del proveedor", ClasesDeFacturaDeServicios.NotaDeAjuste => "Nota de ajuste al documento soporte", ClasesDeFacturaDeServicios.DocumentoSoporte => "Documento soporte", _ => "Factura de servicios" }
        : $"{ClasesDeFacturaDeServicios.Texto(Doc.Kind)} {(string.IsNullOrWhiteSpace(Doc.DisplayNumber) ? "(sin número)" : Doc.DisplayNumber)} · {ClasesDeFacturaDeServicios.Estado(Doc.Status)}";

    /// <summary>Lo que impide confirmar, según el servidor.</summary>
    public IReadOnlyList<FaltaDeFacturaDto> Faltas => Asiento?.Issues ?? [];

    private TablaDeComandos ArmarComandos() => new(
    [
        new("F2", "agregar línea", AgregarLinea, () => Editable && !HayVentanaAbierta),
        new("F4", "proveedor", () => { BuscarProveedor = true; return Task.CompletedTask; }, () => Editable && Corregida is null && !HayVentanaAbierta),
        new("F9", "guardar", () => GuardarAsync(), () => Editable && !Guardado.Activa && !HayVentanaAbierta),
        new("F10", "confirmar", ConfirmarAsync, () => Editable && !EsReemplazo && Lineas.Count > 0 && !Guardado.Activa && !HayVentanaAbierta,
            PorQueNo: () => Editable && Lineas.Count == 0 ? "Lea el XML o agregue una línea." : null),
        new("Ctrl+Delete", "quitar línea", () => Grilla?.QuitarActivaAsync() ?? Task.CompletedTask, () => Editable && Grilla?.LineaActiva is >= 0,
            TeclaVisible: "Ctrl+Supr", PorQueNo: () => Editable ? "Elija primero una línea." : null),
        new("Escape", "volver a la lista", () => { nav.NavigateTo(RutaDeLaLista); return Task.CompletedTask; }, () => !HayVentanaAbierta, TeclaVisible: "Esc"),
    ]);

    // ------------------------------------------------------------------------------------------------------ abrir --

    /// <summary>Abre la factura de la ruta, una nueva, o la nota crédito de <paramref name="corrige"/>; no hace nada si ya es la que está en pantalla.</summary>
    public async Task AbrirAsync(Guid? id, Guid? corrige = null)
    {
        if (_cargado && Doc?.PublicId == id && (id is not null || Corregida?.PublicId == corrige)) return;
        using var carga = Carga.Iniciar();
        if (!_cargado)
        {
            var preparacion = await facturas.PreparacionAsync();
            if (!preparacion.IsSuccess) await notification.ErrorAsync(preparacion.ErrorMessage ?? "No se pudo leer la configuración de las facturas de servicios.");
            Preparacion = preparacion.Value;
            Centros = await http.TryGetListAsync<ItemDeCatalogo>("/api/core/cost-centers?PageNumber=1&PageSize=500");
            Sucursales = await http.TryGetListAsync<ItemDeCatalogo>("/api/core/branches?PageNumber=1&PageSize=500&SortBy=name");
            _cargado = true;
        }
        if (id is { } existente) await CargarAsync(existente);
        else
        {
            Vaciar();
            if (corrige is { } original) await EmpezarNotaAsync(original);
        }
    }

    private void Vaciar()
    {
        Doc = null; Corregida = null; Proveedor = null; Asiento = null; ErrorDelAsiento = null; Archivo = null; _delXml = false;
        Clase = ClasesDeFacturaDeServicios.Factura;
        Prefijo = Numero = Cufe = Municipio = Descripcion = null;
        Emision = FechaContable = Preparacion?.Today ?? DateOnly.FromDateTime(DateTime.Today);
        Vence = null; ACredito = true; Autorretenedor = Agrupar = false; Sucursal = null;
        DescuentoDeCabecera = CargoDeCabecera = Anticipo = Total = null;
        CuentaDeDescuento = CuentaDeCargo = CuentaDeAnticipo = null;
        Lineas = []; Retenciones = []; AvisosDelXml = []; NotasDeRetencion = []; YaRegistrada = null; PorCrear = null;
        Semanal = false; MotivoDian = null; DelProveedor = null;
        _cambiosGuardados = _cambiosLocales;
    }

    public async Task CargarAsync(Guid id)
    {
        var r = await facturas.ObtenerAsync(id);
        if (!r.IsSuccess || r.Value is not { } d) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo consultar la factura."); return; }
        Poner(d);
        if (Editable) await VerAsientoAsync();
    }

    private void Poner(FacturaDeServiciosDto d)
    {
        if (Doc?.PublicId != d.PublicId && Doc is not null) (Archivo, AvisosDelXml, YaRegistrada, NotasDeRetencion, Asiento) = (null, [], null, [], null);
        Doc = d;
        Clase = ClasesDeFacturaDeServicios.Desde(d.Kind);
        Proveedor = new() { PublicId = d.SupplierPublicId, IdentificationNumber = d.SupplierTaxId, FullName = d.SupplierName };
        (Prefijo, Numero, Cufe, Emision, FechaContable, Vence, ACredito) = (d.Prefix, d.Number, d.Cufe, d.IssueDate, d.PostingDate, d.DueDate, d.IsCredit);
        (Autorretenedor, Sucursal, Municipio, Descripcion, Agrupar) = (d.SupplierIsSelfWithholder, d.BranchPublicId, d.MunicipalityDaneCode, d.Description, d.GroupEntryLines);
        (DescuentoDeCabecera, CargoDeCabecera, Anticipo, Total) = (Nulo(d.HeaderDiscount), Nulo(d.HeaderCharge), Nulo(d.Prepaid), d.DeclaredTotal);
        (CuentaDeDescuento, CuentaDeCargo, CuentaDeAnticipo) = (d.DiscountAccount?.ParaElBuscador(), d.ChargeAccount?.ParaElBuscador(), d.PrepaidAccount?.ParaElBuscador());
        _delXml = d.Source == "Xml";
        Corregida = d.Corrects;
        (Semanal, MotivoDian) = (d.PeriodFrom is not null, d.CorrectionConceptCode);
        if (DelProveedor?.PublicId != d.SupplierPublicId) DelProveedor = null;
        Lineas = [.. d.Lines.OrderBy(l => l.LineNumber).Select(LineaDeServicioEnPantalla.Desde)];
        Retenciones = [.. d.Withholdings.Select(RetencionEnPantalla.Desde)];
        PorCrear = null;
        _cambiosGuardados = _cambiosLocales;
    }

    private static decimal? Nulo(decimal v) => v == 0m ? null : v;

    /// <summary>La nota crédito parte de la factura: el mismo proveedor, las mismas cuentas y sus valores, que se bajan si es parcial.</summary>
    private async Task EmpezarNotaAsync(Guid original)
    {
        var r = await facturas.ObtenerAsync(original);
        if (!r.IsSuccess || r.Value is not { } d) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo consultar la factura que se corrige."); return; }
        Poner(d);
        Doc = null;
        _delXml = false;
        Clase = Clase == ClasesDeFacturaDeServicios.DocumentoSoporte ? ClasesDeFacturaDeServicios.NotaDeAjuste : ClasesDeFacturaDeServicios.NotaCredito;
        Corregida = new FacturaRelacionadaDto(d.PublicId, d.Kind, d.DisplayNumber, d.Status, d.Total);
        Prefijo = Numero = Cufe = null;
        Emision = FechaContable = Preparacion?.Today ?? DateOnly.FromDateTime(DateTime.Today);
        Vence = null;
        Semanal = false;
        foreach (var l in Lineas) l.Dia = null;
        Anticipo = null;
        CuentaDeAnticipo = null;
        MarcarCambio();
    }

    // -------------------------------------------------------------------------------------------------- el archivo --

    /// <summary>El servidor lee el XML o el ZIP y devuelve la factura armada; el archivo queda aquí para dejarlo como soporte al guardar.</summary>
    public async Task LeerAsync(string nombre, Stream contenido)
    {
        using var leyendo = Leyendo.Iniciar();
        using var memoria = new MemoryStream();
        try
        {
            await contenido.CopyToAsync(memoria);
        }
        catch (IOException ex)
        {
            await notification.ErrorAsync($"No se pudo leer el archivo: {ex.Message}");
            return;
        }
        var r = await facturas.LeerXmlAsync(nombre, memoria.ToArray(), null);
        if (!r.IsSuccess || r.Value is not { } x) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo leer el archivo."); return; }

        var i = x.Input;
        Archivo = (nombre, memoria.ToArray());
        _delXml = true;
        Clase = i.Kind;
        (Prefijo, Numero, Cufe, Emision, FechaContable, Vence, ACredito, Autorretenedor) = (i.Prefix, i.Number, i.Cufe, i.IssueDate, i.PostingDate, i.DueDate, i.IsCredit, i.SupplierIsSelfWithholder);
        Descripcion = i.Description;
        (DescuentoDeCabecera, CargoDeCabecera, Anticipo, Total) = (Nulo(i.HeaderDiscount), Nulo(i.HeaderCharge), Nulo(i.Prepaid), i.Total);
        Lineas = [.. i.Lines.Select(l => LineaDeServicioEnPantalla.Desde(l, x.Accounts))];
        Retenciones = [];
        AvisosDelXml = x.Warnings;
        YaRegistrada = x.AlreadyRegistered;
        if (i.CorrectsPublicId is { } corrige) await EnlazarCorregidaAsync(corrige);
        else Corregida = null;
        if (x.Supplier.PublicId is { } persona)
        {
            Proveedor = new() { PublicId = persona, IdentificationNumber = x.Supplier.TaxId, FullName = x.Supplier.Name ?? "" };
            PorCrear = null;
        }
        else
        {
            Proveedor = null;
            PorCrear = x.Supplier;
        }
        MarcarCambio();
        if (YaRegistrada is { } registrada) { await notification.WarningAsync(registrada); return; }
        await notification.InfoAsync($"{ClasesDeFacturaDeServicios.Texto(Clase)} {Prefijo}{Numero} leída: {Lineas.Count} línea(s), valor {Total:N2}.");
        if (Proveedor is not null) await ProponerRetencionesAsync();
    }

    private async Task EnlazarCorregidaAsync(Guid id)
    {
        var r = await facturas.ObtenerAsync(id);
        Corregida = r.Value is { } d ? new FacturaRelacionadaDto(d.PublicId, d.Kind, d.DisplayNumber, d.Status, d.Total) : null;
    }

    // ----------------------------------------------------------------------------------- el proveedor y las líneas --

    public async Task CambiarProveedorAsync(PersonSearchPicker.PersonSearchItem? proveedor)
    {
        var otro = proveedor?.PublicId != Proveedor?.PublicId;
        Proveedor = proveedor;
        if (proveedor is not null) PorCrear = null;
        // El autorretenedor lo dice el XML o la ficha: con otro proveedor deja de valer lo que decía el anterior.
        if (otro && !_delXml) Autorretenedor = false;
        MarcarCambio();
        if (!otro || proveedor is null) return;
        await ElegirClaseAsync(proveedor.PublicId);
        await SugerirCuentasAsync();
        if (Lineas.Count > 0) await ProponerRetencionesAsync();
    }

    /// <summary>La clase sale de la ficha del proveedor: el que no factura lleva documento soporte. Lo leído del XML y las notas no cambian de clase.</summary>
    private async Task ElegirClaseAsync(Guid proveedor)
    {
        var r = await facturas.ProveedorAsync(proveedor);
        if (!r.IsSuccess || r.Value is not { } p) { await notification.WarningAsync(r.ErrorMessage ?? "No se pudo consultar si el proveedor factura."); return; }
        DelProveedor = p;
        if (_delXml || EsNota) return;
        Autorretenedor = p.IsSelfWithholder;
        await CambiarClaseAsync(p.IsObligatedToInvoice || !string.IsNullOrWhiteSpace(Cufe) ? ClasesDeFacturaDeServicios.Factura : ClasesDeFacturaDeServicios.DocumentoSoporte);
    }

    /// <summary>Al pasar a documento soporte se quita lo que sólo trae la factura del proveedor: su número, el CUFE y los valores de cabecera.</summary>
    public Task CambiarClaseAsync(int clase)
    {
        if (clase == Clase) return Task.CompletedTask;
        Clase = clase;
        Semanal = clase == ClasesDeFacturaDeServicios.DocumentoSoporte && Preparacion?.WeeklyByDefault == true;
        if (clase == ClasesDeFacturaDeServicios.DocumentoSoporte)
        {
            Prefijo = Numero = Cufe = null;
            DescuentoDeCabecera = CargoDeCabecera = Total = null;
            CuentaDeDescuento = CuentaDeCargo = null;
        }
        MarcarCambio();
        return Task.CompletedTask;
    }

    /// <summary>Las cuentas y los centros de la última vez con este proveedor, sólo en las líneas que no tienen cuenta.</summary>
    public async Task SugerirCuentasAsync()
    {
        var sinCuenta = Lineas.Where(l => l.Cuenta is null && !string.IsNullOrWhiteSpace(l.Descripcion)).ToList();
        if (Proveedor is not { } p || sinCuenta.Count == 0) return;
        var r = await facturas.SugerirCuentasAsync(p.PublicId, [.. sinCuenta.Select(l => l.Descripcion!)]);
        if (!r.IsSuccess || r.Value is null) { await notification.WarningAsync(r.ErrorMessage ?? "No se pudieron proponer las cuentas."); return; }
        var cambio = false;
        foreach (var s in r.Value.Where(s => s.Index >= 0 && s.Index < sinCuenta.Count))
        {
            var l = sinCuenta[s.Index];
            if (s is { Account: null, CostCenterPublicId: null, WithholdingConceptPublicId: null } || l.Cuenta is not null) continue;
            (l.Cuenta, l.CentroPublicId, l.ConceptoPublicId) = (s.Account?.ParaElBuscador(), l.CentroPublicId ?? s.CostCenterPublicId, l.ConceptoPublicId ?? s.WithholdingConceptPublicId);
            cambio = true;
        }
        if (cambio) MarcarCambio();
    }

    public Task AgregarLinea()
    {
        // La línea nueva repite la cuenta y el centro de la anterior: lo usual es que vayan al mismo gasto.
        var anterior = Lineas.LastOrDefault();
        Lineas.Add(new LineaDeServicioEnPantalla { Cuenta = anterior?.Cuenta, CentroPublicId = anterior?.CentroPublicId, ConceptoPublicId = anterior?.ConceptoPublicId });
        Grilla?.EnfocarCelda(Lineas.Count - 1, "descripcion");
        MarcarCambio();
        return Task.CompletedTask;
    }

    /// <summary>Con una sola cuenta de centro único, el centro queda puesto.</summary>
    public void CambiarCuenta(LineaDeServicioEnPantalla linea, CuentaBuscadaDto? cuenta)
    {
        linea.Cuenta = cuenta;
        if (cuenta is { RequiresCostCenter: true } && linea.CentroPublicId is null && Centros.Count == 1) linea.CentroPublicId = Centros[0].PublicId;
        MarcarCambio();
    }

    /// <summary>La cuenta, el centro y el concepto de la línea activa (o de la primera que tenga cuenta) pasan a todas.</summary>
    public async Task UsarLaMismaCuentaAsync()
    {
        var origen = Grilla?.LineaActiva is >= 0 and var i && i < Lineas.Count && Lineas[i].Cuenta is not null ? Lineas[i] : Lineas.FirstOrDefault(l => l.Cuenta is not null);
        if (origen is null) { await notification.WarningAsync("Elija primero la cuenta en una línea."); return; }
        foreach (var l in Lineas) (l.Cuenta, l.CentroPublicId, l.ConceptoPublicId) = (origen.Cuenta, origen.CentroPublicId, origen.ConceptoPublicId);
        MarcarCambio();
    }

    // ------------------------------------------------------------------------------------------------ retenciones --

    public async Task ProponerRetencionesAsync()
    {
        if (Falta() is { } falta) { await notification.WarningAsync(falta); return; }
        using var proponiendo = Proponiendo.Iniciar();
        var r = await facturas.ProponerRetencionesAsync(Pedido() with { Withholdings = [] });
        if (!r.IsSuccess || r.Value is not { } p) { await notification.WarningAsync(r.ErrorMessage ?? "No se pudieron proponer las retenciones."); return; }
        Retenciones = [.. p.Withholdings.Select(RetencionEnPantalla.Desde)];
        NotasDeRetencion = p.Notes;
        MarcarCambio();
    }

    public void AgregarRetencion()
    {
        Retenciones.Add(new RetencionEnPantalla { Base = Lineas.Sum(l => l.Valor) });
        MarcarCambio();
    }

    public void QuitarRetencion(RetencionEnPantalla r)
    {
        Retenciones.Remove(r);
        MarcarCambio();
    }

    // ------------------------------------------------------------------------------------------------- el asiento --

    /// <summary>Cualquier cambio de la pantalla: cuenta y programa el asiento que quedaría.</summary>
    public void MarcarCambio()
    {
        _cambiosLocales++;
        _espera?.Cancel();
        _espera = new CancellationTokenSource();
        var token = _espera.Token;
        _ = invocar(async () =>
        {
            try { await Task.Delay(EsperaDelAsiento, token); }
            catch (TaskCanceledException) { return; }
            await VerAsientoAsync(token);
            redibujar();
        });
    }

    public async Task VerAsientoAsync(CancellationToken ct = default)
    {
        if (Falta() is { } falta) { (Asiento, ErrorDelAsiento) = (null, falta); return; }
        var r = await facturas.VerAsientoAsync(Pedido(), ct);
        if (ct.IsCancellationRequested) return;
        Asiento = r.IsSuccess ? r.Value : null;
        ErrorDelAsiento = r.IsSuccess ? null : r.ErrorMessage ?? "No se pudo calcular el asiento.";
    }

    /// <summary>Lo mínimo para que el servidor pueda armarla; nulo si está.</summary>
    private string? Falta() =>
        Proveedor is null ? "Elija el proveedor."
        : Emision is null || FechaContable is null ? "Escriba la fecha de emisión y la fecha contable."
        : NumeraElProveedor && string.IsNullOrWhiteSpace(Numero) ? "Escriba el número de la factura del proveedor."
        : EsNota && Corregida is null ? "La nota se registra desde la factura que corrige: ábrala y use «Nota crédito»."
        : Lineas.Count == 0 ? "Lea el XML o agregue una línea (F2)."
        : Lineas.FindIndex(l => string.IsNullOrWhiteSpace(l.Descripcion)) is >= 0 and var i ? $"Escriba la descripción de la línea {i + 1}."
        : null;

    public FacturaDeServiciosRequest Pedido() => new()
    {
        Kind = Clase, Source = _delXml ? 2 : 1, SupplierPublicId = Proveedor?.PublicId, Prefix = Vacio(Prefijo), Number = Vacio(Numero), Cufe = Vacio(Cufe),
        IssueDate = Emision ?? default, PostingDate = FechaContable ?? default, DueDate = Vence, IsCredit = ACredito, SupplierIsSelfWithholder = Autorretenedor, BranchPublicId = Sucursal,
        MunicipalityDaneCode = Vacio(Municipio), Description = Vacio(Descripcion), GroupEntryLines = Agrupar, HeaderDiscount = DescuentoDeCabecera ?? 0m, HeaderCharge = CargoDeCabecera ?? 0m,
        Prepaid = Anticipo ?? 0m, Total = Total, DiscountAccountCode = CuentaDeDescuento?.Code, ChargeAccountCode = CuentaDeCargo?.Code, PrepaidAccountCode = CuentaDeAnticipo?.Code,
        CorrectsPublicId = Corregida?.PublicId, CorrectionConceptCode = MotivoDian, IsWeekly = Semanal, Lines = [.. Lineas.Select(l => l.Pedido())], Withholdings = [.. Retenciones.Select(r => r.Pedido())],
    };

    private static string? Vacio(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    // ----------------------------------------------------------------------------- guardar, confirmar, anular --

    public async Task<bool> GuardarAsync(bool silencioso = false)
    {
        if (FaltaCorregir is { } corregir && await corregir()) return false;
        if (Falta() is { } falta) { await notification.WarningAsync(falta); return false; }
        var version = _cambiosLocales;
        using var guardado = Guardado.Iniciar();
        var r = await facturas.GuardarAsync(Doc?.PublicId, Pedido(), _claveGuardar);
        if (!r.IsSuccess || r.Value is not { } g) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo guardar el borrador."); return false; }
        _claveGuardar.Exito();
        var nueva = Doc is null;
        (Asiento, ErrorDelAsiento) = (g.Entry, null);

        // El archivo se manda después: si falla, el borrador ya quedó y se reintenta al volver a guardar.
        if (Archivo is { } a)
        {
            var subido = await facturas.AdjuntarOrigenAsync(g.PublicId, a.Nombre, a.Contenido);
            if (subido.IsSuccess) Archivo = null;
            else await notification.WarningAsync($"El borrador quedó guardado, pero su archivo no se pudo dejar como soporte: {subido.ErrorMessage} Guarde otra vez para reintentar.");
        }
        var leida = await facturas.ObtenerAsync(g.PublicId);
        // Lo que se digitó mientras se guardaba no se pisa con lo guardado.
        if (leida.Value is { } d && _cambiosLocales == version) Poner(d);
        else if (leida.Value is { } d2) Doc = d2;
        _cambiosGuardados = version;
        if (g.AddedToWeekly) await notification.InfoAsync("El proveedor ya tenía un documento soporte de esa semana en borrador: las líneas se agregaron allí.");
        else if (!silencioso) await notification.SuccessAsync("Borrador guardado.");
        if (nueva)
        {
            AvisoDeSalida?.PermitirSalida();
            nav.NavigateTo($"{RutaDeLaLista}/{g.PublicId}", replace: true);
        }
        return true;
    }

    /// <summary>Guarda si hay cambios y confirma: el asiento que se ve es el que se contabiliza.</summary>
    public async Task ConfirmarAsync()
    {
        if (FaltaCorregir is { } corregir && await corregir()) return;
        if ((Doc is null || HayCambios || Archivo is not null) && !await GuardarAsync(true)) return;
        if (Doc is not { } d) return;
        using var guardado = Guardado.Iniciar();
        var r = await facturas.ConfirmarAsync(d.PublicId, _claveConfirmar);
        if (!r.IsSuccess || r.Value is not { } c) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo confirmar la factura."); return; }
        _claveConfirmar.Exito();
        (AvisosDelXml, NotasDeRetencion) = ([], []);
        await CargarAsync(d.PublicId);
        await notification.SuccessAsync(c.Posted ? $"{c.DisplayNumber} confirmada: comprobante {c.Voucher}." : $"{c.DisplayNumber} confirmada.");
        foreach (var aviso in c.Notices ?? []) await notification.InfoAsync(aviso);
    }

    public async Task DescartarAsync()
    {
        if (Doc is not { } d) return;
        using var guardado = Guardado.Iniciar();
        var r = await facturas.DescartarAsync(d.PublicId, _claveDescartar);
        if (!r.IsSuccess) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo descartar el borrador."); return; }
        PedirDescarte = false;
        await notification.SuccessAsync("Borrador descartado: su número queda libre.");
        AvisoDeSalida?.PermitirSalida();
        nav.NavigateTo(RutaDeLaLista);
    }

    public void AbrirMotivo()
    {
        Motivo = null;
        FechaDeAnulacion = Preparacion?.Today;
        PedirMotivo = true;
    }

    public async Task AnularAsync()
    {
        if (Doc is not { } d || string.IsNullOrWhiteSpace(Motivo)) return;
        using var guardado = Guardado.Iniciar();
        var r = await facturas.AnularAsync(d.PublicId, Motivo.Trim(), FechaDeAnulacion, _claveAnular);
        if (!r.IsSuccess || r.Value is not { } a) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo anular la factura."); return; }
        _claveAnular.Exito();
        PedirMotivo = false;
        await CargarAsync(d.PublicId);
        await notification.SuccessAsync(a.PublicId != d.PublicId ? $"Anulado con la nota de ajuste {a.DisplayNumber}." : a.Voucher is { } v ? $"Anulada: su comprobante quedó reversado con {v}." : "Anulada.");
        foreach (var aviso in a.Notices ?? []) await notification.InfoAsync(aviso);
    }

    public void Dispose() => _espera?.Cancel();
}
