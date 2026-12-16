using IngenIA365ERP.Shared.Models.Compras;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Compras;
using IngenIA365ERP.Shared.Services.Http;
using IngenIA365ERP.Shared.Services.Inventario;

namespace IngenIA365ERP.Shared.Components.Compras;

/// <summary>
/// Descartar el borrador de la factura o anular su registro, con su motivo. Es una pieza de <see cref="EstadoDeLaFacturaDeProveedor"/>
/// (feature 036, etapa 4).
/// </summary>
public sealed class MotivoDeLaFactura(EstadoDeLaFacturaDeProveedor factura, ComprasClient compras, INotificationService notification)
{
    private readonly ClaveDeOperacion _clave = new();

    /// <summary>La ventana del motivo: descartar el borrador o, con <see cref="Anular"/>, anular el registro.</summary>
    public bool Mostrar { get; set; }
    public bool Anular { get; private set; }
    public string? Texto { get; set; }

    public void Abrir(bool anular)
    {
        Anular = anular;
        Texto = null;
        Mostrar = true;
    }

    public async Task AplicarAsync()
    {
        if (factura.Doc is null || string.IsNullOrWhiteSpace(Texto)) return;
        using var guardado = factura.Guardado.Iniciar();
        if (Anular)
        {
            var r = await compras.AnularAsync(ComprasClient.Rutas.Facturas, factura.Doc.Document.PublicId, Texto, _clave);
            if (!r.IsSuccess) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo anular."); return; }
            await notification.SuccessAsync($"Registro anulado con {r.Value?.DisplayNumber}.");
        }
        else
        {
            var r = await compras.DescartarAsync(ComprasClient.Rutas.Facturas, factura.Doc.Document.PublicId, Texto, _clave);
            if (!r.IsSuccess) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo descartar."); return; }
            await notification.SuccessAsync("Borrador descartado.");
        }
        Mostrar = false;
        await factura.CargarAsync(factura.Doc.Document.PublicId);
    }
}
