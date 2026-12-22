using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Contabilidad;
using IngenIA365ERP.Shared.Services.Http;

namespace IngenIA365ERP.Shared.Components.Contabilidad.FacturasDeServicios;

/// <summary>Los eventos RADIAN de la factura de servicios (feature 039, D3): emitirlos por el canal o anotar los que se emitieron por fuera. (nuevo)</summary>
public sealed class RadianDeLaFactura(EstadoDeLaFacturaDeServicios factura, FacturasDeServiciosClient facturas, INotificationService notification)
{
    private readonly ClaveDeOperacion _claveRegistro = new(), _claveEmision = new();
    private bool _corregir;

    public bool Mostrar { get; set; }
    public int Codigo { get; private set; }
    public DateOnly? Fecha { get; set; }
    public string Fuente { get; set; } = "DianPortal";
    public string? Cude { get; set; }
    public string? Notas { get; set; }

    /// <summary>Lo que el ERP puede emitir: lo pendiente que no va en camino y lo rechazado; el 030 antes que el 032.</summary>
    public IReadOnlyList<int> PorEmitir => factura is { Confirmada: true, Doc: { } d }
        ? [.. d.RadianEvents.Where(e => (e.Status == 0 && !e.EnCamino) || e.Status == 3).Select(e => e.EventCode).Order()] : [];

    /// <summary>El pendiente se registra y el registrado por fuera se corrige.</summary>
    public bool SeRegistra(EventoDeFacturaDto e) => factura.Confirmada && (e.Status == 1 || (e.Status == 0 && !e.EnCamino));

    public void Abrir(EventoDeFacturaDto e)
    {
        (Codigo, _corregir, Cude, Notas) = (e.EventCode, e.Status == 1, e.Cude, e.Notes);
        Fecha = e.Date ?? factura.Preparacion?.Today;
        Fuente = e.Source is "SupplierPortal" ? "SupplierPortal" : "DianPortal";
        Mostrar = true;
    }

    public async Task RegistrarAsync()
    {
        if (factura.Doc is not { } d || Fecha is not { } fecha) return;
        using var guardado = factura.Guardado.Iniciar();
        var r = await facturas.RegistrarEventoAsync(d.PublicId, new EventoPorFueraRequest(Codigo, fecha, Fuente, Vacio(Cude), Vacio(Notas), _corregir), _claveRegistro);
        if (!r.IsSuccess) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo registrar el evento."); return; }
        _claveRegistro.Exito();
        Mostrar = false;
        await factura.CargarAsync(d.PublicId);
        await notification.SuccessAsync("Evento registrado.");
    }

    public async Task EmitirAsync()
    {
        if (factura.Doc is not { } d || PorEmitir is not { Count: > 0 } eventos) return;
        using var guardado = factura.Guardado.Iniciar();
        var r = await facturas.EmitirEventosAsync(d.PublicId, eventos, _claveEmision);
        if (!r.IsSuccess)
        {
            var falta = r.ErrorCode == "ElectronicInvoicing.NotReady" && r.Dato<List<string>>("missing") is { Count: > 0 } m ? $" Falta: {string.Join(", ", m)}." : "";
            await notification.ErrorAsync($"{r.ErrorMessage ?? "No se pudieron emitir los eventos."}{falta}");
            return;
        }
        _claveEmision.Exito();
        await factura.CargarAsync(d.PublicId);
        await notification.SuccessAsync($"{r.Value?.Events.Count ?? 0} evento(s) enviados: se verán emitidos cuando la DIAN los valide.");
    }

    private static string? Vacio(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
