using IngenIA365ERP.Domain.Common;
using IngenIA365ERP.Domain.Enums.Adjustments;

namespace IngenIA365ERP.Domain.Entities.Adjustments;

/// <summary>
/// <c>AJU_AdjustmentNoteLines</c> (feature 035): una línea de la nota, como una fila de un comprobante. <see cref="PersonId"/> es siempre el asociado al que obra
/// la línea (el tercero del puente): la nota cuadra por persona. Las líneas de producto (crédito, cuenta, factura, concepto, saldo a favor, anticipo) dicen el
/// producto, la operación, la modalidad y el valor; las contables, la cuenta, el lado, su tercero, centro, sucursal y documento cruce. Guardar la grilla
/// reemplaza todas las líneas del borrador (las anteriores quedan de baja lógica). Al aplicar, cada línea guarda lo que produjo. (nuevo)
/// </summary>
public class AdjustmentNoteLine : AuditableEntity
{
    public int NoteId { get; init; }

    /// <summary>El orden en la grilla (1, 2, …): la fila del plano o de la pantalla.</summary>
    public int Ordinal { get; set; }

    /// <summary>El asociado al que obra la línea (<c>COR_People</c>).</summary>
    public int PersonId { get; set; }

    public AdjustmentLineKind Kind { get; set; }

    public AdjustmentOperation Operation { get; set; }

    /// <summary>El crédito, la cuenta (su <c>PublicId</c>) o nulo.</summary>
    public Guid? ProductPublicId { get; set; }

    /// <summary>El número del crédito o de la cuenta, o el de la factura (documento cruce).</summary>
    public string? ProductNumber { get; set; }

    /// <summary>El concepto vario o el concepto del anticipo (<c>RCD_MiscConcepts</c>).</summary>
    public int? MiscConceptId { get; set; }

    /// <summary>La modalidad de pago de un crédito (el número de <c>ModalidadDePago</c> del contrato); nula = abono libre.</summary>
    public int? LoanModality { get; set; }

    /// <summary>La modalidad de consignación de una cuenta (el número de <c>ModalidadDeConsignacion</c>); nula = libre.</summary>
    public int? AccountModality { get; set; }

    public decimal Amount { get; set; }

    /// <summary>La cuenta contable de una línea contable (<c>ACC_ChartOfAccounts</c>).</summary>
    public int? AccountId { get; set; }

    /// <summary>El tercero de la cuenta contable; nulo = el asociado de la línea.</summary>
    public int? ThirdPartyPersonId { get; set; }

    public int? CostCenterId { get; set; }

    /// <summary>La sucursal de la línea contable (<c>COR_Branches</c>); nula = la oficina de la nota.</summary>
    public int? AccountBranchId { get; set; }

    /// <summary>El documento cruce de la línea contable o del concepto vario.</summary>
    public string? CrossDocument { get; set; }

    /// <summary>
    /// 2026-12-09 (entrega E): el tipo del documento cruce de la línea contable (el código de <c>ACC_CrossDocumentTypes</c>, como en el comprobante); nulo =
    /// <c>OT</c>, como antes de la entrega E. (nuevo)
    /// </summary>
    public string? CrossDocumentType { get; set; }

    public string? Detail { get; set; }

    // ------------------------------------------------------------------------------------------------ resultado --

    /// <summary>El recibo sin caja que la aplicó (crédito, cuenta, factura, concepto).</summary>
    public Guid? ReceiptPublicId { get; set; }

    public string? ReceiptNumber { get; set; }

    /// <summary>El saldo a favor o anticipo que creó, o el movimiento con que lo usó.</summary>
    public Guid? CreditBalancePublicId { get; set; }

    public Guid? CreditBalanceMovementPublicId { get; set; }
}
