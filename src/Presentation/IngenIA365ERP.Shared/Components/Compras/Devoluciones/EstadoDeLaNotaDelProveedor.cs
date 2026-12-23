using IngenIA365ERP.Shared.Components.Shared;
using IngenIA365ERP.Shared.Models.Compras;
using IngenIA365ERP.Shared.Services;
using IngenIA365ERP.Shared.Services.Compras;
using IngenIA365ERP.Shared.Services.Http;
using IngenIA365ERP.Shared.Services.Inventario;
using IngenIA365ERP.Shared.Services.Teclado;
using Microsoft.AspNetCore.Components.Forms;

namespace IngenIA365ERP.Shared.Components.Compras.Devoluciones;

/// <summary>La factura que corrige una nota: del ERP o anterior.</summary>
public sealed record FacturaPorCorregir(Guid PublicId, bool Anterior, string Texto);

/// <summary>Una línea de la factura con lo que acredita la nota. En una factura anterior se escribe la cantidad (hasta <see cref="Acreditable"/>) y sale el valor.</summary>
public sealed class LineaDeLaNota
{
    public Guid LineaDeLaFactura { get; init; }
    public Guid? Producto { get; init; }
    public string Texto { get; init; } = "";
    public string Unidad { get; init; } = "";
    public decimal Facturado { get; init; }

    /// <summary>Lo devuelto y confirmado que aún no tiene nota; nulo en una factura del ERP.</summary>
    public decimal? Acreditable { get; init; }

    /// <summary>El neto de la línea en la factura anterior.</summary>
    public decimal Neto { get; init; }
    public decimal Cantidad { get; private set; }
    public decimal Valor { get; set; }
    public bool AfectaCosto { get; set; }
    public bool SePasa => Acreditable is { } tope && Cantidad > tope;

    /// <summary>El valor que corresponde a la cantidad: la parte del neto de la factura.</summary>
    public decimal ValorDeLaCantidad => Facturado <= 0m ? 0m : Math.Round(Neto * Cantidad / Facturado, 2, MidpointRounding.AwayFromZero);

    public void CambiarCantidad(decimal cantidad)
    {
        Cantidad = cantidad;
        Valor = ValorDeLaCantidad;
    }

    public bool VaEnLaNota => Acreditable is null ? Valor > 0m : Cantidad > 0m;
}

/// <summary>
/// Feature 039: la nota crédito o débito que emitió el proveedor, contra una factura del ERP o una anterior; a mano, desde su XML o prellenada con lo que pidió
/// una devolución. F10 guarda, pregunta a Contabilidad y confirma, y sigue con la siguiente nota de la misma devolución. (nuevo)
/// </summary>
public sealed class EstadoDeLaNotaDelProveedor
{
    public static readonly string[] TeclasRegistradas = ["F9", "F10"];
    public const string Credito = "Credit";
    public const string Debito = "Debit";
    private const int Confirmada = 2;

    /// <summary>Lo que puede diferir, por redondeo, el total del XML del que calcula el servidor.</summary>
    private const decimal ToleranciaDelXml = 1m;

    private readonly ComprasClient _compras;
    private readonly InventarioClient _inventario;
    private readonly INotificationService _notification;
    private readonly ClaveDeOperacion _claveGuardar = new(), _claveConfirmar = new();
    private Guid? _devolucion;
    private decimal? _totalDelXml;

    public EstadoDeLaNotaDelProveedor(ComprasClient compras, InventarioClient inventario, INotificationService notification)
    {
        (_compras, _inventario, _notification) = (compras, inventario, notification);
        Comandos = new TablaDeComandos(
        [
            new("F9", "Guardar y calcular", () => GuardarAsync(), () => PuedeGuardar, PorQueNo: () => LoQueFalta),
            new("F10", "Confirmar la nota", ConfirmarAsync, () => PuedeGuardar, PorQueNo: () => LoQueFalta),
        ]);
    }

    public TablaDeComandos Comandos { get; }
    public EstadoDeCarga Trabajando { get; } = new();
    public PersonSearchPicker.PersonSearchItem? Proveedor { get; private set; }
    public List<TipoDeDocumentoDto> Tipos { get; private set; } = [];
    public List<FacturaPorCorregir> Facturas { get; private set; } = [];
    public FacturaPorCorregir? Factura { get; private set; }
    public List<LineaDeLaNota> Lineas { get; } = [];
    public Guid? Tipo { get; set; }
    public string Clase { get; set; } = Credito;
    public string? Prefijo { get; set; }
    public string? Numero { get; set; }
    public string? Cude { get; set; }
    public DateOnly? Emision { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public string? Motivo { get; set; }

    /// <summary>La referencia de la devolución que pidió la nota.</summary>
    public string? Referencia { get; private set; }
    public DocumentoDeInventarioDto? Borrador { get; private set; }
    public IReadOnlyList<string> AvisosDelXml { get; private set; } = [];

    /// <summary>El número de la nota recién confirmada: la pantalla dice dónde ver el saldo a favor.</summary>
    public string? NotaConfirmada { get; private set; }

    public Func<Guid, Task<bool>>? Validar { get; set; }
    public Func<ResultadoDeInventario<ResultadoDeConfirmacionDto>, bool>? MostrarRechazo { get; set; }
    public Func<Task>? AlConfirmar { get; set; }

    public bool DeFacturaAnterior => Factura?.Anterior == true;
    public bool PuedeGuardar => LoQueFalta is null && !Trabajando.Activa;

    public string? LoQueFalta =>
        Proveedor is null ? "Elija el proveedor."
        : Factura is null ? "Elija la factura que corrige la nota."
        : Tipo is null ? "Elija el tipo de documento."
        : string.IsNullOrWhiteSpace(Numero) ? "Escriba el número de la nota del proveedor."
        : Emision is null ? "Escriba la fecha de emisión de la nota."
        : Lineas.FirstOrDefault(l => l.SePasa) is { } l ? $"De {l.Texto} se pueden acreditar como máximo {l.Acreditable:0.####} {l.Unidad}: lo devuelto que no tiene nota."
        : !Lineas.Any(x => x.VaEnLaNota) ? (DeFacturaAnterior ? "Escriba la cantidad que acredita la nota en al menos una línea." : "Escriba el valor de la nota en al menos una línea.")
        : null;

    /// <summary>La diferencia entre el total del XML y el que calculó el servidor; nula si cuadran o no hay XML.</summary>
    public string? DiferenciaConElXml => _totalDelXml is { } xml && Borrador?.Totals is { } t && Math.Abs(xml - t.Total) > ToleranciaDelXml
        ? $"El XML del proveedor suma {xml:N2} con impuestos y lo calculado suma {t.Total:N2}: revise las cantidades y los valores."
        : null;

    public async Task IniciarAsync(Guid? devolucion, Guid? factura)
    {
        using var carga = Trabajando.Iniciar();
        var tipos = await _inventario.ListarTiposAsync(grupo: 1);
        if (!tipos.IsSuccess) await _notification.ErrorAsync(tipos.ErrorMessage ?? "No se pudieron leer los tipos de documento.");
        Tipos = tipos.IsSuccess ? [.. (tipos.Value ?? []).Where(t => t.IsActive && t.Class == ClasesDeCompra.Nota)] : [];
        Tipo = Tipos.FirstOrDefault()?.PublicId;
        if (devolucion is { } d && factura is { } f) await PrellenarDesdeLaDevolucionAsync(d, f);
    }

    /// <summary>
    /// La nota crédito que pide una devolución: el proveedor, la factura (del ERP o anterior), las líneas con lo devuelto, el motivo y la referencia. Falta lo
    /// que pone el proveedor: su número, su CUDE y la fecha.
    /// </summary>
    private async Task PrellenarDesdeLaDevolucionAsync(Guid devolucion, Guid factura)
    {
        var p = await _compras.NotaPorDevolucionAsync(devolucion);
        if (!p.IsSuccess || p.Value is null) { await _notification.ErrorAsync(p.ErrorMessage ?? "No se pudo leer la devolución."); return; }
        if (p.Value.Invoices.FirstOrDefault(f => f.InvoicePublicId == factura) is not { } propuesta) { await _notification.WarningAsync("La devolución no pide nota sobre esa factura."); return; }
        PersonSearchPicker.PersonSearchItem? proveedor;
        if (propuesta.IsPriorInvoice)
        {
            var f = await _compras.ObtenerFacturaAnteriorAsync(factura);
            if (!f.IsSuccess || f.Value is null) { await _notification.ErrorAsync(f.ErrorMessage ?? "No se pudo leer la factura anterior."); return; }
            proveedor = SelectorDeProveedor.Desde(f.Value.Supplier);
        }
        else
        {
            var f = await _compras.ObtenerFacturaAsync(factura);
            if (!f.IsSuccess || f.Value is null) { await _notification.ErrorAsync(f.ErrorMessage ?? "No se pudo leer la factura."); return; }
            proveedor = SelectorDeProveedor.Desde(f.Value.Document.Counterparty);
        }
        if (proveedor is null) { await _notification.ErrorAsync("La factura no tiene proveedor."); return; }
        await CambiarProveedorAsync(proveedor);
        await ElegirFacturaAsync(factura);
        if (Factura is null) return;
        _devolucion = devolucion;
        Clase = Credito;
        foreach (var l in Lineas)
        {
            var pedidas = propuesta.Lines.Where(x => x.InvoiceLinePublicId == l.LineaDeLaFactura).ToList();
            if (l.Acreditable is { } tope) l.CambiarCantidad(Math.Min(tope, pedidas.Sum(x => x.Quantity)));
            else l.Valor = pedidas.Sum(x => x.Amount);
        }
        Referencia = p.Value.Reference;
        Motivo = $"Devolución de mercancía {p.Value.ReturnNumber}".Trim();
        await _notification.InfoAsync("Nota prellenada con lo devuelto: escriba el número, el CUDE y la fecha de la nota que emitió el proveedor, o léala de su XML.");
    }

    public async Task CambiarProveedorAsync(PersonSearchPicker.PersonSearchItem? proveedor)
    {
        Proveedor = proveedor;
        SoltarLaFactura();
        Facturas = [];
        if (proveedor is null) return;
        using var carga = Trabajando.Iniciar();
        var delErp = await _compras.ListarFacturasAsync(new FiltroDeCompras { SupplierPersonPublicId = proveedor.PublicId, Status = Confirmada, PageSize = 100 });
        var anteriores = await _compras.ListarFacturasAnterioresAsync(proveedor.PublicId);
        if (!delErp.IsSuccess || !anteriores.IsSuccess)
            await _notification.ErrorAsync(delErp.ErrorMessage ?? anteriores.ErrorMessage ?? "No se pudieron consultar las facturas del proveedor.");
        Facturas =
        [
            .. (delErp.Value?.Items ?? []).Select(f => new FacturaPorCorregir(f.Document.PublicId, false,
                $"{f.Supplier?.Prefix}{f.Supplier?.Number} · registro {f.Document.DisplayNumber} · {f.Document.Total:N2}")),
            // Sólo se acredita lo devuelto: una factura anterior sin devoluciones no tiene qué acreditar.
            .. (anteriores.Value?.Items ?? []).Where(f => f.HasReturns).Select(f => new FacturaPorCorregir(f.PublicId, true,
                $"{f.DisplayNumber} · factura anterior del {f.IssueDate:dd/MM/yyyy} · {f.Total:N2}")),
        ];
    }

    private void SoltarLaFactura()
    {
        (Factura, Borrador, _devolucion, Referencia) = (null, null, null, null);
        Lineas.Clear();
    }

    public async Task ElegirFacturaAsync(Guid? factura)
    {
        SoltarLaFactura();
        if (factura is not { } id || Facturas.FirstOrDefault(f => f.PublicId == id) is not { } elegida) return;
        using var carga = Trabajando.Iniciar();
        if (elegida.Anterior)
        {
            var a = await _compras.ObtenerFacturaAnteriorAsync(id);
            if (!a.IsSuccess || a.Value is null) { await _notification.ErrorAsync(a.ErrorMessage ?? "No se pudo leer la factura anterior."); return; }
            Clase = Credito;
            Lineas.AddRange(a.Value.Lines.OrderBy(l => l.LineNumber).Select(l => new LineaDeLaNota
            {
                LineaDeLaFactura = l.PublicId, Producto = l.Product.PublicId, Texto = $"{l.Product.Code} · {l.Product.Name}", Unidad = l.Unit.Code,
                Facturado = l.Quantity, Acreditable = Math.Max(0m, l.Returned - l.Credited), Neto = l.NetAmount,
            }));
        }
        else
        {
            var r = await _compras.ObtenerFacturaAsync(id);
            if (!r.IsSuccess || r.Value is null) { await _notification.ErrorAsync(r.ErrorMessage ?? "No se pudo leer la factura."); return; }
            Lineas.AddRange(r.Value.Document.Lines.OrderBy(l => l.LineNumber).Select(l => new LineaDeLaNota
            {
                LineaDeLaFactura = l.LinePublicId, Producto = l.Product.PublicId, Texto = $"{l.Product.Code} · {l.Product.Name}", Unidad = l.Unit.Code, Facturado = l.Quantity,
            }));
        }
        Factura = elegida;
    }

    /// <summary>
    /// Lee la nota crédito del XML del proveedor. Si la pantalla venía de una devolución, sólo toma el número, el CUDE y la fecha —las líneas son las de lo
    /// devuelto—; si no, busca la factura que corrige y pone las cantidades y los valores del XML.
    /// </summary>
    public async Task LeerXmlAsync(InputFileChangeEventArgs e)
    {
        using var carga = Trabajando.Iniciar();
        if (await ArchivoDeCompra.LeerAsync(e, _notification) is not { } contenido) return;
        var r = await _compras.PrellenarNotaAsync(e.File.Name, contenido);
        if (!r.IsSuccess || r.Value is not { } x) { await _notification.ErrorAsync(r.ErrorMessage ?? "No se pudo leer el archivo."); return; }
        var avisos = new List<string>(x.Warnings);
        if (x.AlreadyRegistered is { } registrada) avisos.Add(registrada);
        var facturaDelXml = x.InvoicePublicId ?? x.PriorInvoicePublicId;
        if (_devolucion is not null && (x.Supplier.PersonPublicId != Proveedor?.PublicId || (facturaDelXml is not null && facturaDelXml != Factura?.PublicId)))
        {
            AvisosDelXml = [$"El XML es de la nota {x.Prefix}{x.Number} de {x.Supplier.Name} sobre la factura {x.CorrectedInvoiceNumber}, que no es la de esta devolución: no se tomó nada."];
            return;
        }
        (Prefijo, Numero, Cude, Emision, Clase) = (x.Prefix, x.Number, x.Cude, x.IssueDate, Credito);
        _totalDelXml = x.Totals.TaxInclusive;
        if (_devolucion is null)
        {
            if (x.Supplier.PersonPublicId is { } persona && persona != Proveedor?.PublicId)
                await CambiarProveedorAsync(new PersonSearchPicker.PersonSearchItem { PublicId = persona, IdentificationNumber = x.Supplier.DocumentNumber, FullName = x.Supplier.Name });
            if (facturaDelXml is { } f) await ElegirFacturaAsync(f);
            if (Factura is null) avisos.Add($"No se encontró la factura {x.CorrectedInvoiceNumber ?? "que corrige la nota"}: elíjala, o registre primero la devolución de la factura anterior.");
            else PonerLoDelXml(x, avisos);
        }
        AvisosDelXml = avisos;
    }

    private void PonerLoDelXml(PrellenadoDeNotaDto x, List<string> avisos)
    {
        foreach (var l in x.Lines)
        {
            var linea = l.SuggestedProductPublicId is { } producto ? Lineas.FirstOrDefault(o => o.Producto == producto && !o.VaEnLaNota) : null;
            if (linea is null) { avisos.Add($"«{l.Description}» no se encontró en la factura: póngala a mano."); continue; }
            if (linea.Acreditable is not null) linea.CambiarCantidad(l.Quantity);
            linea.Valor = Math.Round(l.Quantity * l.UnitPrice, 2, MidpointRounding.AwayFromZero) - l.Discount;
        }
    }

    public async Task<bool> GuardarAsync()
    {
        if (LoQueFalta is { } falta) { await _notification.WarningAsync(falta); return false; }
        using var guardado = Trabajando.Iniciar();
        NotaConfirmada = null;
        var pedido = new BorradorDeCompraRequest(Tipo!.Value, null, null, Proveedor!.PublicId, Referencia, Texto(Motivo), null, Borrador?.RowVersion,
            [.. Lineas.Where(l => l.VaEnLaNota).Select(l => DeFacturaAnterior
                ? new LineaDeCompraRequest(null, Guid.Empty, Guid.Empty, l.Cantidad, Amount: l.Valor == l.ValorDeLaCantidad ? null : l.Valor, PriorInvoiceLinePublicId: l.LineaDeLaFactura)
                : new LineaDeCompraRequest(null, Guid.Empty, Guid.Empty, 0m, InvoiceLinePublicId: l.LineaDeLaFactura, Amount: l.Valor, AffectsCost: l.AfectaCosto ? true : null))],
            Supplier: new DocumentoDelProveedorRequest(Texto(Prefijo), Numero!.Trim(), Texto(Cude), Emision!.Value, null, null, Texto(Cude) is not null),
            SupplierInvoicePublicId: DeFacturaAnterior ? null : Factura!.PublicId, NoteKind: DeFacturaAnterior ? Credito : Clase);
        var r = await _compras.GuardarAsync(ComprasClient.Rutas.Notas, Borrador?.PublicId, pedido, _claveGuardar);
        if (!r.IsSuccess || r.Value is null) { await _notification.ErrorAsync(r.ErrorMessage ?? "No se pudo guardar la nota."); return false; }
        Borrador = r.Value;
        return true;
    }

    public async Task ConfirmarAsync()
    {
        if (!await GuardarAsync() || Borrador is not { } b) return;
        if (Validar is not null && !await Validar(b.PublicId)) return;
        using var guardado = Trabajando.Iniciar();
        var r = await _compras.ConfirmarAsync(ComprasClient.Rutas.Notas, b.PublicId, b.RowVersion, _claveConfirmar);
        if (!r.IsSuccess || r.Value is null)
        {
            if (MostrarRechazo?.Invoke(r) != true) await _notification.ErrorAsync(r.ErrorMessage ?? "No se pudo confirmar la nota.");
            return;
        }
        var enFirme = r.Value.Status == Confirmada;
        await _notification.SuccessAsync(enFirme ? $"Nota {r.Value.DisplayNumber} registrada." : "La nota quedó en aprobación.");
        var (devolucion, factura) = (_devolucion, Factura?.PublicId);
        (Numero, Prefijo, Cude, Motivo, _totalDelXml, AvisosDelXml) = (null, null, null, null, null, []);
        SoltarLaFactura();
        if (enFirme) NotaConfirmada = r.Value.DisplayNumber;
        if (AlConfirmar is not null) await AlConfirmar();
        // Una devolución de varias facturas pide una nota por cada una: se sigue con la que falta.
        if (devolucion is not { } d) return;
        var p = await _compras.NotaPorDevolucionAsync(d);
        if (p.IsSuccess && p.Value?.Invoices.FirstOrDefault(f => !f.Covered && f.Notes.Count == 0 && f.InvoicePublicId != factura && f.Class != ClasesDeCompra.DocumentoSoporte) is { } siguiente)
            await PrellenarDesdeLaDevolucionAsync(d, siguiente.InvoicePublicId);
    }

    private static string? Texto(string? t) => string.IsNullOrWhiteSpace(t) ? null : t.Trim();
}
