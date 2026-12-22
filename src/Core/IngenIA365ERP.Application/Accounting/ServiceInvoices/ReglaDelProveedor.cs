using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.ElectronicInvoicing.Catalogs;
using IngenIA365ERP.Domain.Entities.Accounting.ServiceInvoices;
using IngenIA365ERP.Domain.Entities.Core;
using IngenIA365ERP.Domain.Enums.Accounting;

namespace IngenIA365ERP.Application.Accounting.ServiceInvoices;

/// <summary>
/// Qué documento le corresponde al proveedor (feature 039, D2; Res. 167/2021): al obligado a facturar se le exige su factura y no se le hace documento
/// soporte; al que no lo está, el documento soporte es obligatorio. Una factura con CUFE vale siempre: ella misma prueba que el proveedor factura,
/// aunque su ficha no lo diga. (nuevo)
/// </summary>
public static class ReglaDelProveedor
{
    public static Error? Revisar(ServiceInvoiceKind clase, string? cufe, Person proveedor) => clase switch
    {
        ServiceInvoiceKind.Invoice when !proveedor.IsObligatedToInvoice && cufe is null => ErroresDeFacturaDeServicios.SupportDocumentRequired(ConstructorDeFactura.NombreDe(proveedor)),
        ServiceInvoiceKind.SupportDocument when proveedor.IsObligatedToInvoice => ErroresDeFacturaDeServicios.SupplierObligated(ConstructorDeFactura.NombreDe(proveedor)),
        _ => null,
    };

    /// <summary>Lo que le falta al documento para poder emitirlo; el borrador se guarda igual y la pantalla lo muestra.</summary>
    public static IReadOnlyList<Error> Faltas(ServiceInvoice f, Person proveedor)
    {
        var faltas = new List<Error>();
        if (Revisar(f.Kind, f.Cufe, proveedor) is { } clase) faltas.Add(clase);
        if (!f.EsSoporte) return faltas;
        var lineas = f.Lines.Where(l => !l.IsDeleted).ToList();
        if (lineas.Any(l => l.Quantity <= 0m || l.NetAmount <= 0m)) faltas.Add(ErroresDeFacturaDeServicios.SupportLineInvalid);
        if (f.HeaderDiscount != 0m || f.HeaderCharge != 0m || f.RoundingDifference != 0m) faltas.Add(ErroresDeFacturaDeServicios.SupportNoHeader);
        if (f.PeriodFrom is { } desde && f.PeriodTo is { } hasta && lineas.Any(l => l.ServiceDate is { } dia && (dia < desde || dia > hasta)))
            faltas.Add(ErroresDeFacturaDeServicios.ServiceDateOutOfWeek(desde, hasta));
        if (f.EsNota && CatalogoDian.Embebido.ConceptoDeCorreccion(ClaseDeNotaDian.NotaDeAjusteDelDocumentoSoporte, f.CorrectionConceptCode, f.IssueDate) is null)
            faltas.Add(ErroresDeFacturaDeServicios.CorrectionConceptRequired);
        return faltas;
    }

    /// <summary>La vista del asiento con esas faltas delante de las contables.</summary>
    public static ServiceInvoiceEntryDto Completar(ServiceInvoiceEntryDto vista, ServiceInvoice f, Person proveedor)
    {
        var faltas = Faltas(f, proveedor);
        return faltas.Count == 0 ? vista : vista with { Issues = [.. faltas.Select(x => new ServiceInvoiceIssueDto(0, null, x.Code, x.Message, true)), .. vista.Issues] };
    }
}

/// <summary>Un borrador nuevo con el contenido de una factura: el reemplazo de un rechazado y la nota que anula un documento soporte. (nuevo)</summary>
public static class CopiaDeFactura
{
    public static ServiceInvoice De(ServiceInvoice o, ServiceInvoiceKind clase, DateOnly fecha, DateTime ahora, string quien, int usuario)
    {
        var copia = new ServiceInvoice
        {
            Kind = clase, Source = ServiceInvoiceSource.Manual, SupplierPersonId = o.SupplierPersonId, IssueDate = fecha, PostingDate = o.PostingDate, DueDate = o.DueDate, IsCredit = o.IsCredit,
            SupplierIsSelfWithholder = o.SupplierIsSelfWithholder, BranchId = o.BranchId, MunicipalityDaneCode = o.MunicipalityDaneCode, Description = o.Description,
            GroupEntryLines = o.GroupEntryLines, Subtotal = o.Subtotal, TaxTotal = o.TaxTotal, HeaderDiscount = o.HeaderDiscount, HeaderCharge = o.HeaderCharge, Prepaid = o.Prepaid,
            DeclaredTotal = o.DeclaredTotal, Total = o.Total, RoundingDifference = o.RoundingDifference, WithholdingTotal = o.WithholdingTotal, AmountDue = o.AmountDue,
            DiscountAccountId = o.DiscountAccountId, ChargeAccountId = o.ChargeAccountId, PrepaidAccountId = o.PrepaidAccountId, PayableAccountId = o.PayableAccountId,
            CorrectsInvoiceId = o.CorrectsInvoiceId, CorrectionConceptCode = o.CorrectionConceptCode, PeriodFrom = o.PeriodFrom, PeriodTo = o.PeriodTo,
            RegisteredByUserId = usuario, RegisteredBy = quien, CreatedAt = ahora, CreatedBy = quien,
        };
        foreach (var l in o.Lines.Where(l => !l.IsDeleted).OrderBy(l => l.LineNumber))
            copia.Lines.Add(new ServiceInvoiceLine
            {
                LineNumber = l.LineNumber, Description = l.Description, DescriptionKey = l.DescriptionKey, Quantity = l.Quantity, UnitPrice = l.UnitPrice, Discount = l.Discount,
                NetAmount = l.NetAmount, AccountId = l.AccountId, CostCenterId = l.CostCenterId, WithholdingConceptId = l.WithholdingConceptId, ServiceDate = l.ServiceDate,
                CreatedAt = ahora, CreatedBy = quien,
            });
        foreach (var t in o.Taxes.Where(t => !t.IsDeleted).OrderBy(t => t.Id)) copia.Taxes.Add(Impuesto(t, t.LineNumber, ahora, quien));
        return copia;
    }

    internal static ServiceInvoiceTax Impuesto(ServiceInvoiceTax t, int? linea, DateTime ahora, string quien) => new()
    {
        LineNumber = linea, IsWithholding = t.IsWithholding, Kind = t.Kind, TaxDefinitionId = t.TaxDefinitionId, TaxRateId = t.TaxRateId, TaxRateCode = t.TaxRateCode,
        DianTaxCode = t.DianTaxCode, Name = t.Name, WithholdingConceptId = t.WithholdingConceptId, Base = t.Base, Rate = t.Rate, Amount = t.Amount, Treatment = t.Treatment,
        AccountId = t.AccountId, CreatedAt = ahora, CreatedBy = quien,
    };
}
