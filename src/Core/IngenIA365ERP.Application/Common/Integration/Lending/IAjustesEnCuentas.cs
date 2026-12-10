using IngenIA365ERP.Application.Common.Models;

namespace IngenIA365ERP.Application.Common.Integration.Lending;

/// <summary>
/// Lo que una nota de ajuste de cartera le pide a Captaciones para <b>bajar sin dinero</b> una cuenta de aportes o de ahorro (feature 035, 2026-12-10, pedido
/// del dueño). Las notas no escriben tablas <c>LND_</c> ni entran por el contrato de cuentas —que exige un recaudador registrado y no retira aportes—: sólo
/// este puerto. Corre en la transacción de quien llama y toma él mismo el cerrojo de Cartera (después de los de Recaudo que ya tomó la nota).
/// <list type="bullet">
/// <item>la baja es un retiro de la cuenta con el recaudador <see cref="ClaseDeRecaudador.Adjustment"/>, el medio <see cref="ClaseDeMedioDeRecaudo.Adjustment"/> y
/// el número de la nota como referencia: el extracto la muestra como «Nota de ajuste …» y Contabilidad la lleva contra el puente de ajustes;</item>
/// <item>en <b>ahorros</b> respeta lo que respeta un retiro —estado, bloqueos, embargos, canje y el mínimo de la línea—, sin GMF, topes, firmas ni cargos;</item>
/// <item>en <b>aportes</b>, por clase de aporte, sin dejar al asociado bajo el mínimo no reducible (con lo que tiene en sus otras cuentas), sin tocar lo
/// pignorado o embargado, ni bajar del capital mínimo de la entidad y, si el asociado tiene créditos vivos, sin dejar sus aportes en cero.</item>
/// </list>
/// Una clave ya aplicada devuelve la misma operación. Sin transacción en curso responde <c>Lending.Contract.TransactionRequired</c>. (nuevo)
/// </summary>
public interface IAjustesEnCuentas
{
    /// <summary>El código con que la baja queda como «recaudador» de la operación (junto con la clave, su idempotencia).</summary>
    const string Recaudador = "AJU";

    /// <summary>La cuenta es de una clase que <c>Ajustes.BajarCuentas</c> no deja bajar.</summary>
    const string CodigoNoPermitida = "Lending.Adjustment.WithdrawNotAllowed";

    /// <summary>La clave de la baja de una línea: una por nota y línea.</summary>
    static string Clave(Guid nota, int linea) => $"AJU:{nota:N}:L{linea}";

    Task<Result<BajaDeCuentaAplicada>> BajarAsync(SolicitudDeBajaDeCuenta solicitud, CancellationToken ct);

    /// <summary>Reversa la baja de la clave <paramref name="clave"/> (la anulación de la nota). Una clave sin baja, o ya reversada, no hace nada.</summary>
    Task<Result> ReversarAsync(string clave, string motivo, CancellationToken ct);
}

/// <summary>
/// La baja que pide una línea de la nota: su clave (<see cref="IAjustesEnCuentas.Clave"/>), la cuenta, el valor, la fecha valor de la nota, su número (la referencia del medio),
/// la oficina de la nota y el motivo que queda en la operación. (nuevo)
/// </summary>
public sealed record SolicitudDeBajaDeCuenta(string Clave, Guid AccountPublicId, decimal Amount, DateOnly ValueDate, string NoteNumber, Guid OfficePublicId,
    string Reason);

/// <summary>Lo que dejó la baja: la operación de la cuenta, su número y si ya estaba aplicada con la misma clave. (nuevo)</summary>
public sealed record BajaDeCuentaAplicada(Guid OperationPublicId, string OperationNumber, bool AlreadyApplied);
