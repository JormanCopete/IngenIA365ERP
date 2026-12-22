using IngenIA365ERP.Application.Common.Integration.Contracts.Inventory;

namespace IngenIA365ERP.Application.Common.Integration.Contracts.Treasury;

/// <summary>
/// <c>SaldoAFavorDeProveedorAplicado</c> v1 (<c>SPA</c>; feature 039): el saldo a favor de una nota crédito pagó, en todo o en parte, otra factura del mismo
/// proveedor. Mueve el cruce dentro de la cuenta por pagar: débito a la factura que se paga (<c>CuentasPorPagarProveedores</c> o
/// <c>CuentaPorPagarContable</c>) y crédito a <c>CuentasPorPagarProveedores</c> con el cruce donde estaba el saldo. Lo que se le debe al proveedor no cambia. Su
/// reverso es el mismo hecho con los lados al contrario (<see cref="IsReversal"/>). En línea, comprobante sugerido <c>TP</c>. (nuevo)
/// </summary>
public sealed record SaldoAFavorDeProveedorAplicadoV1
{
    public const string Type = "SaldoAFavorDeProveedorAplicado";

    public Guid ApplicationPublicId { get; init; }

    public Guid NotePublicId { get; init; }

    public string NoteNumber { get; init; } = string.Empty;

    public Guid SupplierPersonPublicId { get; init; }

    public string OriginCrossDocument { get; init; } = string.Empty;

    public string TargetCrossDocument { get; init; } = string.Empty;

    public Guid? PaymentOrderPublicId { get; init; }

    public string? OrderNumber { get; init; }

    public decimal Amount { get; init; }

    public DateOnly OccurredOn { get; init; }

    public bool IsReversal { get; init; }

    public string? Reason { get; init; }

    public UserRefV1 RegisteredBy { get; init; } = new();

    public IReadOnlyList<TreasuryFactLineV1> Lines { get; init; } = [];
}
