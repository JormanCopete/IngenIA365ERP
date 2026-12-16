using IngenIA365ERP.Shared.Models.Compras;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Compras;
using IngenIA365ERP.Shared.Services.Http;
using IngenIA365ERP.Shared.Services.Inventario;
using Microsoft.AspNetCore.Components;

namespace IngenIA365ERP.Shared.Components.Compras;

/// <summary>
/// Confirmar la factura del proveedor, y «Recibir y confirmar» cuando trae mercancía sin recepción. Es una pieza de
/// <see cref="EstadoDeLaFacturaDeProveedor"/> (feature 036, etapa 4).
/// </summary>
public sealed class ConfirmacionDeLaFactura(EstadoDeLaFacturaDeProveedor factura, ComprasClient compras, INotificationService notification, NavigationManager nav)
{
    private const string ProveedorNoResponsableDeIva = "Inventory.Purchase.SupplierNotVatResponsible";
    private const string RequiereNotaAclaratoria = "Inventory.Purchase.XmlClarificationRequired";

    private readonly ClaveDeOperacion _claveConfirmar = new(), _claveRecibir = new();

    /// <summary>2026-12-11: «Recibir y confirmar»: dónde y con qué tipo se recibe la mercancía sin recepción.</summary>
    public bool Mostrar { get; set; }
    public Guid? BodegaQueRecibe { get; set; }
    public Guid? TipoDeRecepcion { get; set; }

    /// <summary>
    /// 2026-12-10: F10 guarda lo que falte —también una factura nueva— y confirma, con lo mismo que pide la compra directa: a crédito, el
    /// vencimiento; lo que no cuadra con el XML, la nota aclaratoria; y si el proveedor no es responsable de IVA, la aceptación.
    /// 2026-12-11: con mercancía sin recepción, pregunta dónde recibirla y lo hace todo en una operación (<see cref="RecibirYConfirmarAsync"/>).
    /// </summary>
    public async Task ConfirmarAsync()
    {
        if (factura.Lineas.Count == 0) { await notification.WarningAsync("Lea el XML, traiga lo pendiente de una recepción o agregue un producto."); return; }
        if (!await ListaParaConfirmarAsync()) return;
        if (factura.Editable && factura.SinRecepcion.Count > 0)
        {
            BodegaQueRecibe ??= factura.Bodegas.FirstOrDefault(b => b.IsDefault)?.PublicId ?? factura.Bodegas.FirstOrDefault()?.PublicId;
            TipoDeRecepcion ??= factura.TiposDeRecepcion.FirstOrDefault()?.PublicId;
            Mostrar = true;
            return;
        }
        if (factura.Editable && (factura.Doc is null || factura.HayCambios) && !await factura.GuardarAsync(true)) return;
        if (factura.Doc is null) return;
        if (!factura.Puede("Confirm")) { await notification.WarningAsync("La factura no se puede confirmar en su estado."); return; }
        if (factura.Validacion is not null && !await factura.Validacion.ValidarAsync(factura.Doc.Document.PublicId)) return;
        using var guardado = factura.Guardado.Iniciar();
        var r = await compras.ConfirmarCompraAsync(ComprasClient.Rutas.Facturas, factura.Doc.Document.PublicId, factura.Doc.Document.RowVersion,
            factura.AvisoSinIva is not null && factura.AceptaSinIva, XmlParaConfirmar(), _claveConfirmar);
        if (!r.IsSuccess || r.Value is null)
        {
            if (await AtenderRechazoAsync(r.ErrorCode, r.ErrorMessage, r.Data)) return;
            if (factura.Validacion?.MostrarRechazo(r) != true) await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo confirmar la factura.");
            return;
        }
        factura.Validacion?.Limpiar();
        await notification.SuccessAsync(r.Value.Status == 1 ? "Quedó en aprobación." : $"Factura {r.Value.DisplayNumber} registrada.");
        factura.DarPorConfirmada();
        await factura.CargarAsync(factura.Doc.Document.PublicId);
    }

    /// <summary>Lo que se revisa en pantalla antes de confirmar (con o sin recibir): el vencimiento, los productos y la nota aclaratoria.</summary>
    private async Task<bool> ListaParaConfirmarAsync()
    {
        if (!factura.Editable) return true;
        if (factura.FormaDePago == "Credit" && factura.Vence is null) { await notification.WarningAsync("La factura es a crédito: indique su vencimiento."); return false; }
        if (factura.Lineas.FirstOrDefault(l => l.ProductPublicId is null || l.UnitPublicId is null) is { } sinProducto)
        {
            await notification.WarningAsync($"La línea del XML «{sinProducto.DescripcionXml}» no tiene producto: use «Elegir producto» o quítela.");
            return false;
        }
        if (factura.RequiereNota && string.IsNullOrWhiteSpace(factura.Nota))
        {
            await notification.WarningAsync("Escriba la nota aclaratoria: lo que no cuadra con el XML del proveedor se confirma con ella.");
            return false;
        }
        return true;
    }

    /// <summary>
    /// El proveedor sin IVA y lo que no cuadra con el XML no confirman nada: la pantalla los muestra para aceptar o escribir la nota y volver a
    /// confirmar. Verdadero si lo atendió.
    /// </summary>
    private async Task<bool> AtenderRechazoAsync(string? codigo, string? mensaje, System.Text.Json.JsonElement? data)
    {
        if (codigo == ProveedorNoResponsableDeIva)
        {
            factura.PedirAceptarSinIva(mensaje);
            await notification.WarningAsync("El proveedor no es responsable de IVA: acepte que la factura va sin IVA para confirmarla.");
            return true;
        }
        if (codigo == RequiereNotaAclaratoria)
        {
            factura.PedirNota(ReglasDelXmlDeCompra.Motivos(data) ?? [mensaje ?? "La factura no cuadra con el XML del proveedor."]);
            await notification.WarningAsync("La factura no cuadra con el XML del proveedor: escriba la nota aclaratoria y vuelva a confirmar.");
            return true;
        }
        return false;
    }

    /// <summary>
    /// 2026-12-11 (decisión del dueño): recibe la mercancía sin recepción en la bodega elegida, la enlaza y confirma la factura, en una sola
    /// operación del servidor (un error no deja nada guardado). Lo ya guardado de la factura se reemplaza con lo de la pantalla.
    /// </summary>
    public async Task RecibirYConfirmarAsync()
    {
        if (factura.Tipo is null || BodegaQueRecibe is not { } bodega || TipoDeRecepcion is not { } tipoDeRecepcion) return;
        if (!await ListaParaConfirmarAsync()) return;
        using var guardado = factura.Guardado.Iniciar();
        var version = factura.Cambios;
        var r = await compras.RecibirYConfirmarFacturaAsync(new RecibirYConfirmarFacturaRequest(factura.Doc?.Document.PublicId, factura.Pedido(), tipoDeRecepcion, bodega,
            factura.AvisoSinIva is not null && factura.AceptaSinIva, XmlParaConfirmar()), _claveRecibir);
        if (!r.IsSuccess || r.Value is null)
        {
            Mostrar = false;
            if (await AtenderRechazoAsync(r.ErrorCode, r.ErrorMessage, r.Data)) return;
            if (factura.Validacion?.MostrarRechazo(r) != true) await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo recibir y confirmar la factura.");
            return;
        }
        Mostrar = false;
        factura.Validacion?.Limpiar();
        var v = r.Value;
        await notification.SuccessAsync(v.Status == 1
            ? $"La recepción {v.Receipt.DisplayNumber ?? ""} quedó en aprobación; la factura se confirma con la última aprobación."
            : $"Recepción {v.Receipt.DisplayNumber} y factura {v.SupplierInvoice.DisplayNumber} confirmadas.");
        factura.DarPorConfirmada();
        factura.DarPorGuardado(version);
        if (factura.Doc is null)
        {
            factura.AvisoDeSalida?.PermitirSalida();
            nav.NavigateTo($"/compras/facturas-proveedor/{v.SupplierInvoice.PublicId}", replace: true);
        }
        else await factura.CargarAsync(v.SupplierInvoice.PublicId);
    }

    /// <summary>Lo leído del XML para el control al confirmar (las líneas del XML que quedaron en la factura, con su producto).</summary>
    private XmlDeCompraRequest? XmlParaConfirmar() => factura.Xml is { } x
        ? new XmlDeCompraRequest(x.Totals.TaxInclusive, x.Lines.Sum(l => l.Taxes.Sum(t => t.Amount)), x.Totals.HeaderDiscount, x.Totals.HeaderCharges,
            string.IsNullOrWhiteSpace(factura.Nota) ? null : factura.Nota.Trim(),
            [.. factura.Lineas.Where(l => l.DelXml && l.ProductPublicId is not null && l.UnitPublicId is not null).Select(ReglasDeLineasDeCompra.LineaDelXml)])
        : null;
}
