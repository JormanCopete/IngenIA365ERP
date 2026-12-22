using IngenIA365ERP.Domain.Common;

namespace IngenIA365ERP.Domain.Entities.Inventory.Purchasing;

/// <summary>
/// La <b>factura anterior</b> de un proveedor (<c>INV_PriorSupplierInvoices</c>; feature 039): una compra hecha en el sistema anterior, antes de la
/// apertura del inventario, que se registra sólo para poder devolver lo que se compró en ella. <b>No es una compra</b>: no mueve inventario, no
/// emite mensajes y no crea una cuenta por pagar —lo que se deba de ella, si algo se debe, ya está en la apertura contable—. Es única por
/// proveedor y número, no choca con una factura registrada en el ERP y se corrige mientras no tenga devoluciones confirmadas o en aprobación. (nuevo)
/// </summary>
public class PriorSupplierInvoice : AuditableEntity
{
    public const int LargoDelCruce = 40;

    public int SupplierPersonId { get; set; }

    /// <summary><c>''</c> si el proveedor numera sin prefijo.</summary>
    public string SupplierPrefix { get; set; } = string.Empty;

    public string SupplierNumber { get; set; } = string.Empty;

    /// <summary>CUFE (96 hexadecimales en minúscula); opcional.</summary>
    public string? Cufe { get; set; }

    public DateOnly IssueDate { get; set; }

    /// <summary>
    /// El documento cruce con que la factura quedó en la apertura contable; por defecto, el número del proveedor. La nota crédito cruza con él.
    /// </summary>
    public string CrossDocumentNumber { get; set; } = string.Empty;

    public string? Notes { get; set; }

    public decimal Subtotal { get; set; }

    public decimal DiscountTotal { get; set; }

    public decimal TaxTotal { get; set; }

    public decimal WithholdingTotal { get; set; }

    public decimal Total { get; set; }

    /// <summary>Total menos retenciones.</summary>
    public decimal AmountDue { get; set; }

    public ICollection<PriorSupplierInvoiceLine> Lines { get; set; } = [];

    /// <summary>El número como lo imprimió el proveedor (prefijo y número).</summary>
    public string NumeroVisible => $"{SupplierPrefix}{SupplierNumber}";

    /// <summary>Recalcula los totales con las líneas vivas.</summary>
    public void Totalizar()
    {
        var vivas = Lines.Where(l => !l.IsDeleted).ToList();
        Subtotal = vivas.Sum(l => l.GrossAmount);
        DiscountTotal = vivas.Sum(l => l.DiscountAmount);
        TaxTotal = vivas.Sum(l => l.VatAmount);
        WithholdingTotal = vivas.Sum(l => l.WithholdingAmount);
        Total = Subtotal - DiscountTotal + TaxTotal;
        AmountDue = Total - WithholdingTotal;
    }
}

/// <summary>
/// Una línea de la factura anterior (<c>INV_PriorSupplierInvoiceLines</c>; feature 039): el producto del catálogo, lo comprado, su precio y descuento, y
/// las tarifas de IVA y de retención que tuvo, copiadas del catálogo tributario. Los impuestos de la nota crédito salen de aquí, en proporción. (nuevo)
/// </summary>
public class PriorSupplierInvoiceLine : AuditableEntity
{
    public int PriorSupplierInvoiceId { get; set; }

    public PriorSupplierInvoice? Invoice { get; set; }

    public int LineNumber { get; set; }

    public int ProductId { get; set; }

    public int UnitId { get; set; }

    public decimal Quantity { get; set; }

    /// <summary>Copiado de la unidad al guardar; 1 en la base.</summary>
    public decimal Factor { get; set; } = 1m;

    public decimal QuantityBase { get; set; }

    public decimal UnitPrice { get; set; }

    public decimal GrossAmount { get; set; }

    public decimal DiscountAmount { get; set; }

    public decimal NetAmount { get; set; }

    /// <summary>La tarifa de IVA (<c>COR_TaxRates</c>); nula si la línea no tuvo IVA.</summary>
    public int? VatTaxRateId { get; set; }

    /// <summary>Copia de la tarifa, como fracción.</summary>
    public decimal? VatRate { get; set; }

    public decimal VatAmount { get; set; }

    /// <summary>El IVA no fue descontable: quedó en el costo del producto.</summary>
    public bool VatAddedToCost { get; set; }

    /// <summary>La tarifa de retención (<c>COR_TaxRates</c>); nula si no se practicó.</summary>
    public int? WithholdingTaxRateId { get; set; }

    public decimal? WithholdingRate { get; set; }

    public decimal WithholdingAmount { get; set; }

    /// <summary>
    /// El costo por unidad base con que se devuelve: el neto de la línea —más su IVA si fue al costo— entre su cantidad base, a seis decimales.
    /// </summary>
    public decimal CostoUnitario() => QuantityBase == 0m
        ? 0m
        : Math.Round((NetAmount + (VatAddedToCost ? VatAmount : 0m)) / QuantityBase, 6, MidpointRounding.AwayFromZero);

    /// <summary>Calcula bruto, neto, IVA y retención con lo digitado, a dos decimales.</summary>
    public void Calcular()
    {
        GrossAmount = Math.Round(Quantity * UnitPrice, 2, MidpointRounding.AwayFromZero);
        NetAmount = GrossAmount - DiscountAmount;
        VatAmount = Math.Round(NetAmount * (VatRate ?? 0m), 2, MidpointRounding.AwayFromZero);
        WithholdingAmount = Math.Round(NetAmount * (WithholdingRate ?? 0m), 2, MidpointRounding.AwayFromZero);
    }
}
