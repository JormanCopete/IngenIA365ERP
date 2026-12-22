using IngenIA365ERP.Shared.Components.Shared;
using IngenIA365ERP.Shared.Models.Compras;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Compras;
using IngenIA365ERP.Shared.Services.Http;
using IngenIA365ERP.Shared.Services.Inventario;
using IngenIA365ERP.Shared.Services.Teclado;
using Microsoft.AspNetCore.Components;

namespace IngenIA365ERP.Shared.Components.Compras.Devoluciones;

/// <summary>De dónde sale lo que se devuelve.</summary>
public enum OrigenDeLaDevolucion { RecepcionDelErp, FacturaAnterior }

/// <summary>Una línea que se puede devolver, de una recepción del ERP o de una factura anterior, en la unidad de su origen.</summary>
public sealed class LineaADevolver
{
    public Guid? ReceiptLinePublicId { get; init; }
    public Guid? PriorInvoiceLinePublicId { get; init; }

    /// <summary>La recepción o la factura anterior de la línea.</summary>
    public Guid OrigenPublicId { get; init; }
    public string Origen { get; init; } = "";
    public string Producto { get; init; } = "";
    public string Unidad { get; init; } = "";
    public decimal Comprado { get; init; }
    public decimal Devolvible { get; init; }
    public decimal Cantidad { get; set; }
    public bool SePasa => Cantidad > Devolvible;
}

/// <summary>
/// Feature 039: la devolución a proveedor desde una recepción del ERP o desde facturas anteriores, y el paso siguiente: la nota crédito que falta. Guardar y
/// confirmar son del ciclo común de documentos; F10 guarda lo digitado, pregunta a Contabilidad y confirma. (nuevo)
/// </summary>
public sealed class EstadoDeLaDevolucion
{
    public static readonly string[] TeclasRegistradas = ["F9", "F10"];
    private const int Confirmada = 2;

    private readonly ComprasClient _compras;
    private readonly InventarioClient _inventario;
    private readonly INotificationService _notification;
    private readonly NavigationManager _nav;
    private readonly ClaveDeOperacion _claveGuardar = new(), _claveConfirmar = new(), _claveDescartar = new();
    private Guid? _bodegaDeLaRecepcion;

    public EstadoDeLaDevolucion(ComprasClient compras, InventarioClient inventario, INotificationService notification, NavigationManager nav)
    {
        (_compras, _inventario, _notification, _nav) = (compras, inventario, notification, nav);
        Anterior = new EstadoDeLaFacturaAnterior(compras, inventario, notification);
        Comandos = new TablaDeComandos(
        [
            new("F9", "Guardar", () => GuardarConTecla(), () => Anterior.Visible ? Anterior.PuedeGuardar : PuedeGuardar, PorQueNo: () => Anterior.Visible ? FaltaEnLaFactura : LoQueFalta),
            new("F10", "Confirmar", ConfirmarOSeguirAsync, () => !Anterior.Visible && (Pendiente is not null || PuedeGuardar), PorQueNo: () => Anterior.Visible ? "Guarde primero la factura anterior (F9)." : LoQueFalta),
        ]);
    }

    private const string FaltaEnLaFactura = "Falta algo en la factura anterior: proveedor, número, fecha y al menos una línea con su producto y su cantidad.";

    public TablaDeComandos Comandos { get; }
    public EstadoDeLaFacturaAnterior Anterior { get; }
    public EstadoDeCarga Trabajando { get; } = new();

    public OrigenDeLaDevolucion Origen { get; private set; }
    public PersonSearchPicker.PersonSearchItem? Proveedor { get; private set; }
    public List<TipoDeDocumentoDto> Tipos { get; private set; } = [];
    public List<BodegaDto> Bodegas { get; private set; } = [];
    public List<ResumenDeRecepcionDto> Recepciones { get; private set; } = [];
    public List<ResumenDeFacturaAnteriorDto> Facturas { get; private set; } = [];
    public List<LineaADevolver> Lineas { get; } = [];
    public Guid? Tipo { get; set; }
    public Guid? Recepcion { get; private set; }

    /// <summary>De dónde sale la mercancía de una factura anterior; con una recepción, la de ella.</summary>
    public Guid? Bodega { get; set; }
    public string? Motivo { get; set; }
    public DocumentoDeInventarioDto? Borrador { get; private set; }

    /// <summary>Lo que la devolución recién confirmada pide: la nota de cada factura.</summary>
    public NotaPorDevolucionDto? NotaPedida { get; private set; }

    /// <summary>Pregunta a Contabilidad por el borrador; la pone la pantalla (<c>ResultadoDeValidacionPrevia</c>).</summary>
    public Func<Guid, Task<bool>>? Validar { get; set; }
    public Func<ResultadoDeInventario<ResultadoDeConfirmacionDto>, bool>? MostrarRechazo { get; set; }

    /// <summary>Se confirmó: la lista se vuelve a traer.</summary>
    public Func<Task>? AlConfirmar { get; set; }

    public bool DeFacturaAnterior => Origen == OrigenDeLaDevolucion.FacturaAnterior;

    /// <summary>La primera factura a la que le falta la nota de la devolución recién confirmada.</summary>
    public NotaPorFacturaDto? Pendiente => NotaPedida?.Invoices.FirstOrDefault(f => !f.Covered);

    public bool PuedeGuardar => LoQueFalta is null && !Trabajando.Activa;

    /// <summary>Lo primero que falta para guardar; nulo si está completa.</summary>
    public string? LoQueFalta =>
        Proveedor is null ? "Elija el proveedor."
        : Tipo is null ? "Elija el tipo de documento."
        : !DeFacturaAnterior && Recepcion is null ? "Elija la recepción de donde se devuelve."
        : DeFacturaAnterior && Lineas.Count == 0 ? "Elija al menos una factura anterior («Devolver de ésta»)."
        : DeFacturaAnterior && Bodega is null ? "Elija la bodega de donde sale la mercancía."
        : Lineas.FirstOrDefault(l => l.SePasa) is { } l ? $"De {l.Producto} se pueden devolver como máximo {l.Devolvible:0.####} {l.Unidad}."
        : !Lineas.Any(x => x.Cantidad > 0m) ? "Escriba cuánto se devuelve en al menos una línea."
        : string.IsNullOrWhiteSpace(Motivo) ? "Escriba el motivo de la devolución."
        : null;

    public async Task IniciarAsync()
    {
        using var carga = Trabajando.Iniciar();
        var tipos = await _inventario.ListarTiposAsync(grupo: 1);
        if (!tipos.IsSuccess) await _notification.ErrorAsync(tipos.ErrorMessage ?? "No se pudieron leer los tipos de documento.");
        Tipos = tipos.IsSuccess ? [.. (tipos.Value ?? []).Where(t => t.IsActive && t.Class == ClasesDeCompra.Devolucion)] : [];
        Tipo = Tipos.FirstOrDefault()?.PublicId;
        var bodegas = await _inventario.ListarBodegasAsync();
        if (!bodegas.IsSuccess) await _notification.ErrorAsync(bodegas.ErrorMessage ?? "No se pudieron leer las bodegas.");
        Bodegas = bodegas.IsSuccess ? [.. bodegas.Value ?? []] : [];
        if (Bodegas.Count == 1) Bodega = Bodegas[0].PublicId;
    }

    public async Task CambiarOrigenAsync(OrigenDeLaDevolucion origen)
    {
        if (origen == Origen) return;
        Origen = origen;
        await CambiarProveedorAsync(Proveedor);
    }

    public async Task CambiarProveedorAsync(PersonSearchPicker.PersonSearchItem? proveedor)
    {
        Proveedor = proveedor;
        NotaPedida = null;
        SoltarLoElegido();
        (Recepciones, Facturas) = ([], []);
        if (proveedor is null) return;
        using var carga = Trabajando.Iniciar();
        await TraerOrigenesAsync();
    }

    private void SoltarLoElegido()
    {
        (Recepcion, _bodegaDeLaRecepcion, Borrador) = (null, null, null);
        Lineas.Clear();
    }

    private async Task TraerOrigenesAsync()
    {
        if (Proveedor is not { } p) return;
        if (DeFacturaAnterior)
        {
            var f = await _compras.ListarFacturasAnterioresAsync(p.PublicId);
            Facturas = f.IsSuccess ? [.. f.Value!.Items] : [];
            if (!f.IsSuccess) await _notification.ErrorAsync(f.ErrorMessage ?? "No se pudieron consultar las facturas anteriores.");
            return;
        }
        var r = await _compras.ListarRecepcionesAsync(new FiltroDeCompras { SupplierPersonPublicId = p.PublicId, Status = Confirmada, PageSize = 100 });
        Recepciones = r.IsSuccess ? [.. r.Value!.Items] : [];
        if (!r.IsSuccess) await _notification.ErrorAsync(r.ErrorMessage ?? "No se pudieron consultar las recepciones.");
    }

    public async Task ElegirRecepcionAsync(Guid? recepcion)
    {
        SoltarLoElegido();
        NotaPedida = null;
        if (recepcion is not { } id) return;
        using var carga = Trabajando.Iniciar();
        var r = await _compras.ObtenerRecepcionAsync(id);
        if (!r.IsSuccess || r.Value is not { } doc) { await _notification.ErrorAsync(r.ErrorMessage ?? "No se pudo leer la recepción."); return; }
        Recepcion = id;
        _bodegaDeLaRecepcion = doc.Document.Warehouse?.PublicId;
        foreach (var l in doc.Document.Lines.OrderBy(l => l.LineNumber))
        {
            var saldo = doc.LineBalances.FirstOrDefault(s => s.LinePublicId == l.LinePublicId)?.Returnable;
            Lineas.Add(new LineaADevolver
            {
                ReceiptLinePublicId = l.LinePublicId, OrigenPublicId = id, Origen = doc.Document.DisplayNumber ?? "", Producto = $"{l.Product.Code} · {l.Product.Name}",
                Unidad = l.Unit.Code, Comprado = l.Quantity,
                Devolvible = l.Factor == 0m ? saldo ?? l.Quantity : Math.Round((saldo ?? l.QuantityBase) / l.Factor, 4),
            });
        }
    }

    public bool Elegida(Guid factura) => Lineas.Any(l => l.OrigenPublicId == factura);

    /// <summary>Suma a la devolución las líneas de una factura anterior; una devolución puede llevar productos de varias del mismo proveedor.</summary>
    public async Task AgregarFacturaAsync(Guid factura)
    {
        if (Elegida(factura)) return;
        NotaPedida = null;
        using var carga = Trabajando.Iniciar();
        var r = await _compras.ObtenerFacturaAnteriorAsync(factura);
        if (!r.IsSuccess || r.Value is not { } f) { await _notification.ErrorAsync(r.ErrorMessage ?? "No se pudo leer la factura anterior."); return; }
        var devolvibles = f.Lines.Where(l => l.Returnable > 0m).OrderBy(l => l.LineNumber).ToList();
        if (devolvibles.Count == 0) { await _notification.WarningAsync($"De la factura {f.DisplayNumber} ya se devolvió todo."); return; }
        Lineas.AddRange(devolvibles.Select(l => new LineaADevolver
        {
            PriorInvoiceLinePublicId = l.PublicId, OrigenPublicId = f.PublicId, Origen = f.DisplayNumber, Producto = $"{l.Product.Code} · {l.Product.Name}",
            Unidad = l.Unit.Code, Comprado = l.Quantity, Devolvible = l.Returnable,
        }));
    }

    public void QuitarFactura(Guid factura) => Lineas.RemoveAll(l => l.OrigenPublicId == factura);

    public void DevolverTodo()
    {
        foreach (var l in Lineas) l.Cantidad = l.Devolvible;
    }

    /// <summary>La factura digitada o corregida: se vuelve a leer y queda en la devolución.</summary>
    public async Task FacturaGuardadaAsync(FacturaAnteriorDto factura)
    {
        if (Proveedor?.PublicId != factura.Supplier.PersonPublicId) await CambiarProveedorAsync(SelectorDeProveedor.Desde(factura.Supplier));
        else await TraerOrigenesAsync();
        QuitarFactura(factura.PublicId);
        await AgregarFacturaAsync(factura.PublicId);
    }

    public async Task DescartarFacturaAsync(Guid factura, string motivo)
    {
        using var carga = Trabajando.Iniciar();
        var r = await _compras.DescartarFacturaAnteriorAsync(factura, motivo, _claveDescartar);
        if (!r.IsSuccess) { await _notification.ErrorAsync(r.ErrorMessage ?? "No se pudo quitar la factura anterior."); return; }
        QuitarFactura(factura);
        await TraerOrigenesAsync();
        await _notification.SuccessAsync("Factura anterior quitada.");
    }

    /// <summary>F9 en la página. En la ventana de la factura anterior, la guarda ella (<see cref="GuardarLaFactura"/>).</summary>
    public Func<Task>? GuardarLaFactura { get; set; }

    private Task GuardarConTecla() => Anterior.Visible ? GuardarLaFactura?.Invoke() ?? Task.CompletedTask : GuardarAsync();

    public async Task<bool> GuardarAsync()
    {
        if (LoQueFalta is { } falta) { await _notification.WarningAsync(falta); return false; }
        using var guardado = Trabajando.Iniciar();
        NotaPedida = null;
        var pedido = new BorradorDeCompraRequest(Tipo!.Value, null, DeFacturaAnterior ? Bodega : _bodegaDeLaRecepcion, Proveedor!.PublicId, null, Motivo!.Trim(),
            null, Borrador?.RowVersion,
            [.. Lineas.Where(l => l.Cantidad > 0m).Select(l => new LineaDeCompraRequest(null, Guid.Empty, Guid.Empty, l.Cantidad,
                ReceiptLinePublicId: l.ReceiptLinePublicId, PriorInvoiceLinePublicId: l.PriorInvoiceLinePublicId))]);
        var r = await _compras.GuardarAsync(ComprasClient.Rutas.Devoluciones, Borrador?.PublicId, pedido, _claveGuardar);
        if (!r.IsSuccess || r.Value is null) { await _notification.ErrorAsync(r.ErrorMessage ?? "No se pudo guardar la devolución."); return false; }
        Borrador = r.Value;
        return true;
    }

    private Task ConfirmarOSeguirAsync()
    {
        if (Pendiente is not { } nota) return ConfirmarAsync();
        _nav.NavigateTo(RutaDeLaNota(NotaPedida!.ReturnPublicId, nota));
        return Task.CompletedTask;
    }

    /// <summary>Guarda lo digitado —confirmar un borrador viejo dejaría por fuera el último cambio—, pregunta a Contabilidad y confirma.</summary>
    public async Task ConfirmarAsync()
    {
        if (!await GuardarAsync() || Borrador is not { } b) return;
        if (Validar is not null && !await Validar(b.PublicId)) return;
        using var guardado = Trabajando.Iniciar();
        var r = await _compras.ConfirmarAsync(ComprasClient.Rutas.Devoluciones, b.PublicId, b.RowVersion, _claveConfirmar);
        if (!r.IsSuccess || r.Value is null)
        {
            if (MostrarRechazo?.Invoke(r) != true) await _notification.ErrorAsync(r.ErrorMessage ?? "No se pudo confirmar la devolución.");
            return;
        }
        var enFirme = r.Value.Status == Confirmada;
        await _notification.SuccessAsync(enFirme ? $"Devolución {r.Value.DisplayNumber} confirmada." : "La devolución quedó en aprobación.");
        SoltarLoElegido();
        Motivo = null;
        await TraerOrigenesAsync();
        if (enFirme)
        {
            var nota = await _compras.NotaPorDevolucionAsync(b.PublicId);
            if (nota.IsSuccess) NotaPedida = nota.Value is { Invoices.Count: > 0 } pedida ? pedida : null;
            else await _notification.WarningAsync(nota.ErrorMessage ?? "La devolución quedó confirmada, pero no se pudo consultar qué nota falta: ábrala desde la lista.");
        }
        if (AlConfirmar is not null) await AlConfirmar();
    }

    /// <summary>La nota prellenada: la de ajuste en el documento soporte; la del proveedor en la pantalla de notas, también contra una factura anterior.</summary>
    public static string RutaDeLaNota(Guid devolucion, NotaPorFacturaDto f) => f.Class == ClasesDeCompra.DocumentoSoporte && !f.IsPriorInvoice
        ? $"/compras/documentos-soporte/nuevo?corrige={f.InvoicePublicId}&devolucion={devolucion}"
        : $"/compras/notas-proveedor?devolucion={devolucion}&factura={f.InvoicePublicId}";
}
