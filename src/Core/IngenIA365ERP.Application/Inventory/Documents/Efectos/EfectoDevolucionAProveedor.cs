using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Inventory.Common;
using IngenIA365ERP.Application.Inventory.Integration;
using IngenIA365ERP.Application.Inventory.Kardex;
using IngenIA365ERP.Application.Inventory.Purchasing;
using IngenIA365ERP.Application.Inventory.Purchasing.Common;
using IngenIA365ERP.Domain.Entities.Inventory.Documents;
using IngenIA365ERP.Domain.Entities.Inventory.Transactions;
using IngenIA365ERP.Domain.Enums.Inventory;
using IngenIA365ERP.Domain.Inventory.Costing;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Inventory.Documents.Efectos;

/// <summary>
/// La estrategia de <c>SupplierReturn</c> (feature 012, T343; FR-044, FR-051; contracts/api.md §14.6; mensajes.md §6.8, §6.10).
/// (nuevo)
/// <list type="bullet">
/// <item>toda línea va enlazada (<c>ReturnOf</c>) a una línea de recepción confirmada del mismo proveedor
/// (<c>Inventory.Return.ReceiptLineRequired</c>) y no pasa de lo recibido menos lo ya devuelto
/// (<c>Inventory.Return.ExceedsReceived</c>);</item>
/// <item>sale al <b>costo con que entró</b> (<see cref="ValoracionDelMovimiento.DevolucionDeEntrada"/> con el costo de la fila del
/// kardex de la recepción), aunque el promedio haya cambiado; la diferencia con el promedio vigente es
/// <c>KardexReason.VoidDifference</c> sobre esa entrada y viaja en un <c>AjusteDeCostoReconocido</c> por recepción;</item>
/// <item>sin disponible suficiente, <c>Inventory.Stock.Insufficient</c> (lo decide <see cref="RegistroDeKardex"/>);</item>
/// <item>emite <c>DevolucionRegistrada</c> v1 (<c>DevolucionAProveedor</c>, <c>Exit</c>) y copia el modo de su recepción
/// (derivado, data-model §5.3);</item>
/// <item>revisión comercial (2026-11-12): si lo devuelto ya lo facturó el proveedor, la devolución no toca su factura: hace falta su nota crédito
/// (o, si lo cubrió un documento soporte, la nota de ajuste del soporte, obligatoria por la regla de la clase). Lo dice
/// <see cref="Purchasing.GetReturnCreditProposalQuery"/>, que propone las líneas de la nota; la pantalla la abre prellenada.</item>
/// <item>feature 039: también contra una <b>factura anterior</b> del proveedor (la que el ERP no compró, <c>INV_PriorSupplierInvoices</c>): no más de
/// lo comprado menos lo devuelto, y sale al <b>precio neto</b> de esa factura (más el IVA que fue al costo). No hay fila del kardex que devolver, así que
/// la <c>VoidDifference</c> queda sin <c>AffectsEntryId</c> —como la regularización de un negativo— y su ajuste nombra como afectada la propia
/// devolución. Se eligió ese costo, y no el promedio, porque es lo que el proveedor acredita: la mercancía por facturar queda en cero con su nota;</item>
/// <item>feature 039: lo que se puede devolver se vuelve a mirar <b>dentro</b> del cerrojo, para los dos orígenes; y una devolución con su nota
/// registrada no se anula antes que la nota.</item>
/// </list>
/// </summary>
public sealed class EfectoDevolucionAProveedor(
    RegistroDeKardex registro,
    ReversionDeKardex reversion,
    EmisionDeInventario emision,
    IMaestrosDelDocumento maestros,
    VinculosDeCompra vinculos,
    IApplicationDbContext db,
    ConsumoDeFacturasAnteriores? anteriores = null) : EfectoDeClaseBase
{
    private readonly ConsumoDeFacturasAnteriores _anteriores = anteriores ?? new ConsumoDeFacturasAnteriores(db);

    /// <summary>Las facturas anteriores que toca cada documento (feature 039): se bloquean con el cerrojo del flujo.</summary>
    private readonly Dictionary<Guid, IReadOnlyList<int>> _facturasAnteriores = [];

    private readonly Dictionary<Guid, (PreparacionDelRegistro Preparacion, IReadOnlyList<MovimientoDeKardex> Movimientos, IReadOnlyList<InventoryDocument> Recepciones)> _preparados = [];
    private readonly Dictionary<Guid, RegistroHecho> _registrados = [];
    private readonly Dictionary<Guid, ReversionHecha> _revertidos = [];

    public override DocumentClass Clase => DocumentClass.SupplierReturn;

    public override Task<IReadOnlyList<Error>> AvisosDelBorradorAsync(ContextoDeEfecto contexto, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Error>>([]);

    public override async Task<IReadOnlyList<InventoryDocument>> OrigenesDelModoAsync(ContextoDeEfecto contexto, CancellationToken ct) =>
        _preparados.TryGetValue(contexto.Documento.PublicId, out var p)
            ? p.Recepciones.Where(r => r.Status == DocumentStatus.Confirmed).ToList()
            : (await vinculos.OrigenesAsync(contexto.Documento, DocumentLinkKind.ReturnOf, ct)).Where(r => r.Status == DocumentStatus.Confirmed).ToList();

    public override async Task<Result> ValidarAsync(ContextoDeEfecto contexto, CancellationToken ct)
    {
        var documento = contexto.Documento;
        if (contexto.EsAnulacion)
        {
            if (await ConNotaAsync(contexto.Original!, ct) is { } conNota) return Result.Failure(conNota);
            _facturasAnteriores[documento.PublicId] = await FacturasDeAsync(contexto.Original!, ct);
            var reversa = await reversion.MovimientosAsync(documento, contexto.Original!, ct);
            if (reversa.Count == 0) return Result.Success();
            var prep = await registro.PrepararAsync(documento, reversa, ct);
            if (prep.IsFailure) return Result.Failure(prep.Error);
            _preparados[documento.PublicId] = (prep.Value, reversa, []);
            return Result.Success();
        }

        var comunes = await ReglasDeCompra.ComunesAsync(contexto, maestros, ct);
        if (comunes is not null) return Result.Failure(comunes);
        var productos = await ReglasDeCompra.ProductosDeMercanciaAsync(documento, maestros, ct);
        if (productos.Count > 0) return Result.Failure(productos[0]);
        if (documento.WarehouseId is not int bodega) return Result.Failure(InventoryErrors.FieldRequired(ReglasDelDocumento.CampoBodega));

        var vivas = documento.Lines.Where(l => !l.IsDeleted).OrderBy(l => l.LineNumber).ToList();
        if (vivas.Any(l => l.PriorInvoiceLineId is not null)) return await ValidarContraFacturaAnteriorAsync(documento, bodega, vivas, ct);

        var pares = await vinculos.DeAsync(documento, DocumentLinkKind.ReturnOf, ct);
        var porLinea = pares.GroupBy(p => p.TargetLineId).ToDictionary(g => g.Key, g => g.First());
        foreach (var linea in vivas)
            if (!porLinea.ContainsKey(linea.Id)) return Result.Failure(ErroresDeCompras.ReturnReceiptLineRequired(linea.LineNumber));

        var lineasDeRecepcion = pares.Select(p => p.SourceLineId).Distinct().ToList();
        var origenes = await db.InventoryDocumentLines.AsNoTracking().Where(l => lineasDeRecepcion.Contains(l.Id)).ToDictionaryAsync(l => l.Id, ct);
        var recepciones = await vinculos.OrigenesAsync(documento, DocumentLinkKind.ReturnOf, ct);
        foreach (var linea in vivas)
        {
            var origen = origenes[porLinea[linea.Id].SourceLineId];
            var recepcion = recepciones.First(r => r.Id == origen.DocumentId);
            var numero = VistaDeDocumentos.NumeroVisible(recepcion.Prefix, recepcion.Number);
            if (recepcion.Status != DocumentStatus.Confirmed) return Result.Failure(ErroresDeCompras.ReceiptNotConfirmed(linea.LineNumber, recepcion.PublicId, numero));
            if (recepcion.CounterpartyPersonId != documento.CounterpartyPersonId)
                return Result.Failure(ErroresDeCompras.ReceiptFromOtherSupplier(linea.LineNumber, recepcion.PublicId, numero));
        }

        if (await DeMasContraRecepcionesAsync(documento, ct) is { } deMas) return Result.Failure(deMas);

        // Cada línea sale al costo de la fila del kardex de su línea de recepción (la entrada que devuelve).
        var entradas = await db.KardexEntries.AsNoTracking()
            .Where(k => lineasDeRecepcion.Contains(k.DocumentLineId) && k.Kind == KardexEntryKind.Entry)
            .ToListAsync(ct);
        var movimientos = new List<MovimientoDeKardex>(vivas.Count);
        foreach (var linea in vivas.Where(l => l.QuantityBase > 0m))
        {
            var entrada = entradas.Where(k => k.DocumentLineId == porLinea[linea.Id].SourceLineId).OrderBy(k => k.Id).FirstOrDefault();
            if (entrada is null) return Result.Failure(ErroresDeCompras.ReturnReceiptLineRequired(linea.LineNumber));
            movimientos.Add(new MovimientoDeKardex(linea, bodega, -linea.QuantityBase, ValoracionDelMovimiento.DevolucionDeEntrada, entrada.UnitCost,
                entrada, LocationId: linea.LocationId));
        }

        var preparado = await registro.PrepararAsync(documento, movimientos, ct);
        if (preparado.IsFailure) return Result.Failure(preparado.Error);
        _preparados[documento.PublicId] = (preparado.Value, movimientos, recepciones);
        return Result.Success();
    }

    /// <summary>Feature 039: la devolución contra facturas anteriores, cada línea a su costo neto de compra y sin entrada del kardex de origen.</summary>
    private async Task<Result> ValidarContraFacturaAnteriorAsync(InventoryDocument documento, int bodega, List<InventoryDocumentLine> vivas, CancellationToken ct)
    {
        if (await _anteriores.RevisarDevolucionAsync(documento, ct) is { } problema) return Result.Failure(problema);
        var lineas = await _anteriores.LineasAsync(ConsumoDeFacturasAnteriores.LineasDe(documento), ct);
        var movimientos = vivas.Where(l => l.QuantityBase > 0m)
            .Select(l => new MovimientoDeKardex(l, bodega, -l.QuantityBase, ValoracionDelMovimiento.DevolucionDeEntrada,
                lineas[l.PriorInvoiceLineId!.Value].CostoUnitario(), null, LocationId: l.LocationId))
            .ToList();
        var preparado = await registro.PrepararAsync(documento, movimientos, ct);
        if (preparado.IsFailure) return Result.Failure(preparado.Error);
        _preparados[documento.PublicId] = (preparado.Value, movimientos, []);
        _facturasAnteriores[documento.PublicId] = lineas.Values.Select(l => l.PriorSupplierInvoiceId).Distinct().ToList();
        return Result.Success();
    }

    /// <summary>Lo devuelto de cada línea de recepción, con esta devolución, no pasa de lo recibido. Nulo si cabe.</summary>
    private async Task<Error?> DeMasContraRecepcionesAsync(InventoryDocument documento, CancellationToken ct)
    {
        var pares = await vinculos.DeAsync(documento, DocumentLinkKind.ReturnOf, ct);
        var porLinea = pares.GroupBy(p => p.TargetLineId).ToDictionary(g => g.Key, g => g.First().SourceLineId);
        var ids = porLinea.Values.Distinct().ToList();
        var recibido = await db.InventoryDocumentLines.AsNoTracking().Where(l => ids.Contains(l.Id)).ToDictionaryAsync(l => l.Id, l => l.QuantityBase, ct);
        var consumo = await vinculos.ConsumoAsync(ids, documento.Id, ct);
        foreach (var grupo in documento.Lines.Where(l => !l.IsDeleted && porLinea.ContainsKey(l.Id)).OrderBy(l => l.LineNumber).GroupBy(l => porLinea[l.Id]))
        {
            var devuelto = consumo.GetValueOrDefault(grupo.Key)?.Devuelto ?? 0m;
            if (devuelto + grupo.Sum(l => l.QuantityBase) > recibido[grupo.Key])
                return ErroresDeCompras.ReturnExceedsReceived(grupo.First().LineNumber, recibido[grupo.Key], devuelto);
        }
        return null;
    }

    /// <summary>
    /// Feature 039: la nota de la devolución (la que lleva su referencia, o la que acredita lo que se devolvió de una factura anterior) se anula primero:
    /// sin la devolución acreditaría mercancía que no salió. Nulo si no hay.
    /// </summary>
    private async Task<Error?> ConNotaAsync(InventoryDocument devolucion, CancellationToken ct)
    {
        if (await _anteriores.RevisarAnulacionDeDevolucionAsync(devolucion, ct) is { } acreditada) return acreditada;
        if (devolucion.Number is null) return null;
        var referencia = GetReturnCreditProposalQueryHandler.Referencia(VistaDeDocumentos.NumeroVisible(devolucion.Prefix, devolucion.Number));
        var notas = await db.InventoryDocuments.AsNoTracking()
            .Where(d => (d.Class == DocumentClass.SupplierNote || d.Class == DocumentClass.SupportDocumentAdjustmentNote)
                        && (d.Status == DocumentStatus.PendingApproval || d.Status == DocumentStatus.Confirmed)
                        && d.CounterpartyPersonId == devolucion.CounterpartyPersonId && d.ExternalReference == referencia)
            .Select(d => new { d.PublicId, d.Class, d.Prefix, d.Number, d.Status }).ToListAsync(ct);
        return notas.Count == 0 ? null : InventoryErrors.HasDependents(notas
            .Select(d => new InventoryErrors.Dependiente(d.PublicId, d.Class.ToString(), VistaDeDocumentos.NumeroVisible(d.Prefix, d.Number), d.Status.ToString())).ToList());
    }

    private async Task<IReadOnlyList<int>> FacturasDeAsync(InventoryDocument devolucion, CancellationToken ct)
    {
        var ids = ConsumoDeFacturasAnteriores.LineasDe(devolucion);
        return ids.Count == 0 ? [] : await db.PriorSupplierInvoiceLines.AsNoTracking().IgnoreQueryFilters().Where(l => ids.Contains(l.Id))
            .Select(l => l.PriorSupplierInvoiceId).Distinct().ToListAsync(ct);
    }

    public override decimal MontoParaAprobar(ContextoDeEfecto contexto) =>
        _preparados.TryGetValue(contexto.Documento.PublicId, out var p) ? p.Preparacion.ValorEstimado : base.MontoParaAprobar(contexto);

    public override PedidoDeCerrojo Cerrojo(ContextoDeEfecto contexto) =>
        _preparados.TryGetValue(contexto.Documento.PublicId, out var p)
            ? p.Preparacion.Cerrojo with
            {
                Bodegas = base.Cerrojo(contexto).Bodegas.Concat(p.Preparacion.Cerrojo.Bodegas).Distinct().ToList(),
                DocumentosDeOrigen = p.Recepciones.Select(r => r.Id).ToList(),
                FacturasAnteriores = _facturasAnteriores.GetValueOrDefault(contexto.Documento.PublicId) ?? [],
            }
            : base.Cerrojo(contexto) with { FacturasAnteriores = _facturasAnteriores.GetValueOrDefault(contexto.Documento.PublicId) ?? [] };

    public override async Task<Result> AplicarAsync(ContextoDeEfecto contexto, CancellationToken ct)
    {
        var (_, movimientos, _) = _preparados[contexto.Documento.PublicId];
        // Feature 039: con el origen ya bloqueado, otra devolución pudo llevarse lo que quedaba.
        var deMas = contexto.Documento.Lines.Any(l => !l.IsDeleted && l.PriorInvoiceLineId is not null)
            ? await _anteriores.RevisarDevolucionAsync(contexto.Documento, ct)
            : await DeMasContraRecepcionesAsync(contexto.Documento, ct);
        if (deMas is not null) return Result.Failure(deMas);
        var registrado = await registro.RegistrarAsync(contexto.Documento, movimientos, ct);
        if (registrado.IsFailure) return Result.Failure(registrado.Error);
        _registrados[contexto.Documento.PublicId] = registrado.Value;
        return Result.Success();
    }

    public override async Task<IReadOnlyList<object>> MensajesAsync(ContextoDeEfecto contexto, CancellationToken ct)
    {
        var documento = contexto.Documento;
        var filas = _registrados.TryGetValue(documento.PublicId, out var hecho)
            ? hecho.Lineas.ToList()
            : await ReglasDeCompra.KardexDelDocumentoAsync(db, documento, ct);
        if (filas.Count == 0) return [];

        var contenidos = new List<object> { await emision.DevolucionAProveedorAsync(documento, filas, ct) };
        // La diferencia contra el promedio (VoidDifference) corrige la entrada de la recepción: uno por recepción afectada.
        var diferencias = filas.Where(f => f.Kind == KardexEntryKind.CostAdjustment && f.Reason == KardexReason.VoidDifference).ToList();
        if (diferencias.Count > 0)
        {
            var entradas = diferencias.Select(d => d.AffectsEntryId).OfType<long>().Distinct().ToList();
            var documentoDeEntrada = await db.KardexEntries.AsNoTracking().Where(k => entradas.Contains(k.Id))
                .ToDictionaryAsync(k => k.Id, k => k.DocumentId, ct);
            foreach (var porRecepcion in diferencias.GroupBy(d => d.AffectsEntryId is long e && documentoDeEntrada.TryGetValue(e, out var doc) ? doc : 0))
            {
                if (porRecepcion.Key == 0)
                {
                    // Feature 039: contra una factura anterior no hay entrada que corregir; la diferencia la causa la propia devolución.
                    contenidos.Add(await emision.AjusteDeCostoAsync(documento, KardexReason.VoidDifference, documento.OperationDate, porRecepcion.ToList(), ct));
                    continue;
                }
                var recepcion = await db.InventoryDocuments.AsNoTracking().FirstAsync(d => d.Id == porRecepcion.Key, ct);
                contenidos.Add(await emision.AjusteDeCostoAsync(recepcion, KardexReason.VoidDifference, documento.OperationDate, porRecepcion.ToList(), ct));
            }
        }
        return contenidos;
    }

    /// <summary>
    /// T520: la <c>DevolucionRegistrada</c> del borrador para la validación previa. Feature 039: al costo con que saldrá y, si no es el promedio
    /// vigente, con su <c>AjusteDeCostoReconocido</c>: a quien le falte la regla del ajuste de costo se le dice antes de confirmar y no después.
    /// </summary>
    public override async Task<IReadOnlyList<object>> MensajesProvisionalesAsync(ContextoDeEfecto contexto, CancellationToken ct)
    {
        if (contexto.EsAnulacion) return await MensajesDeAnulacionAsync(contexto, ct);
        if (contexto.Documento.WarehouseId is not int bodega) return [];
        if (_preparados.TryGetValue(contexto.Documento.PublicId, out var p) && p.Movimientos.Count > 0)
        {
            var contenidos = new List<object> { await emision.DevolucionAProveedorAsync(contexto.Documento, await registro.FilasProvisionalesDeAsync(contexto.Documento, p.Movimientos, ct), ct) };
            var diferencias = await registro.DiferenciasProvisionalesAsync(contexto.Documento, p.Movimientos, ct);
            var porAfectado = p.Movimientos.Zip(diferencias, (m, d) => (Afectado: m.Origen?.DocumentId, Diferencia: d))
                .Where(x => x.Diferencia is not null).GroupBy(x => x.Afectado);
            foreach (var g in porAfectado)
            {
                var afectado = p.Recepciones.FirstOrDefault(r => r.Id == g.Key) ?? contexto.Documento;
                contenidos.Add(await emision.AjusteDeCostoAsync(afectado, KardexReason.VoidDifference, contexto.Documento.OperationDate, g.Select(x => x.Diferencia!).ToList(), ct));
            }
            return contenidos;
        }
        var filas = await registro.FilasProvisionalesAsync(contexto.Documento, bodega, KardexEntryKind.Exit, null, ct);
        return filas.Count == 0 ? [] : [await emision.DevolucionAProveedorAsync(contexto.Documento, filas, ct)];
    }

    public override async Task<Result> RevertirAsync(ContextoDeEfecto contexto, CancellationToken ct)
    {
        if (await _anteriores.RevisarAnulacionDeDevolucionAsync(contexto.Original!, ct) is { } acreditada) return Result.Failure(acreditada);
        var revertido = await reversion.RevertirAsync(contexto.Documento, contexto.Original!, ct);
        if (revertido.IsFailure) return Result.Failure(revertido.Error);
        _revertidos[contexto.Documento.PublicId] = revertido.Value;
        return Result.Success();
    }

    public override async Task<IReadOnlyList<object>> MensajesDeAnulacionAsync(ContextoDeEfecto contexto, CancellationToken ct)
    {
        var diferencias = _revertidos.TryGetValue(contexto.Documento.PublicId, out var hecha) ? hecha.Diferencias : [];
        return await emision.AnulacionAsync(contexto.Documento, contexto.Original!, diferencias, ct);
    }
}
