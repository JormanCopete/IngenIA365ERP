using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Application.Inventory.Documents;
using IngenIA365ERP.Domain.Enums.Core;
using IngenIA365ERP.Domain.Enums.Inventory;

namespace IngenIA365ERP.Application.Inventory.Cash;

/// <summary>
/// Los errores y avisos de la caja: sesiones, arqueo, movimientos y cierre del día (feature 012, I3, T617–T620; contracts/api.md §21.5).
/// <c>Inventory.CashSession.NotOpen</c> es el de <c>ErroresDelPos</c> (lo comparten el POS y la caja); <c>RegisterBusy</c>,
/// <c>CashierBusy</c> y <c>Inventory.DayClose.AlreadyClosed</c> los arma <c>ColisionesDeVenta</c>, que también traduce la carrera.
/// <c>Inventory.CashSession.{NotFound, BaseRequired, CashMeansMissing}</c>, <c>Inventory.CashMovement.Invalid</c> e
/// <c>Inventory.DayClose.{NotFound, NotClosed}</c> son (nuevo). Una sesión ajena sin <c>Inventory.CashSessions.ViewAll</c> es el mismo
/// 404 que la inexistente. (nuevo)
/// </summary>
public static class ErroresDeCaja
{
    public const string SessionNotFoundCode = "Inventory.CashSession.NotFound";
    public const string CashierWithoutPersonCode = "Inventory.CashSession.CashierWithoutPerson";
    public const string DayClosedCode = "Inventory.CashSession.DayClosed";
    public const string HasOpenDraftsCode = "Inventory.CashSession.HasOpenDrafts";
    public const string HasPendingMovementsCode = "Inventory.CashSession.HasPendingMovements";
    public const string ReasonRequiredCode = "Inventory.CashSession.ReasonRequired";
    public const string CountMethodMismatchCode = "Inventory.CashSession.CountMethodMismatch";
    public const string NothingToRecountCode = "Inventory.CashSession.NothingToRecount";
    public const string BaseDiffersCode = "Inventory.CashSession.BaseDiffers";
    public const string BaseRequiredCode = "Inventory.CashSession.BaseRequired";
    public const string CashMeansMissingCode = "Inventory.CashSession.CashMeansMissing";
    public const string MovementSessionClosedCode = "Inventory.CashMovement.SessionClosed";
    public const string DestinationRegisterClosedCode = "Inventory.CashMovement.DestinationRegisterClosed";
    public const string ExceedsExpectedCode = "Inventory.CashMovement.ExceedsExpected";
    public const string MovementInvalidCode = "Inventory.CashMovement.Invalid";
    public const string DayCloseSessionsOpenCode = "Inventory.DayClose.SessionsOpen";
    public const string DayCloseAlreadyClosedCode = "Inventory.DayClose.AlreadyClosed";
    public const string DayCloseDifferencesPendingCode = "Inventory.DayClose.DifferencesPending";
    public const string DayCloseNotFoundCode = "Inventory.DayClose.NotFound";
    public const string DayCloseNotClosedCode = "Inventory.DayClose.NotClosed";

    /// <summary>La sesión no existe, está fuera del alcance o es de otro cajero y quien pregunta no tiene <c>ViewAll</c> (404).</summary>
    public const string ClosesWithReceiptsCode = "Inventory.CashSession.ClosesWithReceipts";

    /// <summary>2026-11-23, caja única: la sesión vinculada a una de Recaudo se cierra con el arqueo de Recaudo.</summary>
    public static Error ClosesWithReceipts() => new(ClosesWithReceiptsCode,
        "Esta caja está unida a su caja de Recaudo (caja única): se cierra con «Arquear y cerrar» en Recaudo → Sesiones de caja, que cuenta todo junto.");

    public static Error SessionNotFound() => new(SessionNotFoundCode, "La sesión de caja no existe.");

    public const string ClosingGoesToMainCashBoxCode = "Inventory.CashSession.ClosingGoesToMainCashBox";
    public const string LinkedSessionCode = "Inventory.CashMovement.LinkedSession";
    public const string SweepNeedsApprovalCode = "Inventory.CashMovement.SweepNeedsApproval";

    /// <summary>
    /// 2026-12-04 (fase 2 de las cajas, <c>Caja.PuntoDeVentaEnRecaudo</c> en «Concentrar»): la caja del punto de venta unida a Recaudo (caja única) no
    /// registra retiros ni ingresos de base: su efectivo pasa a Recaudo y se entrega desde allá (422). (nuevo)
    /// </summary>
    public static Error LinkedSessionMovesFromReceipts() => new(LinkedSessionCode,
        "El efectivo de esta caja se mueve desde Recaudo: está unida a su caja de Recaudo (caja única). Entregue a la caja principal o lleve a la caja " +
        "fuerte desde Recaudo → Mi caja; el sistema pasa primero lo del punto de venta.");

    /// <summary>2026-12-04: el traspaso del efectivo a Recaudo lo hace el sistema y no se anula aquí (422). (nuevo)</summary>
    public static Error SweepNotVoidable() => new(LinkedSessionCode,
        "Este movimiento es el traspaso del efectivo a Recaudo (caja única) y ya entró a la caja de Recaudo: no se anula desde el punto de venta.");

    /// <summary>
    /// 2026-12-04: el traspaso del efectivo de la caja unida a Recaudo quedó esperando aprobación por la política de los movimientos de caja; no se hace
    /// (422). (nuevo)
    /// </summary>
    public static Error SweepNeedsApproval() => new(SweepNeedsApprovalCode,
        "El efectivo del punto de venta no pudo pasar a Recaudo: los movimientos de caja de ese tipo piden aprobación. Quite la aprobación para los " +
        "movimientos del sistema o entregue sólo el efectivo de Recaudo.");

    /// <summary>
    /// 2026-12-04 (fase 2 de las cajas, <c>Caja.PuntoDeVentaEnRecaudo</c> en «Concentrar»): en una oficina con caja principal, la caja suelta del punto de
    /// venta entrega su efectivo a la caja principal o lo lleva a la caja fuerte al cerrar; no queda en la caja ni va a consignar (422). (nuevo)
    /// </summary>
    public static Error ClosingGoesToMainCashBox() => new(ClosingGoesToMainCashBoxCode,
        "En esta oficina todo el efectivo del punto de venta llega a la caja principal: al cerrar, elija «Entregar a la caja principal» o «Llevar a la caja " +
        "fuerte». Con fondo fijo, el fondo se queda en la caja.");

    public const string MovementGoesToMainCashBoxCode = "Inventory.CashMovement.GoesToMainCashBox";

    /// <summary>
    /// 2026-12-07 (pedido del dueño: «sencillo y seguro como en Recaudo»): en una oficina donde el punto de venta le entrega el efectivo a la caja principal
    /// (<c>Caja.PuntoDeVentaEntregaALaCajaPrincipal</c> o «Concentrar»), la caja suelta del punto de venta no pasa efectivo a otra caja, ni retira para
    /// consignar, ni recibe base de la caja fuerte: sólo entrega a la caja principal, que lo cuenta, o lo lleva a la caja fuerte por medio de ella (422). (nuevo)
    /// </summary>
    public static Error MovementGoesToMainCashBox() => new(MovementGoesToMainCashBoxCode,
        "En esta oficina el efectivo del punto de venta va a la caja principal: elija «Entregar a la caja principal» o «Llevar a la caja fuerte». La " +
        "cajera principal lo recibe contándolo.");

    /// <summary>2026-12-07: los retiros y la base mueven sólo efectivo; la reclasificación es la que cambia un pago de medio (422). (nuevo)</summary>
    public static Error MovementCashOnly() => MovementInvalid("sourcePaymentMeansPublicId",
        "Los retiros, los traslados y la base mueven sólo efectivo. Para corregir el medio de un pago use «Reclasificar un medio».");

    public const string CashierNotAssignedCode = "Inventory.CashSession.CashierNotAssigned";

    /// <summary>
    /// 2026-11-25 (pedido del dueño), <c>Caja.SoloCajerosAsignados</c>: la caja tiene cajeros asignados y quien abre no es uno de ellos (422). Dice quiénes
    /// la abren para que elija la suya o pida que lo asignen. (nuevo)
    /// </summary>
    public static Error CashierNotAssigned(string cashRegisterCode, IReadOnlyList<string> cashiers) => new ErrorConDatos(CashierNotAssignedCode,
        $"La caja {cashRegisterCode} sólo la abren sus cajeros asignados ({string.Join(", ", cashiers)}). Elija su caja, o pida que lo asignen en " +
        "Ventas → Puntos de venta → Cajas → «Cajeros».", new { cashRegister = cashRegisterCode, cashiers });

    /// <summary>Con el faltante a cargo del cajero, el usuario tiene que ser una persona (422, §21.1).</summary>
    public static Error CashierWithoutPerson() => new(CashierWithoutPersonCode,
        "El faltante de arqueo de este punto va a cargo del cajero y su usuario no está vinculado a una persona: vincúlelo en " +
        "Seguridad › Usuarios (campo «Persona») antes de abrir la caja.");

    /// <summary>El día ya se cerró en el punto: no se abren sesiones con esa fecha operativa (422, §21.1).</summary>
    public static Error DayClosed(DateOnly operatingDate) => new ErrorConDatos(DayClosedCode,
        $"El día {operatingDate:yyyy-MM-dd} ya se cerró en este punto de venta: pida reabrirlo para abrir otra sesión.",
        new { operatingDate });

    /// <summary>La fecha operativa, sin base del día (422). (nuevo)</summary>
    public static Error BaseRequired() => new ErrorConDatos(BaseRequiredCode,
        "Esta caja abre con base del día: indique la base con que empieza.", new { field = "openingBase" });

    /// <summary>No hay un medio de clase efectivo activo al que entre la base (422). (nuevo)</summary>
    public static Error CashMeansMissing() => new(CashMeansMissingCode,
        "No hay un medio de pago de clase efectivo activo: créelo en Maestros › Medios de pago.");

    /// <summary>Ventas suspendidas o borradores abiertos en la sesión (422, §21.2).</summary>
    public static Error HasOpenDrafts(IReadOnlyList<BorradorAbiertoDto> drafts) => new ErrorConDatos(HasOpenDraftsCode,
        $"La sesión tiene {drafts.Count} venta(s) sin terminar: cóbrelas, descártelas o recupérelas antes de cerrar.", new { drafts });

    /// <summary>Movimientos de caja en borrador o en aprobación (422, §21.2).</summary>
    public static Error HasPendingMovements(IReadOnlyList<MovimientoPendienteDto> movements) => new ErrorConDatos(HasPendingMovementsCode,
        $"La sesión tiene {movements.Count} movimiento(s) de caja sin terminar: confírmelos, descártelos o anúlelos antes de cerrar.",
        new { movements });

    /// <summary>Medios con diferencia y sin motivo (422, §21.2).</summary>
    public static Error ReasonRequired(IReadOnlyList<string> paymentMeansCodes) => new ErrorConDatos(ReasonRequiredCode,
        $"Explique la diferencia de {string.Join(", ", paymentMeansCodes)}: toda diferencia distinta de cero lleva su motivo.",
        new { paymentMeansCodes });

    /// <summary>Un dato que no corresponde a cómo se cuenta el medio (422, §21.2).</summary>
    public static Error CountMethodMismatch(string paymentMeansCode, CashCountMethod countMethod) => new ErrorConDatos(CountMethodMismatchCode,
        countMethod switch
        {
            CashCountMethod.PhysicalCount => $"{paymentMeansCode} se cuenta por denominaciones o por su total.",
            CashCountMethod.VoucherTotal => $"{paymentMeansCode} se cuenta con el lote de cierre de cada datáfono.",
            CashCountMethod.ByReference => $"{paymentMeansCode} se cuenta marcando cada referencia.",
            _ => $"{paymentMeansCode} no se cuenta: su esperado es lo contado.",
        },
        new { paymentMeansCode, countMethod });

    /// <summary>No hay una diferencia rechazada que recontar (422, §21.2).</summary>
    public static Error NothingToRecount() => new(NothingToRecountCode,
        "No hay nada que recontar: la diferencia de esta sesión no fue rechazada.");

    /// <summary>El aviso de una base distinta del fondo fijo (no es error, §21.1).</summary>
    public static AvisoDto BaseDiffers(decimal openingBase, decimal fund) => new(BaseDiffersCode,
        $"La caja trabaja con fondo fijo de {fund:N2}; la base indicada ({openingBase:N2}) es sólo informativa.",
        new { openingBase, fund });

    /// <summary>Anular un movimiento con su sesión ya cerrada (422, §21.3).</summary>
    public static Error MovementSessionClosed() => new(MovementSessionClosedCode,
        "La sesión del movimiento ya se cerró: el movimiento sólo se anula con la sesión abierta.");

    /// <summary>La caja destino no tiene sesión abierta (422, §21.3).</summary>
    public static Error DestinationRegisterClosed(string cashRegisterCode) => new ErrorConDatos(DestinationRegisterClosedCode,
        $"La caja {cashRegisterCode} no tiene una sesión abierta que reciba el dinero.", new { cashRegisterCode });

    /// <summary>El retiro supera lo esperado del medio (422, §21.3).</summary>
    public static Error ExceedsExpected(string paymentMeansCode, decimal expected) => new ErrorConDatos(ExceedsExpectedCode,
        $"El retiro supera lo que la sesión tiene en {paymentMeansCode} ({expected:N2}).", new { paymentMeansCode, expected });

    /// <summary>Un campo del movimiento que su clase exige o no admite (422). (nuevo)</summary>
    public static Error MovementInvalid(string field, string message) => new ErrorConDatos(MovementInvalidCode, message, new { field });

    /// <summary>Sesiones abiertas del punto con esa fecha (422, §21.4).</summary>
    public static Error DayCloseSessionsOpen(IReadOnlyList<SesionAbiertaDto> sessions) => new ErrorConDatos(DayCloseSessionsOpenCode,
        $"Hay {sessions.Count} sesión(es) abierta(s) en el punto con esa fecha: ciérrelas antes de cerrar el día.", new { sessions });

    /// <summary>2026-11-26: diferencias de arqueo del día esperando aprobación (422), igual que en Recaudo. (nuevo)</summary>
    public static Error DayCloseDifferencesPending(IReadOnlyList<string> documents) => new ErrorConDatos(DayCloseDifferencesPendingCode,
        $"Hay {documents.Count} diferencia(s) de arqueo del día esperando aprobación ({string.Join(", ", documents)}): apruébelas o recházelas antes de cerrar el día.",
        new { documents });

    /// <summary>El cierre del día no existe o está fuera del alcance (404). (nuevo)</summary>
    public static Error DayCloseNotFound() => new(DayCloseNotFoundCode, "El cierre del día no existe.");

    /// <summary>Se pidió reabrir un cierre ya reabierto (422). (nuevo)</summary>
    public static Error DayCloseNotClosed() => new(DayCloseNotClosedCode, "Ese cierre del día ya fue reabierto: el vigente es el más reciente.");

    // Feature 015, T1 (fase 33, T0412; E-03): la remesa del efectivo del punto de venta por Tesorería al cerrar el día. (nuevos)
    public const string DayCloseRemittanceUnavailableCode = "Inventory.DayClose.RemittanceUnavailable";
    public const string DayCloseRemittanceOverCashCode = "Inventory.DayClose.RemittanceOverCash";
    public const string DayCloseRemittanceRejectedCode = "Inventory.DayClose.RemittanceRejected";

    public static Error DayCloseRemittanceUnavailable() => new(DayCloseRemittanceUnavailableCode,
        "Tesorería no está disponible para registrar la remesa: cierre el día sin remesa y regístrela después desde la bóveda.");

    public static Error DayCloseRemittanceOverCash(decimal remesa, decimal efectivo) => new ErrorConDatos(DayCloseRemittanceOverCashCode,
        $"La remesa es por {remesa:N2} y lo contado en efectivo es {efectivo:N2}: remese a lo sumo el efectivo contado.", new { amount = remesa, countedCash = efectivo });

    public static Error DayCloseRemittanceRejected(string motivo) => new(DayCloseRemittanceRejectedCode,
        $"Tesorería no recibió la remesa: {motivo}");

    // 2026-12-04 (pedido del dueño, fase 2 de las cajas, Caja.CierreDelDiaUnico): el día de los puntos de una oficina que concentra en la caja principal lo
    // cierra y lo reabre Recaudo, todo junto. (nuevos)
    public const string DayCloseClosesWithReceiptsCode = "Inventory.DayClose.ClosesWithReceipts";
    public const string DayCloseReopensWithReceiptsCode = "Inventory.DayClose.ReopensWithReceipts";

    public static Error DayCloseClosesWithReceipts() => new(DayCloseClosesWithReceiptsCode,
        "El día se cierra desde Recaudo: en Recaudo → Cierre del día se cierra el día de toda la oficina, con el punto de venta.");

    public static Error DayCloseReopensWithReceipts() => new(DayCloseReopensWithReceiptsCode,
        "Este día lo cerró Recaudo con el día de la oficina: se reabre desde Recaudo → Cierre del día, todo junto.");
}

/// <summary>Una venta sin terminar en <c>Inventory.CashSession.HasOpenDrafts</c>. (nuevo)</summary>
public sealed record BorradorAbiertoDto(Guid DraftPublicId, string? Label, decimal Total);

/// <summary>Un movimiento sin terminar en <c>Inventory.CashSession.HasPendingMovements</c>. (nuevo)</summary>
public sealed record MovimientoPendienteDto(Guid DocumentPublicId, CashMovementKind Kind, decimal Amount, DocumentStatus Status);

/// <summary>Una sesión que impide cerrar el día (<c>Inventory.DayClose.SessionsOpen</c>). (nuevo)</summary>
public sealed record SesionAbiertaDto(Guid CashSessionPublicId, string CashRegisterCode, string CashierName);
