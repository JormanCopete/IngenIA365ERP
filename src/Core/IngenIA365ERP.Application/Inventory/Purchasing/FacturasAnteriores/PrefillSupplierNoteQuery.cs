using FluentValidation;
using IngenIA365ERP.Application.Common.FacturasElectronicas;
using IngenIA365ERP.Application.Common.Integration.FacturasDeProveedor;
using IngenIA365ERP.Application.Common.Interfaces;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Common.Personas;
using IngenIA365ERP.Application.Core.People.Services;
using IngenIA365ERP.Application.Inventory.Purchasing.Common;
using IngenIA365ERP.Domain.Entities.Inventory.Purchasing;
using IngenIA365ERP.Domain.Enums.Inventory;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IngenIA365ERP.Application.Inventory.Purchasing;

/// <summary>
/// Lo que deja prellenar el XML de la nota crédito del proveedor (feature 039; <c>POST /purchases/supplier-notes/prefill</c>): su número, su CUDE, su fecha
/// y sus valores, y la factura que corrige si está en el ERP o como factura anterior. El archivo no se guarda (E10). (nuevo)
/// </summary>
public sealed record PrefillSupplierNoteQuery(byte[] Contenido, Guid? SupplierPublicId = null) : IRequest<Result<SupplierNotePrefillDto>>;

public sealed record SupplierNotePrefillDto(PrefillSupplierDto Supplier, string? Prefix, string Number, string? Cude, DateOnly IssueDate, string? CorrectedInvoiceNumber,
    Guid? InvoicePublicId, Guid? PriorInvoicePublicId, IReadOnlyList<PrefillLineDto> Lines, PrefillTotalsDto Totals, IReadOnlyList<string> Warnings, string? AlreadyRegistered);

public sealed class PrefillSupplierNoteQueryValidator : AbstractValidator<PrefillSupplierNoteQuery>
{
    public PrefillSupplierNoteQueryValidator() =>
        RuleFor(x => x.Contenido).NotNull().Must(c => c.Length > 0).WithMessage("Suba el XML, el AttachedDocument o el ZIP de la nota crédito.");
}

public sealed class PrefillSupplierNoteQueryHandler(IApplicationDbContext db, LectorDeFacturaUbl lector, IFacturasDeServiciosRegistradas? deServicios = null) : IRequestHandler<PrefillSupplierNoteQuery, Result<SupplierNotePrefillDto>>
{
    public async Task<Result<SupplierNotePrefillDto>> Handle(PrefillSupplierNoteQuery request, CancellationToken ct)
    {
        var leida = lector.LeerNotaCredito(request.Contenido);
        if (leida.IsFailure) return Result.Failure<SupplierNotePrefillDto>(leida.Error);
        var n = leida.Value;

        var encontradas = n.SupplierTaxId.Any(char.IsDigit)
            ? await ResolutorDePersonaPorDocumento.Filtrar(db.People.AsNoTracking(), null, n.SupplierTaxId).Select(p => new { p.Id, p.PublicId, p.IdType }).Take(5).ToListAsync(ct)
            : [];
        var elegida = ResolutorDePersonaPorDocumento.Elegir(encontradas, p => p.IdType);
        var delXml = elegida.IsSuccess ? elegida.Value : null;
        var avisos = new List<string>(n.Warnings ?? []);
        if (request.SupplierPublicId is { } pedido && delXml is not null && delXml.PublicId != pedido)
            avisos.Add($"La nota es de {n.SupplierName}, que no es el proveedor de la factura.");
        var proveedorId = request.SupplierPublicId is { } pp
            ? await db.People.AsNoTracking().Where(p => p.PublicId == pp).Select(p => (int?)p.Id).FirstOrDefaultAsync(ct)
            : delXml?.Id;

        Guid? factura = null, anterior = null;
        if (proveedorId is int id && n.CorrectedNumber is { } corregida)
        {
            var numero = SupplierInvoiceDetail.NormalizarNumero(corregida);
            factura = await db.SupplierInvoiceDetails.AsNoTracking()
                .Where(d => !d.IsReleased && d.DocumentClass == DocumentClass.SupplierInvoice && d.SupplierPersonId == id && d.SupplierPrefix + d.SupplierNumber == numero)
                .Join(db.InventoryDocuments.AsNoTracking(), d => d.DocumentId, x => x.Id, (d, x) => (Guid?)x.PublicId).FirstOrDefaultAsync(ct);
            if (factura is null)
                anterior = await db.PriorSupplierInvoices.AsNoTracking().Where(f => f.SupplierPersonId == id && f.SupplierPrefix + f.SupplierNumber == numero)
                    .Select(f => (Guid?)f.PublicId).FirstOrDefaultAsync(ct);
        }
        var repetida = await ColisionDeFacturaDeProveedor.BuscarAsync(db, new SupplierInvoiceDetail
        {
            DocumentClass = DocumentClass.SupplierNote,
            SupplierPersonId = proveedorId ?? 0,
            SupplierPrefix = SupplierInvoiceDetail.NormalizarNumero(n.Prefix),
            SupplierNumber = SupplierInvoiceDetail.NormalizarNumero(n.Number),
            Cufe = SupplierInvoiceDetail.NormalizarCufe(n.Cufe),
        }, ct, deServicios);

        var lineas = n.Lines.Select(l => new PrefillLineDto(l.SupplierItemCode, l.Description, l.Quantity, l.UnitCode, l.UnitPrice, l.Discount,
            l.Taxes.Select(t => new PrefillTaxDto(t.Code, t.Rate, t.Amount)).ToList(), null) { Barcode = l.Barcode }).ToList();
        return Result.Success(new SupplierNotePrefillDto(new PrefillSupplierDto(n.SupplierTaxId, n.SupplierName, delXml?.PublicId), n.Prefix, n.Number, n.Cufe, n.IssueDate,
            n.CorrectedNumber, factura, anterior, lineas,
            new PrefillTotalsDto(n.Totals.LineExtension, n.Totals.TaxExclusive, n.Totals.TaxInclusive, n.Totals.Payable, n.Totals.HeaderDiscount, n.Totals.HeaderCharges,
                n.Totals.FromLines, n.Totals.Difference), avisos, repetida?.Message));
    }
}
