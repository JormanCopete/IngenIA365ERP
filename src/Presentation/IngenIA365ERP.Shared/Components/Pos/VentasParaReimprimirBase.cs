using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Adjuntos;
using IngenIA365ERP.Shared.Services.FacturacionElectronica;
using IngenIA365ERP.Shared.Services.Http;
using IngenIA365ERP.Shared.Services.Inventario;
using IngenIA365ERP.Shared.Services.Nomina;
using IngenIA365ERP.Shared.Services.Ventas;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace IngenIA365ERP.Shared.Components.Pos;

/// <summary>
/// Las ventas que se vuelven a imprimir: la última de la caja o las que se buscan, en tirilla, carta o la representación de la DIAN. Es la lógica de <see cref="VentasParaReimprimir"/> sin cambiarla, para que la versión con el kit la comparta (feature 036, T451).
/// </summary>
public abstract class VentasParaReimprimirBase : ComponentBase
{
    [Inject] protected VentasClient Ventas { get; set; } = default!;
    [Inject] protected IImpresionDeDocumentos Impresion { get; set; } = default!;
    [Inject] protected INotificationService Notification { get; set; } = default!;
    [Inject] protected DescargaDeArchivos Descargas { get; set; } = default!;
    [Inject] protected AdjuntosClient Adjuntos { get; set; } = default!;
    [Inject] protected IJSRuntime JS { get; set; } = default!;

    /// <summary>Una sola venta (la última de la caja); sin ella, la lista con filtros.</summary>
    [Parameter] public Guid? Documento { get; set; }

    /// <summary>El día de la caja: la lista arranca en esa fecha.</summary>
    [Parameter] public DateOnly? Fecha { get; set; }

    /// <summary>El formato de tirilla de la caja (58 u 80).</summary>
    [Parameter] public int FormatoTirilla { get; set; } = 80;

    /// <summary>El id del primer campo, que el POS enfoca al abrir el diálogo.</summary>
    [Parameter] public string IdDelPrimerCampo { get; set; } = "pos-dialogo";

    /// <summary>Después de imprimir una copia (el POS cierra el diálogo de la última venta).</summary>
    [Parameter] public EventCallback Impreso { get; set; }

    protected enum Copia { Tirilla, Carta, Dian }

    protected const int FormatoCarta = 216;
    protected const int TamanoDePagina = 20;
    protected const string TipoFacturas = "facturas", TipoTodas = "todas", TipoNotas = "notas";

    /// <summary>
    /// Qué clases trae cada tipo (<c>DocumentClass</c>): facturas = factura de venta, factura desde remisiones y documento equivalente POS;
    /// todas = además el comprobante no electrónico; notas = crédito, débito, ajuste del documento equivalente y las de papel.
    /// </summary>
    internal static IReadOnlyList<int> ClasesDe(string tipo) => tipo switch
    {
        TipoTodas => [26, 27, 28, 29],
        TipoNotas => [30, 31, 32, 33, 35],
        _ => [26, 27, 28],
    };

    protected readonly EstadoDeCarga _carga = new(), _impresion = new();
    protected List<ResumenDeVentaDto> _filas = [];
    protected string _tipo = TipoFacturas;
    protected int? _numero;
    protected string? _cliente, _motivo;
    protected DateOnly? _desde, _hasta;
    protected bool _soloMias = true;
    protected int _pagina = 1;
    protected long _total;
    protected Guid? _cargado;
    protected bool _sinConsulta;
    protected bool _iniciado;

    protected int Paginas => (int)Math.Max(1, (_total + TamanoDePagina - 1) / TamanoDePagina);

    protected override async Task OnParametersSetAsync()
    {
        if (Documento is { } id)
        {
            if (_cargado == id) return;
            _cargado = id;
            await BuscarAsync();
            return;
        }
        if (_iniciado) return;
        _iniciado = true;
        _desde = _hasta = Fecha ?? DateOnly.FromDateTime(DateTime.Today);
        await BuscarAsync();
    }

    protected async Task AlPulsarEnFiltroAsync(KeyboardEventArgs e)
    {
        if (e.Key == "Enter") await BuscarDesdeElInicioAsync();
    }

    protected Task BuscarDesdeElInicioAsync()
    {
        _pagina = 1;
        return BuscarAsync();
    }

    protected Task IrAPaginaAsync(int pagina)
    {
        _pagina = Math.Clamp(pagina, 1, Paginas);
        return BuscarAsync();
    }

    protected async Task BuscarAsync()
    {
        using var carga = _carga.Iniciar();
        var filtro = Documento is { } id
            ? new FiltroDeVentas { Document = id, PageSize = 1 }
            : new FiltroDeVentas
            {
                Classes = ClasesDe(_tipo),
                Number = _numero is > 0 ? _numero : null,
                Customer = string.IsNullOrWhiteSpace(_cliente) ? null : _cliente.Trim(),
                From = _desde,
                To = _hasta,
                Mine = _soloMias ? true : null,
                Page = _pagina,
                PageSize = TamanoDePagina,
            };
        var r = await Ventas.ListarDocumentosAsync(filtro);
        _sinConsulta = Documento is not null && r.StatusCode == 403;
        if (!r.IsSuccess || r.Value is null)
        {
            _filas = [];
            _total = 0;
            if (_sinConsulta) return;
            await Notification.ErrorAsync(r.ErrorMessage ?? "No se pudieron consultar las ventas.");
            return;
        }
        _filas = [.. r.Value.Items];
        _total = r.Value.TotalCount;
    }

    protected static string PorQueNoDian(ResumenDeVentaDto d, int? estado) =>
        d.DianPrintable ? "La representación gráfica que validó la DIAN (la misma del correo al comprador)"
        : estado is null ? "No es una venta electrónica"
        : estado is TextosDeFacturacionElectronica.EstadoValidado or TextosDeFacturacionElectronica.EstadoValidadoConNotificaciones
            ? "La representación gráfica todavía se está guardando: intente en un momento"
        : "La DIAN aún no la valida";

    protected async Task ImprimirAsync(Guid documento, string numero, Copia copia)
    {
        using var impresion = _impresion.Iniciar();
        var request = new EntregaRequest(
            TextosDeVentas.NombreDeFormato(copia == Copia.Tirilla ? FormatoTirilla : FormatoCarta),
            Reason: string.IsNullOrWhiteSpace(_motivo) ? null : _motivo.Trim(),
            DianRepresentation: copia == Copia.Dian ? true : null,
            InlinePdf: copia == Copia.Carta ? true : null);
        var r = await Ventas.ReimprimirAsync(documento, request, new ClaveDeOperacion());
        if (!r.IsSuccess || r.Value is null) { await Notification.ErrorAsync(r.ErrorMessage ?? "No se pudo reimprimir."); return; }

        if (r.Value.Ticket is { } tirilla)
        {
            if (!await Impresion.ImprimirAsync(HtmlDeTirilla.Documento(tirilla), numero))
                await Notification.WarningAsync("No se pudo abrir la impresión en este equipo: elija «Carta» para tener el PDF.");
        }
        else if (r.Value.Archivo is { } archivo) await ImprimirPdfAsync(archivo);
        else if (r.Value.Link is { Url: { } url }) await Adjuntos.DescargarAsync(url, $"{numero}.pdf");
        await Impreso.InvokeAsync();
    }

    /// <summary>El PDF se imprime en el acto (descargas.imprimirPdf); si el navegador no deja, se entrega el archivo para imprimirlo desde el visor.</summary>
    protected async Task ImprimirPdfAsync(ArchivoDescargado archivo)
    {
        try
        {
            using var flujo = new MemoryStream(archivo.Contenido);
            using var referencia = new DotNetStreamReference(flujo);
            await JS.InvokeVoidAsync("descargas.imprimirPdf", referencia);
        }
        catch (JSException)
        {
            await Descargas.GuardarAsync(archivo.Nombre, archivo.TipoContenido, archivo.Contenido);
        }
    }
}
