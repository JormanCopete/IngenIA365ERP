using System.Globalization;
using IngenIA365ERP.Shared.Components.Comunes;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Adjuntos;
using IngenIA365ERP.Shared.Services.Cartera;
using IngenIA365ERP.Shared.Services.Http;
using IngenIA365ERP.Shared.Services.Nomina;
using IngenIA365ERP.Shared.Services.Pagos;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace IngenIA365ERP.Shared.Components.Cartera;

/// <summary>
/// La lógica de los documentos para firma de una solicitud: qué aplica, los campos que se digitan, generar el juego y descargarlo.
/// <c>DocumentosParaFirmaDeSolicitud.razor</c> y la versión con el kit sólo dibujan (feature 036, T441: «partir sin cambiar nada»).
/// </summary>
public sealed class EstadoDeLosDocumentosParaFirma(DocumentosParaFirmaClient cliente, AdjuntosClient adjuntos, DescargaDeArchivos descargas,
    INotificationService notification)
{
    private ClaveDeOperacion _clave = new();
    private EventCallback _alGenerar;
    private Guid _solicitud;

    public EstadoDeCarga Carga { get; } = new();
    public EstadoDeCarga Generando { get; } = new();
    public EstadoDeCarga Bajando { get; } = new();
    public DocumentosParaFirmaDeSolicitudDto? Documentos { get; private set; }

    /// <summary>Lo que dijo la última generación: los campos que quedaron vacíos y los avisos.</summary>
    public JuegoGeneradoDto? Ultimo { get; private set; }

    /// <summary>Los campos que se digitan, por su código.</summary>
    public Dictionary<string, string?> Valores { get; } = [];

    /// <summary>Toma la solicitud; la lee sólo si es otra.</summary>
    public async Task TomarAsync(Guid solicitud, EventCallback alGenerar)
    {
        _alGenerar = alGenerar;
        if (solicitud == _solicitud) return;
        _solicitud = solicitud;
        await CargarAsync();
    }

    private async Task CargarAsync()
    {
        using var carga = Carga.Iniciar();
        var r = await cliente.DeLaSolicitudAsync(_solicitud);
        if (!r.IsSuccess) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudieron leer los documentos para firma."); return; }
        Documentos = r.Value;
        foreach (var campo in Documentos?.TypedFields ?? [])
            if (!Valores.ContainsKey(campo.Code)) Valores[campo.Code] = campo.DefaultValue;
    }

    /// <summary>Los decimales de un campo de número.</summary>
    public const int DecimalesDeUnNumero = 4;

    /// <summary>El valor de un campo de dinero o de número, leído con la regla de todas las pantallas; nulo si no se entiende.</summary>
    public static decimal? Numero(string? texto) => LecturaDeValor.Leer(texto, DecimalesDeUnNumero, permiteNegativos: true).Valor;

    /// <summary>
    /// Un campo de número se imprime tal como está escrito. Si el valor propuesto se vería distinto en un campo de número («150.000» se vería 150), va
    /// como texto, para que quien genera vea lo que sale en el papel.
    /// </summary>
    public static bool SeVeComoSeImprime(string? propuesto) =>
        string.IsNullOrWhiteSpace(propuesto) || Numero(propuesto)?.ToString("G29", CultureInfo.InvariantCulture) == propuesto.Trim().Replace(',', '.');

    /// <summary>Una fecha como la lee el servidor: año-mes-día o día/mes/año, nunca mes/día.</summary>
    public static DateOnly? Fecha(string? texto) =>
        DateOnly.TryParseExact(texto?.Trim(), ["yyyy-MM-dd", "dd/MM/yyyy", "d/M/yyyy"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var f) ? f : null;

    public string? Valor(string codigo) => Valores.TryGetValue(codigo, out var v) ? v : null;

    public async Task GenerarAsync()
    {
        using var generando = Generando.Iniciar();
        var r = await cliente.GenerarAsync(_solicitud, Valores, _clave);
        if (!r.IsSuccess) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudieron generar los documentos."); return; }
        _clave = new ClaveDeOperacion();
        Ultimo = r.Value;
        await notification.SuccessAsync("Documentos generados. Descárguelos, imprímalos y hágalos firmar.");
        await CargarAsync();
        await _alGenerar.InvokeAsync();
        if (r.Value?.Set is { } juego) await DescargarAsync(juego);
    }

    public async Task DescargarAsync(JuegoDeFirmaDto juego)
    {
        using var bajando = Bajando.Iniciar();
        var enlace = await adjuntos.EnlaceDeDescargaAsync(juego.AttachmentPublicId);
        if (!enlace.IsSuccess || enlace.Value is null) { await notification.ErrorAsync(enlace.ErrorMessage ?? "No se pudo preparar la descarga."); return; }
        const string nombre = "Documentos-para-firma.pdf";
        try
        {
            if (enlace.Value is { Direct: true, Url: { } url })
            {
                await adjuntos.DescargarAsync(url, nombre);
                return;
            }
            using var resp = await adjuntos.AbrirPorLaApiAsync(juego.AttachmentPublicId);
            if (!resp.IsSuccessStatusCode) { await notification.ErrorAsync("No se pudo descargar el documento."); return; }
            await descargas.GuardarAsync(nombre, "application/pdf", await resp.Content.ReadAsByteArrayAsync());
        }
        catch (JSException ex)
        {
            await notification.ErrorAsync($"El navegador no pudo guardar el archivo: {ex.Message}");
        }
    }
}
