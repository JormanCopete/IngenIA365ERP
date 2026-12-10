namespace IngenIA365ERP.Domain.Enums.Adjustments;

// 2026-12-04 (feature 035, pedido del dueño): las notas de ajuste de cartera. (nuevo)

/// <summary>El ciclo de una nota de ajuste: borrador → por aprobar → aplicada → anulada; un borrador se puede descartar. (nuevo)</summary>
public enum AdjustmentNoteStatus
{
    /// <summary>Se edita: encabezado, líneas (a mano o por plano) y revisión.</summary>
    Draft = 1,

    /// <summary>Enviada a aprobar con la huella de su última revisión; no se edita. Rechazada, vuelve a borrador.</summary>
    PendingApproval = 2,

    /// <summary>Aprobada y aplicada en una sola transacción: recibos sin caja, saldos a favor, anticipos y su comprobante.</summary>
    Applied = 3,

    /// <summary>Anulada: sus recibos anulados, sus saldos a favor revertidos y su comprobante reversado.</summary>
    Voided = 4,

    /// <summary>Un borrador que no se aplicó y se descartó.</summary>
    Discarded = 5,
}

/// <summary>Sobre qué obra una línea de la nota. (nuevo)</summary>
public enum AdjustmentLineKind
{
    /// <summary>Un crédito de Cartera (<c>LND_Loans</c>): se abona por el contrato de obligaciones.</summary>
    Loan = 1,

    /// <summary>Una cuenta de aportes o de ahorro (<c>LND_MemberAccounts</c>): se consigna por el contrato de cuentas.</summary>
    Account = 2,

    /// <summary>Un saldo a favor de la persona en Recaudo (<c>RCD_PayerCreditBalances</c> sin concepto).</summary>
    CreditBalance = 3,

    /// <summary>Un anticipo de un concepto vario (<c>RCD_PayerCreditBalances</c> con concepto).</summary>
    Advance = 4,

    /// <summary>Una factura a crédito de Comercial (cuenta por cobrar comercial): se abona con el recibo.</summary>
    Invoice = 5,

    /// <summary>Un concepto vario de Recaudo, como en la caja.</summary>
    MiscConcept = 6,

    /// <summary>Una cuenta contable: la contrapartida que elige la persona, en el comprobante de la nota.</summary>
    LedgerAccount = 7,
}

/// <summary>Lo que hace la línea. Qué operación admite cada clase lo dice <c>ReglasDeLaNotaDeAjuste</c>. (nuevo)</summary>
public enum AdjustmentOperation
{
    /// <summary>Abonar un crédito o una factura, consignar en una cuenta, pagar un concepto vario.</summary>
    Pay = 1,

    /// <summary>Crear un saldo a favor o un anticipo sin dinero.</summary>
    Create = 2,

    /// <summary>Usar (bajar) un saldo a favor o un anticipo de la persona.</summary>
    Use = 3,

    /// <summary>Débito a la cuenta contable.</summary>
    Debit = 4,

    /// <summary>Crédito a la cuenta contable.</summary>
    Credit = 5,

    /// <summary>
    /// 2026-12-10 (pedido del dueño): bajar sin dinero una cuenta de aportes o de ahorro —el valor va a otra línea de la misma persona—. Lo admite sólo
    /// lo que diga <c>Ajustes.BajarCuentas</c>; en aportes, sin dejar al asociado bajo el mínimo ni en cero si tiene créditos vivos.
    /// </summary>
    Withdraw = 6,
}
