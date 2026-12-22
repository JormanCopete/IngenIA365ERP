using IngenIA365ERP.Application.Common.Models;

namespace IngenIA365ERP.Application.Common.Integration.Accounting;

// Feature 015, T0041 (R-22; FR-004; E-04; contracts/interfaces.md §3): lo que Recaudo y Tesorería preguntan a Contabilidad y lo que le ofrecen.
// Sin implementación todavía: la trae la fase 16 (US8) con la integración contable. Recaudo y Tesorería nunca conocen una cuenta: lo que cruza
// a Contabilidad cruza por hechos (RecaudoNoConoceContabilidad, TesoreriaNoConoceContabilidad).

/// <summary>Una combinación de hecho × rol × dimensiones (por código) que la validación previa evalúa. (nuevo)</summary>
public sealed record CombinacionDeHecho(string Module, string FactType, IReadOnlyDictionary<string, string> Dimensions, DateOnly AccountingDate);

/// <summary>El resultado de la validación previa: si cada combinación tiene regla, y qué hace la política si no (D25). (nuevo)</summary>
public sealed record EvaluacionContableDto(bool Postable, string Policy, IReadOnlyList<CombinacionSinReglaDto> Missing);

/// <summary>
/// Una combinación sin regla: hecho, rol y lo que falta, para que la pantalla diga quién debe parametrizarla. <c>Combination</c> son las dimensiones por código de la
/// pregunta («MeansCode=EF · CashBoxCode=C1»), nula si no traía ninguna. (nuevo)
/// </summary>
public sealed record CombinacionSinReglaDto(string FactType, string Role, string Detail, string? Combination = null);

/// <summary>El saldo contable que piden los cuadres (caja por oficina, partidas, saldos a favor). (nuevo)</summary>
public sealed record SolicitudDeSaldo(string Concept, DateOnly Date, Guid? OfficePublicId, Guid? OwnBankAccountPublicId);

public sealed record SaldoContableDto(string Concept, Guid? OfficePublicId, Guid? OwnBankAccountPublicId, decimal Balance);

/// <summary>Una cuenta por cobrar comercial de la persona (R1). (nuevo)</summary>
public sealed record CuentaPorCobrarComercialDto(Guid DocumentPublicId, string Number, DateOnly Date, decimal Pending);

/// <summary>Una cuenta bancaria del plan, para vincular una cuenta propia de Tesorería (E-04). (nuevo)</summary>
public sealed record CuentaContableBancariaDto(Guid ChartAccountPublicId, string Code, string Name, Guid? BankPublicId, string? BankAccountNumber);

/// <summary>El vínculo vigente de una cuenta propia con su auxiliar (<c>ACC_OwnBankAccountLinks</c>). (nuevo)</summary>
public sealed record VinculoDto(Guid OwnBankAccountPublicId, Guid ChartAccountPublicId, string Code, DateOnly ValidFrom);

/// <summary>Un movimiento contable de la cuenta bancaria, para la conciliación mínima (FR-209). (nuevo)</summary>
public sealed record MovimientoContableDeCuentaDto(
    Guid JournalEntryPublicId, string VoucherNumber, DateOnly Date, decimal Debit, decimal Credit, string? Description, string SourceModule);

/// <summary>Qué cuentas por pagar pide Tesorería (T2). (nuevo)</summary>
public sealed record FiltroDeCuentasPorPagar(Guid? PersonPublicId, DateOnly? DueUntil);

public sealed record CuentaPorPagarDto(Guid DocumentPublicId, Guid PersonPublicId, string Number, DateOnly DueDate, decimal Pending);

/// <summary>Un pendiente operativo que el cierre del mes contable consulta (FR-228; T1: conciliaciones abiertas, sesiones sin cerrar). (nuevo)</summary>
public sealed record PendienteDeCierreDto(string Module, string Code, string Message, bool Blocks);

/// <summary>
/// La completitud de la matriz de un módulo para su activación (feature 015, US9, T0303; FR-150; nuevo, DT §2.7): con Contabilidad iniciada, el porcentaje de las
/// combinaciones de la plantilla que tienen regla y cuántas faltan; con el modo de paso en «no pasa» (<see cref="NotPosted"/>) o sin Contabilidad iniciada, no se exige.
/// </summary>
public sealed record CompletitudContableDeModuloDto(bool AccountingInitialized, bool NotPosted, decimal Percent, int Missing)
{
    /// <summary>¿Cumple el requisito de FR-150?</summary>
    public bool Cumple => !AccountingInitialized || NotPosted || Percent >= 100m;
}

/// <summary>Lo que Recaudo pregunta a Contabilidad (interfaces.md §3). (nuevo)</summary>
public interface IContabilidadParaRecaudo
{
    /// <summary>La validación previa.</summary>
    Task<EvaluacionContableDto> EvaluarAsync(IReadOnlyList<CombinacionDeHecho> combinaciones, CancellationToken ct);

    /// <summary>La fecha contable propuesta.</summary>
    Task<EstadoDelPeriodoDto> EstadoDelPeriodoAsync(DateOnly fecha, CancellationToken ct);

    /// <summary>Caja por oficina, partidas y saldos a favor para los cuadres.</summary>
    Task<IReadOnlyList<SaldoContableDto>> SaldoContableAsync(SolicitudDeSaldo solicitud, CancellationToken ct);

    /// <summary>R1.</summary>
    Task<IReadOnlyList<CuentaPorCobrarComercialDto>> CuentasPorCobrarComercialesAsync(Guid personPublicId, CancellationToken ct);

    /// <summary>La completitud de la matriz de Recaudo a la fecha, para la activación (fase 19, T0303).</summary>
    Task<CompletitudContableDeModuloDto> CompletitudDeLaMatrizAsync(DateOnly fecha, CancellationToken ct);

    /// <summary>
    /// 2026-11-16 (pedido del dueño): la cuenta a la que va cada concepto vario según la matriz de Recaudo a la fecha —el rol <c>ConceptoVario</c> del recibo con el
    /// código del concepto, la regla más específica—, sólo para que la configuración la muestre: Recaudo no la usa ni la guarda. Un concepto sin regla (o con dos
    /// igual de específicas) no viene. Sin Contabilidad (un doble), ninguno. (nuevo)
    /// </summary>
    Task<IReadOnlyDictionary<string, CuentaDeConceptoVarioDto>> CuentasDeConceptosVariosAsync(IReadOnlyCollection<string> codigos, DateOnly fecha, CancellationToken ct) =>
        Task.FromResult<IReadOnlyDictionary<string, CuentaDeConceptoVarioDto>>(new Dictionary<string, CuentaDeConceptoVarioDto>());

    /// <summary>
    /// 2026-12-01 (pedido del dueño): ¿la cuenta sirve para un concepto vario de Recaudo (de movimiento, activa y habilitada para Recaudo)? Devuelve lo que exige
    /// (tercero, documento cruce, centro de costo) para que la configuración del concepto lo respete. Sin Contabilidad (un doble), el rechazo. (nuevo)
    /// </summary>
    Task<Result<CuentaDeConceptoVarioDto>> CuentaParaConceptoAsync(string codigoDelConcepto, Guid cuentaPublicId, CancellationToken ct) =>
        Task.FromResult(Result.Failure<CuentaDeConceptoVarioDto>(SinContabilidadParaConceptos.Error));

    /// <summary>
    /// 2026-12-01 (pedido del dueño): que el concepto vario <paramref name="codigoDelConcepto"/> vaya a la cuenta <paramref name="cuentaPublicId"/> desde
    /// <paramref name="desde"/>: la regla propia del concepto (rol <c>ConceptoVario</c>, cualquier hecho, sólo el código del concepto) en la matriz de Recaudo, con las
    /// mismas reglas que la pantalla de la matriz (nada retroactivo sobre lo contabilizado). Si ya va ahí, no hace nada. Guarda por su cuenta. (nuevo)
    /// </summary>
    Task<Result> FijarCuentaDeConceptoVarioAsync(string codigoDelConcepto, Guid cuentaPublicId, DateOnly desde, CancellationToken ct) =>
        Task.FromResult(Result.Failure(SinContabilidadParaConceptos.Error));

    /// <summary>
    /// Feature 032 (2026-12-03, pedido del dueño): la cuenta a la que va el descuento de las opciones del concepto vario (rol <c>DescuentoDeConceptoVario</c> del
    /// recibo con el código del concepto) a la fecha; nula sin regla. Sólo para mostrarla. (nuevo)
    /// </summary>
    Task<CuentaDeConceptoVarioDto?> CuentaDelDescuentoDeConceptoAsync(string codigoDelConcepto, DateOnly fecha, CancellationToken ct) =>
        Task.FromResult<CuentaDeConceptoVarioDto?>(null);

    /// <summary>
    /// Feature 032: que el descuento del concepto vario vaya a <paramref name="cuentaPublicId"/> desde <paramref name="desde"/> (la regla propia del rol
    /// <c>DescuentoDeConceptoVario</c> con el código del concepto), con las mismas reglas que la cuenta del concepto. Guarda por su cuenta. (nuevo)
    /// </summary>
    Task<Result> FijarCuentaDelDescuentoDeConceptoAsync(string codigoDelConcepto, Guid cuentaPublicId, DateOnly desde, CancellationToken ct) =>
        Task.FromResult(Result.Failure(SinContabilidadParaConceptos.Error));

    /// <summary>
    /// 2026-12-10 (pedido del dueño, egresos de caja simples): la cuenta del IVA descontable del egreso vario (rol <c>IvaDeEgresoVario</c> con el código del
    /// concepto) a la fecha; nula sin regla. Sólo para mostrarla. (nuevo)
    /// </summary>
    Task<CuentaDeConceptoVarioDto?> CuentaDelIvaDeEgresoVarioAsync(string codigoDelConcepto, DateOnly fecha, CancellationToken ct) =>
        Task.FromResult<CuentaDeConceptoVarioDto?>(null);

    /// <summary>2026-12-10: que el IVA del egreso vario vaya a <paramref name="cuentaPublicId"/> desde <paramref name="desde"/>, como la cuenta del concepto. (nuevo)</summary>
    Task<Result> FijarCuentaDelIvaDeEgresoVarioAsync(string codigoDelConcepto, Guid cuentaPublicId, DateOnly desde, CancellationToken ct) =>
        Task.FromResult(Result.Failure(SinContabilidadParaConceptos.Error));

    /// <summary>
    /// 2026-12-10 (pedido del dueño): cuánto se legalizó de cada egreso de caja: lo contabilizado por fuera de Recaudo (un comprobante) en la cuenta del concepto
    /// (rol <c>ConceptoVario</c> del egreso) con el mismo tercero y el mismo documento cruce, crédito menos débito. Trae la cuenta y el tipo de cruce con que quedó el
    /// egreso para proponer el comprobante. Sin Contabilidad, nada legalizado y sin cuenta. (nuevo)
    /// </summary>
    Task<IReadOnlyList<LegalizacionDeEgresoDto>> LegalizacionDeEgresosAsync(IReadOnlyList<EgresoPorLegalizarConsulta> egresos, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<LegalizacionDeEgresoDto>>(egresos.Select(e => new LegalizacionDeEgresoDto(e.Key, null, null, null, null, 0m)).ToList());
}

/// <summary>2026-12-10: un egreso de caja por legalizar: su clave (la de quien pregunta), el concepto, el beneficiario, el documento cruce y su fecha. (nuevo)</summary>
public sealed record EgresoPorLegalizarConsulta(Guid Key, string ConceptCode, Guid PersonPublicId, string CrossDocument, DateOnly Date);

/// <summary>2026-12-10: lo legalizado de un egreso de caja, con la cuenta en tránsito y el tipo de cruce con que quedó contabilizado. (nuevo)</summary>
public sealed record LegalizacionDeEgresoDto(Guid Key, string? AccountCode, string? AccountName, Guid? AccountPublicId, string? CrossDocumentTypeCode,
    decimal Settled);

/// <summary>2026-12-01: el rechazo cuando Contabilidad no responde a la cuenta de un concepto. (nuevo)</summary>
public static class SinContabilidadParaConceptos
{
    public static readonly Error Error = new("Receipts.MiscConcept.AccountingUnavailable",
        "Contabilidad no responde: la cuenta del concepto se configura en la matriz de Recaudo.");
}

/// <summary>
/// 2026-11-16: la cuenta de la matriz de Recaudo para un concepto vario, informativa (código y nombre del auxiliar).
/// 2026-12-01: con su <c>PublicId</c>, si la regla es la propia del concepto (<c>Specific</c>) o una general que lo captura, y lo que la cuenta exige.
/// (nuevo)
/// </summary>
public sealed record CuentaDeConceptoVarioDto(
    string ConceptCode,
    string AccountCode,
    string AccountName,
    Guid AccountPublicId = default,
    bool Specific = true,
    bool RequiresThirdParty = false,
    bool RequiresCrossDocument = false,
    bool RequiresCostCenter = false,
    bool RuleHasCostCenter = false);

/// <summary>Lo que Tesorería pregunta a Contabilidad (interfaces.md §3). (nuevo)</summary>
public interface IContabilidadParaTesoreria
{
    Task<EvaluacionContableDto> EvaluarAsync(IReadOnlyList<CombinacionDeHecho> combinaciones, CancellationToken ct);

    /// <summary>La fecha contable propuesta de un hecho de Tesorería (US10, T0145; nuevo, DT §2.7): el mismo estado del período que lee Recaudo.</summary>
    Task<EstadoDelPeriodoDto> EstadoDelPeriodoAsync(DateOnly fecha, CancellationToken ct);

    Task<IReadOnlyList<CuentaContableBancariaDto>> CuentasBancariasDelPlanAsync(Guid? bankPublicId, CancellationToken ct);

    /// <summary>
    /// Escribe <c>ACC_OwnBankAccountLinks</c> en la unidad de trabajo de quien llama, sin guardar (US10, T0137). Responde un <see cref="Result"/> (interfaces.md §3
    /// decía <c>Task</c>; DT §2.7): la cuenta contable que no es bancaria o ya representa a otra cuenta propia es un rechazo, no una excepción.
    /// </summary>
    Task<Result> VincularCuentaBancariaAsync(Guid ownBankAccountPublicId, Guid chartAccountPublicId, DateOnly desde, CancellationToken ct);

    Task<VinculoDto?> VinculoAsync(Guid ownBankAccountPublicId, CancellationToken ct);

    Task<decimal> SaldoEnLibrosAsync(Guid ownBankAccountPublicId, DateOnly fecha, CancellationToken ct);

    /// <summary>
    /// Segunda ronda del 2026-10-27 (D-i; FR-103): de los documentos de Tesorería dados, los que tienen su hecho del tipo dado contabilizado hasta la fecha (lo que el
    /// saldo en libros ya refleja): el disponible proyectado no resta dos veces un cheque. (nuevo)
    /// </summary>
    Task<IReadOnlySet<Guid>> ContabilizadosAsync(string tipoDeHecho, IReadOnlyCollection<Guid> origenes, DateOnly fecha, CancellationToken ct);

    /// <summary>La conciliación mínima (FR-209).</summary>
    Task<IReadOnlyList<MovimientoContableDeCuentaDto>> MovimientosDeCuentaBancariaAsync(Guid ownBankAccountPublicId, DateOnly desde, DateOnly hasta, CancellationToken ct);

    Task<IReadOnlyList<SaldoContableDto>> SaldoContableAsync(SolicitudDeSaldo solicitud, CancellationToken ct);

    /// <summary>T2.</summary>
    Task<IReadOnlyList<CuentaPorPagarDto>> CuentasPorPagarAsync(FiltroDeCuentasPorPagar filtro, CancellationToken ct);

    /// <summary>
    /// Feature 039: lo que los libros deben a un tercero por un documento cruce en las cuentas por pagar (contables y de proveedores), sin contar los comprobantes
    /// que nacieron de <paramref name="sinOrigenes"/> (documentos de Comercial o de Tesorería por su <c>PublicId</c>). Puede ser negativo. (nuevo)
    /// </summary>
    Task<decimal> PendienteDelCruceAsync(Guid personPublicId, string cruce, IReadOnlyCollection<Guid> sinOrigenes, CancellationToken ct);

    /// <summary>La completitud de la matriz de Tesorería a la fecha, para la activación (fase 19, T0303).</summary>
    Task<CompletitudContableDeModuloDto> CompletitudDeLaMatrizAsync(DateOnly fecha, CancellationToken ct);
}

// IDimensionesDeRecaudo e IDimensionesDeTesoreria: en IDimensionesDeRecaudoYTesoreria.cs (fase 16, T0260).

/// <summary>
/// Lo que Recaudo y Tesorería ofrecen al cierre del mes contable (interfaces.md §3): el cuadre provisional pendiente del mes de la activación
/// bloquea (FR-228); en T1, conciliaciones abiertas y sesiones sin cerrar avisan (bloquean con <c>Contabilidad.CierreExigeConciliaciones</c>). (nuevo)
/// </summary>
public interface IEstadoOperativoParaElCierre
{
    Task<IReadOnlyList<PendienteDeCierreDto>> PendientesAsync(int anio, int mes, CancellationToken ct);
}
