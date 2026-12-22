using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Domain.Entities.Inventory.Documents;
using IngenIA365ERP.Domain.Entities.Inventory.Purchasing;
using IngenIA365ERP.Domain.Enums.Core;
using IngenIA365ERP.Domain.Enums.Inventory;
using IngenIA365ERP.Domain.Taxes;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Inventory.Purchasing;

/// <summary>
/// Lo devuelto y lo acreditado de una línea de factura anterior, en unidad base, y el neto acreditado. <see cref="Devuelto"/> cuenta también lo que
/// espera aprobación (ya está comprometido); <see cref="DevueltoConfirmado"/>, sólo lo que salió: es lo que una nota puede acreditar. (nuevo)
/// </summary>
public sealed record ConsumoDeLineaAnterior(decimal Devuelto, decimal DevueltoConfirmado, decimal Acreditado, decimal NetoAcreditado)
{
    public static ConsumoDeLineaAnterior Nada { get; } = new(0m, 0m, 0m, 0m);
}

/// <summary>
/// Lo que las devoluciones y las notas consumen de las facturas anteriores (feature 039). <b>No se guardan contadores</b>, igual que en
/// <c>VinculosDeCompra</c>: se suma lo que llevan las líneas de los documentos en aprobación o confirmados que apuntan a cada línea
/// (<c>INV_DocumentLines.PriorInvoiceLineId</c>). Lo valida el borrador (como aviso), la confirmación antes del cerrojo y otra vez <b>dentro</b> de él,
/// con la factura anterior bloqueada: dos devoluciones a la vez no se pasan de lo comprado. (nuevo)
/// </summary>
public sealed class ConsumoDeFacturasAnteriores(IApplicationDbContext db)
{
    private static readonly DocumentStatus[] Vigentes = [DocumentStatus.PendingApproval, DocumentStatus.Confirmed];

    public static IReadOnlyList<int> LineasDe(InventoryDocument documento) =>
        documento.Lines.Where(l => !l.IsDeleted).Select(l => l.PriorInvoiceLineId).OfType<int>().Distinct().ToList();

    /// <summary>Las líneas con su factura.</summary>
    public async Task<IReadOnlyDictionary<int, PriorSupplierInvoiceLine>> LineasAsync(IReadOnlyCollection<int> ids, CancellationToken ct) =>
        ids.Count == 0
            ? new Dictionary<int, PriorSupplierInvoiceLine>()
            : await db.PriorSupplierInvoiceLines.AsNoTracking().Include(l => l.Invoice).Where(l => ids.Contains(l.Id) && !l.IsDeleted)
                .ToDictionaryAsync(l => l.Id, ct);

    /// <summary>Lo consumido por los documentos vigentes, sin contar <paramref name="excluir"/>.</summary>
    public async Task<IReadOnlyDictionary<int, ConsumoDeLineaAnterior>> ConsumoAsync(IReadOnlyCollection<int> ids, int excluir, CancellationToken ct)
    {
        if (ids.Count == 0) return new Dictionary<int, ConsumoDeLineaAnterior>();
        var filas = await db.InventoryDocumentLines.AsNoTracking()
            .Where(l => l.PriorInvoiceLineId != null && ids.Contains(l.PriorInvoiceLineId.Value) && !l.IsDeleted && l.DocumentId != excluir
                        && Vigentes.Contains(l.Document!.Status)
                        && (l.Document.Class == DocumentClass.SupplierReturn || l.Document.Class == DocumentClass.SupplierNote))
            .Select(l => new { Id = l.PriorInvoiceLineId!.Value, l.Document!.Class, l.Document.Status, l.QuantityBase, l.NetAmount })
            .ToListAsync(ct);
        return filas.GroupBy(f => f.Id).ToDictionary(g => g.Key, g => new ConsumoDeLineaAnterior(
            g.Where(f => f.Class == DocumentClass.SupplierReturn).Sum(f => f.QuantityBase),
            g.Where(f => f.Class == DocumentClass.SupplierReturn && f.Status == DocumentStatus.Confirmed).Sum(f => f.QuantityBase),
            g.Where(f => f.Class == DocumentClass.SupplierNote).Sum(f => f.QuantityBase),
            g.Where(f => f.Class == DocumentClass.SupplierNote).Sum(f => f.NetAmount)));
    }

    /// <summary>La devolución: mismo proveedor, mismo producto y no más de lo comprado menos lo ya devuelto. Nulo si cabe.</summary>
    public async Task<Error?> RevisarDevolucionAsync(InventoryDocument devolucion, CancellationToken ct)
    {
        var ids = LineasDe(devolucion);
        var lineas = await LineasAsync(ids, ct);
        var consumo = await ConsumoAsync(ids, devolucion.Id, ct);
        var vivas = devolucion.Lines.Where(l => !l.IsDeleted).OrderBy(l => l.LineNumber).ToList();
        foreach (var l in vivas)
        {
            if (l.PriorInvoiceLineId is not int id) return ErroresDeFacturaAnterior.MixedOrigins();
            if (!lineas.TryGetValue(id, out var origen) || origen.ProductId != l.ProductId) return ErroresDeFacturaAnterior.NotFound();
            var factura = origen.Invoice!;
            if (factura.SupplierPersonId != devolucion.CounterpartyPersonId) return ErroresDeFacturaAnterior.FromOtherSupplier(l.LineNumber, factura.NumeroVisible);
            if (devolucion.OperationDate < factura.IssueDate) return ErroresDeFacturaAnterior.ReturnDateBeforeInvoice(factura.NumeroVisible, factura.IssueDate);
        }
        foreach (var grupo in vivas.GroupBy(l => l.PriorInvoiceLineId!.Value))
        {
            var origen = lineas[grupo.Key];
            var devuelto = (consumo.GetValueOrDefault(grupo.Key) ?? ConsumoDeLineaAnterior.Nada).Devuelto;
            if (devuelto + grupo.Sum(l => l.QuantityBase) > origen.QuantityBase)
                return ErroresDeFacturaAnterior.ReturnExceedsPurchased(grupo.First().LineNumber, origen.Invoice!.NumeroVisible, origen.QuantityBase, devuelto);
        }
        return null;
    }

    /// <summary>La nota crédito: una sola factura anterior, del mismo proveedor, y no más de lo devuelto ni del neto de la línea. Nulo si cabe.</summary>
    public async Task<Error?> RevisarNotaAsync(InventoryDocument nota, CancellationToken ct)
    {
        var ids = LineasDe(nota);
        var lineas = await LineasAsync(ids, ct);
        var consumo = await ConsumoAsync(ids, nota.Id, ct);
        var vivas = nota.Lines.Where(l => !l.IsDeleted).OrderBy(l => l.LineNumber).ToList();
        int? factura = null;
        foreach (var l in vivas)
        {
            if (l.PriorInvoiceLineId is not int id || !lineas.TryGetValue(id, out var origen)
                || (factura is int f && f != origen.PriorSupplierInvoiceId))
                return Common.ErroresDeCompras.NoteLineRequired(l.LineNumber);
            factura = origen.PriorSupplierInvoiceId;
            if (origen.Invoice!.SupplierPersonId != nota.CounterpartyPersonId)
                return ErroresDeFacturaAnterior.FromOtherSupplier(l.LineNumber, origen.Invoice.NumeroVisible);
        }
        foreach (var grupo in vivas.GroupBy(l => l.PriorInvoiceLineId!.Value))
        {
            var origen = lineas[grupo.Key];
            var c = consumo.GetValueOrDefault(grupo.Key) ?? ConsumoDeLineaAnterior.Nada;
            if (c.Acreditado + grupo.Sum(l => l.QuantityBase) > c.DevueltoConfirmado)
                return ErroresDeFacturaAnterior.NoteExceedsReturned(grupo.First().LineNumber, c.DevueltoConfirmado, c.Acreditado);
            var restante = origen.NetAmount - c.NetoAcreditado;
            if (grupo.Sum(l => l.NetAmount) > restante) return ErroresDeFacturaAnterior.NoteAmountExceedsLine(grupo.First().LineNumber, Math.Max(0m, restante));
        }
        return null;
    }

    /// <summary>Anular una devolución no puede dejar notas que acrediten más de lo que queda devuelto. Nulo si se puede.</summary>
    public async Task<Error?> RevisarAnulacionDeDevolucionAsync(InventoryDocument devolucion, CancellationToken ct)
    {
        var ids = LineasDe(devolucion);
        if (ids.Count == 0) return null;
        var lineas = await db.PriorSupplierInvoiceLines.AsNoTracking().IgnoreQueryFilters().Include(l => l.Invoice).Where(l => ids.Contains(l.Id))
            .ToDictionaryAsync(l => l.Id, ct);
        var sinEsta = await ConsumoAsync(ids, devolucion.Id, ct);
        foreach (var l in devolucion.Lines.Where(l => !l.IsDeleted && l.PriorInvoiceLineId != null).OrderBy(l => l.LineNumber))
        {
            var c = sinEsta.GetValueOrDefault(l.PriorInvoiceLineId!.Value) ?? ConsumoDeLineaAnterior.Nada;
            if (c.Acreditado > c.DevueltoConfirmado) return ErroresDeFacturaAnterior.ReturnCredited(l.LineNumber, lineas[l.PriorInvoiceLineId.Value].Invoice!.NumeroVisible);
        }
        return null;
    }

    /// <summary>
    /// Los impuestos y retenciones de la factura anterior como la foto del original (E9): un renglón de IVA y uno de retención por línea, los dos
    /// con su línea, así el motor los aplica sobre la base de cada línea de la nota sin volver a probar la base mínima ni mirar el concepto que
    /// hoy tenga el producto.
    /// </summary>
    public async Task<IReadOnlyList<RenglonTributario>> RenglonesAsync(IEnumerable<PriorSupplierInvoiceLine> lineas, CancellationToken ct)
    {
        var deLasLineas = lineas.ToList();
        var ids = deLasLineas.SelectMany(l => new[] { l.VatTaxRateId, l.WithholdingTaxRateId }).OfType<int>().Distinct().ToList();
        var tarifas = await db.TaxRates.AsNoTracking().IgnoreQueryFilters().Include(t => t.TaxDefinition).Where(t => ids.Contains(t.Id)).ToDictionaryAsync(t => t.Id, ct);
        var renglones = new List<RenglonTributario>();
        foreach (var l in deLasLineas.OrderBy(l => l.LineNumber))
        {
            if (l.VatTaxRateId is int iva && tarifas.TryGetValue(iva, out var t))
                renglones.Add(new RenglonTributario(l.LineNumber, t.TaxDefinitionId, t.Id, t.Code, t.TaxDefinition!.Kind,
                    l.VatAddedToCost ? TaxTreatment.AddedToCost : TaxTreatment.Deductible, null, null, l.VatRate, null, null, l.NetAmount, l.VatAmount,
                    t.TaxDefinition.DianTaxCode, new ExplicacionTributaria()));
            if (l.WithholdingTaxRateId is int rete && tarifas.TryGetValue(rete, out var r))
                renglones.Add(new RenglonTributario(l.LineNumber, r.TaxDefinitionId, r.Id, r.Code, r.TaxDefinition!.Kind, TaxTreatment.WithholdingApplied,
                    r.WithholdingConceptId, r.MunicipalityDaneCode, l.WithholdingRate, null, null, l.NetAmount, l.WithholdingAmount,
                    r.TaxDefinition.DianTaxCode, new ExplicacionTributaria()));
        }
        return renglones;
    }

    /// <summary>La última devolución confirmada de estas líneas: la nota toma de ella la bodega, la sucursal y el camino a Contabilidad.</summary>
    public async Task<InventoryDocument?> DevolucionDeAsync(IReadOnlyCollection<int> lineasAnteriores, CancellationToken ct) =>
        lineasAnteriores.Count == 0
            ? null
            : await db.InventoryDocuments.AsNoTracking()
                .Where(d => d.Class == DocumentClass.SupplierReturn && d.Status == DocumentStatus.Confirmed
                            && d.Lines.Any(l => !l.IsDeleted && l.PriorInvoiceLineId != null && lineasAnteriores.Contains(l.PriorInvoiceLineId.Value)))
                .OrderByDescending(d => d.OperationDate).ThenByDescending(d => d.Id).FirstOrDefaultAsync(ct);
}
