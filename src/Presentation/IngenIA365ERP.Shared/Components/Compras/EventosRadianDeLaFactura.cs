using IngenIA365ERP.Shared.Models.Compras;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Compras;
using IngenIA365ERP.Shared.Services.Http;
using IngenIA365ERP.Shared.Services.Inventario;

namespace IngenIA365ERP.Shared.Components.Compras;

/// <summary>
/// Los eventos RADIAN de la factura del proveedor: registrar el que se emitió por fuera y emitir los pendientes por el canal. Es una pieza de
/// <see cref="EstadoDeLaFacturaDeProveedor"/> (feature 036, etapa 4).
/// </summary>
public sealed class EventosRadianDeLaFactura(EstadoDeLaFacturaDeProveedor factura, ComprasClient compras, INotificationService notification)
{
    private readonly ClaveDeOperacion _claveEvento = new(), _claveEmision = new();
    private bool _corregir;

    /// <summary>La ventana «Evento RADIAN emitido por fuera» y lo que se escribe en ella.</summary>
    public bool Mostrar { get; set; }
    public int Codigo { get; private set; }
    public DateOnly? Fecha { get; set; }
    public string Fuente { get; set; } = "DianPortal";
    public string? Cude { get; set; }
    public string? Notas { get; set; }

    /// <summary>Los eventos RADIAN pendientes (o rechazados) que el ERP puede emitir, en orden: el 030 antes que el 032.</summary>
    public IReadOnlyList<int> PorEmitir => factura.Doc?.RadianEvents is { Count: > 0 } eventos && factura.Doc.Document.Status == 2
        ? [.. eventos.Where(e => e.Status is 0 or 3).Select(e => e.EventCode).OrderBy(c => c)]
        : [];

    public void Abrir(EventoRadianDto e)
    {
        Codigo = e.EventCode;
        _corregir = e.Status == 1;
        Fecha = e.Date ?? DateOnly.FromDateTime(DateTime.Today);
        Fuente = e.Source is "SupplierPortal" ? "SupplierPortal" : "DianPortal";
        Cude = e.Cude;
        Notas = e.Notes;
        Mostrar = true;
    }

    public async Task RegistrarAsync()
    {
        if (factura.Doc is null || Fecha is null) return;
        using var guardado = factura.Guardado.Iniciar();
        var r = await compras.RegistrarEventoRadianAsync(factura.Doc.Document.PublicId,
            new RegistrarEventoRadianRequest(Codigo, Fecha.Value, Fuente, string.IsNullOrWhiteSpace(Cude) ? null : Cude,
                string.IsNullOrWhiteSpace(Notas) ? null : Notas, _corregir), _claveEvento);
        if (!r.IsSuccess) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo registrar el evento."); return; }
        Mostrar = false;
        await notification.SuccessAsync("Evento registrado.");
        await factura.CargarAsync(factura.Doc.Document.PublicId);
    }

    /// <summary>I5 (T815; api.md §14.8): el ERP emite los eventos pendientes por el canal (202: quedan pendientes y los lleva el procesador).</summary>
    public async Task EmitirAsync()
    {
        if (factura.Doc is null || PorEmitir.Count == 0) return;
        using var guardado = factura.Guardado.Iniciar();
        var r = await compras.EmitirEventosRadianAsync(factura.Doc.Document.PublicId, PorEmitir, _claveEmision);
        if (!r.IsSuccess)
        {
            await notification.ErrorAsync(r.ErrorCode == "ElectronicInvoicing.NotReady"
                ? $"{r.ErrorMessage} Falta: {string.Join(", ", r.Dato<List<string>>("missing") ?? [])}."
                : r.ErrorMessage ?? "No se pudieron emitir los eventos.");
            return;
        }
        await notification.SuccessAsync($"{r.Value?.Events.Count ?? 0} evento(s) enviados al canal: se verán emitidos cuando la DIAN los valide.");
        await factura.CargarAsync(factura.Doc.Document.PublicId);
    }
}
