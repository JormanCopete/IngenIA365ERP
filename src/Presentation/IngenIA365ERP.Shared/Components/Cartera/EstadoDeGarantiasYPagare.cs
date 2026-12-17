using IngenIA365ERP.Shared.Components.Comunes;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Adjuntos;
using IngenIA365ERP.Shared.Services.Cartera;
using IngenIA365ERP.Shared.Services.Http;
using IngenIA365ERP.Shared.Services.Nomina;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace IngenIA365ERP.Shared.Components.Cartera;

/// <summary>
/// La lógica de «Garantías y pagaré» en el expediente de una solicitud: registrar garantías y pasarlas de estado, y crear, firmar, custodiar y ver el
/// pagaré. <c>GarantiasYPagare.razor</c> y la versión con el kit sólo dibujan (feature 036, T441: «partir sin cambiar nada»).
/// </summary>
public sealed class EstadoDeGarantiasYPagare(GarantiasClient garantias, AdjuntosClient adjuntos, DescargaDeArchivos descargas, INotificationService notification)
{
    /// <summary>La garantía que se está digitando.</summary>
    public sealed class NuevaGarantia
    {
        public string Clase { get; set; } = "Pledge";
        public string? Descripcion { get; set; }
        public decimal? Valor { get; set; }
        public DateOnly? VigenteHasta { get; set; }
        public string? Matricula { get; set; }
        public byte? Grado { get; set; } = 1;
    }

    private SolicitudDto _solicitud = default!;
    private EventCallback _alCambiar;
    private GarantiaDto? _garantia;
    private ClaveDeOperacion _clave = new();

    public EstadoDeCarga Carga { get; } = new();
    public EstadoDeCarga Accion { get; } = new();
    public EstadoDeCarga Viendo { get; } = new();
    public List<GarantiaDto> Garantias { get; private set; } = [];
    public PagareDto? Pagare { get; private set; }
    public NuevaGarantia Nueva { get; private set; } = new();

    /// <summary>La garantía bajo la que está abierto el cuadro de adjuntar.</summary>
    public Guid? AdjuntarA { get; set; }

    /// <summary>El estado al que va a pasar la garantía del diálogo, con su motivo.</summary>
    public string EstadoNuevo { get; private set; } = "Valid";
    public string? Motivo { get; set; }
    public bool MostrarEstado { get; set; }

    public string FormaDelPagare { get; set; } = "SystemGenerated";
    public string? NumeroFisico { get; set; }
    public string? Custodia { get; set; }
    public DateOnly? FirmadoEl { get; set; } = DateOnly.FromDateTime(DateTime.Today);

    /// <summary>Toma la solicitud y lee sus garantías y su pagaré.</summary>
    public Task TomarAsync(SolicitudDto solicitud, EventCallback alCambiar)
    {
        _solicitud = solicitud;
        _alCambiar = alCambiar;
        return CargarAsync();
    }

    public async Task CargarAsync()
    {
        using var carga = Carga.Iniciar();
        Garantias = [.. (await garantias.GarantiasAsync(_solicitud.PublicId)).Value?.Items ?? []];
        Pagare = (await garantias.PagaresAsync(_solicitud.PublicId)).Value?.Items.FirstOrDefault(p => p.Status != "Voided");
    }

    public async Task RegistrarAsync()
    {
        using var carga = Accion.Iniciar();
        var r = await garantias.RegistrarGarantiaAsync(new GarantiaRequest
        {
            OwnerPublicId = _solicitud.PublicId,
            Kind = Nueva.Clase,
            Description = Nueva.Descripcion!.Trim(),
            Value = Nueva.Valor ?? 0m,
            ValidUntil = Nueva.VigenteHasta,
            RegistrationReference = Nueva.Clase == "Mortgage" && !string.IsNullOrWhiteSpace(Nueva.Matricula) ? Nueva.Matricula.Trim() : null,
            MortgageRank = Nueva.Clase == "Mortgage" ? Nueva.Grado : null,
        }, _clave);
        if (!r.IsSuccess) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo registrar la garantía."); return; }
        Nueva = new NuevaGarantia();
        _clave = new ClaveDeOperacion();
        await CambioAsync();
    }

    public void AbrirEstado(GarantiaDto garantia, string estado)
    {
        _garantia = garantia;
        EstadoNuevo = estado;
        Motivo = null;
        _clave = new ClaveDeOperacion();
        MostrarEstado = true;
    }

    public async Task CambiarEstadoAsync()
    {
        if (_garantia is null || string.IsNullOrWhiteSpace(Motivo)) return;
        using var carga = Accion.Iniciar();
        var r = await garantias.CambiarEstadoAsync(_garantia.PublicId, new EstadoDeGarantiaRequest(EstadoNuevo, Motivo.Trim()), _clave);
        if (!r.IsSuccess) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo cambiar el estado."); return; }
        MostrarEstado = false;
        await CambioAsync();
    }

    public async Task CrearPagareAsync()
    {
        using var carga = Accion.Iniciar();
        var r = await garantias.CrearPagareAsync(new PagareRequest("Application", _solicitud.PublicId, FormaDelPagare,
            string.IsNullOrWhiteSpace(NumeroFisico) ? null : NumeroFisico.Trim()), new ClaveDeOperacion());
        if (!r.IsSuccess) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo crear el pagaré."); return; }
        await CambioAsync();
    }

    public async Task ActualizarAsync()
    {
        if (Pagare is null) return;
        using var carga = Accion.Iniciar();
        var r = await garantias.ActualizarPagareAsync(Pagare.PublicId);
        if (!r.IsSuccess) { await notification.ErrorAsync(r.ErrorMessage ?? "El depósito de valores no respondió."); return; }
        Pagare = r.Value;
        await _alCambiar.InvokeAsync();
    }

    public async Task CustodiaAsync()
    {
        if (Pagare is not { Documents.Count: > 0 } p || string.IsNullOrWhiteSpace(Custodia)) return;
        using var carga = Accion.Iniciar();
        var r = await garantias.CustodiaAsync(p.PublicId, new CustodiaDePagareRequest(DateTime.UtcNow, Custodia.Trim(), p.Documents[^1]),
            new ClaveDeOperacion());
        if (!r.IsSuccess) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo registrar la custodia."); return; }
        await CambioAsync();
    }

    /// <summary>2026-12-02: el generado por el sistema o el físico, firmado y sin escanearlo; queda perfeccionado para desembolsar.</summary>
    public async Task MarcarFirmadoAsync()
    {
        if (Pagare is not { } p || FirmadoEl is not { } firmado) return;
        using var carga = Accion.Iniciar();
        var r = await garantias.MarcarFirmadoAsync(p.PublicId, firmado, new ClaveDeOperacion());
        if (!r.IsSuccess) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo marcar firmado el pagaré."); return; }
        await notification.SuccessAsync("Pagaré marcado firmado: ya no impide desembolsar.");
        await CambioAsync();
    }

    /// <summary>Vuelve a leer garantías y pagaré y avisa a la página (que vuelve a leer lo que falta).</summary>
    public async Task CambioAsync()
    {
        await CargarAsync();
        await _alCambiar.InvokeAsync();
    }

    /// <summary>2026-12-02: el PDF en que salió el pagaré generado por el sistema (el juego vigente de los documentos para firma).</summary>
    public async Task VerPagareAsync(Guid adjunto)
    {
        using var viendo = Viendo.Iniciar();
        var enlace = await adjuntos.EnlaceDeDescargaAsync(adjunto);
        if (!enlace.IsSuccess || enlace.Value is null) { await notification.ErrorAsync(enlace.ErrorMessage ?? "No se pudo abrir el pagaré."); return; }
        var nombre = $"Pagare-{Pagare?.Number ?? _solicitud.Number}.pdf";
        try
        {
            if (enlace.Value is { Direct: true, Url: { } url })
            {
                await adjuntos.DescargarAsync(url, nombre);
                return;
            }
            using var resp = await adjuntos.AbrirPorLaApiAsync(adjunto);
            if (!resp.IsSuccessStatusCode) { await notification.ErrorAsync("No se pudo abrir el pagaré."); return; }
            await descargas.GuardarAsync(nombre, "application/pdf", await resp.Content.ReadAsByteArrayAsync());
        }
        catch (JSException ex)
        {
            await notification.ErrorAsync($"El navegador no pudo abrir el archivo: {ex.Message}");
        }
    }

    public static string Mayuscula(string texto) => texto.Length == 0 ? texto : char.ToUpperInvariant(texto[0]) + texto[1..];
}
