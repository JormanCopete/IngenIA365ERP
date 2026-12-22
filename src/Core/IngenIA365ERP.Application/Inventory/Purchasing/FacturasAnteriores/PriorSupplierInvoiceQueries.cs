using FluentValidation;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Paging;
using IngenIA365ERP.Application.Core.Taxes;
using IngenIA365ERP.Application.Inventory.Documents;
using IngenIA365ERP.Domain.Enums.Core;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Inventory.Purchasing;

/// <summary>Una línea de la factura anterior con lo que ya se devolvió y se acreditó (en su unidad). (feature 039, nuevo)</summary>
public sealed record PriorSupplierInvoiceLineDto(
    Guid PublicId, int LineNumber, ReferenciaDto Product, UnidadDto Unit, decimal Quantity, decimal UnitPrice, decimal GrossAmount, decimal DiscountAmount,
    decimal NetAmount, Guid? VatTaxRatePublicId, decimal? VatRate, decimal VatAmount, bool VatAddedToCost, Guid? WithholdingTaxRatePublicId,
    decimal? WithholdingRate, decimal WithholdingAmount, decimal Returned, decimal Credited, decimal Returnable);

/// <summary>La factura anterior del proveedor. <see cref="Editable"/>: sin devoluciones ni notas vigentes. (feature 039, nuevo)</summary>
public sealed record PriorSupplierInvoiceDto(
    Guid PublicId, ContraparteDto Supplier, string Prefix, string Number, string DisplayNumber, DateOnly IssueDate, string? Cufe, string CrossDocumentNumber,
    string? Notes, decimal Subtotal, decimal DiscountTotal, decimal TaxTotal, decimal WithholdingTotal, decimal Total, decimal AmountDue, bool Editable,
    byte[]? RowVersion, IReadOnlyList<PriorSupplierInvoiceLineDto> Lines);

/// <summary>Una fila de la lista de facturas anteriores. (feature 039, nuevo)</summary>
public sealed record PriorSupplierInvoiceSummaryDto(Guid PublicId, ContraparteDto Supplier, string DisplayNumber, DateOnly IssueDate, decimal Total, decimal AmountDue,
    int LineCount, bool HasReturns);

/// <summary>Lo que comparten las consultas de facturas anteriores. (feature 039, nuevo)</summary>
public static class ConsultaDeFacturasAnteriores
{
    public static async Task<PriorSupplierInvoiceDto> DetalleAsync(IApplicationDbContext db, ConsumoDeFacturasAnteriores consumo, int id, CancellationToken ct)
    {
        var f = await db.PriorSupplierInvoices.AsNoTracking().Include(x => x.Lines).FirstAsync(x => x.Id == id, ct);
        var vivas = f.Lines.Where(l => !l.IsDeleted).OrderBy(l => l.LineNumber).ToList();
        var idsDeProducto = vivas.Select(l => l.ProductId).Distinct().ToList();
        var productos = await db.Products.AsNoTracking().IgnoreQueryFilters().Where(p => idsDeProducto.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => new ReferenciaDto(p.PublicId, p.Code, p.Name), ct);
        var idsDeUnidad = vivas.Select(l => l.UnitId).Distinct().ToList();
        var unidades = await db.UnitsOfMeasure.AsNoTracking().IgnoreQueryFilters().Where(u => idsDeUnidad.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => new UnidadDto(u.PublicId, u.Code), ct);
        var idsDeTarifa = vivas.SelectMany(l => new[] { l.VatTaxRateId, l.WithholdingTaxRateId }).OfType<int>().Distinct().ToList();
        var tarifas = await db.TaxRates.AsNoTracking().IgnoreQueryFilters().Where(t => idsDeTarifa.Contains(t.Id)).ToDictionaryAsync(t => t.Id, t => t.PublicId, ct);
        var usado = await consumo.ConsumoAsync(vivas.Select(l => l.Id).ToList(), 0, ct);
        var proveedor = await db.People.AsNoTracking().IgnoreQueryFilters().FirstAsync(p => p.Id == f.SupplierPersonId, ct);

        var lineas = vivas.Select(l =>
        {
            var c = usado.GetValueOrDefault(l.Id) ?? ConsumoDeLineaAnterior.Nada;
            return new PriorSupplierInvoiceLineDto(l.PublicId, l.LineNumber, productos[l.ProductId], unidades[l.UnitId], l.Quantity, l.UnitPrice, l.GrossAmount,
                l.DiscountAmount, l.NetAmount, l.VatTaxRateId is int v ? tarifas.GetValueOrDefault(v) : null, l.VatRate, l.VatAmount, l.VatAddedToCost,
                l.WithholdingTaxRateId is int w ? tarifas.GetValueOrDefault(w) : null, l.WithholdingRate, l.WithholdingAmount,
                EnSuUnidad(c.Devuelto, l.Factor), EnSuUnidad(c.Acreditado, l.Factor), Math.Max(0m, EnSuUnidad(l.QuantityBase - c.Devuelto, l.Factor)));
        }).ToList();
        return new PriorSupplierInvoiceDto(f.PublicId, new ContraparteDto(proveedor.PublicId, Pos.BorradorDelPos.Nombre(proveedor), proveedor.TaxId), f.SupplierPrefix,
            f.SupplierNumber, f.NumeroVisible, f.IssueDate, f.Cufe, f.CrossDocumentNumber, f.Notes, f.Subtotal, f.DiscountTotal, f.TaxTotal, f.WithholdingTotal,
            f.Total, f.AmountDue, usado.Count == 0, f.RowVersion, lineas);
    }

    public static decimal EnSuUnidad(decimal cantidadBase, decimal factor) =>
        factor == 0m ? cantidadBase : Math.Round(cantidadBase / factor, 4, MidpointRounding.AwayFromZero);
}

/// <summary>El detalle de una factura anterior (feature 039; <c>GET /purchases/prior-invoices/{id}</c>). (nuevo)</summary>
public sealed record GetPriorSupplierInvoiceQuery(Guid PublicId) : IRequest<Result<PriorSupplierInvoiceDto>>;

public sealed class GetPriorSupplierInvoiceQueryHandler(IApplicationDbContext db, ConsumoDeFacturasAnteriores consumo)
    : IRequestHandler<GetPriorSupplierInvoiceQuery, Result<PriorSupplierInvoiceDto>>
{
    public async Task<Result<PriorSupplierInvoiceDto>> Handle(GetPriorSupplierInvoiceQuery request, CancellationToken ct)
    {
        var id = await db.PriorSupplierInvoices.AsNoTracking().Where(f => f.PublicId == request.PublicId).Select(f => (int?)f.Id).FirstOrDefaultAsync(ct);
        return id is int interno
            ? Result.Success(await ConsultaDeFacturasAnteriores.DetalleAsync(db, consumo, interno, ct))
            : Result.Failure<PriorSupplierInvoiceDto>(ErroresDeFacturaAnterior.NotFound());
    }
}

/// <summary>La lista de facturas anteriores, por proveedor y número (feature 039; <c>GET /purchases/prior-invoices</c>). (nuevo)</summary>
public sealed record ListPriorSupplierInvoicesQuery(Guid? SupplierPersonPublicId, string? Number, PageRequest Pagina)
    : IRequest<Result<PagedResult<PriorSupplierInvoiceSummaryDto>>>;

public sealed class ListPriorSupplierInvoicesQueryValidator : AbstractValidator<ListPriorSupplierInvoicesQuery>
{
    public ListPriorSupplierInvoicesQueryValidator() => RuleFor(x => x.Pagina).NotNull();
}

public sealed class ListPriorSupplierInvoicesQueryHandler(IApplicationDbContext db)
    : IRequestHandler<ListPriorSupplierInvoicesQuery, Result<PagedResult<PriorSupplierInvoiceSummaryDto>>>
{
    public async Task<Result<PagedResult<PriorSupplierInvoiceSummaryDto>>> Handle(ListPriorSupplierInvoicesQuery request, CancellationToken ct)
    {
        var consulta = db.PriorSupplierInvoices.AsNoTracking();
        if (request.SupplierPersonPublicId is { } proveedor)
            consulta = consulta.Where(f => db.People.Any(p => p.Id == f.SupplierPersonId && p.PublicId == proveedor));
        if (!string.IsNullOrWhiteSpace(request.Number))
        {
            var texto = request.Number.Trim().ToUpperInvariant();
            consulta = consulta.Where(f => (f.SupplierPrefix + f.SupplierNumber).Contains(texto));
        }
        var total = await consulta.LongCountAsync(ct);
        var filas = await consulta.OrderByDescending(f => f.IssueDate).ThenByDescending(f => f.Id)
            .Skip((request.Pagina.SafePage - 1) * request.Pagina.SafePageSize).Take(request.Pagina.SafePageSize)
            .Select(f => new
            {
                f.Id, f.PublicId, f.SupplierPersonId, f.SupplierPrefix, f.SupplierNumber, f.IssueDate, f.Total, f.AmountDue, Lineas = f.Lines.Count(l => !l.IsDeleted),
            }).ToListAsync(ct);
        var ids = filas.Select(f => f.Id).ToList();
        var conDevolucion = await db.PriorSupplierInvoiceLines.AsNoTracking()
            .Where(l => ids.Contains(l.PriorSupplierInvoiceId) && db.InventoryDocumentLines.Any(d => d.PriorInvoiceLineId == l.Id && !d.IsDeleted
                && (d.Document!.Status == Domain.Enums.Inventory.DocumentStatus.Confirmed || d.Document.Status == Domain.Enums.Inventory.DocumentStatus.PendingApproval)))
            .Select(l => l.PriorSupplierInvoiceId).Distinct().ToListAsync(ct);
        var personas = filas.Select(f => f.SupplierPersonId).Distinct().ToList();
        var nombres = (await db.People.AsNoTracking().IgnoreQueryFilters().Where(p => personas.Contains(p.Id)).ToListAsync(ct))
            .ToDictionary(p => p.Id, p => new ContraparteDto(p.PublicId, Pos.BorradorDelPos.Nombre(p), p.TaxId));
        return Result.Success(new PagedResult<PriorSupplierInvoiceSummaryDto>(filas.Select(f => new PriorSupplierInvoiceSummaryDto(f.PublicId,
                nombres[f.SupplierPersonId], $"{f.SupplierPrefix}{f.SupplierNumber}", f.IssueDate, f.Total, f.AmountDue, f.Lineas, conDevolucion.Contains(f.Id))).ToList(),
            request.Pagina.SafePage, request.Pagina.SafePageSize, total));
    }
}

/// <summary>Una tarifa que se puede elegir en la factura anterior. (feature 039, nuevo)</summary>
public sealed record PriorInvoiceTaxRateDto(Guid PublicId, string Code, string Name, decimal Rate);

/// <summary>Las tarifas de IVA y de retención, y si el IVA va al costo (la cooperativa no es responsable de IVA). (feature 039, nuevo)</summary>
public sealed record PriorInvoiceTaxOptionsDto(IReadOnlyList<PriorInvoiceTaxRateDto> VatRates, IReadOnlyList<PriorInvoiceTaxRateDto> WithholdingRates, bool VatAddedToCostByDefault);

/// <summary>Las tarifas de compras del catálogo tributario vigentes a la fecha de la factura (feature 039; <c>GET /prior-invoices/tax-options</c>). (nuevo)</summary>
public sealed record GetPriorInvoiceTaxOptionsQuery(DateOnly? IssueDate) : IRequest<Result<PriorInvoiceTaxOptionsDto>>;

public sealed class GetPriorInvoiceTaxOptionsQueryHandler(IApplicationDbContext db, LectorDeCatalogoTributario catalogo, IDateTimeService reloj)
    : IRequestHandler<GetPriorInvoiceTaxOptionsQuery, Result<PriorInvoiceTaxOptionsDto>>
{
    public async Task<Result<PriorInvoiceTaxOptionsDto>> Handle(GetPriorInvoiceTaxOptionsQuery request, CancellationToken ct)
    {
        var fecha = request.IssueDate ?? reloj.HoyLocal;
        var tarifas = (await db.TaxRates.AsNoTracking().Include(t => t.TaxDefinition)
                .Where(t => t.AppliesTo != TaxAppliesTo.Sales && t.Rate != null).ToListAsync(ct))
            // Una factura vieja puede ser anterior a la primera vigencia cargada: de cada código, la vigente a su fecha o la más cercana.
            .GroupBy(t => t.Code, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.Where(t => t.ValidFrom <= fecha && (t.ValidTo == null || t.ValidTo >= fecha)).OrderByDescending(t => t.ValidFrom).FirstOrDefault()
                         ?? g.OrderBy(t => t.ValidFrom).First())
            .OrderBy(t => t.Rate).ThenBy(t => t.Code, StringComparer.Ordinal).ToList();
        var foto = await catalogo.FotoAsync(fecha, ct);
        return Result.Success(new PriorInvoiceTaxOptionsDto(
            tarifas.Where(SavePriorSupplierInvoiceCommandHandler.EsIva).Select(Dto).ToList(),
            tarifas.Where(SavePriorSupplierInvoiceCommandHandler.EsRetencion).Select(Dto).ToList(),
            foto.IsSuccess && !foto.Value.Cooperativa.IsVatResponsible));

        static PriorInvoiceTaxRateDto Dto(Domain.Entities.Core.Taxes.TaxRate t) => new(t.PublicId, t.Code, t.Name, t.Rate!.Value);
    }
}
