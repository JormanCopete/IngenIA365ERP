using System.Globalization;
using System.Text.Json;
using IngenIA365ERP.Shared.Components.Comunes;
using IngenIA365ERP.Shared.Components.Shared;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Contabilidad;
using IngenIA365ERP.Shared.Services.Nomina;
using IngenIA365ERP.Shared.Services.Security;
using Microsoft.AspNetCore.Components;

namespace IngenIA365ERP.Shared.Components.Contabilidad;

/// <summary>
/// La lógica de la lista de comprobantes: los filtros, el orden y las páginas (en el servidor), las columnas de cada usuario y el Excel. La pantalla
/// (<c>Pages/Contabilidad/Comprobantes.razor</c>) sólo dibuja (feature 036, etapa 4, T435: «partir sin cambiar nada»).
/// </summary>
public sealed class EstadoDeLaListaDeComprobantes(ContabilidadClient contabilidad, PreferenciasClient preferencias, INotificationService notification,
    DescargaDeArchivos descargas, HttpClient http)
{
    public static readonly (string Codigo, string Nombre)[] Modulos = [("CNT", "Contabilidad"), ("NOM", "Nómina"), ("CAR", "Cartera"), ("INV", "Inventario"), ("TES", "Tesorería"), ("REC", "Recaudo"), ("CDT", "CDT"), ("ACT", "Activos fijos"), ("AJU", "Ajustes de cartera")];

    private static readonly Dictionary<string, string> NombresDeOrden = new(StringComparer.Ordinal)
    {
        ["voucher"] = "comprobante", ["type"] = "tipo", ["date"] = "fecha", ["description"] = "descripción", ["origin"] = "origen", ["status"] = "estado",
        ["debit"] = "débitos", ["credit"] = "créditos", ["lines"] = "líneas", ["registeredBy"] = "quién registró", ["registeredAt"] = "fecha de registro",
        ["postedBy"] = "quién contabilizó", ["postedAt"] = "fecha de contabilización",
    };

    /// <summary>Las columnas cuyo ancho se ajusta a su contenido, si se ven (la descripción conserva el suyo y recorta).</summary>
    private static readonly (string Codigo, string Campo)[] Ajustables =
    [
        ("tipo", nameof(ComprobanteResumenDto.VoucherTypeName)), ("origen", nameof(ComprobanteResumenDto.OriginModule)), ("estado", nameof(ComprobanteResumenDto.Status)),
        ("clase", nameof(ComprobanteResumenDto.Kind)), ("creditos", nameof(ComprobanteResumenDto.TotalCredit)), ("lineas", nameof(ComprobanteResumenDto.Lines)),
        ("registro", nameof(ComprobanteResumenDto.RegisteredBy)), ("registradoEl", nameof(ComprobanteResumenDto.RegisteredAt)),
        ("contabilizo", nameof(ComprobanteResumenDto.PostedBy)), ("contabilizadoEl", nameof(ComprobanteResumenDto.PostedAt)),
        ("reversion", nameof(ComprobanteResumenDto.ReversalReference)),
    ];

    private bool _ajustar;

    public EstadoDeCarga Carga { get; } = new();
    public EstadoDeCarga Guardando { get; } = new();
    public EstadoDeCarga Exportando { get; } = new();

    public List<TipoComprobanteDto> Tipos { get; private set; } = [];
    public List<ItemDeCatalogo> Sucursales { get; private set; } = [];
    public PaginaDto<ComprobanteResumenDto>? Pagina { get; private set; }
    public List<string> Columnas { get; private set; } = [.. ColumnasDeComprobantes.PorDefecto];
    public bool VerColumnas { get; set; }
    public bool VerMasFiltros { get; set; }

    public DateOnly? Desde { get; set; } = PrimeroDelMes;
    public DateOnly? Hasta { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public string Tipo { get; set; } = "";
    public string Estado { get; set; } = "";
    public string Origen { get; set; } = "";
    public string Clase { get; set; } = "";
    public string? Texto { get; set; }
    public string? Cuenta { get; set; }
    public string? Usuario { get; set; }
    public string? Cruce { get; set; }
    public long? Numero { get; set; }
    public long? NumeroHasta { get; set; }
    public decimal? ValorDesde { get; set; }
    public decimal? ValorHasta { get; set; }
    public Guid? Sucursal { get; set; }
    public PersonSearchPicker.PersonSearchItem? Tercero { get; set; }

    public int Tamano { get; private set; } = 50;
    public string? Orden { get; private set; }
    public bool Descendente { get; private set; }

    private static DateOnly PrimeroDelMes => new(DateTime.Today.Year, DateTime.Today.Month, 1);

    public int FiltrosAdicionales =>
        new object?[] { Tercero, Vacio(Cuenta), Sucursal, Vacio(Cruce), Numero, NumeroHasta, ValorDesde, ValorHasta, Vacio(Usuario), Vacio(Clase) }.Count(x => x is not null);

    public string NombreDelOrden => Orden is { } o ? NombresDeOrden.GetValueOrDefault(o, o) : "";

    public async Task IniciarAsync()
    {
        var tipos = contabilidad.ListarTiposDeComprobanteAsync(incluirInactivos: true);
        var sucursales = http.TryGetListAsync<ItemDeCatalogo>("/api/core/branches?PageNumber=1&PageSize=500&SortBy=name");
        var guardado = preferencias.LeerDelServidorAsync();
        await Task.WhenAll(tipos, sucursales, guardado);
        Tipos = tipos.Result.IsSuccess ? [.. tipos.Result.Value!] : [];
        Sucursales = sucursales.Result;
        if (guardado.Result.IsSuccess && guardado.Result.Value?.ColumnasComprobantes is { Count: > 0 } guardadas)
            Columnas = [.. ColumnasDeComprobantes.Normalizar(guardadas)];
        await CargarAsync(1);
    }

    private FiltroDeComprobantes Filtro(int pagina) => new(Desde, Hasta, Vacio(Tipo), Vacio(Estado), Vacio(Origen), Numero, pagina, Tamano,
        Tercero?.PublicId, Vacio(Cuenta), Vacio(Texto), Vacio(Usuario), ValorDesde, ValorHasta, Sucursal, Vacio(Cruce), NumeroHasta, Vacio(Clase),
        Orden, Descendente);

    public async Task CargarAsync(int pagina)
    {
        using var carga = Carga.Iniciar();
        var r = await contabilidad.ListarComprobantesAsync(Filtro(pagina));
        if (!r.IsSuccess) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo consultar."); return; }
        Pagina = r.Value;
        _ajustar = true;
    }

    public async Task LimpiarAsync()
    {
        Desde = PrimeroDelMes;
        Hasta = DateOnly.FromDateTime(DateTime.Today);
        Tipo = Estado = Origen = Clase = "";
        Texto = Cuenta = Usuario = Cruce = null;
        Numero = NumeroHasta = null;
        ValorDesde = ValorHasta = null;
        Sucursal = null;
        Tercero = null;
        Orden = null;
        Descendente = false;
        await CargarAsync(1);
    }

    /// <summary>Clic en un encabezado: ordena por esa columna en el servidor; el segundo clic invierte y el tercero vuelve al orden de siempre.</summary>
    public async Task OrdenarAsync(string clave)
    {
        if (Orden != clave) { Orden = clave; Descendente = false; }
        else if (!Descendente) Descendente = true;
        else { Orden = null; Descendente = false; }
        await CargarAsync(1);
    }

    public async Task CambiarTamanoAsync(ChangeEventArgs e)
    {
        if (int.TryParse(e.Value?.ToString(), out var n)) await PorPaginaAsync(n);
    }

    public Task PorPaginaAsync(int tamano)
    {
        Tamano = tamano;
        return CargarAsync(1);
    }

    // ------------------------------------------------------------------------------------- columnas --

    public bool Ve(string codigo) => Columnas.Contains(codigo);

    public void MarcarColumna(string codigo, bool marcada)
    {
        if (marcada && !Columnas.Contains(codigo)) Columnas.Add(codigo);
        if (!marcada) Columnas.Remove(codigo);
        _ajustar = true;
    }

    public void LasDePorDefecto() => Columnas = [.. ColumnasDeComprobantes.PorDefecto];

    public async Task GuardarColumnasAsync()
    {
        using (Guardando.Iniciar())
        {
            var codigos = ColumnasDeComprobantes.Normalizar(Columnas).ToList();
            var r = await preferencias.EstablecerAsync(new Dictionary<string, string?> { ["contabilidad.comprobantes.columnas"] = JsonSerializer.Serialize(codigos) });
            if (!r.IsSuccess) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudieron guardar las columnas."); return; }
            Columnas = codigos;
            VerColumnas = false;
            _ajustar = true;
            await notification.SuccessAsync("Columnas guardadas.");
        }
    }

    /// <summary>Al pintar datos o columnas nuevas, una sola vez: los campos cuyo ancho se ajusta a su contenido. Nulo si no hay nada que ajustar.</summary>
    public string[]? PorAjustar()
    {
        if (!_ajustar) return null;
        _ajustar = false;
        return
        [
            nameof(ComprobanteResumenDto.Number), nameof(ComprobanteResumenDto.Date), nameof(ComprobanteResumenDto.TotalDebit),
            .. Ajustables.Where(c => Ve(c.Codigo)).Select(c => c.Campo),
        ];
    }

    public async Task ExportarAsync()
    {
        using var carga = Exportando.Iniciar();
        var r = await contabilidad.ExportarListaDeComprobantesAsync(Filtro(1));
        if (!r.IsSuccess) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo exportar."); return; }
        await descargas.GuardarAsync(r.Value!.Nombre, r.Value.TipoContenido, r.Value.Contenido);
    }

    // --------------------------------------------------------------------------- leer y nombrar --

    private static string? Vacio(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    public static DateOnly? LeerFecha(ChangeEventArgs e) => DateOnly.TryParse(e.Value?.ToString(), out var d) ? d : null;
    public static long? LeerEntero(ChangeEventArgs e) => long.TryParse(e.Value?.ToString(), out var n) && n > 0 ? n : null;
    public static decimal? LeerValor(ChangeEventArgs e) =>
        decimal.TryParse(e.Value?.ToString(), NumberStyles.Number, CultureInfo.InvariantCulture, out var v) && v >= 0 ? v : null;

    public static string NombreDelEstado(string s) => s switch { "Draft" => "Borrador", "Posted" => "Contabilizado", "Reversed" => "Reversado", _ => s };
    public static string NombreDeLaClase(string s) => s switch { "Regular" => "Normal", "Opening" => "Apertura", "Closing" => "Cierre", "Reversal" => "Reversión", _ => s };
    public static string NombreDelModulo(string modulo) => Modulos.FirstOrDefault(m => m.Codigo == modulo).Nombre ?? modulo;
}
