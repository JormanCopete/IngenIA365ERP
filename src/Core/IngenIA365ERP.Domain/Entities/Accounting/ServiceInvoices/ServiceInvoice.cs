using IngenIA365ERP.Domain.Common;
using IngenIA365ERP.Domain.ElectronicInvoicing;
using IngenIA365ERP.Domain.Entities.Accounting.Transactions;
using IngenIA365ERP.Domain.Entities.Core;
using IngenIA365ERP.Domain.Enums.Accounting;

namespace IngenIA365ERP.Domain.Entities.Accounting.ServiceInvoices;

/// <summary>
/// La factura de servicios y gastos de un proveedor (feature 039, frente D; <c>ACC_ServiceInvoices</c>): telefonía, software, servicios
/// públicos, honorarios. Es de Contabilidad: no tiene productos ni bodega, cada línea va a una cuenta y un centro de costo. Se corrige mientras
/// es borrador; confirmada no se edita ni se borra (Principio XI): se anula, y la anulación reversa su comprobante por el contrato contable. La
/// misma tabla lleva la nota crédito del proveedor (<see cref="CorrectsInvoiceId"/>). (nuevo)
/// </summary>
public class ServiceInvoice : AuditableEntity, IDocumentoConNumeroFiscal
{
    public const int LargoDelPrefijo = 10;
    public const int LargoDelNumero = 20;
    public const int LargoDelCufe = 96;

    /// <summary>El <c>SourceType</c> del comprobante contable que nace de una factura de servicios.</summary>
    public const string TipoDeOrigen = "ServiceInvoice";

    public ServiceInvoiceKind Kind { get; set; } = ServiceInvoiceKind.Invoice;
    public ServiceInvoiceStatus Status { get; set; } = ServiceInvoiceStatus.Draft;
    public ServiceInvoiceSource Source { get; set; } = ServiceInvoiceSource.Manual;

    public int SupplierPersonId { get; set; }
    public Person? Supplier { get; set; }

    /// <summary>Vacío si el proveedor numera sin prefijo.</summary>
    public string Prefix { get; set; } = string.Empty;

    /// <summary>El número del documento, sin prefijo.</summary>
    public string? Number { get; set; }

    /// <summary>CUFE de la factura o CUDE de la nota, en minúscula; nulo si no es electrónica.</summary>
    public string? Cufe { get; set; }

    public DateOnly IssueDate { get; set; }

    /// <summary>La fecha con que se contabiliza.</summary>
    public DateOnly PostingDate { get; set; }

    /// <summary>Cuándo vence; es la que muestra Tesorería.</summary>
    public DateOnly? DueDate { get; set; }

    public bool IsCredit { get; set; }

    /// <summary>El proveedor es autorretenedor según su factura (TaxLevelCode O-15) o su ficha: no se propone retención.</summary>
    public bool SupplierIsSelfWithholder { get; set; }

    public int BranchId { get; set; }
    public Branch? Branch { get; set; }

    /// <summary>Municipio de la operación (código DANE), para la retención de ICA.</summary>
    public string? MunicipalityDaneCode { get; set; }

    public string Description { get; set; } = string.Empty;

    /// <summary>Una sola línea contable por cuenta y centro de costo.</summary>
    public bool GroupEntryLines { get; set; }

    // ------------------------------------------------------------------------------------ totales --

    /// <summary>Suma de las bases de las líneas.</summary>
    public decimal Subtotal { get; set; }

    public decimal TaxTotal { get; set; }

    /// <summary>Descuento de la cabecera: no baja la base de los impuestos de las líneas.</summary>
    public decimal HeaderDiscount { get; set; }

    public decimal HeaderCharge { get; set; }

    /// <summary>Lo que ya se le había pagado al proveedor (anticipo): baja la cuenta por pagar.</summary>
    public decimal Prepaid { get; set; }

    /// <summary>El valor de la factura que trae el XML o que se digitó, antes del anticipo y de las retenciones; nulo = el que dan las líneas.</summary>
    public decimal? DeclaredTotal { get; set; }

    /// <summary>El valor de la factura: <see cref="DeclaredTotal"/> o, sin él, el calculado.</summary>
    public decimal Total { get; set; }

    /// <summary>Total menos lo que dan las líneas, los impuestos, el descuento y los cargos.</summary>
    public decimal RoundingDifference { get; set; }

    public decimal WithholdingTotal { get; set; }

    /// <summary>La cuenta por pagar: total menos retenciones y anticipo.</summary>
    public decimal AmountDue { get; set; }

    /// <summary>Cuentas del descuento, los cargos y el anticipo de cabecera; nulas = las de la configuración o la de la línea mayor.</summary>
    public int? DiscountAccountId { get; set; }
    public int? ChargeAccountId { get; set; }
    public int? PrepaidAccountId { get; set; }

    // ------------------------------------------------------------------------------- vida del documento --

    public int RegisteredByUserId { get; set; }
    public string RegisteredBy { get; set; } = string.Empty;
    public string? ConfirmedBy { get; set; }
    public DateTime? ConfirmedAt { get; set; }
    public string? VoidedBy { get; set; }
    public DateTime? VoidedAt { get; set; }
    public string? VoidReason { get; set; }

    /// <summary>El comprobante contable; en borrador si la empresa deja que otra persona lo contabilice.</summary>
    public long? AccountingDocumentId { get; set; }
    public AccountingDocument? AccountingDocument { get; set; }

    /// <summary>La cuenta por pagar que se usó al confirmar (la de la configuración puede cambiar después).</summary>
    public int? PayableAccountId { get; set; }

    /// <summary>En una nota, la factura que corrige.</summary>
    public int? CorrectsInvoiceId { get; set; }
    public ServiceInvoice? CorrectsInvoice { get; set; }

    // ------------------------------------------------------------------ documento soporte (feature 039, D2) --

    /// <summary>El documento soporte rechazado por la DIAN que este borrador reemplaza, con el mismo número.</summary>
    public int? ReplacesInvoiceId { get; set; }

    /// <summary>La semana del documento soporte acumulado (Res. 167/2021); nulas = uno por operación.</summary>
    public DateOnly? PeriodFrom { get; set; }
    public DateOnly? PeriodTo { get; set; }

    /// <summary>En una nota de ajuste, el concepto de corrección de la DIAN.</summary>
    public string? CorrectionConceptCode { get; set; }

    /// <summary>Se anuló o se descartó: su número vuelve a estar libre.</summary>
    public bool IsReleased { get; set; }

    public ICollection<ServiceInvoiceLine> Lines { get; set; } = [];
    public ICollection<ServiceInvoiceTax> Taxes { get; set; } = [];

    /// <summary>El número como lo imprimió el proveedor.</summary>
    public string NumeroVisible => $"{Prefix}{Number}";

    public bool EsNota => Kind is ServiceInvoiceKind.CreditNote or ServiceInvoiceKind.SupportAdjustmentNote;

    /// <summary>Los numera la empresa y van a la DIAN: el documento soporte y su nota de ajuste.</summary>
    public bool EsSoporte => Kind is ServiceInvoiceKind.SupportDocument or ServiceInvoiceKind.SupportAdjustmentNote;

    bool IDocumentoConNumeroFiscal.TieneNumeroFiscal => Number is not null;

    void IDocumentoConNumeroFiscal.AsignarNumeroFiscal(string prefijo, long consecutivo) =>
        (Prefix, Number) = (prefijo, consecutivo.ToString(System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>El lunes de la semana de una fecha: donde empieza el documento soporte semanal.</summary>
    public static DateOnly LunesDe(DateOnly fecha) => fecha.AddDays(-(((int)fecha.DayOfWeek + 6) % 7));

    public static string? NormalizarCufe(string? cufe) => string.IsNullOrWhiteSpace(cufe) ? null : cufe.Trim().ToLowerInvariant();

    public static string NormalizarNumero(string? texto) => (texto ?? string.Empty).Trim().ToUpperInvariant();
}

/// <summary>Una línea de la factura de servicios (<c>ACC_ServiceInvoiceLines</c>): lo que cobró el proveedor y a qué cuenta va. (nuevo)</summary>
public class ServiceInvoiceLine : AuditableEntity
{
    public const int LargoDeDescripcion = 200;

    public int ServiceInvoiceId { get; set; }
    public ServiceInvoice? ServiceInvoice { get; set; }
    public int LineNumber { get; set; }
    public string Description { get; set; } = string.Empty;

    /// <summary>La descripción en mayúsculas y sin dobles espacios, para proponer la cuenta que se usó la última vez.</summary>
    public string DescriptionKey { get; set; } = string.Empty;

    public decimal Quantity { get; set; } = 1m;
    public decimal UnitPrice { get; set; }
    public decimal Discount { get; set; }

    /// <summary>El valor de la línea sin impuestos.</summary>
    public decimal NetAmount { get; set; }

    /// <summary>Nula mientras la persona no la elija; obligatoria para confirmar.</summary>
    public int? AccountId { get; set; }
    public ChartOfAccount? Account { get; set; }
    public int? CostCenterId { get; set; }
    public CostCenter? CostCenter { get; set; }

    /// <summary>El concepto con que se propone la retención en la fuente de la línea.</summary>
    public int? WithholdingConceptId { get; set; }

    /// <summary>En un documento soporte semanal, el día de la operación.</summary>
    public DateOnly? ServiceDate { get; set; }

    public static string Clave(string? descripcion) => Common.Text.NormalizadorDeBusqueda.Normalizar(descripcion);
}

/// <summary>
/// Un impuesto de una línea o una retención de la factura de servicios (<c>ACC_ServiceInvoiceTaxes</c>). El impuesto lleva su línea y cómo se
/// lleva (<see cref="Treatment"/>); la retención es del documento, con la cuenta donde se causa. (nuevo)
/// </summary>
public class ServiceInvoiceTax : AuditableEntity
{
    public int ServiceInvoiceId { get; set; }
    public ServiceInvoice? ServiceInvoice { get; set; }

    /// <summary>El número de la línea del impuesto; nulo en una retención.</summary>
    public int? LineNumber { get; set; }

    public bool IsWithholding { get; set; }
    public Domain.Enums.Core.TaxKind Kind { get; set; }

    /// <summary>El impuesto y la tarifa del catálogo, si salió de él.</summary>
    public int? TaxDefinitionId { get; set; }
    public int? TaxRateId { get; set; }
    public string? TaxRateCode { get; set; }
    public string? DianTaxCode { get; set; }
    public string Name { get; set; } = string.Empty;
    public int? WithholdingConceptId { get; set; }

    public decimal Base { get; set; }

    /// <summary>Como fracción (0,19); nula en un impuesto por unidad.</summary>
    public decimal? Rate { get; set; }
    public decimal Amount { get; set; }

    /// <summary>Sólo en un impuesto.</summary>
    public ServiceTaxTreatment? Treatment { get; set; }

    /// <summary>La cuenta del impuesto descontable (nula = la de la configuración) o la de la retención.</summary>
    public int? AccountId { get; set; }
    public ChartOfAccount? Account { get; set; }
}
