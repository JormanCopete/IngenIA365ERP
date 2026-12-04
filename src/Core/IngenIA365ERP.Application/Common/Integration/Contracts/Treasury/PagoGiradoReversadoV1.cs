using IngenIA365ERP.Application.Common.Integration.Contracts.Inventory;

namespace IngenIA365ERP.Application.Common.Integration.Contracts.Treasury;

/// <summary>
/// Una línea del espejo de un hecho de Tesorería (feature 034, D-04): la misma línea del hecho original con el lado contrario y el tipo del hecho del que sale
/// (<see cref="OriginalFactType"/>). Contabilidad resuelve su cuenta con las reglas de ese hecho, así el espejo cae en las mismas cuentas que el original aunque
/// un rol de resultado (el gasto por GMF) tenga reglas propias por hecho. (nuevo)
/// </summary>
public sealed record LineaReversadaV1
{
    public string Role { get; init; } = string.Empty;

    /// <summary><c>Debit</c> o <c>Credit</c>: el contrario del original.</summary>
    public string Side { get; init; } = string.Empty;

    public decimal Amount { get; init; }

    public Guid? ThirdPartyPersonPublicId { get; init; }

    public string? CrossDocument { get; init; }

    public TreasuryFactDimensionsV1 Dimensions { get; init; } = new();

    /// <summary>El hecho original de la línea (<c>PagoDeCuentaPorPagarGirado</c>, <c>PagoDeOrdenGirado</c>, <c>GmfDePagoCausado</c>…).</summary>
    public string OriginalFactType { get; init; } = string.Empty;
}

/// <summary>
/// <c>PagoGiradoReversado</c> v1 (<c>PGR</c>; feature 034, D-04, 2026-12-04, pedido del dueño): el reverso controlado de un pago confirmado por error. Una persona con
/// <c>Treasury.Payments.Reverse</c>, con motivo, deja la orden «reversada» y este hecho es el <b>espejo exacto</b> de los hechos contables de su pago
/// (<see cref="ReversedMessagePublicIds"/>): cada línea con el lado contrario —débito al <c>Banco</c>, crédito a la cuenta por pagar o al puente de la orden, a la
/// retención y al GMF por pagar—. Hereda el modo de paso del original (si el pago no pasó a Contabilidad, el reverso tampoco) y se relaciona con la orden para que
/// Contabilidad no lo contabilice antes que el pago. En línea, comprobante sugerido <c>TP</c>. (nuevo)
/// </summary>
public sealed record PagoGiradoReversadoV1
{
    public const string Type = "PagoGiradoReversado";

    public Guid PaymentOrderPublicId { get; init; }

    public string OrderNumber { get; init; } = string.Empty;

    public string OrderOrigin { get; init; } = string.Empty;

    public string OrderKind { get; init; } = string.Empty;

    public Guid BeneficiaryPersonPublicId { get; init; }

    /// <summary>Lo que se había girado (el neto del pago).</summary>
    public decimal Amount { get; init; }

    /// <summary>La fecha del pago que se reversa.</summary>
    public DateOnly PaidOn { get; init; }

    public DateOnly ReversedOn { get; init; }

    public string Reason { get; init; } = string.Empty;

    /// <summary>Los hechos del pago que este espejo deshace.</summary>
    public IReadOnlyList<Guid> ReversedMessagePublicIds { get; init; } = [];

    public UserRefV1 RegisteredBy { get; init; } = new();

    public IReadOnlyList<LineaReversadaV1> Lines { get; init; } = [];
}
