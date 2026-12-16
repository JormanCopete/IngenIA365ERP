using IngenIA365ERP.Shared.Models.Compras;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Compras;
using IngenIA365ERP.Shared.Services.Inventario;

namespace IngenIA365ERP.Shared.Components.Compras;

/// <summary>
/// La recepción de cada línea de la factura del proveedor (2026-12-11): lo pendiente de facturar, el enlace automático y el que la persona cambia.
/// Es una pieza de <see cref="EstadoDeLaFacturaDeProveedor"/> (feature 036, etapa 4).
/// </summary>
public sealed class RecepcionesDeLaFactura(EstadoDeLaFacturaDeProveedor factura, ComprasClient compras, INotificationService notification)
{
    /// <summary>Lo pendiente de facturar de una línea de recepción del proveedor, en la unidad de la recepción.</summary>
    public sealed record PendienteDeRecepcion(Guid ReceiptLinePublicId, Guid ProductPublicId, string Producto, Guid UnitPublicId, string Unidad, string Recepcion,
        decimal Pendiente, decimal Precio);

    /// <summary>2026-12-11: las líneas de mercancía que la persona dejó «Sin recepción» (el enlace automático no las vuelve a tomar).</summary>
    private HashSet<LineaDeCompraEnPantalla> _dejadasSinRecepcion = new(ReferenceEqualityComparer.Instance);

    public List<ResumenDeRecepcionDto> Disponibles { get; private set; } = [];
    public List<PendienteDeRecepcion> Pendientes { get; private set; } = [];

    /// <summary>La recepción elegida en la lista, para «Facturar lo pendiente de la recepción».</summary>
    public Guid? Elegida { get; set; }

    /// <summary>Lo guardado vuelve en el mismo orden: la línea que la persona dejó sin recepción sigue así.</summary>
    public void ConservarSinRecepcion(List<LineaDeCompraEnPantalla> anteriores, List<LineaDeCompraEnPantalla> nuevas)
    {
        var elegidas = new HashSet<LineaDeCompraEnPantalla>(ReferenceEqualityComparer.Instance);
        for (var i = 0; i < nuevas.Count && i < anteriores.Count; i++)
            if (_dejadasSinRecepcion.Contains(anteriores[i]) && nuevas[i].ReceiptLinePublicId is null) elegidas.Add(nuevas[i]);
        _dejadasSinRecepcion = elegidas;
    }

    /// <summary>Las recepciones confirmadas del proveedor con algo por facturar y lo pendiente de cada una de sus líneas.</summary>
    public async Task CargarAsync()
    {
        Disponibles = [];
        Pendientes = [];
        if (factura.Proveedor is null || !factura.Editable) return;
        var r = await compras.ListarRecepcionesAsync(new FiltroDeCompras { SupplierPersonPublicId = factura.Proveedor.PublicId, Status = 2, PageSize = 100 });
        Disponibles = r.IsSuccess ? [.. r.Value!.Items.Where(x => x.PendingToInvoice > 0m)] : [];
        await CargarPendientesAsync();
    }

    /// <summary>Las líneas de la recepción con lo que falta por facturar, en su unidad, a su precio y con su parte del descuento de la
    /// recepción (2026-11-13: antes iban sin descuento; el neto superaba al de la recepción y nacía una diferencia de precio falsa).
    /// </summary>
    public async Task TraerAsync()
    {
        if (Elegida is not { } id) return;
        var r = await compras.ObtenerRecepcionAsync(id);
        if (!r.IsSuccess || r.Value is null) { await notification.ErrorAsync(r.ErrorMessage ?? "No se pudo leer la recepción."); return; }
        var nuevas = new List<LineaDeCompraEnPantalla>();
        foreach (var l in r.Value.Document.Lines.OrderBy(x => x.LineNumber))
        {
            var pendiente = r.Value.LineBalances.FirstOrDefault(s => s.LinePublicId == l.LinePublicId)?.PendingToInvoice ?? 0m;
            if (pendiente <= 0m || factura.Lineas.Any(x => x.ReceiptLinePublicId == l.LinePublicId)) continue;
            nuevas.Add(new LineaDeCompraEnPantalla
            {
                ProductPublicId = l.Product.PublicId, Producto = $"{l.Product.Code} · {l.Product.Name}", UnitPublicId = l.Unit.PublicId, Unidad = l.Unit.Code,
                ReceiptLinePublicId = l.LinePublicId, Origen = r.Value.Document.DisplayNumber,
                Cantidad = l.Factor == 0m ? pendiente : Math.Round(pendiente / l.Factor, 4), Precio = l.UnitPrice ?? 0m, PrecioConocido = true,
                Descuento = DescuentosDeCompra.Proporcional(l.DiscountAmount, pendiente, l.QuantityBase),
            });
        }
        if (nuevas.Count == 0) { await notification.InfoAsync($"La recepción {r.Value.Document.DisplayNumber} no tiene nada pendiente por facturar."); return; }
        await factura.Catalogo.CompletarAsync(nuevas);
        factura.Lineas.AddRange(nuevas);
        factura.MarcarCambio();
    }

    /// <summary>Lo pendiente de facturar de cada línea de las recepciones del proveedor que tienen algo por facturar.</summary>
    private async Task CargarPendientesAsync()
    {
        Pendientes = [];
        foreach (var r in Disponibles)
        {
            var d = await compras.ObtenerRecepcionAsync(r.Document.PublicId);
            if (!d.IsSuccess || d.Value is null) continue;
            foreach (var l in d.Value.Document.Lines.OrderBy(x => x.LineNumber))
            {
                var pendiente = d.Value.LineBalances.FirstOrDefault(s => s.LinePublicId == l.LinePublicId)?.PendingToInvoice ?? 0m;
                if (pendiente <= 0m) continue;
                Pendientes.Add(new PendienteDeRecepcion(l.LinePublicId, l.Product.PublicId, $"{l.Product.Code} · {l.Product.Name}", l.Unit.PublicId, l.Unit.Code,
                    d.Value.Document.DisplayNumber ?? string.Empty, l.Factor == 0m ? pendiente : Math.Round(pendiente / l.Factor, 4), l.UnitPrice ?? 0m));
            }
        }
    }

    /// <summary>¿Otra línea de la factura ya tomó esa línea de recepción?</summary>
    private bool Usada(Guid lineaDeRecepcion, LineaDeCompraEnPantalla salvo) =>
        factura.Lineas.Any(o => !ReferenceEquals(o, salvo) && o.ReceiptLinePublicId == lineaDeRecepcion);

    /// <summary>Las líneas de recepción pendientes del mismo producto que no tomó otra línea.</summary>
    public List<PendienteDeRecepcion> Opciones(LineaDeCompraEnPantalla l) =>
        [.. Pendientes.Where(p => p.ProductPublicId == l.ProductPublicId && !Usada(p.ReceiptLinePublicId, l))];

    /// <summary>
    /// La mercancía sin recepción toma la primera línea pendiente libre del mismo producto —la de la misma unidad y cantidad, si la hay; si no,
    /// la de la misma unidad—, salvo la que la persona dejó «Sin recepción». Devuelve cuántas enlazó.
    /// </summary>
    public int EnlazarPendientes()
    {
        var enlazadas = 0;
        foreach (var l in factura.Lineas.Where(l => l.ReceiptLinePublicId is null && l.ProductPublicId is not null && !l.EsServicio && !_dejadasSinRecepcion.Contains(l)))
        {
            var libres = Opciones(l);
            var p = libres.FirstOrDefault(p => p.UnitPublicId == l.UnitPublicId && p.Pendiente == l.Cantidad)
                    ?? libres.FirstOrDefault(p => p.UnitPublicId == l.UnitPublicId)
                    ?? libres.FirstOrDefault();
            if (p is null) continue;
            Enlazar(l, p);
            enlazadas++;
        }
        return enlazadas;
    }

    /// <summary>La línea contra la recepción: toma su unidad (el servidor factura en la unidad de la línea recibida).</summary>
    private static void Enlazar(LineaDeCompraEnPantalla l, PendienteDeRecepcion p)
    {
        l.ReceiptLinePublicId = p.ReceiptLinePublicId;
        l.Origen = p.Recepcion;
        if (l.UnitPublicId != p.UnitPublicId) CatalogoDeLineasDeCompra.FijarUnidad(l, p.UnitPublicId, p.Unidad);
    }

    public void Cambiar(LineaDeCompraEnPantalla l, string? valor)
    {
        if (Guid.TryParse(valor, out var id) && Pendientes.FirstOrDefault(p => p.ReceiptLinePublicId == id) is { } p)
        {
            Enlazar(l, p);
            _dejadasSinRecepcion.Remove(l);
        }
        else if (!Guid.TryParse(valor, out _))
        {
            (l.ReceiptLinePublicId, l.Origen) = (null, null);
            _dejadasSinRecepcion.Add(l);
        }
        factura.MarcarCambio();
    }

    /// <summary>Lo que la línea trae distinto de lo pendiente de su recepción (la cantidad en la unidad recibida, el precio recibido).</summary>
    public string? Diferencia(LineaDeCompraEnPantalla l)
    {
        if (l.ReceiptLinePublicId is not { } id || Pendientes.FirstOrDefault(p => p.ReceiptLinePublicId == id) is not { } p) return null;
        var partes = new List<string>();
        if (Math.Abs(l.Cantidad - p.Pendiente) > 0.0001m)
            partes.Add($"queda por facturar {p.Pendiente:#,##0.####} {p.Unidad}{(l.DelXml && !string.IsNullOrWhiteSpace(l.UnidadXml) ? $" (el XML viene en {l.UnidadXml})" : "")}");
        if (p.Precio > 0m && Math.Abs(l.Precio - p.Precio) > 0.005m) partes.Add($"recibido a {p.Precio:N2}");
        return partes.Count == 0 ? null : string.Join(" · ", partes);
    }
}
