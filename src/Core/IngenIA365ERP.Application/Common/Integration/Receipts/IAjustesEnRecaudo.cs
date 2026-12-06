using IngenIA365ERP.Application.Common.Integration.Lending;
using IngenIA365ERP.Application.Common.Models;
using IngenIA365ERP.Domain.Enums.Receipts;

namespace IngenIA365ERP.Application.Common.Integration.Receipts;

// 2026-12-04 (feature 035, pedido del dueño): el puerto que Recaudo ofrece a las notas de ajuste de cartera. La nota vive fuera de los módulos (como el egreso
// directo) y nunca toca tablas RCD_: abona créditos, cuentas, facturas y conceptos con un recibo sin caja del canal Adjustment (medio de la clase Adjustment,
// contra el puente «ajustes de cartera por aplicar»), crea y usa saldos a favor y anticipos sin dinero, y anula todo eso, siempre por aquí y en la transacción de
// la nota. Como los demás puertos de escritura de Recaudo, trae TomarCerrojosAsync: la nota lo llama antes que los cerrojos de Contabilidad. (nuevo)

/// <summary>Una parte del recibo de la nota: un crédito, una cuenta, una factura (su número en <see cref="CrossDocument"/>) o un concepto vario. (nuevo)</summary>
public sealed record ParteDeAjuste(
    ApplicationTarget Target,
    Guid? ProductPublicId,
    decimal Amount,
    Guid? MiscConceptPublicId = null,
    string? CrossDocument = null,
    ModalidadDePago? LoanModality = null,
    ModalidadDeConsignacion? AccountModality = null);

/// <summary>
/// El recibo sin caja de una persona en una nota: la clave (una por nota y persona), la persona (paga y es titular), la oficina, la fecha valor, las partes y el
/// número de la nota (la referencia del medio y el documento cruce del puente). (nuevo)
/// </summary>
public sealed record SolicitudDeReciboDeAjuste(
    string Key,
    Guid PersonPublicId,
    Guid BranchPublicId,
    DateOnly ValueDate,
    IReadOnlyList<ParteDeAjuste> Parts,
    Guid NotePublicId,
    string NoteNumber);

/// <summary>El recibo que emitió la nota. (nuevo)</summary>
public sealed record ReciboDeAjuste(Guid ReceiptPublicId, string Number);

/// <summary>
/// Crear (<paramref name="Crear"/>) o usar un saldo a favor (sin concepto) o un anticipo (con concepto) de la persona por la nota, sin dinero, contra el puente de
/// ajustes. (nuevo)
/// </summary>
public sealed record SolicitudDeSaldoDeAjuste(
    Guid PersonPublicId,
    Guid? MiscConceptPublicId,
    bool Crear,
    decimal Amount,
    DateOnly ValueDate,
    Guid BranchPublicId,
    Guid NotePublicId,
    string NoteNumber);

/// <summary>Lo que hizo con el saldo: el saldo creado, o el primero que usó (puede usar varios, de lo más antiguo a lo más nuevo). (nuevo)</summary>
public sealed record SaldoDeAjuste(Guid CreditBalancePublicId, Guid? MovementPublicId);

/// <summary>Un anticipo disponible de la persona en un concepto. (nuevo)</summary>
public sealed record AnticipoEnRecaudo(Guid MiscConceptPublicId, string ConceptCode, string ConceptName, decimal Balance);

/// <summary>Un concepto vario como lo ve la nota: si es de ingreso, si es de anticipo, si está activo. (nuevo)</summary>
public sealed record ConceptoEnRecaudo(Guid PublicId, int Id, string Code, string Name, bool IsAdvance, bool IsActive, bool IsIncome);

/// <summary>Lo que la persona tiene en Recaudo: saldo a favor disponible, anticipos y facturas a crédito pendientes. (nuevo)</summary>
public sealed record SaldosEnRecaudo(decimal CreditBalance, IReadOnlyList<AnticipoEnRecaudo> Advances, IReadOnlyList<FacturaPendienteEnRecaudo> Invoices);

/// <summary>
/// Ofrece Recaudo → usa la nota de ajuste de cartera (feature 035). (nuevo)
/// </summary>
public interface IAjustesEnRecaudo
{
    /// <summary>Por qué Recaudo no puede aplicar notas de ajuste (nulo si puede): falta el tipo de documento de la clase o el medio del sistema.</summary>
    Task<string?> SinConfigurarAsync(CancellationToken ct);

    /// <summary>Lo que <paramref name="persona"/> tiene en Recaudo. Sólo lee.</summary>
    Task<SaldosEnRecaudo> SaldosAsync(Guid persona, CancellationToken ct);

    /// <summary>Los conceptos varios por su <c>PublicId</c>. Sólo lee.</summary>
    Task<IReadOnlyDictionary<Guid, ConceptoEnRecaudo>> ConceptosAsync(IReadOnlyCollection<Guid> conceptos, CancellationToken ct);

    /// <summary>Los conceptos varios por su código. Sólo lee.</summary>
    Task<IReadOnlyDictionary<string, ConceptoEnRecaudo>> ConceptosPorCodigoAsync(IReadOnlyCollection<string> codigos, CancellationToken ct);

    /// <summary>
    /// Las dimensiones con que los hechos de la nota (el recibo sin caja y el saldo a favor ajustado) llevan el puente de ajustes en la oficina
    /// <paramref name="oficina"/>: el comprobante de la nota resuelve su puente con las mismas, así la cuenta es la misma. Sólo lee.
    /// </summary>
    Task<IReadOnlyDictionary<string, string>> DimensionesDelPuenteAsync(Guid oficina, CancellationToken ct);

    /// <summary>
    /// Antes de los cerrojos de Contabilidad: la configuración de Recaudo y los pagadores <paramref name="personas"/>; con <paramref name="recibos"/>, también esos
    /// recibos (los que se van a anular). Exige la transacción del que llama.
    /// </summary>
    Task TomarCerrojosAsync(IReadOnlyList<Guid> personas, IReadOnlyList<Guid> recibos, CancellationToken ct);

    /// <summary>
    /// Emite el recibo sin caja de la persona con sus partes, en la transacción del que llama y con sus cerrojos ya tomados, y su <c>ReciboEmitido</c>. Una parte
    /// que el contrato rechaza o que no se aplica entera es una falla: la nota no se aplica.
    /// </summary>
    Task<Result<ReciboDeAjuste>> AplicarReciboAsync(SolicitudDeReciboDeAjuste solicitud, CancellationToken ct);

    /// <summary>Crea o usa un saldo a favor o anticipo de la persona y emite <c>SaldoAFavorAjustado</c>. Sin saldo suficiente, falla.</summary>
    Task<Result<SaldoDeAjuste>> MoverSaldoAsync(SolicitudDeSaldoDeAjuste solicitud, CancellationToken ct);

    /// <summary>Anula el recibo <paramref name="recibo"/> de una nota con el espejo exacto de su asiento —no entró dinero— y su <c>ReciboAnulado</c>.</summary>
    Task<Result> AnularReciboAsync(Guid recibo, string motivo, CancellationToken ct);

    /// <summary>
    /// Revierte lo que la nota <paramref name="nota"/> hizo con saldos a favor y anticipos: lo que usó vuelve y lo que creó se cierra (si ya se usó, falla), con
    /// el espejo de cada <c>SaldoAFavorAjustado</c>.
    /// </summary>
    Task<Result> RevertirSaldosAsync(Guid nota, string numeroDeNota, DateOnly fecha, string motivo, CancellationToken ct);
}
