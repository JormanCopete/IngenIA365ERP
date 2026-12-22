using IngenIA365ERP.Domain.Common;
using IngenIA365ERP.Domain.Enums.Treasury;

namespace IngenIA365ERP.Domain.Entities.Treasury.Payments;

/// <summary>
/// <c>TES_SupplierCredits</c> (feature 039): lo que dejó en Tesorería cada nota crédito de un proveedor. Lo que bajó una deuda abierta —su orden, o lo que
/// aún se debe en Contabilidad de una factura anterior— queda en <see cref="AbsorbedAmount"/>; el resto es <b>saldo a favor</b>
/// (<see cref="OriginalAmount"/>), que se usa para pagar menos en otra factura del mismo proveedor. Una fila por nota (única), también cuando no dejó saldo:
/// con ella se sabe qué devolver si la nota se anula. Nunca se borra. (nuevo)
/// </summary>
public class SupplierCredit : AuditableEntity
{
    public const int LargoDelCruce = 40;

    /// <summary>El proveedor (<c>COR_People</c>).</summary>
    public int SupplierPersonId { get; set; }

    /// <summary>La nota crédito de Comercial.</summary>
    public Guid NotePublicId { get; set; }

    public string NoteNumber { get; set; } = string.Empty;

    /// <summary>El número que el proveedor le puso a su nota.</summary>
    public string SupplierNoteNumber { get; set; } = string.Empty;

    /// <summary>La factura que corrigió la nota (la del ERP o la anterior) y su número.</summary>
    public Guid InvoicePublicId { get; set; }

    public string InvoiceNumber { get; set; } = string.Empty;

    /// <summary>El documento cruce donde quedó el saldo a favor en la cuenta por pagar: el de la factura que corrigió la nota.</summary>
    public string CrossDocumentNumber { get; set; } = string.Empty;

    public bool IsPriorInvoice { get; set; }

    public DateOnly IssueDate { get; set; }

    /// <summary>Lo que la nota acreditó (neto de retenciones).</summary>
    public decimal NoteAmount { get; set; }

    /// <summary>La parte que bajó una deuda abierta.</summary>
    public decimal AbsorbedAmount { get; set; }

    /// <summary>El saldo a favor con que nació.</summary>
    public decimal OriginalAmount { get; set; }

    /// <summary>Lo aplicado y no reversado.</summary>
    public decimal UsedAmount { get; set; }

    public SupplierCreditState Status { get; set; } = SupplierCreditState.Available;

    /// <summary>El documento que anuló la nota.</summary>
    public Guid? VoidingPublicId { get; set; }

    /// <summary>La sucursal de la nota: el hecho contable de la aplicación sale con ella.</summary>
    public Guid BranchPublicId { get; set; }

    public Guid OriginMessagePublicId { get; set; }

    public ICollection<SupplierCreditApplication> Applications { get; set; } = [];

    /// <summary>Lo que se puede usar hoy.</summary>
    public decimal Disponible() => Status == SupplierCreditState.Available ? OriginalAmount - UsedAmount : 0m;

    /// <summary>Usa <paramref name="valor"/>; quien llama ya revisó que cabe.</summary>
    public void Usar(decimal valor)
    {
        if (valor <= 0m || valor > Disponible()) throw new InvalidOperationException("El valor no cabe en el saldo a favor.");
        UsedAmount += valor;
    }

    /// <summary>Devuelve <paramref name="valor"/> al saldo (la aplicación se reversó).</summary>
    public void Devolver(decimal valor)
    {
        if (valor <= 0m || valor > UsedAmount) throw new InvalidOperationException("Se devuelve más de lo usado.");
        UsedAmount -= valor;
    }
}

/// <summary>
/// <c>TES_SupplierCreditApplications</c> (feature 039): un uso del saldo a favor. Baja una orden de pago (<see cref="PaymentOrderId"/>) o una cuenta por pagar
/// contable sin orden, y mueve el cruce en Contabilidad. Se reversa mientras el pago no haya salido; no se borra. (nuevo)
/// </summary>
public class SupplierCreditApplication : AuditableEntity
{
    public int SupplierCreditId { get; set; }

    public SupplierCredit? Credit { get; set; }

    /// <summary>La orden que bajó; nula = la cuenta por pagar contable no tenía orden.</summary>
    public int? PaymentOrderId { get; set; }

    /// <summary>La cuenta por pagar es contable (no una factura de Comercial): decide el rol del hecho.</summary>
    public bool IsAccountingPayable { get; set; }

    /// <summary>El documento cruce de la deuda que se paga con el saldo.</summary>
    public string TargetCrossDocument { get; set; } = string.Empty;

    /// <summary>Cómo se le muestra a la persona la factura que se pagó.</summary>
    public string TargetNumber { get; set; } = string.Empty;

    public decimal Amount { get; set; }

    /// <summary>La aplicación dejó la orden en cero y la cerró sin giro.</summary>
    public bool ClosedOrder { get; set; }

    public DateOnly AppliedOn { get; set; }

    public DateTime AppliedAt { get; set; }

    public string AppliedByName { get; set; } = string.Empty;

    public DateTime? ReversedAt { get; set; }

    public string? ReversedByName { get; set; }

    public string? ReversalReason { get; set; }

    /// <summary>El origen del hecho contable del reverso.</summary>
    public Guid? ReversalPublicId { get; set; }

    public bool Vigente => ReversedAt is null;
}
