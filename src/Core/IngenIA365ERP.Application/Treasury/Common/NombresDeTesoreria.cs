using IngenIA365ERP.Domain.Enums.Treasury;

namespace IngenIA365ERP.Application.Treasury.Common;

/// <summary>
/// Feature 034 (2026-12-03, pedido del dueño): los nombres en español de los estados de Tesorería y la <b>etapa</b> a la que pertenece cada uno. Los estados
/// internos no cambian (son la trazabilidad); la persona ve cuatro etapas: <see cref="PorPagar"/>, <see cref="Programado"/>, <see cref="EnProceso"/> y
/// <see cref="Pagado"/> (o <see cref="Devuelto"/>). Lo usan el recorrido del pago y las vistas exportables; la pantalla tiene su espejo en
/// <c>Shared/Services/Tesoreria/EtapasDeTesoreria</c>. (nuevo)
/// </summary>
public static class NombresDeTesoreria
{
    public const string PorPagar = "Por pagar";
    public const string Programado = "Programado";
    public const string EnProceso = "En proceso";
    public const string Pagado = "Pagado";
    public const string Devuelto = "Devuelto o anulado";

    public static string Orden(PaymentOrderState estado) => estado switch
    {
        PaymentOrderState.Received => "Recibida",
        PaymentOrderState.Pending => "Pendiente",
        PaymentOrderState.Ready => "Lista",
        PaymentOrderState.InBatch => "En lote",
        PaymentOrderState.Approved => "Aprobada",
        PaymentOrderState.Sent => "Enviada al banco",
        PaymentOrderState.Disbursed => "Girada",
        PaymentOrderState.Rejected => "Rechazada",
        PaymentOrderState.CheckNotCashed => "Cheque no cobrado",
        PaymentOrderState.Voided => "Anulada",
        PaymentOrderState.RejectedOnArrival => "Rechazada al llegar",
        PaymentOrderState.Grouped => "Agrupada",
        PaymentOrderState.Reversed => "Reversada",
        _ => estado.ToString(),
    };

    public static string EtapaDeOrden(PaymentOrderState estado) => estado switch
    {
        PaymentOrderState.Received or PaymentOrderState.Pending or PaymentOrderState.Ready => Programado,
        PaymentOrderState.InBatch or PaymentOrderState.Approved or PaymentOrderState.Sent or PaymentOrderState.Grouped => EnProceso,
        PaymentOrderState.Disbursed => Pagado,
        _ => Devuelto,
    };

    public static string Lote(PaymentBatchState estado) => estado switch
    {
        PaymentBatchState.Draft => "Borrador",
        PaymentBatchState.PendingApproval => "Por aprobar",
        PaymentBatchState.Approved => "Aprobado",
        PaymentBatchState.FileGenerated => "Archivo generado",
        PaymentBatchState.Sent => "Enviado al banco",
        PaymentBatchState.PartiallyConfirmed => "Confirmado en parte",
        PaymentBatchState.Confirmed => "Confirmado",
        PaymentBatchState.RejectedByBank => "Rechazado por el banco",
        PaymentBatchState.Voided => "Anulado",
        _ => estado.ToString(),
    };

    public static string EtapaDeLote(PaymentBatchState estado) => estado switch
    {
        PaymentBatchState.Draft => Programado,
        PaymentBatchState.Confirmed => Pagado,
        PaymentBatchState.RejectedByBank or PaymentBatchState.Voided => Devuelto,
        _ => EnProceso,
    };

    public static string Forma(PaymentForm forma) => forma switch
    {
        PaymentForm.Transfer => "Transferencia",
        PaymentForm.Check => "Cheque",
        PaymentForm.ThirdPartyPayment => "Pago a tercero",
        PaymentForm.AlreadyPaid => "Pago ya hecho (PSE o débito)",
        _ => forma.ToString(),
    };

    public static string FormaDeLote(PaymentBatchForm forma) => forma switch
    {
        PaymentBatchForm.File => "Archivo plano",
        PaymentBatchForm.BankPortal => "Portal del banco",
        PaymentBatchForm.Checks => "Cheques",
        _ => forma.ToString(),
    };

    public static string Origen(PaymentOrderOrigin origen) => origen switch
    {
        PaymentOrderOrigin.LendingDisbursement => "Desembolso de crédito",
        PaymentOrderOrigin.DepositsPayout => "Pago de captaciones",
        PaymentOrderOrigin.Receipts => "Devolución de Recaudo",
        PaymentOrderOrigin.Manual => "Orden manual",
        PaymentOrderOrigin.SupplierInvoice => "Factura de proveedor",
        PaymentOrderOrigin.AccountingPayable => "Cuenta por pagar contable",
        _ => origen.ToString(),
    };

    public static string Resultado(DisbursementOutcome resultado) => resultado switch
    {
        DisbursementOutcome.Disbursed => "Girada",
        DisbursementOutcome.Rejected => "Rechazada por el banco",
        DisbursementOutcome.CheckNotCashed => "Cheque no cobrado",
        DisbursementOutcome.Voided => "Anulada",
        DisbursementOutcome.Reversed => "Pago reversado",
        _ => resultado.ToString(),
    };

    /// <summary>Feature 034, D-04: el nombre de un rol contable de los hechos del pago, para la vista previa del reverso (Tesorería nunca ve la cuenta).</summary>
    public static string Rol(string rol) => rol switch
    {
        "Banco" => "Banco (la cuenta propia)",
        "PuenteDeGiroDelOrigen" => "Puente de giro de la orden",
        "CuentaPorPagarContable" => "Cuenta por pagar",
        "CuentasPorPagarProveedores" => "Cuenta por pagar a proveedores",
        "RetencionEnLaFuentePorPagar" => "Retención en la fuente por pagar",
        "GmfGasto" => "GMF (gasto)",
        "GmfPorPagar" => "GMF por pagar",
        _ => rol,
    };

    public static string FuenteDelResultado(PaymentResponseSource fuente) => fuente switch
    {
        PaymentResponseSource.BankFormat => "respuesta del banco",
        PaymentResponseSource.StatementMatch => "cruce con el extracto",
        PaymentResponseSource.Manual => "registro manual",
        _ => fuente.ToString(),
    };

    /// <summary>Por qué una orden quedó pendiente y qué hacer, en palabras de la persona (los códigos los deja <c>ValidadorDeOrdenes</c>).</summary>
    public static string Motivo(string codigo) => codigo switch
    {
        ErroresDeTesoreria.CodigoSinCuentaDestino =>
            "El beneficiario no tiene cuenta bancaria registrada: regístrela en Cuentas destino (o pague con cheque).",
        ErroresDeTesoreria.CodigoDestinoNoRegistrado =>
            "La cuenta destino no está registrada y activa para el beneficiario: apruébela en Cuentas destino.",
        ErroresDeTesoreria.CodigoDestinoEnEspera =>
            "La cuenta destino está aprobada pero todavía en los días de espera: se podrá pagar desde la fecha que indica Cuentas destino.",
        ErroresDeTesoreria.CodigoBancoSinCodigo =>
            "El banco de la cuenta destino no tiene código de transferencia (ACH): complételo en Bancos o pague con cheque.",
        ErroresDeTesoreria.CodigoListaVinculante =>
            "El beneficiario coincidió en una lista vinculante: lo revisa el oficial de cumplimiento antes de pagar.",
        ErroresDeTesoreria.CodigoBeneficiarioInexistente => "El beneficiario no existe o fue eliminado.",
        ErroresDeTesoreria.CodigoOrdenManualSinAprobar => "La orden manual espera sus aprobaciones.",
        _ => codigo,
    };

    public static string Archivo(Domain.Entities.Treasury.Payments.PaymentFile a) =>
        a.RejectedByBankAt is not null ? "Rechazado por el banco"
        : a.VoidedAt is not null ? "Anulado"
        : a.SentAt is not null ? "Enviado al banco"
        : a.DownloadedAt is not null ? "Descargado"
        : "Generado";
}
