using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Contabilidad;
using IngenIA365ERP.Shared.Services.Http;

namespace IngenIA365ERP.Shared.Components.Contabilidad.FacturasDeServicios;

/// <summary>La cuenta, el centro y el concepto de retención que se proponen a las líneas del proveedor elegido (feature 039, D3). (nuevo)</summary>
public sealed class ValoresDelProveedor(EstadoDeLaFacturaDeServicios factura, FacturasDeServiciosClient facturas, INotificationService notification)
{
    private readonly ClaveDeOperacion _clave = new();

    public bool Mostrar { get; set; }
    public CuentaBuscadaDto? Cuenta { get; set; }
    public Guid? Centro { get; set; }
    public Guid? Concepto { get; set; }

    /// <summary>Abre la ventana con lo fijado; si no hay nada, con lo de la primera línea que tenga cuenta.</summary>
    public async Task AbrirAsync()
    {
        if (factura.Proveedor is not { } p) return;
        var r = await facturas.ProveedorAsync(p.PublicId);
        if (!r.IsSuccess || r.Value is not { } x) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudieron consultar los valores del proveedor."); return; }
        var linea = factura.Lineas.FirstOrDefault(l => l.Cuenta is not null);
        (Cuenta, Centro, Concepto) = x.Defaults is { } d
            ? (d.Account?.ParaElBuscador(), d.CostCenterPublicId, d.WithholdingConceptPublicId)
            : (linea?.Cuenta, linea?.CentroPublicId, linea?.ConceptoPublicId);
        Mostrar = true;
    }

    public async Task GuardarAsync()
    {
        if (factura.Proveedor is not { } p) return;
        using (factura.Guardado.Iniciar())
        {
            var r = await facturas.GuardarValoresAsync(p.PublicId, new ValoresDelProveedorRequest(Cuenta?.Code, Centro, Concepto), _clave);
            if (!r.IsSuccess) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudieron guardar los valores del proveedor."); return; }
            _clave.Exito();
        }
        Mostrar = false;
        await notification.SuccessAsync("Valores guardados: se proponen en las líneas de este proveedor.");
        if (factura.Editable) await factura.SugerirCuentasAsync();
    }
}
