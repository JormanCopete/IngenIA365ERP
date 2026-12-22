using IngenIA365ERP.Domain.Common;

namespace IngenIA365ERP.Domain.Entities.Accounting.ServiceInvoices;

/// <summary>
/// La copia fiscal del proveedor con que se emitió un documento soporte (feature 039, D2; <c>ACC_ServiceInvoicePartySnapshots</c>): se toma al
/// confirmar y no cambia; si la DIAN rechaza por un dato del proveedor, la corrección agrega la versión siguiente. El documento electrónico se
/// reconstruye siempre desde aquí, nunca desde la ficha de hoy. (nuevo)
/// </summary>
public class ServiceInvoicePartySnapshot : AuditableEntity
{
    public const int LargoDelMotivo = 300;

    public int ServiceInvoiceId { get; set; }
    public ServiceInvoice? ServiceInvoice { get; set; }

    public int Version { get; set; } = 1;

    /// <summary>La identificación y el nombre, sueltos para poder consultarlos.</summary>
    public string TaxId { get; set; } = string.Empty;
    public string LegalName { get; set; } = string.Empty;

    /// <summary>La copia completa, como la recibe el constructor del documento electrónico.</summary>
    public string PartyJson { get; set; } = string.Empty;

    /// <summary>Por qué hay una versión nueva; nulo en la primera.</summary>
    public string? ChangeReason { get; set; }
}
