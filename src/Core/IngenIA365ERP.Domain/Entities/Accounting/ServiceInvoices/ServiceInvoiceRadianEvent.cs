using IngenIA365ERP.Domain.Common;
using IngenIA365ERP.Domain.Enums.Inventory;

namespace IngenIA365ERP.Domain.Entities.Accounting.ServiceInvoices;

/// <summary>
/// Un evento RADIAN de una factura electrónica de servicios a crédito (feature 039, D3; <c>ACC_ServiceInvoiceRadianEvents</c>): el acuse de recibo (030) y
/// el recibo del servicio (032). Nacen pendientes al confirmarla; los emite el ERP o se anota que se emitieron por fuera. Las transiciones son las mismas
/// de Compras (<c>TransicionesDeEventoRadian</c>). (nuevo)
/// </summary>
public class ServiceInvoiceRadianEvent : AuditableEntity
{
    public const int LargoDeLaFuente = 20;
    public const int LargoDelCude = 96;
    public const int LargoDeLasNotas = 300;

    public int ServiceInvoiceId { get; set; }
    public ServiceInvoice? ServiceInvoice { get; set; }
    public SupplierInvoiceEventCode EventCode { get; set; }
    public SupplierInvoiceEventStatus Status { get; set; }
    public DateOnly? EventDate { get; set; }

    /// <summary>Dónde se emitió: el portal de la DIAN, el del proveedor o el ERP.</summary>
    public string? Source { get; set; }
    public string? Cude { get; set; }

    /// <summary>Quién lo pidió o lo registró; va en el evento que recibe la DIAN.</summary>
    public string? RegisteredBy { get; set; }
    public DateTime? RegisteredAt { get; set; }
    public Guid? ElectronicDocumentPublicId { get; set; }
    public string? Notes { get; set; }
}

/// <summary>
/// Los valores con que se propone cada línea de un proveedor (feature 039, D3; <c>ACC_ServiceInvoiceDefaults</c>): la cuenta, el centro de costo y el
/// concepto de retención. Una fila por proveedor; vacía = se propone lo de la última vez. (nuevo)
/// </summary>
public class ServiceInvoiceDefault : AuditableEntity
{
    public int SupplierPersonId { get; set; }
    public int? AccountId { get; set; }
    public ChartOfAccount? Account { get; set; }
    public int? CostCenterId { get; set; }
    public Core.CostCenter? CostCenter { get; set; }
    public int? WithholdingConceptId { get; set; }
    public IngenIA365ERP.Domain.Entities.Core.Taxes.WithholdingConcept? WithholdingConcept { get; set; }
}
