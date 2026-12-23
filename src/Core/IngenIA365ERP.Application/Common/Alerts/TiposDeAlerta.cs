using IngenIA365ERP.Domain.Enums.Alerts;

namespace IngenIA365ERP.Application.Common.Alerts;

/// <summary>
/// La definición fija de un tipo de alerta del catálogo cerrado (feature 012, T39; decisiones-transversales §2.13;
/// data-model §22): su módulo, qué la dispara y el defecto con que la siembra <c>AlertTypesSeeder</c>. La cooperativa
/// cambia destinatarios, canales y umbrales por <c>SaveAlertTypeCommand</c>; no inventa tipos. (nuevo)
/// </summary>
/// <param name="UsaDestinatarios">
/// Falso para <c>Aprobaciones.Pendiente</c>: la reciben los titulares del permiso del nivel pendiente, no una lista fija.
/// </param>
/// <param name="Umbrales">Las claves de umbral que admite (vacío: no tiene umbrales propios).</param>
/// <param name="DisponibleDesde">La entrega desde la que la levanta algún proceso (I1…I6, IC; K1…K6b en Cartera).</param>
/// <param name="UmbralesPorDefecto">Feature 013: los valores con que la semilla llena <c>ThresholdsJson</c> (nulo: sin umbrales).</param>
public sealed record DefinicionDeTipoDeAlerta(
    string TypeCode,
    string Module,
    string Description,
    IReadOnlyList<string> Destinatarios,
    AlertChannels Canales,
    AlertSeverity Severidad,
    string DisponibleDesde,
    bool UsaDestinatarios = true,
    IReadOnlyList<string>? Umbrales = null,
    IReadOnlyDictionary<string, decimal>? UmbralesPorDefecto = null)
{
    public IReadOnlyList<string> UmbralesAdmitidos => Umbrales ?? [];
}

/// <summary>El catálogo cerrado de tipos de alerta (decisiones-transversales §2.13). (nuevo)</summary>
public static class TiposDeAlerta
{
    public const string Reorden = "Inventario.Reorden";
    public const string Quiebre = "Inventario.Quiebre";
    public const string IncidenteDeIntegridad = "Inventario.IncidenteDeIntegridad";
    public const string EventosRadianFaltantes = "Compras.EventosRadianFaltantes";

    // ---- Feature 039 (frente D): las facturas de servicios de Contabilidad ----
    public const string SoporteSemanalSinConfirmar = "Contabilidad.SoporteSemanalSinConfirmar";
    public const string RadianDeServiciosFaltantes = "Contabilidad.EventosRadianFaltantes";

    /// <summary>
    /// 2026-11-14 (compra directa desde el XML): el proveedor facturó un producto en una unidad que el producto no tiene; quien compró
    /// eligió la unidad a mano y dejó una nota aclaratoria. La reciben quienes administran el catálogo, para revisar y ajustar el producto.
    /// </summary>
    public const string ProductoPorRevisar = "Compras.ProductoPorRevisar";
    public const string AprobacionPendiente = "Aprobaciones.Pendiente";
    public const string MensajeSinEntregar = "Integracion.MensajeSinEntregar";
    public const string MensajeRechazado = "Integracion.MensajeRechazado";
    public const string LoteNoCorrio = "Integracion.LoteNoCorrio";
    public const string VentaBajoCosto = "Inventario.VentaBajoCosto";
    public const string SinPoliticaDeDatos = "Personas.SinPoliticaDeDatos";
    public const string ValidacionFallida = "Integracion.ValidacionFallida";
    public const string DocumentoSinValidar = "Dian.DocumentoSinValidar";
    public const string DocumentoRechazado = "Dian.DocumentoRechazado";
    public const string PlazoDeContingencia = "Dian.PlazoDeContingencia";
    public const string ContingenciaAbierta = "Dian.ContingenciaAbierta";
    public const string CanalSinRespuesta = "Dian.CanalSinRespuesta";
    public const string ResolucionPorAgotar = "Dian.ResolucionPorAgotar";
    public const string ResolucionPorVencer = "Dian.ResolucionPorVencer";
    // ---- Feature 023 (data-model §5): trabajos que agotaron el tope y esperan a una persona en /admin/mensajes-muertos ----

    public const string DocumentoSinEnviar = "Dian.DocumentoSinEnviar";
    public const string SeguimientoDetenido = "Dian.SeguimientoDetenido";
    public const string EntregaDetenida = "Integracion.EntregaDetenida";

    public const string ProximoAVencer = "Inventario.ProximoAVencer";
    public const string RemisionSinFacturar = "Inventario.RemisionSinFacturar";

    // ---- Feature 013 (T0091; data-model parte 3 §11; decisiones-transversales §2.18; C99, C123) ----

    public const string ProcesoDiarioNoCorrio = "Cartera.ProcesoDiarioNoCorrio";
    public const string CreditoSinCausar = "Cartera.CreditoSinCausar";
    public const string ReservaVencida = "Cartera.ReservaVencida";
    public const string GiroSinResultado = "Cartera.GiroSinResultado";
    public const string CierreProgramadoFallido = "Cartera.CierreProgramadoFallido";
    public const string ValorNacionalFaltante = "Cartera.ValorNacionalFaltante";
    public const string ReplicaDeValoresNacionalesAtrasada = "Cartera.ReplicaDeValoresNacionalesAtrasada";
    public const string IndiceDesactualizado = "Cartera.IndiceDesactualizado";
    public const string NormativaPendienteDeValidar = "Cartera.NormativaPendienteDeValidar";
    public const string LimiteLegalMasEstricto = "Cartera.LimiteLegalMasEstricto";
    public const string ObligacionSobrevenida = "Cartera.ObligacionSobrevenida";
    public const string ModeloObligatorioNoDisponible = "Cartera.ModeloObligatorioNoDisponible";
    public const string HistorialDeMoraIncompleto = "Cartera.HistorialDeMoraIncompleto";
    public const string CierreMensualPendiente = "Cartera.CierreMensualPendiente";
    public const string CanalExternoNoDisponible = "Cartera.CanalExternoNoDisponible";
    public const string MensajeAlDeudorFallido = "Cartera.MensajeAlDeudorFallido";
    public const string CoincidenciaEnListas = "Cartera.CoincidenciaEnListas";
    public const string PagarePendienteDeFirma = "Cartera.PagarePendienteDeFirma";
    public const string HechoNoContabilizable = "Cartera.HechoNoContabilizable";
    public const string VentaNoIncorporada = "Cartera.VentaNoIncorporada";
    public const string DescuadreContable = "Cartera.DescuadreContable";
    public const string GarantiaPorVencer = "Cartera.GarantiaPorVencer";
    public const string UsuraTopada = "Cartera.UsuraTopada";
    public const string LineaCerradaPorUsura = "Cartera.LineaCerradaPorUsura";
    public const string CuotaNoDescontadaPorNomina = "Cartera.CuotaNoDescontadaPorNomina";
    public const string CupoPorRevalidar = "Cartera.CupoPorRevalidar";
    public const string PlazoRegulatorioPorVencer = "Cartera.PlazoRegulatorioPorVencer";
    public const string PatrimonioTecnicoNoDisponible = "Cartera.PatrimonioTecnicoNoDisponible";
    public const string TareaDiariaNoCorrio = "Cartera.TareaDiariaNoCorrio";

    /// <summary>
    /// US4 (bloque 8C): la verificación del libro (<c>POST /api/lending/integrity/verify</c> o la muestra del paso 8 del ciclo) encontró que el
    /// libro de un crédito no cuadra con su reconstrucción. Hasta el 2026-10-11 se levantaba como <see cref="CreditoSinCausar"/> con la clave
    /// <c>…:libro</c>: no es un crédito sin causar sino un libro descuadrado, y lo revisan cartera y la contadora.
    /// </summary>
    public const string LibroDescuadrado = "Cartera.LibroDescuadrado";
    public const string NoAplicadoDePagaduria = "Cartera.NoAplicadoDePagaduria";
    public const string GiroDePagaduriaAtrasado = "Cartera.GiroDePagaduriaAtrasado";
    public const string ArchivoDeDescuentosPendiente = "Cartera.ArchivoDeDescuentosPendiente";
    public const string AvisoPrevioSinConstancia = "Cartera.AvisoPrevioSinConstancia";

    /// <summary>
    /// K4 (US12, T0943, T0954; data-model §26.8): una promesa de pago venció sin el pago; el ciclo diario (paso 7) la levanta para el gestor del
    /// crédito, con el alcance de su oficina y su línea, y la promesa vuelve a la agenda. (nuevo)
    /// </summary>
    public const string PromesaIncumplida = "Cartera.PromesaIncumplida";

    /// <summary>
    /// Feature 014, US10 (T099; FR-080): la devolución de un retiro de asociado perforaría el mínimo irreducible de la entidad
    /// (<c>Aportes.MinimoIrreducibleEntidad</c>): queda pendiente y se avisa al gerente. (nuevo)
    /// </summary>
    public const string DevolucionRetenidaPorMinimo = "Cartera.DevolucionRetenidaPorMinimo";

    /// <summary>
    /// Feature 014, US4 (T111; contrato-de-cuentas §3.11; FR-056): el recaudador reversó una consignación ya usada (cheque devuelto) y la cuenta quedó con
    /// sobregiro técnico: se bloquea para retiros y se avisa a quien reversa operaciones de cuentas. (nuevo)
    /// </summary>
    public const string SobregiroTecnico = "Cartera.SobregiroTecnico";

    /// <summary>
    /// Feature 014 (decisión del dueño del 2026-10-18, D44): se reversó un pago del cruce al retiro con el retiro ya pagado y sus cuentas canceladas: la
    /// cuenta se reabrió con el saldo a favor del exasociado. Además del aviso por permiso, va por correo a la gerencia, la revisoría fiscal y los
    /// destinatarios de <c>Captaciones.DestinatariosReversoTardio</c>. (nuevo)
    /// </summary>
    public const string ReversoTardioDeCruce = "Cartera.ReversoTardioDeCruce";

    /// <summary>
    /// Feature 014 (decisión del dueño del 2026-10-21, E248): un ahorro contractual venció y no se movió plata porque el asociado no dejó instrucción válida
    /// (o la línea ya no admite la que dejó): queda vencido, a disposición del titular, que decide cómo retirarlo. (nuevo)
    /// </summary>
    public const string ContractualADisposicion = "Cartera.ContractualADisposicion";

    /// <summary>
    /// Feature 014, US5 (T131; US5-5): el paso de captaciones tuvo que poner al día la causación de cuentas atrasadas más de un día (el proceso falló o no
    /// corrió): se causaron en orden desde el último día causado y se avisa al jefe de captaciones. (nuevo)
    /// </summary>
    public const string CausacionDeCaptacionesAtrasada = "Cartera.CausacionDeCaptacionesAtrasada";

    /// <summary>
    /// Feature 014, US15 (T216; US15-1; FR-109): el constituido del fondo de liquidez es menor que el requerido a la fecha de la foto: se avisa al tesorero y
    /// a la gerencia con la diferencia. (nuevo en contracts)
    /// </summary>
    public const string FondoDeLiquidezInsuficiente = "Cartera.FondoDeLiquidezInsuficiente";

    /// <summary>
    /// Feature 014, US15 (T216): el constituido cubre el requerido pero no el colchón de <c>FondoDeLiquidez.MargenDeAlerta</c>: aviso previo. (nuevo)
    /// </summary>
    public const string FondoDeLiquidezEnElMargen = "Cartera.FondoDeLiquidezEnElMargen";

    /// <summary>
    /// Feature 014, US15 (T216; research §24): el IRL acumulado de alguna banda quedó por debajo de <c>RiesgoDeLiquidez.UmbralIrl</c> (exposición
    /// significativa: la Circular pide un plan de ajuste). (nuevo)
    /// </summary>
    public const string RiesgoDeLiquidezBajo = "Cartera.RiesgoDeLiquidezBajo";

    /// <summary>Quién recibe las alertas de liquidez (US15-1): el tesorero que administra el fondo y la gerencia.</summary>
    public static IReadOnlyList<string> DestinatariosDeLiquidez { get; } = ["Lending.LiquidityFund.Manage", "Lending.Decisions.Management"];
    public const string PeriodoInexistente = "Contabilidad.PeriodoInexistente";
    public const string GrupoNiifDistinto = "Contabilidad.GrupoNiifDistinto";
    public const string ValorNacionalDistinto = "Nomina.ValorNacionalDistinto";
    public const string PlazoDelTitularPorVencer = "Cumplimiento.PlazoDelTitularPorVencer";

    // ---- Feature 015 (T0026; data-model §22; FR-015, FR-169): Recaudo, Tesorería y las dos de plataforma ----

    public const string RecaudoSesionOlvidada = "Recaudo.SesionOlvidada";
    public const string RecaudoTopeDeEfectivo = "Recaudo.TopeDeEfectivo";
    public const string RecaudoDiferenciaPorAprobar = "Recaudo.DiferenciaPorAprobar";
    public const string RecaudoDiaDelPuntoAbierto = "Recaudo.DiaDelPuntoAbierto";
    public const string RecaudoAplicacionReversadaPorModulo = "Recaudo.AplicacionReversadaPorModulo";
    public const string RecaudoChequeDevuelto = "Recaudo.ChequeDevuelto";
    public const string RecaudoPartidaAntigua = "Recaudo.PartidaAntigua";
    public const string RecaudoExtractoSinCargar = "Recaudo.ExtractoSinCargar";
    public const string RecaudoPartidasAbiertasAlCierre = "Recaudo.PartidasAbiertasAlCierre";
    public const string RecaudoSaldoAFavorAntiguo = "Recaudo.SaldoAFavorAntiguo";
    public const string RecaudoNoAplicadoDePagaduria = "Recaudo.NoAplicadoDePagaduria";
    public const string RecaudoGiroDePagaduriaTardio = "Recaudo.GiroDePagaduriaTardio";
    /// <summary>Feature 015, R1 (fase 27; FR-069) (nuevo): una consignación reportada en ventanilla sin encontrar en el extracto en los días configurados.</summary>
    public const string RecaudoConsignacionReportadaSinVerificar = "Recaudo.ConsignacionReportadaSinVerificar";
    /// <summary>2026-12-10 (nuevo): un egreso de caja de un concepto que se legaliza en Contabilidad sigue sin legalizar pasados los días de Caja.DiasParaLegalizar.</summary>
    public const string RecaudoEgresoPorLegalizar = "Recaudo.EgresoPorLegalizar";
    public const string RecaudoFechaValorTardia = "Recaudo.FechaValorTardia";
    /// <summary>2026-11-23 (nuevo): Cartera creó una obligación que un anticipo de concepto cubre y el cruce automático no se pudo hacer: se cruza en la caja.</summary>
    public const string RecaudoCruceDeAnticipoPendiente = "Recaudo.CruceDeAnticipoPendiente";
    /// <summary>Feature 021 (FR-046) (nuevo): un pago en línea del canal quedó en revisión (saldo a favor, parte no aplicada o sin recibo).</summary>
    public const string CanalPagoEnRevision = "Canal.PagoEnRevision";
    public const string RecaudoListaVinculante = "Recaudo.ListaVinculante";
    public const string RecaudoListaNoVinculante = "Recaudo.ListaNoVinculante";
    public const string RecaudoFraccionamiento = "Recaudo.Fraccionamiento";
    public const string RecaudoAcumuladoDeEfectivo = "Recaudo.AcumuladoDeEfectivo";
    public const string RecaudoPagadorOcasionalSobreUmbral = "Recaudo.PagadorOcasionalSobreUmbral";
    public const string RecaudoContingenciaPorDigitar = "Recaudo.ContingenciaPorDigitar";
    public const string RecaudoCuadreDiarioConDiferencia = "Recaudo.CuadreDiarioConDiferencia";
    public const string RecaudoCuadreProvisionalPendiente = "Recaudo.CuadreProvisionalPendiente";
    public const string RecaudoPoliticaContableEnAdvertir = "Recaudo.PoliticaContableEnAdvertir";
    public const string RecaudoHechoNoContabilizable = "Recaudo.HechoNoContabilizable";
    public const string TesoreriaOrdenSinResultado = "Tesoreria.OrdenSinResultado";
    public const string TesoreriaChequeSinCobrar = "Tesoreria.ChequeSinCobrar";
    public const string TesoreriaDiscrepanciaEnRespuesta = "Tesoreria.DiscrepanciaEnRespuesta";
    public const string TesoreriaCuentaDestinoCambiada = "Tesoreria.CuentaDestinoCambiada";
    public const string TesoreriaGiroDevuelto = "Tesoreria.GiroDevuelto";
    public const string TesoreriaListaVinculante = "Tesoreria.ListaVinculante";
    public const string TesoreriaRemesaSinConfirmar = "Tesoreria.RemesaSinConfirmar";
    public const string TesoreriaCargoNoIdentificado = "Tesoreria.CargoNoIdentificado";
    public const string TesoreriaPartidaConciliatoriaAntigua = "Tesoreria.PartidaConciliatoriaAntigua";
    public const string TesoreriaUsoDelFondoDeLiquidez = "Tesoreria.UsoDelFondoDeLiquidez";
    public const string TesoreriaCuadreProvisionalPendiente = "Tesoreria.CuadreProvisionalPendiente";
    public const string TesoreriaPoliticaContableEnAdvertir = "Tesoreria.PoliticaContableEnAdvertir";
    /// <summary>Feature 015, T1 (fase 34; FR-208) (nuevo): un firmante o el dueño de un token vigente se retiró de la cooperativa.</summary>
    public const string TesoreriaFirmanteRetirado = "Tesoreria.FirmanteRetirado";
    public const string PlataformaCuentaDestinoCompartida = "Plataforma.CuentaDestinoCompartida";
    public const string PlataformaGoLiveEnRojo = "Plataforma.GoLiveEnRojo";

    /// <summary>Feature 020 (R14; FR-052): un pago ya notificado al sistema externo se anuló o reversó; allá no se deshace.</summary>
    public const string TransportePagoAnuladoTrasAviso = "Transporte.PagoAnuladoTrasAviso";

    /// <summary>Feature 020 (R14): un cargo que ya avisó volvió a quedar pagado tras una anulación; no se avisa de nuevo.</summary>
    public const string TransportePagadoOtraVez = "Transporte.PagadoOtraVez";

    /// <summary>Feature 020 (R18; FR-050): un envío a un sistema externo agotó sus intentos o pide revisión.</summary>
    public const string ConectorReintentosAgotados = "Conector.ReintentosAgotados";

    /// <summary>Feature 033 (FR-040): una transacción entrante quedó en revisión (vehículo, servicio, valor, Comercial).</summary>
    public const string IntegracionEntradaEnRevision = "Integracion.EntradaEnRevision";

    /// <summary>Feature 033 (FR-043): una transacción entrante agotó sus intentos por fallas transitorias.</summary>
    public const string IntegracionEntradaDetenida = "Integracion.EntradaDetenida";

    /// <summary>Feature 041 (FR-063): el gasto del mes del asistente cruzó el 80 % del tope.</summary>
    public const string AsistenteCercaDelTope = "Asistente.CercaDelTope";

    /// <summary>Los 37 tipos de la 015 (data-model §22), para las pruebas y la siembra.</summary>
    public static IReadOnlyList<string> DeRecaudoYTesoreria => Todos
        .Where(t => t.TypeCode.StartsWith("Recaudo.", StringComparison.Ordinal) || t.TypeCode.StartsWith("Tesoreria.", StringComparison.Ordinal)
                    || t.TypeCode.StartsWith("Plataforma.", StringComparison.Ordinal))
        .Select(t => t.TypeCode)
        .ToList();

    private const string Recaudo = "Receipts";
    private const string Tesoreria = "Treasury";

    /// <summary>El umbral de <see cref="GarantiaPorVencer"/>: con cuántos días de anticipación avisa (data-model §11).</summary>
    public const string DiasDeAnticipacion = "diasDeAnticipacion";

    /// <summary>
    /// Feature 013 (C68; data-model parte 3 §4.14): lo que Cartera suma a los tres tipos reutilizados de la 012. Una cooperativa que
    /// ya tiene versión recibe una versión nueva desde el despliegue con la unión (<c>AlertTypesSeeder</c>); una nueva ya la siembra
    /// con la unión, porque la definición la trae.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> DestinatariosQueSumaCartera =
        new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
        {
            [ValidacionFallida] = ["Lending.ValidationFailures.Confirm"],
            [MensajeRechazado] = ["Lending.Messages.Reprocess", "Accounting.LendingRules.Manage"],
            [MensajeSinEntregar] = ["Lending.Messages.Reprocess", "Accounting.LendingBatches.Run"],
        };

    private const string Cartera = "Lending";
    private const AlertChannels SoloApp = AlertChannels.InApp;
    private const AlertChannels AppYCorreo = AlertChannels.InApp | AlertChannels.Email;

    public static readonly IReadOnlyList<DefinicionDeTipoDeAlerta> Todos =
    [
        new(Reorden, "Inventory", "La posición de un producto en una bodega quedó en o bajo su punto de reorden (FR-035).",
            ["Inventory.Purchases.Create"], SoloApp, AlertSeverity.Info, "I1"),
        new(Quiebre, "Inventory", "El disponible de un producto en una bodega quedó bajo su mínimo (FR-035).",
            ["Inventory.Purchases.Create", "Inventory.Warehouses.Manage"], SoloApp, AlertSeverity.Warning, "I1"),
        new(IncidenteDeIntegridad, "Inventory", "La verificación del kardex encontró una diferencia con las existencias (FR-003).",
            ["Inventory.Integrity.Rebuild"], AppYCorreo, AlertSeverity.Critical, "I1"),
        new(EventosRadianFaltantes, "Inventory", "Una factura de proveedor a crédito sigue sin los eventos RADIAN 030 y 032.",
            ["Inventory.Purchases.RegisterRadianEvent"], AppYCorreo, AlertSeverity.Warning, "I1"),
        new(ProductoPorRevisar, "Inventory", "Un proveedor facturó un producto en una unidad que el producto no tiene: revisar y ajustar el producto.",
            ["Inventory.Catalog.Manage"], AppYCorreo, AlertSeverity.Warning, "I5"),
        new(AprobacionPendiente, "Approvals", "Una solicitud de aprobación espera un nivel: la reciben los titulares del permiso de ese nivel.",
            [], SoloApp, AlertSeverity.Info, "I1", UsaDestinatarios: false),
        new(MensajeSinEntregar, "Integration", "Un mensaje de integración lleva varios intentos o minutos sin entregarse.",
            ["Inventory.Messages.Reprocess", "Accounting.InventoryBatches.Run", "Lending.Messages.Reprocess", "Accounting.LendingBatches.Run"],
            AppYCorreo, AlertSeverity.Warning, "I2"),
        new(MensajeRechazado, "Integration", "Un destino rechazó un mensaje de integración (FR-080).",
            ["Inventory.Messages.Reprocess", "Accounting.InventoryRules.Manage", "Lending.Messages.Reprocess", "Accounting.LendingRules.Manage"],
            AppYCorreo, AlertSeverity.Critical, "I2"),
        new(LoteNoCorrio, "Integration", "Un lote programado no corrió a su hora (FR-080).",
            ["Accounting.InventoryBatches.Run", "Inventory.Messages.Reprocess"], AppYCorreo, AlertSeverity.Warning, "I2"),
        new(VentaBajoCosto, "Inventory", "Se vendió por debajo del costo con la política «Alertar».",
            ["Inventory.Prices.Manage"], SoloApp, AlertSeverity.Warning, "I3"),
        new(SinPoliticaDeDatos, "Core", "Se dio de alta una persona sin política de tratamiento de datos publicada (FR-011).",
            ["Compliance.HabeasData.RecordConsent"], AppYCorreo, AlertSeverity.Warning, "I3"),
        new(ValidacionFallida, "Integration", "Cartera informó una validación negativa de un crédito (FR-061).",
            ["Inventory.Sales.Approve", "Lending.ValidationFailures.Confirm"], AppYCorreo, AlertSeverity.Warning, "IC"),
        new(DocumentoSinValidar, "ElectronicInvoicing", "Un documento electrónico sigue sin validación de la DIAN.",
            ["ElectronicInvoicing.Documents.Transmit"], SoloApp, AlertSeverity.Warning, "I4"),
        new(DocumentoRechazado, "ElectronicInvoicing", "La DIAN rechazó un documento electrónico.",
            ["ElectronicInvoicing.Documents.Correct"], AppYCorreo, AlertSeverity.Critical, "I4"),
        new(PlazoDeContingencia, "ElectronicInvoicing", "Se acerca o venció el plazo para transmitir lo emitido en contingencia.",
            ["ElectronicInvoicing.Contingencies.Declare", "ElectronicInvoicing.Documents.Transmit"], AppYCorreo, AlertSeverity.Critical, "I4"),
        new(ContingenciaAbierta, "ElectronicInvoicing", "Hay una contingencia DIAN abierta.",
            ["ElectronicInvoicing.Contingencies.Declare"], AppYCorreo, AlertSeverity.Warning, "I4"),
        new(CanalSinRespuesta, "ElectronicInvoicing", "El canal de facturación electrónica no responde: decida si declara la contingencia.",
            ["ElectronicInvoicing.Contingencies.Declare"], AppYCorreo, AlertSeverity.Critical, "I4"),
        new(ResolucionPorAgotar, "ElectronicInvoicing", "Una resolución de numeración está por agotarse.",
            ["ElectronicInvoicing.Resolutions.Manage"], AppYCorreo, AlertSeverity.Warning, "I4"),
        new(ResolucionPorVencer, "ElectronicInvoicing", "Una resolución de numeración está por vencer.",
            ["ElectronicInvoicing.Resolutions.Manage"], AppYCorreo, AlertSeverity.Warning, "I4"),
        new(DocumentoSinEnviar, "ElectronicInvoicing",
            "Un documento electrónico agotó sus intentos ante el canal y espera reproceso en Mensajes muertos.",
            ["Platform.DeadLetters.Reprocess", "ElectronicInvoicing.Documents.Transmit"], AppYCorreo, AlertSeverity.Critical, "I4"),
        new(SeguimientoDetenido, "ElectronicInvoicing",
            "No se pudo guardar la representación o entregar al comprador un documento electrónico; espera reproceso.",
            ["Platform.DeadLetters.Reprocess"], SoloApp, AlertSeverity.Warning, "I4"),
        new(EntregaDetenida, "Integration",
            "Un mensaje de integración agotó sus intentos por fallas transitorias y espera reproceso en Mensajes muertos.",
            ["Platform.DeadLetters.Reprocess", "Inventory.Messages.Reprocess", "Lending.Messages.Reprocess"], AppYCorreo,
            AlertSeverity.Critical, "I2"),
        new(ProximoAVencer, "Inventory", "Un lote con existencia vence pronto (FR-026).",
            ["Inventory.Warehouses.Manage"], SoloApp, AlertSeverity.Info, "I6"),
        new(RemisionSinFacturar, "Inventory", "Una remisión lleva demasiados días sin facturar (FR-052).",
            ["Inventory.Sales.Confirm"], SoloApp, AlertSeverity.Info, "I6"),
        // ---- Feature 013 (T0091; data-model parte 3 §11) ----
        new(ProcesoDiarioNoCorrio, Cartera, "El ciclo diario de Cartera del día anterior no terminó pasada la tolerancia.",
            ["Lending.Processes.Run"], AppYCorreo, AlertSeverity.Critical, "K1"),
        new(CreditoSinCausar, Cartera, "Un crédito quedó con error en el proceso diario y su causación no avanzó.",
            ["Lending.Processes.Run"], SoloApp, AlertSeverity.Warning, "K1"),
        new(ReservaVencida, Cartera, "Venció una reserva de número de crédito (o una versión tomó un número vencido).",
            ["Lending.CreditLimits.Assign"], SoloApp, AlertSeverity.Info, "K1"),
        new(GiroSinResultado, Cartera, "Una orden de giro lleva más días de los admitidos sin resultado.",
            ["Lending.Disbursements.Execute", "Lending.DisbursementOrders.Void"], AppYCorreo, AlertSeverity.Warning, "K1"),
        new(CierreProgramadoFallido, Cartera, "Falló el cierre mensual programado de Cartera.",
            ["Lending.MonthlyClose.Execute"], AppYCorreo, AlertSeverity.Critical, "K1"),
        new(ValorNacionalFaltante, Cartera, "Falta un valor nacional que necesita la causación, el cierre o la originación (NationalValues.Missing).",
            ["Lending.Processes.Run", "Core.NationalValues.Review"], AppYCorreo, AlertSeverity.Critical, "K1"),
        new(ReplicaDeValoresNacionalesAtrasada, Cartera, "La réplica de valores nacionales no corre o la cooperativa tiene migraciones pendientes.",
            ["Core.NationalValues.Review", "Lending.Processes.Run"], AppYCorreo, AlertSeverity.Warning, "K1"),
        new(IndiceDesactualizado, Cartera, "El último índice publicado (IBR, IPC) es más viejo de lo admitido.",
            ["Core.NationalValues.Review"], SoloApp, AlertSeverity.Warning, "K1"),
        new(NormativaPendienteDeValidar, Cartera, "Se calculó con un valor nacional o un documento normativo sin revisar.",
            ["Core.NationalValues.Review"], SoloApp, AlertSeverity.Info, "K1"),
        new(LimiteLegalMasEstricto, Cartera, "La réplica trajo un límite legal más estricto que un parámetro de la cooperativa.",
            ["Lending.Parameters.Manage"], AppYCorreo, AlertSeverity.Warning, "K1"),
        new(ObligacionSobrevenida, Cartera, "Un perfil regulatorio o una regla de pérdida esperada nuevos obligan después de activar.",
            ["Lending.ImpairmentModel.Manage", "Core.RegulatoryProfile.Manage"], AppYCorreo, AlertSeverity.Critical, "K1"),
        new(ModeloObligatorioNoDisponible, Cartera, "Un cierre se hizo sin el modelo de deterioro obligatorio.",
            ["Lending.MonthlyClose.Execute", "Lending.ImpairmentModel.Manage"], AppYCorreo, AlertSeverity.Critical, "K1"),
        new(HistorialDeMoraIncompleto, Cartera, "Hay créditos de segmentos cubiertos sin historial de mora completo.",
            ["Lending.Migration.Load", "Lending.ArrearsHistory.Import"], SoloApp, AlertSeverity.Warning, "K1"),
        new(CierreMensualPendiente, Cartera, "Pasó el día límite sin cierre de Cartera del mes anterior.",
            ["Lending.MonthlyClose.Execute"], AppYCorreo, AlertSeverity.Warning, "K1"),
        new(CanalExternoNoDisponible, Cartera, "Se abrió el circuito de un canal externo (mensajería, listas, centrales).",
            ["Core.ExternalChannels.Manage"], AppYCorreo, AlertSeverity.Critical, "K1"),
        new(MensajeAlDeudorFallido, Cartera, "Un mensaje al deudor falló en definitiva.",
            ["Lending.DebtorMessages.Send"], SoloApp, AlertSeverity.Warning, "K1"),
        new(CoincidenciaEnListas, Cartera, "Una consulta de listas restrictivas (radicación, venta, cupo o re-escaneo) coincidió.",
            ["Compliance.RestrictiveLists.Release"], AppYCorreo, AlertSeverity.Critical, "K1"),
        new(PagarePendienteDeFirma, Cartera, "Un pagaré desmaterializado sigue sin firma.",
            ["Lending.PromissoryNotes.Manage"], SoloApp, AlertSeverity.Warning, "K1"),
        new(HechoNoContabilizable, Cartera, "La validación previa selló un hecho de Cartera como no contabilizable en una operación que no se bloquea.",
            ["Accounting.LendingRules.Manage"], SoloApp, AlertSeverity.Warning, "K1"),
        new(VentaNoIncorporada, Cartera, "Una venta a crédito fechada hasta el corte llegó después de activar y no se incorporó (C63, C99).",
            ["Lending.Messages.Reprocess", "Inventory.Messages.Reprocess", "Lending.Activation.Execute"], AppYCorreo, AlertSeverity.Warning, "K1"),
        new(DescuadreContable, Cartera, "La conciliación de Cartera con Contabilidad encontró una diferencia sin explicar (FR-130).",
            ["Accounting.LendingRules.Manage", "Lending.Messages.Reprocess"], AppYCorreo, AlertSeverity.Critical, "K1"),
        new(GarantiaPorVencer, Cartera, "Una garantía (póliza, avalúo) vence pronto (FR-043).",
            ["Lending.Guarantees.Manage"], SoloApp, AlertSeverity.Info, "K1",
            Umbrales: [DiasDeAnticipacion], UmbralesPorDefecto: new Dictionary<string, decimal> { [DiasDeAnticipacion] = 30m }),
        new(UsuraTopada, Cartera, "La causación topó la tasa del día en la usura (FR-021).",
            ["Lending.CreditLines.Manage"], SoloApp, AlertSeverity.Warning, "K1"),
        new(LineaCerradaPorUsura, Cartera, "Una usura nueva cerró una línea a créditos nuevos (FR-021).",
            ["Lending.CreditLines.Manage"], AppYCorreo, AlertSeverity.Critical, "K1"),
        new(CuotaNoDescontadaPorNomina, Cartera, "Una cuota no se descontó por nómina, o Cartera estaba sin activar al liquidar (FR-112).",
            ["Lending.Blocks.Manage"], SoloApp, AlertSeverity.Warning, "K1"),
        new(CupoPorRevalidar, Cartera, "Al activar o reemplazar la carga, un cupo otorgado a mano excede un límite (FR-142).",
            ["Lending.CreditLimits.Assign"], AppYCorreo, AlertSeverity.Warning, "K1"),
        new(PlazoRegulatorioPorVencer, Cartera, "Vence un plazo regulatorio: reporte de castigos, SICSES o reclamo sobre el reporte a centrales.",
            ["Lending.RegulatoryReports.Generate", "Lending.WriteOffs.Apply", "Lending.CreditReportClaims.Manage"], AppYCorreo, AlertSeverity.Warning, "K1"),
        new(PatrimonioTecnicoNoDisponible, Cartera, "Los indicadores de la entidad no estaban disponibles al validar la concentración (FR-041).",
            ["Accounting.RegulatoryIndicators.Manage"], AppYCorreo, AlertSeverity.Critical, "K1"),
        new(TareaDiariaNoCorrio, Cartera, "Una tarea diaria de Cartera no corrió en su día (C123, SC-020).",
            ["Lending.Processes.Run"], AppYCorreo, AlertSeverity.Warning, "K1"),
        new(LibroDescuadrado, Cartera, "El libro de un crédito no cuadra con su reconstrucción (verificación de integridad, T33).",
            ["Lending.Processes.Run", "Accounting.LendingRules.Manage"], AppYCorreo, AlertSeverity.Critical, "K1"),
        new(NoAplicadoDePagaduria, Cartera, "El resultado de descuentos de una pagaduría trajo no aplicados.",
            ["Lending.PayrollNotApplied.Manage"], SoloApp, AlertSeverity.Warning, "K2"),
        new(GiroDePagaduriaAtrasado, Cartera, "Venció la ventana de giro de una pagaduría.",
            ["Lending.PayrollTransfers.Manage"], AppYCorreo, AlertSeverity.Warning, "K2"),
        new(ArchivoDeDescuentosPendiente, Cartera, "Hay un archivo de descuentos por generar según el convenio.",
            ["Lending.PayrollDeductionFiles.Generate"], SoloApp, AlertSeverity.Warning, "K2"),
        new(AvisoPrevioSinConstancia, Cartera, "Un episodio de mora sigue sin constancia del aviso previo.",
            ["Lending.PriorNotices.RegisterEvidence"], SoloApp, AlertSeverity.Warning, "K4"),
        new(PromesaIncumplida, Cartera, "Una promesa de pago venció sin el pago: vuelve a la agenda del gestor.",
            ["Lending.Collections.RecordActivity"], SoloApp, AlertSeverity.Warning, "K4"),
        new(DevolucionRetenidaPorMinimo, Cartera, "La devolución de un retiro de asociado perforaría el mínimo irreducible de la entidad: quedó pendiente.",
            ["Lending.MembershipWithdrawals.Approve"], AppYCorreo, AlertSeverity.Critical, "K7"),
        new(SobregiroTecnico, Cartera, "El reverso de una consignación ya usada dejó una cuenta con sobregiro técnico: quedó bloqueada para retiros.",
            ["Lending.Accounts.Reverse"], AppYCorreo, AlertSeverity.Critical, "K8"),
        new(ReversoTardioDeCruce, Cartera, "Se reversó un pago del cruce al retiro con el retiro ya pagado: la cuenta se reabrió con saldo a favor del exasociado.",
            ["Lending.MembershipWithdrawals.ReverseAfterPayment", "Lending.MembershipWithdrawals.Approve"], AppYCorreo, AlertSeverity.Critical, "K7"),
        new(ContractualADisposicion, Cartera, "Un ahorro contractual venció sin una instrucción válida de destino: quedó a disposición del titular y no se movió dinero.",
            ["Lending.Accounts.Parties.Manage"], SoloApp, AlertSeverity.Warning, "K9"),
        // US15 (T216): al tesorero (quien administra el fondo) y a la gerencia (quien decide en su nivel; un destinatario nunca es un permiso de consulta).
        new(FondoDeLiquidezInsuficiente, Cartera, "El constituido del fondo de liquidez es menor que el requerido.",
            DestinatariosDeLiquidez, AppYCorreo, AlertSeverity.Critical, "K11"),
        new(FondoDeLiquidezEnElMargen, Cartera, "El constituido del fondo de liquidez cubre el requerido pero no el margen de alerta de la entidad.",
            DestinatariosDeLiquidez, SoloApp, AlertSeverity.Warning, "K11"),
        new(RiesgoDeLiquidezBajo, Cartera, "El indicador de riesgo de liquidez (IRL) de alguna banda quedó por debajo del mínimo de la entidad.",
            DestinatariosDeLiquidez, AppYCorreo, AlertSeverity.Critical, "K11"),
        new(CausacionDeCaptacionesAtrasada, Cartera, "La causación de intereses de cuentas de captación estaba atrasada: se puso al día desde el último día causado.",
            ["Lending.Interest.Settle", "Lending.Processes.Run"], AppYCorreo, AlertSeverity.Warning, "K8"),
        new(PeriodoInexistente, "Accounting", "Llegó un hecho con fecha contable en un período que no existe.",
            ["Accounting.Periods.CloseYear"], AppYCorreo, AlertSeverity.Critical, "K1"),
        new(GrupoNiifDistinto, "Accounting", "El perfil regulatorio y el grupo NIIF de la configuración contable difieren.",
            ["Core.RegulatoryProfile.Manage"], SoloApp, AlertSeverity.Warning, "K1"),
        new(ValorNacionalDistinto, "Payroll", "La réplica trajo un SMMLV, UVT o festivo distinto del que Nómina tenía (T93).",
            ["Payroll.LegalParameters.Manage"], AppYCorreo, AlertSeverity.Warning, "K1"),
        new(PlazoDelTitularPorVencer, "Compliance", "Una solicitud del titular se acerca a su vencimiento sin respuesta.",
            ["Compliance.DataSubjectRequests.Respond"], AppYCorreo, AlertSeverity.Warning, "K1",
            Umbrales: [DiasDeAnticipacion], UmbralesPorDefecto: new Dictionary<string, decimal> { [DiasDeAnticipacion] = 3m }),
        // ---- Feature 015 (T0026; data-model §22): destinatarios por permiso de acción (nunca un .View) y filtro de alcance de la plataforma ----
        new(RecaudoSesionOlvidada, Recaudo, "Una sesión de caja siguió abierta pasada la hora de corte: queda olvidada y la cierra el supervisor.",
            ["Receipts.Session.CloseForgotten"], AppYCorreo, AlertSeverity.Warning, "R0"),
        new(RecaudoTopeDeEfectivo, Recaudo, "El efectivo de una caja llegó a su tope: hay que trasladarlo a la bóveda.",
            ["Receipts.Vault.Move"], SoloApp, AlertSeverity.Warning, "R0"),
        new(RecaudoDiferenciaPorAprobar, Recaudo, "Un arqueo cerró con una diferencia que espera la aprobación del supervisor.",
            ["Receipts.Count.ApproveDifference"], SoloApp, AlertSeverity.Warning, "R0"),
        new(RecaudoDiaDelPuntoAbierto, Recaudo, "El día de un punto de recaudo sigue abierto pasada la hora de corte.",
            ["Receipts.Day.Close"], AppYCorreo, AlertSeverity.Warning, "R0"),
        new(RecaudoAplicacionReversadaPorModulo, Recaudo, "Cartera o Captaciones reversaron una aplicación de un recibo: hay que resolver el dinero.",
            ["Receipts.Reversals.Resolve"], AppYCorreo, AlertSeverity.Critical, "R0"),
        new(RecaudoChequeDevuelto, Recaudo, "El banco devolvió un cheque recibido: se reversan sus aplicaciones.",
            ["Receipts.Checks.Return"], AppYCorreo, AlertSeverity.Critical, "R0"),
        new(RecaudoPartidaAntigua, Recaudo, "Una partida por identificar pasó uno de sus escalones de antigüedad (30, 60, 90 días).",
            ["Receipts.UnidentifiedItems.Resolve"], SoloApp, AlertSeverity.Warning, "R0"),
        new(RecaudoExtractoSinCargar, Recaudo, "Una cuenta de recaudo lleva más días hábiles de los admitidos sin extracto cargado.",
            ["Treasury.Statements.Load"], SoloApp, AlertSeverity.Warning, "R0"),
        new(RecaudoPartidasAbiertasAlCierre, Recaudo, "Al cierre del mes quedan partidas por identificar abiertas.",
            ["Receipts.UnidentifiedItems.Resolve"], AppYCorreo, AlertSeverity.Warning, "R0"),
        new(RecaudoSaldoAFavorAntiguo, Recaudo, "Un saldo a favor de un pagador lleva demasiado tiempo sin resolver.",
            ["Receipts.CreditBalances.Resolve"], SoloApp, AlertSeverity.Info, "R0"),
        new(RecaudoNoAplicadoDePagaduria, Recaudo, "El giro de una pagaduría dejó líneas sin aplicar.",
            ["Receipts.Paymasters.ApplyRemittance"], SoloApp, AlertSeverity.Warning, "R0"),
        new(RecaudoGiroDePagaduriaTardio, Recaudo, "Una pagaduría giró después del plazo informativo de la libranza.",
            ["Receipts.Paymasters.RegisterRemittance"], SoloApp, AlertSeverity.Info, "R1"),
        new(RecaudoConsignacionReportadaSinVerificar, Recaudo, "Una consignación reportada en ventanilla no aparece en el extracto en los días configurados.",
            ["Receipts.BankItems.Identify"], SoloApp, AlertSeverity.Warning, "R1"),
        new(RecaudoEgresoPorLegalizar, Recaudo, "Un egreso de caja por legalizar sigue sin su comprobante en Contabilidad pasados los días configurados.",
            ["Accounting.Vouchers.Create"], SoloApp, AlertSeverity.Warning, "R1"),
        new(RecaudoFechaValorTardia, Recaudo, "Una partida se identificó con fecha valor anterior a la causación de la obligación.",
            ["Receipts.BankItems.Identify"], SoloApp, AlertSeverity.Warning, "R0"),
        new(RecaudoCruceDeAnticipoPendiente, Recaudo, "Una obligación nueva tiene un anticipo que la cubre y el cruce automático no se pudo hacer: crúcelo en la caja.",
            ["Receipts.CreditBalances.Resolve"], SoloApp, AlertSeverity.Warning, "R2"),
        new(CanalPagoEnRevision, Recaudo, "Un pago en línea del canal digital no se aplicó completo: queda a favor del asociado o sin recibo.",
            ["Receipts.CreditBalances.Resolve"], AppYCorreo, AlertSeverity.Warning, "C2"),
        new(RecaudoListaVinculante, Recaudo, "Un pagador, quien efectúa o un beneficiario coincidió en una lista vinculante: la operación se bloqueó.",
            ["Receipts.Compliance.Release"], AppYCorreo, AlertSeverity.Critical, "R0"),
        new(RecaudoListaNoVinculante, Recaudo, "Una persona de un recaudo coincidió en una lista no vinculante.",
            ["Receipts.Compliance.Release"], SoloApp, AlertSeverity.Warning, "R0"),
        new(RecaudoFraccionamiento, Recaudo, "Varias operaciones en efectivo bajo el umbral de declaración sugieren fraccionamiento.",
            ["Receipts.Sarlaft.Report"], AppYCorreo, AlertSeverity.Critical, "R0"),
        new(RecaudoAcumuladoDeEfectivo, Recaudo, "Una persona superó el acumulado mensual de efectivo.",
            ["Receipts.Sarlaft.Report"], AppYCorreo, AlertSeverity.Warning, "R0"),
        new(RecaudoPagadorOcasionalSobreUmbral, Recaudo, "Un pagador ocasional (no asociado) pagó por encima del umbral.",
            ["Receipts.Compliance.Release"], SoloApp, AlertSeverity.Warning, "R0"),
        new(RecaudoContingenciaPorDigitar, Recaudo, "Hay recibos de contingencia de un talonario sin digitar.",
            ["Receipts.Receipt.RegisterContingency"], AppYCorreo, AlertSeverity.Warning, "R0"),
        new(RecaudoCuadreDiarioConDiferencia, Recaudo, "El cuadre diario de una oficina encontró una diferencia con Contabilidad.",
            ["Receipts.Day.Close"], AppYCorreo, AlertSeverity.Critical, "R0"),
        new(RecaudoCuadreProvisionalPendiente, Recaudo, "La puesta en marcha sigue con el cuadre provisional: falta el definitivo.",
            ["Receipts.Activation.Square"], AppYCorreo, AlertSeverity.Warning, "R0"),
        new(RecaudoPoliticaContableEnAdvertir, Recaudo, "La política contable de Recaudo está en «advertir»: se confirman operaciones sin regla.",
            ["Receipts.Accounting.PolicyChange"], AppYCorreo, AlertSeverity.Warning, "R0"),
        new(RecaudoHechoNoContabilizable, Recaudo, "Un hecho de Recaudo quedó sellado como no contabilizable.",
            ["Accounting.ReceiptsMatrix.Manage"], SoloApp, AlertSeverity.Warning, "R0"),
        new(TesoreriaOrdenSinResultado, Tesoreria, "Una orden de pago enviada lleva más días de los admitidos sin resultado.",
            ["Treasury.Results.Register"], AppYCorreo, AlertSeverity.Warning, "T0"),
        new(TesoreriaChequeSinCobrar, Tesoreria, "Un cheque girado lleva demasiados días sin cobrarse.",
            ["Treasury.Checks.Void"], SoloApp, AlertSeverity.Warning, "T0"),
        new(TesoreriaDiscrepanciaEnRespuesta, Tesoreria, "La respuesta del banco no coincide con el archivo que se envió.",
            ["Treasury.Results.Register"], AppYCorreo, AlertSeverity.Critical, "T0"),
        new(TesoreriaCuentaDestinoCambiada, Tesoreria, "La cuenta destino de una orden cambió hace pocos días o la comparte otro beneficiario.",
            ["Treasury.Batches.Approve"], AppYCorreo, AlertSeverity.Critical, "T0"),
        new(TesoreriaGiroDevuelto, Tesoreria, "El banco devolvió un giro ya confirmado.",
            ["Treasury.Orders.Manage"], AppYCorreo, AlertSeverity.Critical, "T0"),
        new(TesoreriaListaVinculante, Tesoreria, "El beneficiario de una orden coincidió en una lista vinculante: la orden se bloqueó.",
            ["Treasury.Orders.Manage", "Receipts.Compliance.Release"], AppYCorreo, AlertSeverity.Critical, "T0"),
        new(TesoreriaRemesaSinConfirmar, Tesoreria, "Una remesa de efectivo lleva demasiados días sin confirmarse en el banco.",
            ["Treasury.Remittances.Confirm"], SoloApp, AlertSeverity.Warning, "T0"),
        new(TesoreriaCargoNoIdentificado, Tesoreria, "El extracto trajo un cargo sin registro en el sistema.",
            ["Treasury.Reconciliation.Work"], SoloApp, AlertSeverity.Warning, "T0"),
        new(TesoreriaPartidaConciliatoriaAntigua, Tesoreria, "Una partida conciliatoria lleva demasiado tiempo abierta.",
            ["Treasury.Reconciliation.Work"], SoloApp, AlertSeverity.Warning, "T0"),
        new(TesoreriaUsoDelFondoDeLiquidez, Tesoreria, "Se pidió usar el fondo de liquidez: hay que dar aviso previo a la Supersolidaria.",
            ["Treasury.LiquidityFund.Approve"], AppYCorreo, AlertSeverity.Critical, "T0"),
        new(TesoreriaCuadreProvisionalPendiente, Tesoreria, "La puesta en marcha de Tesorería sigue con el cuadre provisional: falta el definitivo.",
            ["Treasury.Activation.Square"], AppYCorreo, AlertSeverity.Warning, "T0"),
        new(TesoreriaFirmanteRetirado, Tesoreria, "Un firmante o el dueño de un token de una cuenta propia se retiró de la cooperativa: hay que pedir su retiro.",
            ["Treasury.Signers.Manage", "Treasury.Signers.Approve"], AppYCorreo, AlertSeverity.Critical, "T1"),
        new(TesoreriaPoliticaContableEnAdvertir, Tesoreria, "La política contable de Tesorería está en «advertir»: se confirman operaciones sin regla.",
            ["Treasury.Accounting.PolicyChange"], AppYCorreo, AlertSeverity.Warning, "T0"),
        new(PlataformaCuentaDestinoCompartida, "Core", "Una cuenta bancaria registrada para una persona es también la de otro beneficiario o la de un usuario interno.",
            ["Core.PersonBankAccounts.Approve"], AppYCorreo, AlertSeverity.Critical, "T0"),
        new(PlataformaGoLiveEnRojo, "Core", "Una lista de go/no-go tiene condiciones en rojo cerca de su fecha de salida.",
            ["Platform.GoLive.Override"], AppYCorreo, AlertSeverity.Critical, "R0"),
        // Feature 020 (T153; R14, R18): textos sin datos de ninguna cooperativa.
        new(TransportePagoAnuladoTrasAviso, "Transport",
            "Se anuló o reversó el pago de un servicio que ya se había avisado al sistema externo: revise allá, el aviso no se deshace.",
            ["Transport.Notifications.Manage"], AppYCorreo, AlertSeverity.Critical, "020"),
        new(TransportePagadoOtraVez, "Transport",
            "Un servicio que ya se había avisado volvió a quedar pagado tras una anulación: no se avisa de nuevo, revise el sistema externo.",
            ["Transport.Notifications.Manage"], SoloApp, AlertSeverity.Warning, "020"),
        new(ConectorReintentosAgotados, "Transport",
            "Un envío a un sistema externo agotó sus intentos o el sistema pidió revisión: reintente o ciérrelo a mano en Transporte › Envíos.",
            ["Transport.Notifications.Manage"], AppYCorreo, AlertSeverity.Warning, "020"),
        // Feature 033 (I2): las transacciones que llegan de sistemas externos y de la app del asociado.
        new(IntegracionEntradaEnRevision, "Integration",
            "Un pago recibido por integración quedó en revisión: corríjalo o reprocéselo en Administración › Integraciones de entrada.",
            ["Integration.Inbound.Reprocess"], SoloApp, AlertSeverity.Warning, "033"),
        new(IntegracionEntradaDetenida, "Integration",
            "Un pago recibido por integración agotó sus intentos por fallas transitorias y espera reproceso.",
            ["Integration.Inbound.Reprocess", "Platform.DeadLetters.Reprocess"], AppYCorreo, AlertSeverity.Critical, "033"),
        // Feature 041 (FR-063): el gasto del asistente cruzó el 80 % del tope del mes.
        new(AsistenteCercaDelTope, "Assistant",
            "El asistente gastó el 80 % de su tope del mes: súbalo o espere al mes siguiente en Administración › Asistente.",
            ["Assistant.Admin"], AppYCorreo, AlertSeverity.Warning, "041"),
        // Feature 039 (frente D): informativas, no bloquean.
        new(SoporteSemanalSinConfirmar, "Accounting", "Un documento soporte semanal sigue en borrador al llegar el último día hábil de su semana.",
            ["Accounting.ServiceInvoices.Confirm"], AppYCorreo, AlertSeverity.Warning, "039"),
        new(RadianDeServiciosFaltantes, "Accounting", "Una factura electrónica de servicios a crédito sigue sin los eventos RADIAN 030 y 032.",
            ["Accounting.ServiceInvoices.Confirm"], AppYCorreo, AlertSeverity.Warning, "039"),
    ];

    private static readonly Dictionary<string, DefinicionDeTipoDeAlerta> PorCodigo = Todos.ToDictionary(t => t.TypeCode, StringComparer.Ordinal);

    /// <summary>La definición del tipo, o nula si no es del catálogo.</summary>
    public static DefinicionDeTipoDeAlerta? Buscar(string? typeCode) =>
        typeCode is not null && PorCodigo.TryGetValue(typeCode, out var def) ? def : null;
}
