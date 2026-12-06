using IngenIA365ERP.Application.Common.Integration.Contracts.Inventory;
using IngenIA365ERP.Application.Common.Integration.Contracts.Lending;

namespace IngenIA365ERP.Application.Common.Integration.Contracts.Receipts;

// 2026-12-04 (feature 035, pedido del dueño): el hecho con que una nota de ajuste de cartera crea o usa un saldo a favor o un anticipo de la persona sin dinero.
// Sin cuentas: roles y dimensiones por código, como todo hecho de Recaudo.

/// <summary>
/// <c>SaldoAFavorAjustado</c> v1 (<c>SFJ</c>): una nota de ajuste crea (<c>Created</c>: débito <c>PuenteDeAjustes</c>, crédito <c>SaldoAFavorDePagadores</c> o el
/// <c>ConceptoVario</c> del anticipo) o usa (<c>Used</c>: al revés) un saldo a favor o un anticipo; su anulación emite el espejo (<c>CreateVoided</c>,
/// <c>UseVoided</c>). El puente lleva el asociado de tercero y el número de la nota de cruce. (nuevo)
/// </summary>
public sealed record SaldoAFavorAjustadoV1
{
    public const string Type = "SaldoAFavorAjustado";

    public Guid CreditBalancePublicId { get; init; }

    public Guid PersonPublicId { get; init; }

    /// <summary>El código del concepto del anticipo; nulo en un saldo a favor.</summary>
    public string? MiscConceptCode { get; init; }

    /// <summary><c>Created</c>, <c>Used</c>, <c>CreateVoided</c> o <c>UseVoided</c>.</summary>
    public string Form { get; init; } = string.Empty;

    public decimal Amount { get; init; }

    public Guid NotePublicId { get; init; }

    public string NoteNumber { get; init; } = string.Empty;

    public DateOnly ValueDate { get; init; }

    public UserRefV1 RegisteredBy { get; init; } = new();

    public IReadOnlyList<FactLineV1> Lines { get; init; } = [];
}
