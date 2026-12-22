namespace IngenIA365ERP.Domain.Enums.Accounting;

/// <summary>
/// Qué documento es (feature 039, frente D): la factura del proveedor, su nota crédito, el documento soporte que emite la empresa cuando el
/// proveedor no está obligado a facturar y la nota de ajuste que lo corrige. (nuevo)
/// </summary>
public enum ServiceInvoiceKind
{
    Invoice = 1,
    CreditNote = 2,
    SupportDocument = 3,
    SupportAdjustmentNote = 4,
}

/// <summary>Borrador → confirmada → anulada; descartada es un borrador que no se registró. (nuevo)</summary>
public enum ServiceInvoiceStatus
{
    Draft = 1,
    Confirmed = 2,
    Voided = 3,
    Discarded = 4,
}

/// <summary>De dónde salió: digitada o leída del XML del proveedor. (nuevo)</summary>
public enum ServiceInvoiceSource
{
    Manual = 1,
    Xml = 2,
}

/// <summary>Cómo se lleva el IVA o el consumo de una línea: suma al gasto o va a la cuenta del impuesto descontable. (nuevo)</summary>
public enum ServiceTaxTreatment
{
    AddedToExpense = 1,
    Deductible = 2,
}
