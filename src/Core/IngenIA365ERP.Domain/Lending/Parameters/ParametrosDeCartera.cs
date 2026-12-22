using IngenIA365ERP.Domain.Common.NationalValues;
using IngenIA365ERP.Domain.Common.Parametros;
using IngenIA365ERP.Domain.Enums.Parameters;
using IngenIA365ERP.Domain.Lending.Documents;
using static IngenIA365ERP.Domain.Common.Parametros.CatalogoDeParametros;
using static IngenIA365ERP.Domain.Lending.EntregaDeCartera;

namespace IngenIA365ERP.Domain.Lending.Parameters;

/// <summary>
/// Catálogo cerrado de las claves <c>LND</c> de Cartera (feature 013, T43, R17; decisiones-transversales §2.20; data-model parte 3
/// §12.1). Las claves <b>no</b> llevan el prefijo «Cartera.»: el módulo ya lo dice (CH36). Cada una con su tipo, valores, defecto
/// seguro, ámbitos (<c>None</c>, <c>CreditLine</c>, <c>LendingFactType</c>), la entrega de Cartera desde la que existe
/// (<see cref="DefinicionDeParametro.DisponibleDesde"/>: una de K2 no se ofrece ni se acepta con
/// <see cref="CatalogoDeCartera.EntregaVigente"/> en K1), los límites legales que la acotan
/// (<see cref="DefinicionDeParametro.LimitesLegales"/>, §12.5) y si su defecto está «pendiente de validar».
///
/// <para>
/// <b>Sin valores legales en el código</b> (<c>LaCarteraNoTieneValoresLegalesFijos</c>): los defectos son texto, configurable con
/// vigencia; donde el defecto es «el límite nacional» la clave admite vacío y vacío significa «rige el límite» (lo resuelve
/// <c>ReglasDeParametrosDeCartera</c> al leer). Los únicos números del archivo son rangos de forma (un día del mes hasta 28, una
/// fracción hasta 1, segundos hasta 30), no normas.
/// </para>
///
/// <para>
/// Dos ajustes frente a data-model §12.1 para no cambiar las invariantes de la plataforma de la 012 (<c>LectorDeParametrosTests</c>):
/// toda clave admite el ámbito general —<c>Contabilidad.Granularidad</c>, <c>.DisparadorDeLote</c> y <c>.HoraDeLote</c>, que la tabla da
/// sólo por tipo de hecho, admiten además el general, que es la caída del lector— y ninguna exige <c>legalSource</c>: la fuente de
/// un límite vive en su valor nacional <c>LIMITE</c> y la comparación la hace <c>ReglasDeParametrosDeCartera</c>.
/// </para>
/// </summary>
public static class ParametrosDeCartera
{
    public const string Modulo = CatalogoDeCartera.Modulo;

    /// <summary>Permiso propio de <see cref="SegregacionIncompatibilidades"/> (api.md §3.4), además del de la ruta.</summary>
    public const string PermisoDeSegregacion = "Lending.Segregation.Manage";

    private const string PendienteContadora =
        "Defecto de data-model §12.1, sembrado pendiente de validar por la contadora (decisiones-transversales §7.7).";
    private const string PendienteLimite =
        "Sin valor propio: rige el límite legal vigente (valor nacional LIMITE, data-model §12.5), sembrado pendiente de validar.";

    // ---------------------------------------------------------------------------------------- pagos, mora y causación --
    public const string PagosDiasMaximosFechaValor = "Pagos.DiasMaximosFechaValor";
    public const string PagosFirmezaDiasPorClaseDeMedio = "Pagos.FirmezaDiasPorClaseDeMedio";

    /// <summary>
    /// 2026-11-24 (feature 025, fase 5, D3): en pantalla se presenta como «¿Devuelve los días no corridos al cancelar?»: <b>Sí</b> («Corrido») o <b>No</b>
    /// («CuotaCompleta»). Con <see cref="CausacionPeriodo"/> en «PeriodoCalendario», lo que se devuelve o se cobra es el tramo del calendario causado; lo
    /// causado de un tramo sin empezar nunca se cobra. Los valores no cambian.
    /// 2026-11-16 (pedido del dueño): qué interés se cobra cuando se <b>cancela</b> antes del vencimiento de la cuota en curso: «Corrido» (el defecto, lo
    /// de siempre: el causado día a día hasta la fecha de pago) o «CuotaCompleta» (todo el interés de la cuota en curso aunque se pague antes). Por
    /// empresa y por línea. Lo aplica el motor en toda cancelación —el <c>FullPayoff</c> de la caja, el abono que termina cancelando, la recogida en un
    /// desembolso, el descuento de nómina que cancela y el cruce del retiro— por <c>InteresesAlCancelar</c>, que lo lee a la fecha valor y cobra el
    /// corrido dentro del tope legal del prepago sin penalidad (Ley 1555 de 2012) y en vivienda (Ley 546 de 1999); el pago lo sella en su decisión.
    /// La novación y la refinanciación (traslado de saldo) no lo miran. (nuevo)
    /// </summary>
    public const string PagosInteresesAlPagarAntesDelVencimiento = "Pagos.InteresesAlPagarAntesDelVencimiento";

    /// <summary>Los valores de <see cref="PagosInteresesAlPagarAntesDelVencimiento"/>.</summary>
    public const string InteresesCorridos = "Corrido";

    /// <inheritdoc cref="InteresesCorridos"/>
    public const string InteresesDeLaCuotaCompleta = "CuotaCompleta";

    /// <summary>
    /// 2026-11-16 (pedido del dueño): el orden de los rubros de los créditos en que un pago los cubre, por empresa: los nombres de
    /// <see cref="Payments.RubroDeCartera"/> separados por coma (<see cref="Payments.OrdenDeRubros"/>). De fábrica <c>Seguro,Administracion,Interes,
    /// CuotasExtras,Capital</c>; los rubros que no nombra van antes del capital. Lo lee <c>PrelacionDeLaEmpresa</c> a la fecha valor de cada pago y el pago
    /// lo sella en su decisión (la reconstrucción repite lo sellado; los pagos anteriores, sin él, siguen con la prelación de la línea). Aplica a todo lo
    /// que reparte un pago por el contrato (caja, nómina, libranza, canal, recogida, cruce del retiro), la cancelación, el abono extraordinario, el saldo a
    /// favor aplicado como abono y el anticipo que cubre una cuota al vencer. Una línea con su propia lista de conceptos (sólo por la API) manda sobre él;
    /// el orden de las cuotas (la más antigua primero o concepto primero) sigue saliendo de la línea. (nuevo)
    /// </summary>
    public const string PagosPrelacionDeRubros = "Pagos.PrelacionDeRubros";

    /// <summary>
    /// 2026-11-26 (pedido del dueño): la fracción del interés de una cuota anticipada que la cooperativa descuenta en caja (0 = sin descuento, el defecto;
    /// 0,2222 = 22,22 %), por empresa y por línea. La lee la caja de Recaudo por el detalle de la obligación: el descuento lo asume la cooperativa y Cartera
    /// recibe la cuota completa, así que no cambia el libro, la causación ni el estado de cuenta del crédito. (nuevo)
    /// </summary>
    public const string PagosDescuentoPorPagoAnticipado = "Pagos.DescuentoPorPagoAnticipado";

    /// <summary>
    /// 2026-12-01 (pedido del dueño): si sólo la modalidad «Anticipo» deja anticipo. Con Sí, «Cuota del período», «Valor libre» y «Cuota específica»
    /// abonan de una vez —después de lo exigible, a los rubros que el libro ya trae de las cuotas siguientes, en orden de cuota y con la prelación de la
    /// empresa— y el saldo baja en el momento. No (de fábrica) = lo de siempre: lo que no ha vencido queda como anticipo hasta el vencimiento. Por empresa y
    /// por línea; cada pago sella la regla con que se aplicó. (nuevo)
    /// </summary>
    public const string PagosAnticipoSoloConModalidadAnticipo = "Pagos.AnticipoSoloConModalidadAnticipo";

    /// <summary>
    /// 2026-11-27 (pedido del dueño; feature 028, D4): si una cancelación en caja cobra la cuota ya enviada a la pagaduría o a la nómina propia:
    /// <see cref="CuotaIncluir"/> (de fábrica, lo de siempre: la cancela entera), <see cref="CuotaExcluir"/> (propone cancelar todo menos esa cuota,
    /// que queda tal como se envió) o <see cref="CuotaPreguntar"/> (el cajero elige). La caja siempre avisa que la cuota está enviada. Por empresa y por
    /// línea del crédito que se cancela. (nuevo)
    /// </summary>
    public const string PagosCuotaEnviadaAlCancelar = "Pagos.CuotaEnviadaAlCancelar";

    // --------------------------------------------------------------------- recogida de créditos y productos (feature 028) --

    /// <summary>
    /// 2026-11-27 (feature 028, HU4, D1 y D2): qué se recoge de la cuota causada del crédito recogido: <see cref="CuotaIncluir"/> (de fábrica, lo de
    /// siempre: todo, incluida la cuota causada), <see cref="CuotaExcluir"/> (todo menos la cuota causada, que queda tal como se envió) o
    /// <see cref="CuotaPreguntar"/> (el asesor elige por crédito). Se lee con la línea del <b>crédito que se recoge</b>. (nuevo)
    /// </summary>
    public const string RecogidaCuotaCausada = "Recogida.CuotaCausada";

    /// <summary>Los valores de <see cref="RecogidaCuotaCausada"/> y de <see cref="PagosCuotaEnviadaAlCancelar"/>.</summary>
    public const string CuotaIncluir = "Incluir";

    /// <inheritdoc cref="CuotaIncluir"/>
    public const string CuotaExcluir = "Excluir";

    /// <inheritdoc cref="CuotaIncluir"/>
    public const string CuotaPreguntar = "Preguntar";

    /// <summary>
    /// 2026-11-27 (feature 028, HU5): cómo se cobra el interés del crédito recogido a la fecha del desembolso: <see cref="ProporcionalesComoAlCancelar"/>
    /// (de fábrica, lo de siempre: lo que diga <see cref="PagosInteresesAlPagarAntesDelVencimiento"/>), <see cref="ProporcionalesSi"/> (se devuelve o
    /// se cobra el proporcional a la fecha: «Corrido») o <see cref="ProporcionalesNo"/> (se cobra completo el interés de la cuota en curso:
    /// «CuotaCompleta»). En vivienda y dentro del tope legal del prepago siempre el proporcional. Se lee con la línea del crédito que se recoge. (nuevo)
    /// </summary>
    public const string RecogidaInteresesProporcionales = "Recogida.InteresesProporcionales";

    /// <summary>Los valores de <see cref="RecogidaInteresesProporcionales"/>.</summary>
    public const string ProporcionalesComoAlCancelar = "ComoAlCancelar";

    /// <inheritdoc cref="ProporcionalesComoAlCancelar"/>
    public const string ProporcionalesSi = "Si";

    /// <inheritdoc cref="ProporcionalesComoAlCancelar"/>
    public const string ProporcionalesNo = "No";

    /// <summary>
    /// 2026-11-27 (feature 028, HU6 e HU7): qué productos y de qué forma recoge un crédito nuevo, como texto <c>Producto:modo,modo;Producto:modo</c>
    /// (<see cref="Payoffs.ProductosAdmitidos"/>). De fábrica, sólo créditos, total o parcial (lo de siempre). Se lee con la línea del <b>crédito
    /// nuevo</b>. (nuevo)
    /// </summary>
    public const string RecogidaProductosAdmitidos = "Recogida.ProductosAdmitidos";

    /// <summary>
    /// 2026-11-27 (feature 028, HU3, D5): si el desembolso aplica lo de ahora (<see cref="AlDesembolsarRecalcular"/>, de fábrica) o lo proyectado en la
    /// solicitud (<see cref="AlDesembolsarMantenerLoProyectado"/>, topado en lo que cancela: el producto puede quedar con saldo). Se lee con la línea
    /// del crédito nuevo. (nuevo)
    /// </summary>
    public const string RecogidaAlDesembolsar = "Recogida.AlDesembolsar";

    /// <summary>Los valores de <see cref="RecogidaAlDesembolsar"/>.</summary>
    public const string AlDesembolsarRecalcular = "Recalcular";

    /// <inheritdoc cref="AlDesembolsarRecalcular"/>
    public const string AlDesembolsarMantenerLoProyectado = "MantenerLoProyectado";

    /// <summary>
    /// 2026-11-27 (feature 028, HU3, D6): la diferencia, en pesos, entre lo proyectado y lo de ahora desde la cual el desembolso se bloquea y pide
    /// devolver la solicitud (<c>Lending.Payoff.DifferenceAboveTolerance</c>). Vacía de fábrica: nunca bloquea, sólo se avisa y se reconoce. Sólo
    /// general. (nuevo)
    /// </summary>
    public const string RecogidaToleranciaDeDiferencia = "Recogida.ToleranciaDeDiferencia";

    /// <summary>
    /// 2026-11-27 (feature 028, HU4, D3): qué se hace con lo que la pagaduría gira después por un crédito ya recogido:
    /// <see cref="GiroPosteriorSaldoDeLaPagaduria"/> (de fábrica, lo de siempre: queda como saldo de la pagaduría), <see cref="GiroPosteriorAlCreditoNuevo"/>
    /// (se aplica al crédito que lo recogió) o <see cref="GiroPosteriorAFavorDelAsociado"/> (queda como saldo a favor de la persona). Sólo general. (nuevo)
    /// </summary>
    public const string RecogidaGiroPosteriorDeCreditoRecogido = "Recogida.GiroPosteriorDeCreditoRecogido";

    /// <summary>Los valores de <see cref="RecogidaGiroPosteriorDeCreditoRecogido"/>.</summary>
    public const string GiroPosteriorSaldoDeLaPagaduria = "SaldoDeLaPagaduria";

    /// <inheritdoc cref="GiroPosteriorSaldoDeLaPagaduria"/>
    public const string GiroPosteriorAlCreditoNuevo = "AlCreditoNuevo";

    /// <inheritdoc cref="GiroPosteriorSaldoDeLaPagaduria"/>
    public const string GiroPosteriorAFavorDelAsociado = "AFavorDelAsociado";

    public const string MoraToleranciaDeSaldoVencido = "Mora.ToleranciaDeSaldoVencido";
    public const string MoraSobreIntereses = "Mora.SobreIntereses";

    /// <summary>
    /// 2026-11-16 (pedido del dueño; feature 024, fase 1): la <b>tasa general de mora</b> de la empresa, efectiva anual como fracción (0,30 = 30 %),
    /// con vigencia; vacía = la de la línea. Mientras rige reemplaza la mora sellada de <b>todos</b> los créditos —también los ya desembolsados—,
    /// siempre topada en la usura del día (en vivienda, en el menor entre la usura y el tope de vivienda). Sólo general; no admite vigencias con
    /// fecha pasada ni en un día ya causado (<c>ReglasDeParametrosDeCartera</c>), así nunca cambia lo causado. La lee la reconstrucción como serie
    /// (<c>SeriesRegulatoriasDeCartera</c> → <c>EntradaDeReconstruccion.MoraGeneral</c>). (nuevo)
    /// </summary>
    public const string MoraTasaGeneral = "Mora.TasaGeneral";

    public const string CausacionContinuaTrasFallecimiento = "Causacion.ContinuaTrasFallecimiento";

    /// <summary>
    /// 2026-11-16 (pedido del dueño; feature 024, fase 1): cómo pasa a contabilidad lo causado de cada concepto: «Automatica» (lo de siempre: el
    /// modo, el disparador y la granularidad de <c>Contabilidad.*</c>) o «Manual»: el motor y el libro causan igual y el hecho se emite igual, pero
    /// queda <b>esperando</b> con el disparador <c>CausacionManual</c> y el alcance <c>CausacionManual:{día}</c>; ni el fin de la causación del día
    /// ni el programador de lotes lo toman. Lo contabiliza el proceso de causación (fase 3) o, mientras tanto, un lote manual de Cartera. Corriente
    /// (<c>InteresCausado</c>), mora (<c>MoraCausada</c>), seguro (<c>SeguroCausado</c>), administración (<c>AdministracionCausada</c>, fase 2) y otros
    /// rubros (la corrección monetaria UVR, <c>CorreccionMonetariaUvrCausada</c>). Se sella al emitir. (nuevo)
    /// </summary>
    public const string CausacionModoInteresCorriente = "Causacion.ModoInteresCorriente";

    /// <inheritdoc cref="CausacionModoInteresCorriente"/>
    public const string CausacionModoInteresDeMora = "Causacion.ModoInteresDeMora";

    /// <inheritdoc cref="CausacionModoInteresCorriente"/>
    public const string CausacionModoSeguro = "Causacion.ModoSeguro";

    /// <inheritdoc cref="CausacionModoInteresCorriente"/>
    public const string CausacionModoOtrosRubros = "Causacion.ModoOtrosRubros";

    /// <summary>
    /// 2026-11-16 (pedido del dueño; feature 024, fase 2): cómo pasa a contabilidad la administración causada (<c>AdministracionCausada</c>),
    /// separada del seguro; «Automatica» o «Manual», como los demás <c>Causacion.Modo*</c>. (nuevo)
    /// </summary>
    public const string CausacionModoAdministracion = "Causacion.ModoAdministracion";

    /// <summary>
    /// 2026-11-16 (pedido del dueño; feature 024, fase 4): cuándo se reconoce la cuota del período: «Diaria» (de fábrica: lo de siempre, se reconoce lo
    /// causado cada noche) o «InicioDelCiclo»: el primer día del período de la cuota (concepto en «Automatica», el ciclo diario) o cuando la persona corre el
    /// proceso de causación (concepto en «Manual», clase <c>PeriodRecognition</c>) se reconoce lo que la cuota va a causar hasta su vencimiento —interés
    /// corriente, seguro y administración; la mora nunca—, contra ingreso diferido o directo (<see cref="CausacionInicioDelCicloReconocimiento"/>). El
    /// cálculo diario no cambia. Por empresa y con excepción por línea (decisión del dueño 4). (nuevo)
    /// </summary>
    public const string CausacionMomento = "Causacion.Momento";

    /// <summary>Los valores de <see cref="CausacionMomento"/>.</summary>
    public const string CausacionDiaria = "Diaria";

    /// <inheritdoc cref="CausacionDiaria"/>
    public const string CausacionAlInicioDelCiclo = "InicioDelCiclo";

    /// <summary>
    /// 2026-11-24 (pedido del dueño; feature 025, fase 5, HU5; FR-016): qué cuota pertenece a cada período: «CicloDeLaCuota» (de fábrica: lo de siempre, el
    /// período de una cuota va del vencimiento anterior al suyo) o «PeriodoCalendario»: el período de una cuota es el tramo del calendario (mes; quincena
    /// 1–15 y 16–fin; década 1–10, 11–20 y 21–fin; semana) que contiene su vencimiento. De ahí salen qué cuota reconoce el ciclo diario el primer día del
    /// tramo (con <see cref="CausacionMomento"/> en «InicioDelCiclo»), qué toma el proceso manual por rango (las que vencen en él), qué ofrece la caja como
    /// cuota del período (la que vence en el tramo en curso; pagada, la siguiente es anticipo) y cómo se cobra un pago dentro del período (D3: el abono
    /// cubre primero lo causado del tramo; la cancelación no cobra lo causado de un tramo sin empezar). El monto de la cuota no cambia. Por empresa y con
    /// excepción por línea, como <see cref="CausacionMomento"/>. Lo leen el reconocimiento, el proceso y los pagos (que lo sellan en su decisión). (nuevo)
    /// </summary>
    public const string CausacionPeriodo = "Causacion.Periodo";

    /// <summary>Los valores de <see cref="CausacionPeriodo"/>.</summary>
    public const string PeriodoCicloDeLaCuota = "CicloDeLaCuota";

    /// <inheritdoc cref="PeriodoCicloDeLaCuota"/>
    public const string PeriodoCalendario = "PeriodoCalendario";

    /// <summary>
    /// 2026-11-16 (pedido del dueño; feature 024, fase 4): contra qué se reconoce la cuota al inicio del ciclo: «IngresoDiferido» (de fábrica; la causación
    /// de cada día pasa el diferido al ingreso) o «IngresoDirecto» (todo al ingreso —el seguro, a su cuenta por pagar— el día del reconocimiento). Se sella en
    /// lo reconocido (su concepto): cambiarlo rige para lo que se reconozca desde su vigencia. Sólo general. (nuevo)
    /// </summary>
    public const string CausacionInicioDelCicloReconocimiento = "Causacion.InicioDelCiclo.Reconocimiento";

    /// <summary>Los valores de <see cref="CausacionInicioDelCicloReconocimiento"/>.</summary>
    public const string ReconocimientoIngresoDiferido = "IngresoDiferido";

    /// <inheritdoc cref="ReconocimientoIngresoDiferido"/>
    public const string ReconocimientoIngresoDirecto = "IngresoDirecto";

    /// <summary>
    /// 2026-12-13 (pedido del dueño para COOFLOPAL): hasta dónde reconoce el proceso de causación «Reconocer la cuota del período» en una línea por período
    /// calendario: «VencimientoDeLaCuota» (de fábrica: lo de siempre, cada cuota que vence en el rango, hasta su vencimiento) o «FinDelRango»: además, lo que
    /// la cuota siguiente causa desde el día después de ese vencimiento hasta el último día del rango, así el día del proceso queda reconocido y
    /// contabilizado todo el rango. Lo reconocido de la cuota siguiente se consume hasta la víspera de su próximo reconocimiento, y lo que no se causó se
    /// devuelve ese día (o al cancelar, con la operación que cancela). Sólo el proceso manual; sin período calendario no aplica. Por empresa y con
    /// excepción por línea. (nuevo)
    /// </summary>
    public const string CausacionInicioDelCicloReconocerHasta = "Causacion.InicioDelCiclo.ReconocerHasta";

    /// <summary>Los valores de <see cref="CausacionInicioDelCicloReconocerHasta"/>.</summary>
    public const string ReconocerHastaElVencimiento = "VencimientoDeLaCuota";

    /// <inheritdoc cref="ReconocerHastaElVencimiento"/>
    public const string ReconocerHastaElFinDelRango = "FinDelRango";

    /// <summary>Los valores de <c>Causacion.Modo*</c>.</summary>
    public const string CausacionAutomatica = "Automatica";

    /// <inheritdoc cref="CausacionAutomatica"/>
    public const string CausacionManual = "Manual";

    // ------------------------------------------------------------------------------------------------ riesgo y cierres --
    public const string RiesgoReglaMesesFaltantes = "Riesgo.ReglaMesesFaltantes";

    /// <summary>
    /// K6a (T1027; data-model §12.1): los días de mora con que se completan los meses de historial que faltan cuando
    /// <see cref="RiesgoReglaMesesFaltantes"/> es «Fija» (<c>HistorialDeMora.Completar</c>). Sin valor; con la regla «Fija» es obligatoria. (nuevo)
    /// </summary>
    public const string RiesgoMesesFaltantesDiasFijos = "Riesgo.MesesFaltantesDiasFijos";
    public const string RiesgoDiaLimiteCierre = "Riesgo.DiaLimiteCierre";
    public const string RiesgoCierreProgramado = "Riesgo.CierreProgramado";
    public const string RiesgoRedondeoDeterioro = "Riesgo.RedondeoDeterioro";
    public const string RiesgoCalificacionDiariaConArrastre = "Riesgo.CalificacionDiariaConArrastre";
    public const string RiesgoExcepcionAportesArrastre = "Riesgo.ExcepcionAportesArrastre";
    public const string ConcentracionLimiteIndividual = "Concentracion.LimiteIndividual";
    public const string ConcentracionLimiteIndividualConGarantia = "Concentracion.LimiteIndividualConGarantia";

    // ---------------------------------------------------------------------------------------------------- contabilidad --
    public const string ContabilidadModoDePaso = "Contabilidad.ModoDePaso";
    public const string ContabilidadGranularidad = "Contabilidad.Granularidad";
    public const string ContabilidadDisparadorDeLote = "Contabilidad.DisparadorDeLote";
    public const string ContabilidadHoraDeLote = "Contabilidad.HoraDeLote";
    public const string ContabilidadPoliticaSinRespuesta = "Contabilidad.PoliticaSinRespuesta";
    public const string ContabilidadFaltaDeRegla = "Contabilidad.FaltaDeRegla";
    public const string ContabilidadValidacionPreviaSegundos = "Contabilidad.ValidacionPreviaSegundos";
    public const string ContabilidadDisminucionDeDeterioro = "Contabilidad.DisminucionDeDeterioro";
    public const string ContabilidadIndicadoresVigenciaMeses = "Contabilidad.IndicadoresVigenciaMeses";
    public const string ContabilidadDiferirComisiones = "Contabilidad.DiferirComisiones";

    /// <summary>
    /// 2026-11-16 (pedido del dueño; feature 024, fase 1): «Sí» contabiliza la causación <b>separada por concepto</b>: cada hecho de causación
    /// (corriente, mora, seguro, administración —fase 2—, el ajuste por fecha valor y la corrección UVR) en su propio comprobante, independiente —si uno
    /// falla no tumba a los demás—, con el tipo que la empresa mapee en «Tipos de comprobante de Cartera» (sugeridos <c>CM</c>, <c>CS</c> y <c>AD</c>,
    /// sin mapear). «No» (de fábrica):
    /// un comprobante por día con todo, como siempre. Se sella al emitir el hecho, en su granularidad (<c>ClavesDeLote.MarcaPorConcepto</c>). (nuevo)
    /// </summary>
    public const string ContabilidadCausacionSeparadaPorConcepto = "Contabilidad.CausacionSeparadaPorConcepto";

    // -------------------------------------------------------------------- originación, cupos, reservas, giros, bloqueos --
    public const string OriginacionDiasVigenciaDeAprobacion = "Originacion.DiasVigenciaDeAprobacion";

    /// <summary>
    /// 2026-11-23 (pedido del dueño): si las solicitudes de crédito validan la capacidad de pago con los ingresos y gastos declarados, por empresa
    /// y por línea. «Sí» (de fábrica) es lo de siempre: sin ingreso declarado no se aprueba y si no alcanza bloquea. «No»: la validación queda
    /// «No aplica» con el código <c>Lending.Capacity.NotValidated</c>, no bloquea ni sube de nivel, y si lo declarado no alcanza sólo lo avisa en
    /// el detalle. No toca la capacidad de descuento (libranza y nómina propia: límite legal) ni la cuota/ingreso de vivienda. (nuevo)
    /// </summary>
    public const string OriginacionValidarIngresosYGastos = "Originacion.ValidarIngresosYGastos";

    /// <summary>
    /// Decisión del dueño del 2026-12-09 (reingreso de asociados): desde cuándo se cuenta la antigüedad como asociado de quien se retiró y
    /// reingresó (la banda de tasas, los requisitos de la línea): «Reinicia» (de fábrica, lo de siempre: desde la fecha de reingreso) o
    /// «SumaPeriodos» (lo afiliado antes del retiro más lo afiliado desde el reingreso; de varios retiros sólo se conoce el último). Por empresa. (nuevo)
    /// </summary>
    public const string OriginacionAntiguedadAlReingresar = "Originacion.AntiguedadAlReingresar";

    /// <summary>Los valores de <see cref="OriginacionAntiguedadAlReingresar"/>.</summary>
    public const string AntiguedadReinicia = "Reinicia";

    /// <inheritdoc cref="AntiguedadReinicia"/>
    public const string AntiguedadSumaPeriodos = "SumaPeriodos";

    public const string ReservasDiasDeVigencia = "Reservas.DiasDeVigencia";
    public const string GirosDiasSinResultado = "Giros.DiasSinResultado";
    public const string CupoMoraMaximaParaVender = "Cupo.MoraMaximaParaVender";

    /// <summary>
    /// Decisión del dueño del 2026-11-12 («tres modos por empresa y línea»): qué pasa cuando un deudor tiene más días de mora que
    /// <see cref="CupoMoraMaximaParaVender"/> y se le quiere vender a crédito: «Bloquear» (el defecto, lo de siempre), «Advertir» (se vende si quien
    /// cobra confirma que vio la mora) o «Aprobacion» (se vende con un supervisor presente). El bloqueo automático de
    /// <see cref="BloqueosDiasDeMoraParaBloquear"/> manda sobre cualquiera de los tres. (nuevo)
    /// </summary>
    public const string CupoPoliticaDeMoraParaVender = "Cupo.PoliticaDeMoraParaVender";

    /// <summary>
    /// 2026-11-30 (pedido del dueño, COOFLOPAL): un cliente que no es asociado y no tiene cupo otorgado compra a crédito con el cupo por defecto
    /// (<see cref="CupoMontoPorDefectoDeClientes"/>) en vez de quedar «sin relación». De fábrica «No»: sin cupo no se le vende a crédito. (nuevo)
    /// </summary>
    public const string CupoClientesConCupoPorDefecto = "Cupo.ClientesConCupoPorDefecto";

    /// <summary>2026-11-30: el monto, en pesos, del cupo por defecto de los clientes; con 0 no hay cupo por defecto aunque esté encendido. (nuevo)</summary>
    public const string CupoMontoPorDefectoDeClientes = "Cupo.MontoPorDefectoDeClientes";
    public const string BloqueosDiasDeMoraParaBloquear = "Bloqueos.DiasDeMoraParaBloquear";
    public const string SegregacionIncompatibilidades = "Segregacion.Incompatibilidades";

    /// <summary>
    /// 2026-11-17 (pedido del dueño, COOFLOPAL): quien radicó una solicitud de crédito también la decide, si tiene la atribución del nivel. Apaga
    /// sólo el par fijo <c>Radicar × Decidir</c> de las solicitudes de crédito (<see cref="Segregation.ReglasDeSegregacion"/>); los demás
    /// expedientes y el voto en los órganos colegiados no cambian. De fábrica «No». (nuevo)
    /// </summary>
    public const string SegregacionQuienRadicaDecide = "Segregacion.QuienRadicaDecide";

    /// <summary>
    /// 2026-11-26 (pedido del dueño): una misma persona hace todo el proceso de un expediente de Cartera —radica, decide, vota y aplica—. Apaga
    /// la regla fija de segregación (<c>Radicar × Decidir</c>, <c>Radicar × Votar</c>, <c>Radicar × Aplicar</c>) en cualquier expediente; los
    /// pares de <c>Segregacion.Incompatibilidades</c> siguen como estén. «No» (de fábrica) es lo de siempre. (nuevo)
    /// </summary>
    public const string SegregacionUnaPersonaHaceTodo = "Segregacion.UnaPersonaHaceTodo";

    /// <summary>
    /// 2026-11-23 (pedido del dueño): qué grupos de datos de una solicitud devuelta para corregir se pueden modificar, como nombres de
    /// <c>GrupoEditableAlDevolver</c> separados por coma. Por cooperativa o por línea. De fábrica, todo (desde el 2026-11-24). (nuevo)
    /// </summary>
    public const string OriginacionGruposEditablesAlDevolver = "Originacion.GruposEditablesAlDevolver";

    /// <summary>
    /// 2026-11-25 (pedido del dueño): si una solicitud ya radicada (en decisión) se edita sin devolverla. Lo editable son los grupos de
    /// <see cref="OriginacionGruposEditablesAlDevolver"/>; se edita con motivo y con el permiso <c>Lending.Applications.EditSubmitted</c>, queda en
    /// <c>LND_CreditApplicationEdits</c> y vuelve a correr las validaciones y el enrutamiento. Por cooperativa o por línea. De fábrica, sí. (nuevo)
    /// </summary>
    public const string OriginacionEditarRadicadaSinDevolver = "Originacion.EditarRadicadaSinDevolver";

    /// <summary>
    /// 2026-11-24 (pedido del dueño): si registrar la autorización de tratamiento general o de trámite de crédito exige adjuntar el soporte
    /// firmado. De fábrica, no. La consulta y el reporte a centrales y el canal de contacto la exigen siempre (salvo la migrada): sin soporte
    /// <c>HasEvidence</c> saldría verdadero por el origen y habilitaría lo que FR-006 reserva a lo probado. (nuevo)
    /// </summary>
    public const string AutorizacionesExigenEvidencia = "Autorizaciones.ExigenEvidencia";

    /// <summary>
    /// 2026-12-21 (feature 039): qué pasa al abrir una cuenta de captación o de aportes, o al cambiar sus partes, si el titular o un cotitular no
    /// tiene autorización de tratamiento general de datos: <see cref="CuentaSinAutorizacionBloquear"/> (de fábrica, lo de siempre) o
    /// <see cref="CuentaSinAutorizacionAdvertir"/> (se abre, la
    /// respuesta lo avisa y queda en la auditoría). No toca los créditos, las centrales de riesgo ni los canales de contacto. (nuevo)
    /// </summary>
    public const string AutorizacionesCuentaSinAutorizacion = "Autorizaciones.CuentaSinAutorizacion";

    /// <summary>La cuenta no se abre ni cambia sus partes sin la autorización de tratamiento de datos. (nuevo)</summary>
    public const string CuentaSinAutorizacionBloquear = "Bloquear";

    /// <summary>La cuenta se abre, con el aviso en la respuesta y la constancia en la auditoría. (nuevo)</summary>
    public const string CuentaSinAutorizacionAdvertir = "Advertir";

    /// <summary>
    /// 2026-11-24 (pedido del dueño): si desde la página del crédito se puede <b>cambiar el plazo</b> (las cuotas) de un crédito que todavía no tiene
    /// pagos ni causación, sin novedad (<c>ChangeLoanTermCommand</c>). Por cooperativa o por línea. De fábrica, sí. (nuevo)
    /// </summary>
    public const string CreditosCambioDePlazo = "Creditos.CambioDePlazo";

    /// <summary>
    /// 2026-11-24 (pedido del dueño): el plazo de un crédito lo cambia una persona distinta de quien lo registró (quien desembolsó o vendió a
    /// crédito). De fábrica «No»: el crédito no movió plata y quien lo registró corrige su propio error. (nuevo)
    /// </summary>
    public const string SegregacionCambioDePlazoPorOtraPersona = "Segregacion.CambioDePlazoPorOtraPersona";

    /// <summary>2026-11-25 (pedido del dueño; feature 026): quien prepara una corrida de cargos masivos no la confirma (no de fábrica). (nuevo)</summary>
    public const string SegregacionCargoMasivoPorOtraPersona = "Segregacion.CargoMasivoPorOtraPersona";

    /// <summary>
    /// 2026-11-30 (pedido del dueño: COOFLOPAL numera el fondo de solidaridad de cada vehículo como el sistema anterior, <c>43-202611001310</c>): el
    /// prefijo del número de las obligaciones que nacen de una corrida de cargos masivos por vehículo del parque. El número es el prefijo, el período
    /// (aaaamm) y el lateral con ceros hasta seis dígitos (<see cref="BulkCharges.ReglasDeCargoMasivo.NumeroPorUnidad"/>). Vacío de fábrica: el
    /// consecutivo de siempre (CR-…). Por línea. (nuevo)
    /// </summary>
    public const string CargoMasivoPrefijoDelNumero = "CargoMasivo.PrefijoDelNumero";

    /// <summary>El patrón del prefijo: letras, dígitos y guiones, hasta ocho, para que el número quepa en veinte.</summary>
    public const string PatronDelPrefijoDelNumero = "^[A-Za-z0-9-]{0,8}$";

    // ------------------------------------------------------------------------------------ notas de ajuste (feature 035) --

    /// <summary>
    /// 2026-12-04 (feature 035, D1, pedido del dueño): quien registra una nota de ajuste de cartera también la aprueba y la aplica, si tiene la atribución
    /// del monto. «No» de fábrica: la aprueba otra persona (<c>Lending.Segregation.Conflict</c>). (nuevo)
    /// </summary>
    public const string AjustesUnaPersonaHaceTodo = "Ajustes.UnaPersonaHaceTodo";

    /// <summary>
    /// 2026-12-04 (feature 035, D2, FR-009): lo que una nota puede subir, nombres de <see cref="Adjustments.AumentoDeSaldo"/> separados por coma. Vacío de
    /// fábrica: sólo baja o abona. General o por línea. (nuevo)
    /// </summary>
    public const string AjustesAumentarSaldos = "Ajustes.AumentarSaldos";

    /// <summary>
    /// 2026-12-04 (feature 035, D4): lo de una persona cuadra con líneas de otra. «No» de fábrica y en esta entrega no se admite «Sí» en la revisión: su
    /// uso se revisa aparte. (nuevo)
    /// </summary>
    public const string AjustesCrucesEntrePersonas = "Ajustes.CrucesEntrePersonas";

    /// <summary>
    /// 2026-12-20 (feature 035, pedido del dueño): una nota de ajuste de cartera acepta cualquier cuenta de movimiento del plan aunque esté inactiva o no
    /// esté habilitada para el módulo Ajustes. Sigue exigiendo que sea auxiliar y no borrada, y las demás reglas de la cuenta (tercero, centro, documento).
    /// Rige el buscador, la validación del campo, la revisión, la cuenta que propone el motivo y el comprobante; sólo en las líneas de la nota, nunca en los
    /// puentes de Recaudo (<see cref="Accounting.ContextoDeReglas"/>). «No» de fábrica: las reglas de siempre. (nuevo)
    /// </summary>
    public const string AjustesCualquierCuentaDelPlan = "Ajustes.CualquierCuentaDelPlan";

    /// <summary>2026-12-04 (feature 035, FR-013): el total de la nota desde el cual se exige soporte. 0 de fábrica: siempre. (nuevo)</summary>
    public const string AjustesSoporteDesdeMonto = "Ajustes.SoporteDesdeMonto";

    /// <summary>
    /// 2026-12-08 (feature 035, entrega D, pedido del dueño): si la nota de ajuste exige el soporte adjunto por su monto (<see cref="AjustesSoporteDesdeMonto"/>).
    /// «Sí» de fábrica (nada cambia); con «No» la nota avanza sin soporte y la revisión sólo lo avisa. El motivo que exige soporte lo sigue exigiendo. (nuevo)
    /// </summary>
    public const string AjustesExigeSoporte = "Ajustes.ExigeSoporte";

    /// <summary>
    /// 2026-12-08 (feature 035, entrega D, pedido del dueño): la nota entera —sus líneas contables, sus recibos sin caja, sus saldos y lo que Cartera contabiliza de
    /// cada abono— en <b>un solo comprobante</b> del tipo <see cref="AjustesTipoDeComprobante"/>, y su anulación en un solo espejo. «No» de fábrica: el comprobante
    /// de la nota y, aparte, el de cada recibo. (nuevo)
    /// </summary>
    public const string AjustesUnSoloComprobante = "Ajustes.UnSoloComprobante";

    /// <summary>2026-12-04 (feature 035, FR-022): las líneas que admite una nota. 1.000 de fábrica. (nuevo)</summary>
    public const string AjustesMaximoDeLineas = "Ajustes.MaximoDeLineas";

    /// <summary>2026-12-04 (feature 035, FR-022): el tope técnico de <see cref="AjustesMaximoDeLineas"/> (y de lo que admite el comando). (nuevo)</summary>
    public const int AjustesTopeDeLineas = 5000;

    /// <summary>
    /// 2026-12-04 (feature 035, FR-016): el código del tipo de comprobante contable de las notas de ajuste: uno de uso «Módulo» y módulo «Ajustes de
    /// cartera» (AJU), que crea la cooperativa en Contabilidad › Tipos de comprobante. Vacío de fábrica: sin él, la nota con líneas de cuenta no se aplica.
    /// (nuevo)
    /// </summary>
    public const string AjustesTipoDeComprobante = "Ajustes.TipoDeComprobante";

    /// <summary>
    /// 2026-12-10 (pedido del dueño): las cuentas que una nota de ajuste puede <b>bajar</b> sin dinero, nombres de <see cref="Adjustments.BajaDeCuenta"/>
    /// separados por coma (<c>Aportes</c>, <c>Ahorros</c>). Vacío de fábrica: la nota no baja ninguna cuenta. General o por línea. En aportes rigen además el
    /// mínimo no reducible del asociado y, con créditos vivos, no dejarlo en cero. (nuevo)
    /// </summary>
    public const string AjustesBajarCuentas = "Ajustes.BajarCuentas";

    // ---------------------------------------------------------------------------------------------------- libranza (K2) --
    public const string LibranzaCapacidadDeDescuento = "Libranza.CapacidadDeDescuento";
    public const string LibranzaVentanaDeGiroDias = "Libranza.VentanaDeGiroDias";
    public const string LibranzaUmbralDeMoraDePagaduria = "Libranza.UmbralDeMoraDePagaduria";

    // ------------------------------------------------------------------------------------------------- castigo (K3) --
    public const string CastigoExigeDeterioroTotal = "Castigo.ExigeDeterioroTotal";
    public const string CastigoDiasMinimosDeMora = "Castigo.DiasMinimosDeMora";
    public const string CastigoGestionesMinimas = "Castigo.GestionesMinimas";

    // -------------------------------------------------------------------- cobranza, aviso previo, mensajes y canales --
    public const string CobranzaHorarioLunesAViernes = "Cobranza.HorarioLunesAViernes";
    public const string CobranzaHorarioSabado = "Cobranza.HorarioSabado";
    public const string CobranzaContactosPorDia = "Cobranza.ContactosPorDia";

    /// <summary>K4 (US12, T0943; data-model §26.8): lo que se perdona, en pesos, para dar por cumplida una promesa de pago. (nuevo)</summary>
    public const string CobranzaToleranciaDePromesa = "Cobranza.ToleranciaDePromesa";

    /// <summary>
    /// K4, bloque D (decisión del dueño del 2026-10-16): el tope del gasto de cobranza como fracción de la base del gasto (lo vencido o el capital
    /// vencido, la base de la regla de la etapa). Vacío = sin tope. (nuevo)
    /// </summary>
    public const string CobranzaTopeGastoPorcentaje = "Cobranza.TopeGasto.Porcentaje";

    /// <summary>K4, bloque D: el tope del gasto de cobranza en pesos. Vacío = sin máximo. Con los dos, rige el menor. (nuevo)</summary>
    public const string CobranzaTopeGastoValorMaximo = "Cobranza.TopeGasto.ValorMaximo";
    public const string AvisoPrevioDiasMinimos = "AvisoPrevio.DiasMinimos";
    public const string AvisoPrevioUmbralDosComunicaciones = "AvisoPrevio.UmbralDosComunicaciones";
    public const string MensajesReintentos = "Mensajes.Reintentos";
    public const string CanalesUmbralDeFallas = "Canales.UmbralDeFallas";
    public const string CentralesDiasDeVigenciaDeConsulta = "Centrales.DiasDeVigenciaDeConsulta";
    public const string ListasUmbralDeCoincidenciaDeNombre = "Listas.UmbralDeCoincidenciaDeNombre";

    // ---------------------------------------------------------------------------------------------- documentos e informes --
    public const string DocumentosFirmanteNombre = "Documentos.Firmante.Nombre";
    public const string DocumentosFirmanteCargo = "Documentos.Firmante.Cargo";
    public const string DocumentosPazYSalvoIncluyeCodeudas = "Documentos.PazYSalvoIncluyeCodeudas";
    public const string InformesRangosDeEdad = "Informes.RangosDeEdad";
    public const string InformesPuntosAlertaUsura = "Informes.PuntosAlertaUsura";

    /// <summary>
    /// K5 (US15, T0980; data-model §12.1): desde qué días de mora un crédito cuenta como cartera <b>vencida</b> en los indicadores de calidad
    /// (<c>quality</c>) y en el tablero: vencida = saldo de capital con días de mora mayores que este valor. Pendiente de validar por la contadora. (nuevo)
    /// </summary>
    public const string InformesDiasCarteraVencida = "Informes.DiasCarteraVencida";

    /// <summary>
    /// K5 (US13; decisión del dueño del 2026-10-16): qué conceptos suma el saldo al 31 de diciembre del certificado tributario, como nombres de
    /// <c>ConceptosDelSaldoCertificado</c> separados por coma (<c>Capital</c>, <c>InteresCorriente</c>, <c>InteresDeMora</c>, <c>OtrosCargos</c> y
    /// <c>MenosAnticipo</c>, que resta el anticipo). El defecto los lleva todos: el saldo de antes del parámetro. Se lee vigente el día de la emisión. (nuevo)
    /// </summary>
    public const string DocumentosCertificadoTributarioSaldoIncluye = "Documentos.CertificadoTributario.SaldoIncluye";

    /// <summary>Feature 014, US13 (T196; documentos.md §2.3, P10): el certificado tributario de captaciones incluye el saldo y la revalorización de aportes.</summary>
    public const string DocumentosCertificadoTributarioIncluyeAportes = "Documentos.CertificadoTributarioIncluyeAportes";

    /// <summary>Feature 014, US13 (T196; documentos.md §2.4): la leyenda del certificado de retención (expedición sin firma autógrafa).</summary>
    public const string DocumentosLeyendaCertificadoRetencion = "Documentos.LeyendaCertificadoRetencion";

    /// <summary>
    /// Feature 014, US13 (T196; research E175): el texto propio de la entidad que se suma a cada clase de documento de captaciones, en JSON
    /// <c>{ clase: texto }</c> (criterio del dueño: textos parametrizables por entidad).
    /// </summary>
    public const string DocumentosTextosDeCaptaciones = "Documentos.TextosDeCaptaciones";

    /// <summary>Feature 014, US13 (T196; research E175): la periodicidad de los extractos de cuenta del lote (Mensual, Trimestral, Semestral, Anual).</summary>
    public const string DocumentosPeriodicidadDeExtractos = "Documentos.PeriodicidadDeExtractos";

    /// <summary>Los lotes de documentos al titular que la tarea programada emite sola (respuesta 86 del dueño, E250); JSON, vacío = ninguno.</summary>
    public const string DocumentosLotesProgramados = "Documentos.LotesProgramados";

    /// <summary>
    /// K5 (US16, T1003; adaptadores-y-archivos.md §7.4): el código de suscriptor (fuente) de la cooperativa en cada central de riesgo, como
    /// <c>CENTRAL=código</c> separados por punto y coma (<c>DATACREDITO=123456;TRANSUNION=ABC123</c>). Va en el archivo de la central
    /// (<c>Archivo.CodigoDeSuscriptor</c>); sin el de una central, el validador lo señala como obligatorio vacío y su archivo no se genera. (nuevo)
    /// </summary>
    public const string CentralesCodigosDeSuscriptor = "Centrales.CodigosDeSuscriptor";

    /// <summary>
    /// K5 (US16; decisión del dueño del 2026-10-16): los rangos de mora del reporte a centrales por tipo de cartera (modalidad) y desde qué rango el
    /// dato es negativo, como <c>TIPO=límite,límite,…|rango</c> separados por punto y coma (<see cref="Regulatory.RangosDeMoraParaCentrales"/>). El
    /// defecto (rangos de 30 días, negativo desde el primero) reproduce el comportamiento de antes: toda mora es dato negativo. Se lee vigente al corte
    /// del archivo. (nuevo)
    /// </summary>
    public const string CentralesRangosDeMora = "Centrales.RangosDeMora";

    /// <summary>
    /// K5 (decisión del dueño del 2026-10-16): el aviso previo al reporte negativo se abre y se envía también a cada codeudor vigente del crédito, con su
    /// propia constancia, y la central reporta al codeudor con dato negativo sólo si <b>su</b> aviso está completo. En <c>false</c> (el defecto), los
    /// codeudores no reciben aviso y no se reportan con dato negativo (quedan fuera con <c>NoPriorNoticeEvidence</c>). (nuevo)
    /// </summary>
    public const string AvisoPrevioIncluirCodeudores = "AvisoPrevio.IncluirCodeudores";

    // ----------------------------------------------------------------------- feature 014: captaciones y aportes (T017) --
    // research R26, C02, C09, C26 y E10; data-model §9.1. Cada clave desde la entrega que la usa: no se ofrece ni se acepta hasta que esa
    // entrega suba CatalogoDeCartera.EntregaVigente. Los defectos son los de la spec o la investigación, sembrados pendientes de validar.

    /// <summary>Tarifa de retención sobre rendimientos de ahorro a la vista (fracción).</summary>
    public const string RetencionTarifaAhorro = "Retencion.TarifaAhorro";

    /// <summary>Tarifa de retención sobre rendimientos de CDAT (fracción).</summary>
    public const string RetencionTarifaCdat = "Retencion.TarifaCdat";

    /// <summary>Tarifa de retención del ahorro contractual (fracción). Sin valor: rige la del ahorro.</summary>
    public const string RetencionTarifaContractual = "Retencion.TarifaContractual";

    /// <summary>Tarifa de retención del ahorro permanente (fracción). Sin valor: rige la del ahorro.</summary>
    public const string RetencionTarifaPermanente = "Retencion.TarifaPermanente";

    /// <summary>Umbral diario de la retención, en UVT (R06).</summary>
    public const string RetencionUmbralDiarioUvt = "Retencion.UmbralDiarioUvt";

    /// <summary>A qué clases aplica el umbral diario (<c>WithholdingThresholdScope</c>; D10).</summary>
    public const string RetencionAlcanceDelUmbral = "Retencion.AlcanceDelUmbral";

    /// <summary>Si se descuenta el componente inflacionario al retener a la persona natural no obligada a llevar contabilidad (P27).</summary>
    public const string RetencionComponenteInflacionarioAplica = "Retencion.ComponenteInflacionarioAplica";

    /// <summary>Feature 014, US5 (T128; research E94): el redondeo de la retención y del componente inflacionario: al peso (defecto) o al centavo.</summary>
    public const string RetencionRedondeo = "Retencion.Redondeo";

    /// <summary>Tarifa del GMF (fracción; admite cero desde su eliminación).</summary>
    public const string GmfTarifa = "Gmf.Tarifa";

    /// <summary>Tope mensual exento de GMF por persona, en UVT.</summary>
    public const string GmfTopeExencionUvt = "Gmf.TopeExencionUvt";

    /// <summary>Política de exención del GMF (<c>GmfExemptionPolicy</c>; P25).</summary>
    public const string GmfPoliticaDeExencion = "Gmf.PoliticaDeExencion";

    /// <summary>Qué operaciones generan GMF (JSON; D32).</summary>
    public const string GmfHechosGeneradores = "Gmf.HechosGeneradores";

    /// <summary>Redondeo del GMF: <c>Peso</c> (defecto) o <c>Centavo</c> (feature 014, decisión del dueño del 2026-10-18, D54).</summary>
    public const string GmfRedondeo = "Gmf.Redondeo";

    /// <summary>Porcentajes del fondo de liquidez por categoría, con la tabla del Decreto 976 de 2026 y su transición (JSON).</summary>
    public const string FondoDeLiquidezPorcentajesPorCategoria = "FondoDeLiquidez.PorcentajesPorCategoria";

    // Feature 014, US15 (T216; research §24): el margen de alerta y la periodicidad del fondo de liquidez, y la medición del riesgo de liquidez (IRL y brecha),
    // todos por entidad con su vigencia; los pisos legales son valores nacionales LIMITE.

    /// <summary>Colchón sobre el requerido bajo el cual se avisa antes de faltar (fracción del requerido).</summary>
    public const string FondoDeLiquidezMargenDeAlerta = "FondoDeLiquidez.MargenDeAlerta";

    /// <summary>Cada cuánto toma el ciclo la foto del fondo y mide el riesgo: <c>Diaria</c>, <c>Semanal</c> o <c>Mensual</c>.</summary>
    public const string FondoDeLiquidezPeriodicidad = "FondoDeLiquidez.Periodicidad";

    /// <summary>
    /// Cómo se reparte entre sus titulares el saldo de una cuenta conjunta para el seguro de depósitos (respuesta 101 C del dueño, E250): <c>PartesIguales</c>
    /// (lo que se aplica mientras Fogacoop no diga otra cosa), <c>ProporcionRegistrada</c> (la de cada cotitular en la cuenta) o <c>AlTitular</c> (todo al titular).
    /// </summary>
    public const string SeguroDeDepositosRepartoDeCotitulares = "SeguroDeDepositos.RepartoDeCotitulares";

    /// <summary>Los topes en días de las bandas del IRL (JSON, p. ej. <c>[15, 30, 60, 90]</c>).</summary>
    public const string RiesgoDeLiquidezBandasIrl = "RiesgoDeLiquidez.BandasIrl";

    /// <summary>Los topes en días de las bandas de la brecha de liquidez; <c>null</c> al final es la banda abierta (JSON).</summary>
    public const string RiesgoDeLiquidezBandasDeBrecha = "RiesgoDeLiquidez.BandasDeBrecha";

    /// <summary>El IRL acumulado mínimo; por debajo, alerta (veces: 1 = 100 %).</summary>
    public const string RiesgoDeLiquidezUmbralIrl = "RiesgoDeLiquidez.UmbralIrl";

    /// <summary>El IRL al que debe volver el plan de ajuste (informativo; veces).</summary>
    public const string RiesgoDeLiquidezUmbralDePlanDeAjuste = "RiesgoDeLiquidez.UmbralDePlanDeAjuste";

    /// <summary>La fracción del ahorro a la vista que se espera retirar en la primera banda (salida no contractual).</summary>
    public const string RiesgoDeLiquidezFraccionDeRetiroALaVista = "RiesgoDeLiquidez.FraccionDeRetiroALaVista";

    /// <summary>
    /// Cómo se estima el retiro esperado del ahorro a la vista (respuesta 100 B del dueño, E250): <c>Automatico</c> (estadístico con la historia del libro cuando
    /// hay la mínima; antes, la fracción fija) o <c>PorcentajeFijo</c> (siempre la fracción fija).
    /// </summary>
    public const string RiesgoDeLiquidezRetirosALaVistaMetodo = "RiesgoDeLiquidez.RetirosALaVistaMetodo";

    /// <summary>Los días de historia del libro que hacen falta para estimar el retiro esperado con estadística.</summary>
    public const string RiesgoDeLiquidezDiasDeHistoriaDelRetiro = "RiesgoDeLiquidez.DiasDeHistoriaDelRetiro";

    /// <summary>El nivel de confianza (fracción) del máximo retiro probable del ahorro a la vista.</summary>
    public const string RiesgoDeLiquidezConfianzaDelRetiro = "RiesgoDeLiquidez.ConfianzaDelRetiro";

    /// <summary>La fracción del ahorro permanente y de los aportes que se espera retirar cada mes (salida no contractual).</summary>
    public const string RiesgoDeLiquidezFraccionMensualDeRetiroDeAportes = "RiesgoDeLiquidez.FraccionMensualDeRetiroDeAportes";

    /// <summary>
    /// Los activos líquidos que se leen de Contabilidad (respuesta 99 B del dueño, E250): JSON de <c>{ "prefijo": "11", "descuento": 0 }</c>, el prefijo del código
    /// de cuenta (disponible, inversiones negociables) y el descuento de esa clase. Vacío o <c>[]</c>: sólo cuenta el fondo de liquidez constituido.
    /// </summary>
    public const string RiesgoDeLiquidezActivosLiquidosContables = "RiesgoDeLiquidez.ActivosLiquidosContables";

    /// <summary>El índice de mora que descuenta las entradas de cartera (fracción). Vacío: sin descuento.</summary>
    public const string RiesgoDeLiquidezIndiceDeMora = "RiesgoDeLiquidez.IndiceDeMora";

    /// <summary>El descuento de cada clase de inversión del fondo para los activos líquidos netos (JSON por <c>LiquidityHoldingKind</c>).</summary>
    public const string RiesgoDeLiquidezDescuentosPorInstrumento = "RiesgoDeLiquidez.DescuentosPorInstrumento";

    /// <summary>
    /// US15 (T216; research E206): el defecto de <see cref="FondoDeLiquidezPorcentajesPorCategoria"/> —«*» el régimen general del Decreto 976 de 2026 (Sección 1)
    /// y «Plena» la madurez residual (Sección 2) con su transición—, como texto (no hay valores legales en el código: los pisos son valores nacionales).
    /// </summary>
    public const string DefectoDelFondoDeLiquidez =
        "{\"*\": {\"regimen\": \"General\", \"porcentajeDepositos\": 0.10, \"porcentajePermanenteSoloAlRetirarse\": 0.02, "
        + "\"fuente\": \"Decreto 1068 de 2015 art. 2.11.7.2.1.1 (Decreto 976 de 2026)\"}, "
        + "\"Plena\": {\"regimen\": \"PorMadurez\", \"porcentajeDepositos\": 0.10, \"porcentajePermanenteSoloAlRetirarse\": 0.05, "
        + "\"bandas\": [{\"hastaDias\": 30, \"porcentaje\": 0.10}, {\"hastaDias\": 540, \"porcentaje\": 0.05}, {\"hastaDias\": null, \"porcentaje\": 0}], "
        + "\"incluyeInteresesCausados\": true, \"incluyeInteresesPorCausar\": true, \"redencionAnticipadaEnLaPrimeraBanda\": true, "
        + "\"finDeLaTransicion\": \"2030-02-06\", \"fuente\": \"Decreto 1068 de 2015 art. 2.11.7.2.2.1 (Decreto 976 de 2026)\"}}";

    /// <summary>Techo de la cuota obligatoria de los fondos de empleados (fracción del ingreso). Vacío: rige el límite legal.</summary>
    public const string AportesTopeCuotaFondoEmpleados = "Aportes.TopeCuotaFondoEmpleados";

    /// <summary>Piso de la fracción de la cuota que va a aportes. Vacío: rige el límite legal.</summary>
    public const string AportesFraccionMinima = "Aportes.FraccionMinima";

    /// <summary>Techo de participación de una persona natural en el total de aportes. Vacío: rige el límite legal.</summary>
    public const string AportesLimiteParticipacionPersonaNatural = "Aportes.LimiteParticipacionPersonaNatural";

    /// <summary>Techo de participación de una persona jurídica en el total de aportes. Vacío: rige el límite legal.</summary>
    public const string AportesLimiteParticipacionPersonaJuridica = "Aportes.LimiteParticipacionPersonaJuridica";

    /// <summary>Mínimo irreducible de aportes de la entidad (estatutos), en pesos (FR-080).</summary>
    public const string AportesMinimoIrreducibleEntidad = "Aportes.MinimoIrreducibleEntidad";

    /// <summary>
    /// 2026-11-24 (pedido del dueño, cooperativas de transporte: un aporte por vehículo): un asociado puede tener varias cuentas de aportes vivas. Cada
    /// una se numera <c>{línea}-{usuario del documento}-{número elegido}</c>; el mínimo no reducible sigue siendo del asociado. De fábrica, sí. (nuevo)
    /// </summary>
    public const string AportesVariasCuentasPorAsociado = "Aportes.VariasCuentasPorAsociado";

    /// <summary>
    /// 2026-11-24 (pedido del dueño): de dónde sale la cuota periódica de una cuenta de aportes. «DeLaLinea» (de fábrica): la de la versión de la línea,
    /// como siempre. «DeLaCuenta»: quien abre la cuenta digita su cuota (la pantalla propone la de la línea) y su canal de pago, y quedan en la cuenta.
    /// 2026-12-01: la periodicidad es siempre la de la línea y la fecha del primer descuento se pide en los dos modos. (nuevo)
    /// </summary>
    public const string AportesOrigenDeLaCuota = "Aportes.OrigenDeLaCuota";

    /// <summary>La cuota de aportes la fija la versión de la línea.</summary>
    public const string CuotaDeLaLinea = "DeLaLinea";

    /// <summary>La cuota de aportes se digita al abrir cada cuenta.</summary>
    public const string CuotaDeLaCuenta = "DeLaCuenta";

    /// <summary>Edad desde la que el titular menor pasa a manejar su cuenta (R22).</summary>
    public const string CaptacionesMayoriaDeEdadAnios = "Captaciones.MayoriaDeEdadAnios";

    /// <summary>Orden en que se embargan las cuentas por clase (JSON; R23).</summary>
    public const string EmbargosOrdenDeCuentas = "Embargos.OrdenDeCuentas";

    /// <summary>US11 (T188): las clases de captación que protege el límite inembargable (JSON; research E156).</summary>
    public const string EmbargosClasesProtegidas = "Embargos.ClasesProtegidas";

    /// <summary>US11 (T188): las clases de captación que no se embargan por estatuto o ley (JSON; research E156).</summary>
    public const string EmbargosClasesInembargables = "Embargos.ClasesInembargables";

    /// <summary>US11 (T188): cómo se aplica el límite por autoridad (JSON; research E156).</summary>
    public const string EmbargosAplicacionDelLimite = "Embargos.AplicacionDelLimite";

    /// <summary>US11 (T188): el límite sólo protege a las personas naturales (research E156).</summary>
    public const string EmbargosLimiteSoloPersonasNaturales = "Embargos.LimiteSoloPersonasNaturales";

    /// <summary>US11 (T189): días hábiles para responder el oficio (informativo; research E157).</summary>
    public const string EmbargosDiasHabilesParaResponder = "Embargos.DiasHabilesParaResponder";

    /// <summary>US11 (T189): las plantillas de las respuestas al juzgado (JSON por clase de respuesta; research E158).</summary>
    public const string EmbargosPlantillasDeRespuesta = "Embargos.PlantillasDeRespuesta";

    /// <summary>Días hacia atrás que admite la fecha valor de una operación de cuenta (D11).</summary>
    public const string CaptacionesDiasMaximosFechaValor = "Captaciones.DiasMaximosFechaValor";

    /// <summary>Días hábiles de canje por clase de medio de recaudo (JSON; C14, FR-050).</summary>
    public const string CaptacionesDiasDeCanjePorClaseDeMedio = "Captaciones.DiasDeCanjePorClaseDeMedio";

    /// <summary>Umbral en pesos desde el que una consignación en efectivo exige la declaración de origen de fondos (FR-059).</summary>
    public const string EfectivoUmbralDeclaracion = "Efectivo.UmbralDeclaracion";

    /// <summary>Si los aportes descuentan del deterioro (FR-094, R20); junto a <see cref="RiesgoExcepcionAportesArrastre"/>.</summary>
    public const string RiesgoDescuentoAportesDeterioro = "Riesgo.DescuentoAportesDeterioro";

    /// <summary>Soportes de la entrega sin juicio de sucesión (JSON; FR-082).</summary>
    public const string FallecimientoSoportesDeEntregaSinSucesion = "Fallecimiento.SoportesDeEntregaSinSucesion";

    /// <summary>Si los saldos de cuentas abandonadas se trasladan (FR-084; confirmación de la contadora, P7).</summary>
    public const string CuentasAbandonadasTrasladoHabilitado = "CuentasAbandonadas.TrasladoHabilitado";

    /// <summary>Días de anticipación del aviso de cambio de tasa de una línea a la vista (FR-038).</summary>
    public const string CaptacionesAnticipacionAvisoCambioDeTasaDias = "Captaciones.AnticipacionAvisoCambioDeTasaDias";

    /// <summary>Plazo estatutario, en días, para devolver los aportes del asociado retirado (FR-079).</summary>
    public const string CaptacionesDiasPlazoDevolucionAportes = "Captaciones.DiasPlazoDevolucionAportes";

    /// <summary>
    /// Feature 014, US12 (T203; D13; CBCF Título I Cap. V num. 5.1: «sobre el monto promedio día/año»): la base por defecto de una decisión de asamblea,
    /// <c>AverageBalance</c> (defecto) o <c>YearEndBalance</c>; la decisión puede traer otra.
    /// </summary>
    public const string AsambleaBaseDeRevalorizacion = "Asamblea.BaseDeRevalorizacion";

    /// <summary>Feature 014, US12: el redondeo de lo que la asamblea abona o devuelve a cada asociado, <c>Peso</c> (defecto) o <c>Centavo</c>.</summary>
    public const string AsambleaRedondeo = "Asamblea.Redondeo";

    /// <summary>
    /// Feature 014, US12 (Decreto 3081 de 1990 art. 1): la serie del valor nacional <c>IPC</c> que limita la revalorización (defecto <c>ANUAL</c>: la variación
    /// de enero a diciembre del ejercicio).
    /// </summary>
    public const string AsambleaSerieDelIpc = "Asamblea.SerieDelIpc";

    /// <summary>Feature 014, US12: el destino por defecto de los excedentes distribuidos, <c>Contributions</c> (defecto), <c>Savings</c> o <c>Payment</c>.</summary>
    public const string AsambleaDestinoDeExcedentes = "Asamblea.DestinoDeExcedentes";

    /// <summary>Feature 014, US12: la clase de aporte en que se capitalizan los excedentes, <c>Ordinary</c> (defecto) o <c>Extraordinary</c>.</summary>
    public const string AsambleaClaseDeAporteDeExcedentes = "Asamblea.ClaseDeAporteDeExcedentes";

    /// <summary>
    /// Feature 014, US12 (FR-044): si la amortización deja fuera a quien tiene créditos vivos (los aportes son su garantía), <c>true</c> por defecto.
    /// </summary>
    public const string AsambleaAmortizacionExcluyeDeudores = "Asamblea.AmortizacionExcluyeDeudores";

    /// <summary>
    /// Respuesta 89 B del dueño (E260): el concepto de retención en la fuente que se practica sobre la revalorización de aportes y los retornos cooperativos
    /// (su nombre o código, el que la cooperativa y el tributarista definan). Vacío (el defecto): no se retiene nada.
    /// </summary>
    public const string AsambleaRetencionConcepto = "Asamblea.Retencion.Concepto";

    /// <summary>Respuesta 89 B (E260): la tarifa de la retención sobre la revalorización de aportes, como fracción. Vacío: no se retiene.</summary>
    public const string AsambleaRetencionTarifaRevalorizacion = "Asamblea.Retencion.TarifaRevalorizacion";

    /// <summary>Respuesta 89 B (E260): la tarifa de la retención sobre los retornos cooperativos (los excedentes), como fracción. Vacío: no se retiene.</summary>
    public const string AsambleaRetencionTarifaExcedentes = "Asamblea.Retencion.TarifaExcedentes";

    /// <summary>
    /// Respuesta 89 B (E260): la base mínima, en UVT, desde la que se retiene lo que recibe un asociado (con la UVT que rige el día de la aplicación). Vacío o
    /// cero: sin base mínima.
    /// </summary>
    public const string AsambleaRetencionBaseMinimaUvt = "Asamblea.Retencion.BaseMinimaUvt";

    /// <summary>Días sin cobrar desde los que lo devuelto pasa a no reclamados (FR-081).</summary>
    public const string CaptacionesDiasParaNoReclamados = "Captaciones.DiasParaNoReclamados";

    /// <summary>
    /// Feature 014, US14 (T208; FR-084; research §23): cuántos días antes de que una cuenta pase a inactiva se avisa al titular (plantilla <c>PREINACTIV</c>).
    /// Vacío o cero: sin aviso previo.
    /// </summary>
    public const string CaptacionesDiasDeAvisoPrevioDeInactividad = "Captaciones.DiasDeAvisoPrevioDeInactividad";

    /// <summary>
    /// Feature 014, US14 (T209; FR-084; Ley 1777 de 2016 art. 2 como referencia): los días sin movimiento del titular desde los que el saldo de una cuenta
    /// inactiva pasa a no reclamados, sólo con <see cref="CuentasAbandonadasTrasladoHabilitado"/>.
    /// </summary>
    public const string CuentasAbandonadasDiasSinMovimiento = "CuentasAbandonadas.DiasSinMovimiento";

    /// <summary>
    /// Feature 014, US7 (T182; FR-074; research §19): los días calendario que una cuota del ahorro contractual puede llegar después de su vencimiento sin
    /// contar como atrasada para la tolerancia de la línea (el descuento de Nómina o de la pagaduría se aplica unos días después del fin del período).
    /// </summary>
    public const string CaptacionesDiasDeGraciaDeCuotaContractual = "Captaciones.DiasDeGraciaDeCuotaContractual";

    /// <summary>
    /// Feature 014 (decisión del dueño del 2026-10-18, D41): de qué fondos sale primero el cruce al retiro del asociado —<c>AportesPrimero</c> (defecto) o
    /// <c>AhorrosPrimero</c>—, según los estatutos.
    /// </summary>
    public const string CaptacionesOrdenDeFondosAlRetiro = "Captaciones.OrdenDeFondosAlRetiro";

    /// <summary>
    /// Feature 014 (D46): la causa del retiro de la Cartera → el código del catálogo de motivos de retiro de Asociados (<c>COR_WithdrawalReasons.LegacyCode</c>),
    /// en JSON <c>{ "Voluntary": "VOL", "Exclusion": "EXC", "Death": "FAL", "Other": "OTR" }</c>. Lo que no se mapea deja el motivo vacío en Asociados.
    /// </summary>
    public const string CaptacionesMotivosDeRetiroDeAsociados = "Captaciones.MotivosDeRetiroDeAsociados";

    /// <summary>
    /// Feature 014 (D44): los correos adicionales que reciben el aviso del reverso tardío de un pago del cruce al retiro (separados por coma o punto y coma),
    /// además de la gerencia y la revisoría fiscal.
    /// </summary>
    public const string CaptacionesDestinatariosReversoTardio = "Captaciones.DestinatariosReversoTardio";

    /// <summary>
    /// 2026-12-03 (pedido del dueño): aprobar o negar el retiro del asociado exige el punto del acta cerrada del órgano (consejo o junta). Con
    /// «No», quien tenga el permiso <c>Lending.MembershipWithdrawals.Approve</c> lo decide sin acta (el acta, si se indica, se sigue validando). De fábrica
    /// «Sí»: lo de siempre. (nuevo)
    /// </summary>
    public const string CaptacionesRetiroExigeActa = "Captaciones.RetiroExigeActa";

    /// <summary>
    /// Decisión del dueño del 2026-10-18: la periodicidad del formato de cartera del SICSES es <b>informativa</b> y la decide la entidad según su
    /// calendario. Los meses de corte en que la cooperativa reporta, separados por coma (<c>3,6,9,12</c> si reporta trimestral); vacío, los del
    /// documento <c>TiposDeOrganizacion</c> para su tipo y nivel. Sólo alimenta el aviso del plazo y la advertencia de mes fuera de la periodicidad:
    /// nada se bloquea por ella. (nuevo)
    /// </summary>
    public const string SicsesMesesDeCorte = "Sicses.MesesDeCorte";

    /// <summary>
    /// Decisión del dueño del 2026-10-18: los días calendario de plazo para entregar el SICSES desde el fin del mes cortado, propios de la entidad;
    /// vacío, los del documento <c>TiposDeOrganizacion</c> (con sus plazos especiales). Con valor, rige para todo corte y los plazos especiales del
    /// documento no se aplican. Informativo, como <see cref="SicsesMesesDeCorte"/>. (nuevo)
    /// </summary>
    public const string SicsesDiasDePlazo = "Sicses.DiasDePlazo";

    /// <summary>Forma de <see cref="SicsesMesesDeCorte"/>: meses del 1 al 12 separados por coma.</summary>
    public const string PatronDeMesesDeCorte = @"^(1[0-2]|[1-9])(,(1[0-2]|[1-9]))*$";

    /// <summary>Forma de <see cref="CentralesCodigosDeSuscriptor"/>.</summary>
    public const string PatronDeCodigosDeSuscriptor = @"^[A-Z0-9_]{1,20}=[A-Za-z0-9-]{1,20}(;[A-Z0-9_]{1,20}=[A-Za-z0-9-]{1,20})*$";

    /// <summary>Forma de un horario de cobranza: <c>HH:mm-HH:mm</c>.</summary>
    public const string PatronDeHorario = @"^([01]\d|2[0-3]):[0-5]\d-([01]\d|2[0-3]):[0-5]\d$";

    private const ParameterScopeKind General = ParameterScopeKind.None;
    private const ParameterScopeKind Linea = ParameterScopeKind.CreditLine;
    private const ParameterScopeKind TipoDeHecho = ParameterScopeKind.LendingFactType;

    public static IReadOnlyList<DefinicionDeParametro> Definiciones { get; } =
    [
        // ------------------------------------------------------------------------------------ pagos, mora y causación --
        Entero(Modulo, PagosDiasMaximosFechaValor,
            "Días hacia atrás que admite la fecha valor de un pago registrado en pantalla. No rige para los pagos sin interacción cuya "
            + "fecha valor fija la norma: Nómina y, desde K2, la pagaduría con referencia (enmienda A9).",
            "5", K1, General),
        Texto(PagosFirmezaDiasPorClaseDeMedio,
            "Días hábiles de firmeza por clase de medio de recaudo, en JSON { clase: días } con «*» para las demás (D23).",
            "{\"*\": 10, \"InternalOffset\": 0}", K1, patron: @"(?s)^\s*\{.*\}\s*$") with { PendienteDeValidar = PendienteContadora },
        // 2026-11-16 (pedido del dueño): el interés de la cuota en curso al pagar antes de su vencimiento, por empresa y por línea.
        // 2026-11-24 (feature 025, fase 5, D3): se presenta como «¿Devuelve los días no corridos al cancelar?»; los valores no cambian.
        Eleccion(Modulo, PagosInteresesAlPagarAntesDelVencimiento,
            "¿Devuelve los días no corridos al cancelar? Sí («Corrido»): cobra el interés causado día a día hasta la fecha de pago y devuelve lo que no "
            + "corrió del período causado. No («CuotaCompleta»): cobra completo el interés de la cuota en curso (por período calendario, el del tramo "
            + "causado). Dentro del tope legal del prepago sin penalidad y en vivienda siempre se devuelven.",
            [InteresesCorridos, InteresesDeLaCuotaCompleta], InteresesCorridos, K1, General, Linea),
        // 2026-11-26 (pedido del dueño): el descuento de intereses por pago anticipado en caja, por empresa y por línea.
        NumeroDecimal(Modulo, PagosDescuentoPorPagoAnticipado,
            "Fracción del interés de cada cuota anticipada que la cooperativa descuenta en caja, de 0 a 1 (0.2222 = 22.22 %; 0 = sin descuento). Se ofrece "
            + "sólo por cuotas completas de períodos que no han empezado y con el crédito al día después del recibo; el cajero decide si lo aplica. La "
            + "cuota entra completa a Cartera: el descuento lo asume la cooperativa en la cuenta del rol «Descuento por pago anticipado» de Recaudo.",
            "0", K1, General, Linea) with
        {
            Minimo = 0m, Maximo = 1m,
        },
        // 2026-12-01 (pedido del dueño): sólo la modalidad «Anticipo» deja anticipo, por empresa y por línea.
        SiNo(Modulo, PagosAnticipoSoloConModalidadAnticipo,
            "¿Sólo la modalidad «Anticipo» deja anticipo? Sí: «Cuota del período», «Valor libre» y «Cuota específica» abonan de una vez a las cuotas "
            + "siguientes aunque no hayan vencido —el capital y el interés que la causación ya reconoció, en orden de cuota y con la prelación de rubros— y el "
            + "saldo baja en el momento; lo que el valor no alcanza queda pendiente en su cuota. No: lo que no ha vencido queda como anticipo y se aplica el "
            + "día del vencimiento. Rige para los pagos desde su vigencia: los ya aplicados no cambian.",
            false, K1, General, Linea),
        // 2026-11-27 (feature 028, D4): la cuota ya enviada a la pagaduría en una cancelación en caja, por empresa y por línea.
        Eleccion(Modulo, PagosCuotaEnviadaAlCancelar,
            "¿Una cancelación en caja cobra la cuota ya enviada a la pagaduría o a la nómina propia? «Incluir»: la cancela entera, como siempre. "
            + "«Excluir»: propone cancelar todo menos esa cuota, que queda tal como se envió y la paga la pagaduría. «Preguntar»: el cajero elige. "
            + "La caja siempre avisa que la cuota está enviada.",
            [CuotaIncluir, CuotaExcluir, CuotaPreguntar], CuotaIncluir, K1, General, Linea),
        // 2026-11-27 (feature 028): la recogida de créditos y productos en el desembolso.
        Eleccion(Modulo, RecogidaCuotaCausada,
            "¿Qué se recoge de la cuota causada del crédito que se recoge? «Incluir»: todo, incluida la cuota causada, como siempre. «Excluir»: todo "
            + "menos la cuota causada, que queda tal como se envió a la pagaduría o a la nómina y se paga por su canal. «Preguntar»: el asesor elige "
            + "por crédito. Rige la línea del crédito que se recoge.",
            [CuotaIncluir, CuotaExcluir, CuotaPreguntar], CuotaIncluir, K1, General, Linea),
        Eleccion(Modulo, RecogidaInteresesProporcionales,
            "¿Se cobran o devuelven los intereses proporcionales a la fecha de la recogida? «ComoAlCancelar»: lo que diga «¿Devuelve los días no "
            + "corridos al cancelar?», como siempre. «Si»: se devuelve el interés ya causado de los días que faltan, o se cobra el de los días que no "
            + "se han causado. «No»: se cobra completo el interés de la cuota en curso. En vivienda y dentro del tope legal del prepago siempre se "
            + "cobra el proporcional. Rige la línea del crédito que se recoge.",
            [ProporcionalesComoAlCancelar, ProporcionalesSi, ProporcionalesNo], ProporcionalesComoAlCancelar, K1, General, Linea),
        Texto(RecogidaProductosAdmitidos,
            "Qué productos y de qué forma recoge un crédito nuevo, como «Producto:modo,modo;Producto:modo». Productos y modos: Creditos (Total, "
            + "Parcial), Aportes (Cuotas, Abono), AhorroALaVista (Abono), AhorroPermanente (Abono), AhorroContractual (Cuotas) y "
            + "FacturasComerciales (Total, Parcial). De fábrica, sólo créditos, total o parcial. Rige la línea del crédito nuevo.",
            Payoffs.ProductosAdmitidos.Defecto, K1, patron: Payoffs.ProductosAdmitidos.Patron)
            with { AmbitosAdmitidos = [General, Linea] },
        Eleccion(Modulo, RecogidaAlDesembolsar,
            "Al desembolsar, ¿se recoge lo de ahora o lo proyectado en la solicitud? «Recalcular»: lo de ahora, como siempre; la pantalla muestra la "
            + "diferencia con lo proyectado. «MantenerLoProyectado»: lo proyectado, topado en lo que cancela; si no alcanza, el producto queda con el "
            + "saldo que falta. Rige la línea del crédito nuevo.",
            [AlDesembolsarRecalcular, AlDesembolsarMantenerLoProyectado], AlDesembolsarRecalcular, K1, General, Linea),
        NumeroDecimal(Modulo, RecogidaToleranciaDeDiferencia,
            "Diferencia, en pesos, entre lo proyectado en la solicitud y lo que se recoge al desembolsar desde la cual el desembolso se bloquea y pide "
            + "devolver la solicitud para corregirla. Vacía: nunca bloquea; la diferencia sólo se avisa y quien desembolsa la reconoce.",
            "", K1, General) with
        {
            AdmiteVacio = true, Minimo = 0m,
        },
        Eleccion(Modulo, RecogidaGiroPosteriorDeCreditoRecogido,
            "¿Qué se hace con lo que la pagaduría gira después por un crédito que ya se recogió? «SaldoDeLaPagaduria»: queda como saldo de la "
            + "pagaduría, como siempre. «AlCreditoNuevo»: se aplica al crédito que lo recogió. «AFavorDelAsociado»: queda como saldo a favor del "
            + "asociado.",
            [GiroPosteriorSaldoDeLaPagaduria, GiroPosteriorAlCreditoNuevo, GiroPosteriorAFavorDelAsociado], GiroPosteriorSaldoDeLaPagaduria, K1, General),
        // 2026-11-16 (pedido del dueño): el orden de los rubros en que un pago cubre lo que debe un crédito, por empresa.
        Texto(PagosPrelacionDeRubros,
            "Orden en que un pago cubre los rubros de los créditos, separados por coma: Seguro, Administracion, Interes (mora y corriente), "
            + "GastosDeCobranza, OtrosCargos, CuotasExtras (el capital de las cuotas con prima) y Capital. Los que no nombre van antes del capital "
            + "(si nombra sólo uno de Seguro y Administracion, el otro va a su lado). Rige para los pagos desde su vigencia: los ya aplicados no cambian.",
            Payments.OrdenDeRubros.Defecto, K1, patron: Payments.OrdenDeRubros.Patron),
        NumeroDecimal(Modulo, MoraToleranciaDeSaldoVencido,
            "Saldo vencido, en pesos, por debajo del cual el crédito no se considera en mora.", "0", K1, General, Linea),
        SiNo(Modulo, MoraSobreIntereses,
            "Se causa mora sobre los intereses vencidos, si la norma lo permite. Nunca en vivienda.", false, K1, General) with
        {
            LimitesLegales = [CatalogoDeLimitesLegales.MoraSobreInteresesPermitida],
        },
        SiNo(Modulo, CausacionContinuaTrasFallecimiento,
            "La causación sigue después del fallecimiento del deudor hasta que se resuelva el crédito.", true, K1, General, Linea),
        // 2026-11-16 (pedido del dueño; feature 024): la tasa general de mora, con vigencia y sin vigencias hacia atrás.
        NumeroDecimal(Modulo, MoraTasaGeneral,
            "Tasa de mora de la empresa, efectiva anual como fracción (0.30 = 30 %). Desde su vigencia reemplaza la mora de la línea en todos los "
            + "créditos, también los ya desembolsados, siempre topada en la usura del día. Vacía: rige la de la línea. No admite vigencias con fecha "
            + "pasada ni en un día ya causado.", "", K1, General) with
        {
            AdmiteVacio = true, Maximo = 1m,
        },
        // 2026-11-16 (pedido del dueño; feature 024): automática o manual, por concepto, la contabilización de lo causado.
        Eleccion(Modulo, CausacionModoInteresCorriente,
            "Cómo pasa a contabilidad el interés corriente causado: «Automatica» cada noche, como siempre; «Manual» se causa igual pero queda "
            + "esperando hasta que lo contabilice el proceso de causación o un lote manual de Cartera.",
            [CausacionAutomatica, CausacionManual], CausacionAutomatica, K1, General),
        Eleccion(Modulo, CausacionModoInteresDeMora,
            "Cómo pasa a contabilidad el interés de mora causado: «Automatica» cada noche, como siempre; «Manual» se causa igual pero queda "
            + "esperando hasta que lo contabilice el proceso de causación o un lote manual de Cartera.",
            [CausacionAutomatica, CausacionManual], CausacionAutomatica, K1, General),
        Eleccion(Modulo, CausacionModoSeguro,
            "Cómo pasa a contabilidad el seguro causado: «Automatica» cada noche, como siempre; «Manual» se causa igual pero queda esperando "
            + "hasta que lo contabilice el proceso de causación o un lote manual de Cartera.",
            [CausacionAutomatica, CausacionManual], CausacionAutomatica, K1, General),
        // 2026-11-16 (pedido del dueño; feature 024, fase 2): la administración, separada del seguro.
        Eleccion(Modulo, CausacionModoAdministracion,
            "Cómo pasa a contabilidad la cuota de administración causada: «Automatica» cada noche, como siempre; «Manual» se causa igual pero queda "
            + "esperando hasta que lo contabilice el proceso de causación o un lote manual de Cartera.",
            [CausacionAutomatica, CausacionManual], CausacionAutomatica, K1, General),
        // 2026-11-16 (pedido del dueño; feature 024, fase 4): el reconocimiento al inicio del ciclo, por empresa y por línea, y contra qué se reconoce.
        Eleccion(Modulo, CausacionMomento,
            "Cuándo se reconoce la cuota del período: «Diaria» reconoce lo causado cada noche, como siempre; «InicioDelCiclo» reconoce el primer día del período "
            + "(o al correr el proceso de causación, con el concepto en «Manual») lo que la cuota va a causar hasta su vencimiento —interés, seguro y "
            + "administración; la mora nunca—, y la causación de cada día lo consume. El cálculo de intereses no cambia.",
            [CausacionDiaria, CausacionAlInicioDelCiclo], CausacionDiaria, K1, General, Linea) with { PendienteDeValidar = PendienteContadora },
        // 2026-11-24 (feature 025, fase 5): el período de la cuota, por empresa y por línea.
        Eleccion(Modulo, CausacionPeriodo,
            "Qué cuota pertenece a cada período: «CicloDeLaCuota» (como siempre: del vencimiento anterior al suyo) o «PeriodoCalendario»: el tramo del "
            + "calendario (mes; quincena 1-15 y 16-fin; década 1-10, 11-20 y 21-fin; semana) que contiene su vencimiento. Con él la cuota se reconoce el "
            + "primer día de su tramo, el proceso por rango toma las que vencen en el rango, la caja ofrece la que vence en el tramo en curso y un abono "
            + "cubre primero lo causado del tramo. El monto de la cuota no cambia.",
            [PeriodoCicloDeLaCuota, PeriodoCalendario], PeriodoCicloDeLaCuota, K1, General, Linea) with { PendienteDeValidar = PendienteContadora },
        Eleccion(Modulo, CausacionInicioDelCicloReconocimiento,
            "Contra qué se reconoce la cuota al inicio del ciclo: «IngresoDiferido» la pasa al ingreso día a día con la causación; «IngresoDirecto» la lleva "
            + "toda al ingreso (el seguro, a su cuenta por pagar) el día del reconocimiento. Rige para lo que se reconozca desde su vigencia.",
            [ReconocimientoIngresoDiferido, ReconocimientoIngresoDirecto], ReconocimientoIngresoDiferido, K1, General)
            with { PendienteDeValidar = PendienteContadora },
        // 2026-12-13 (pedido del dueño): hasta dónde reconoce el proceso manual por período calendario.
        Eleccion(Modulo, CausacionInicioDelCicloReconocerHasta,
            "Hasta dónde reconoce el proceso «Reconocer la cuota del período» (líneas por período calendario): «VencimientoDeLaCuota» reconoce cada cuota que "
            + "vence en el rango hasta su vencimiento; «FinDelRango» reconoce además lo que la cuota siguiente causa hasta el último día del rango, así queda "
            + "contabilizado todo el rango el día del proceso. Lo reconocido y no causado se devuelve en el siguiente reconocimiento o al cancelar.",
            [ReconocerHastaElVencimiento, ReconocerHastaElFinDelRango], ReconocerHastaElVencimiento, K1, General, Linea)
            with { PendienteDeValidar = PendienteContadora },
        Eleccion(Modulo, CausacionModoOtrosRubros,
            "Cómo pasa a contabilidad lo causado de los otros rubros (hoy, la corrección monetaria de los créditos en UVR): «Automatica» cada "
            + "noche, como siempre; «Manual» se causa igual pero queda esperando hasta que lo contabilice el proceso de causación o un lote manual.",
            [CausacionAutomatica, CausacionManual], CausacionAutomatica, K1, General),

        // -------------------------------------------------------------------------------------------- riesgo y cierres --
        Eleccion(Modulo, RiesgoReglaMesesFaltantes,
            "Cómo se completan los meses de historial que faltan para la pérdida esperada (se usa desde K6a).",
            ["MayorObservada", "DelCorte", "Fija"], "MayorObservada", K1, General) with { PendienteDeValidar = PendienteContadora },
        Entero(Modulo, RiesgoMesesFaltantesDiasFijos,
            "Días de mora con que se completan los meses de historial que faltan si la regla de meses faltantes es «Fija». Sin valor; "
            + "obligatoria con esa regla.", "", K6a, General) with
        {
            AdmiteVacio = true, Minimo = 0m,
            PendienteDeValidar = "Sin valor: la cooperativa lo fija si elige la regla «Fija» (pregunta E9 de la contadora).",
        },
        Entero(Modulo, RiesgoDiaLimiteCierre, "Día del mes siguiente hasta el que se puede cerrar el mes de cartera.", "10", K1, General)
            with { Minimo = 1, Maximo = 28 },
        SiNo(Modulo, RiesgoCierreProgramado, "El cierre mensual corre solo el día límite si nadie lo ordenó antes.", false, K1, General),
        Eleccion(Modulo, RiesgoRedondeoDeterioro, "Redondeo del deterioro calculado.", ["Centavo", "Peso"], "Centavo", K1, General),
        SiNo(Modulo, RiesgoCalificacionDiariaConArrastre,
            "La calificación diaria aplica el arrastre entre créditos del mismo deudor.", true, K1, General),
        SiNo(Modulo, RiesgoExcepcionAportesArrastre,
            "Los créditos cubiertos con aportes se exceptúan del arrastre. Forzado en «false» mientras rija D19.", false, K1, General),
        NumeroDecimal(Modulo, ConcentracionLimiteIndividual,
            "Límite de concentración individual, como fracción del patrimonio técnico. Vacío: rige el límite legal.", "", K1, General) with
        {
            AdmiteVacio = true, Maximo = 1m,
            LimitesLegales = [CatalogoDeLimitesLegales.ConcentracionIndividual],
            PendienteDeValidar = PendienteLimite,
        },
        NumeroDecimal(Modulo, ConcentracionLimiteIndividualConGarantia,
            "Límite de concentración individual con garantía admisible, como fracción del patrimonio técnico. Vacío: rige el límite legal.",
            "", K1, General) with
        {
            AdmiteVacio = true, Maximo = 1m,
            LimitesLegales = [CatalogoDeLimitesLegales.ConcentracionIndividualConGarantia],
            PendienteDeValidar = PendienteLimite,
        },

        // ------------------------------------------------------------------------------------------------- contabilidad --
        Eleccion(Modulo, ContabilidadModoDePaso,
            "Cómo pasan los hechos de Cartera a contabilidad. El defecto por tipo de hecho (D8, T56: por lotes los de causación, "
            + "deterioro, reclasificación y reverso de cierre; en línea el resto) lo propone la semilla de tipos de hecho; sin "
            + "contabilidad iniciada no pasa.",
            ["EnLinea", "PorLotes", "NoPasa"], "EnLinea", K1, General, TipoDeHecho) with { SelladoAlConfirmar = true },
        Eleccion(Modulo, ContabilidadGranularidad, "Cómo se resume el comprobante de un lote de hechos.",
            ["PorDia", "PorDiaYSucursal", "PorHecho"], "PorDia", K1, General, TipoDeHecho),
        Eleccion(Modulo, ContabilidadDisparadorDeLote,
            "Qué dispara el lote contable: una hora, el fin de la causación (los de causación) o el cierre de cartera (los del cierre).",
            ["Hora", "FinDeCausacion", "CierreDeCartera"], "FinDeCausacion", K1, General, TipoDeHecho),
        new DefinicionDeParametro
        {
            Modulo = Modulo, Clave = ContabilidadHoraDeLote,
            Descripcion = "Hora del lote contable, sólo con el disparador «Hora». Vacío: sin hora.",
            Tipo = TipoDeParametro.Time, DefectoSeguro = string.Empty, AdmiteVacio = true, DisponibleDesde = K1,
            AmbitosAdmitidos = [General, TipoDeHecho],
        },
        Eleccion(Modulo, ContabilidadPoliticaSinRespuesta,
            "Qué pasa si la validación previa contable no responde a tiempo. «Bloquear» sólo muerde en las operaciones de pantalla "
            + "de Cartera (desembolso, novedad, condonación, castigo); en el contrato, el consumidor y los procesos se confirma con "
            + "pendiente (A8 tocó sólo la falta de regla).",
            ["ConfirmarConPendiente", "Bloquear"], "ConfirmarConPendiente", K1, General),
        Eleccion(Modulo, ContabilidadFaltaDeRegla,
            "Qué pasa cuando la evaluación contable encuentra un hallazgo (falta la regla, la cuenta o un dato). «Bloquear» detiene "
            + "todo (A8, respuesta del dueño del 2026-10-14): la pantalla no confirma, el contrato rechaza el pago (Nómina no aprueba), "
            + "la venta de Comercial queda en reproceso y el proceso detiene su tanda y alerta. «Advertir» confirma y alerta. "
            + "Arranca en «Bloquear» (decisión del dueño del 2026-10-14).",
            ["Advertir", "Bloquear"], "Bloquear", K1, General, TipoDeHecho),
        Entero(Modulo, ContabilidadValidacionPreviaSegundos, "Segundos que espera la validación previa contable.", "3", K1, General)
            with { Minimo = 1m, Maximo = 30m },
        Eleccion(Modulo, ContabilidadDisminucionDeDeterioro,
            "Cómo se contabiliza una disminución del deterioro: primero contra el gasto del mismo ejercicio o toda a recuperación.",
            ["MismoEjercicioPrimero", "TodoARecuperacion"], "MismoEjercicioPrimero", K1, General) with { PendienteDeValidar = PendienteContadora },
        Entero(Modulo, ContabilidadIndicadoresVigenciaMeses, "Meses de vigencia de los indicadores regulatorios calculados.", "6", K1, General)
            with { Minimo = 1m },
        SiNo(Modulo, ContabilidadDiferirComisiones,
            "Diferir comisiones y costos de originación (FR-017). Ninguna entrega lo implementa todavía: sólo se admite «false».",
            false, K1, General) with { PendienteDeValidar = "Pregunta C10 a la contadora (decisiones-transversales §5); defecto FR-017." },
        // 2026-11-16 (pedido del dueño; feature 024): la causación en un comprobante por concepto.
        SiNo(Modulo, ContabilidadCausacionSeparadaPorConcepto,
            "Contabiliza la causación separada por concepto: corriente, mora, seguro, administración y demás rubros, cada uno en su propio comprobante, con el "
            + "tipo que se elija en «Tipos de comprobante de Cartera». «No»: un comprobante por día con todo, como siempre.", false, K1, General),

        // ---------------------------------------------------------------- originación, cupos, reservas, giros, bloqueos --
        Entero(Modulo, OriginacionDiasVigenciaDeAprobacion, "Días que dura una aprobación de crédito sin desembolsar.", "30", K1, General, Linea)
            with { Minimo = 1m, PendienteDeValidar = PendienteContadora },
        // 2026-11-23 (pedido del dueño): no validar ingresos y gastos en las solicitudes, por empresa y por línea.
        SiNo(Modulo, OriginacionValidarIngresosYGastos,
            "Las solicitudes de crédito validan la capacidad de pago con los ingresos y gastos declarados. Con «No» la solicitud se radica, se analiza "
            + "y se aprueba aunque no tenga ingresos ni gastos, y si los declarados no alcanzan sólo se avisa. No cambia la capacidad de descuento de la "
            + "libranza y la nómina propia ni la relación cuota/ingreso de vivienda, que son límites legales: un crédito que se paga por nómina sigue "
            + "pidiendo el ingreso mensual neto del solicitante, y sin él la capacidad de descuento bloquea.",
            true, K1, General, Linea),
        // 2026-12-09 (decisión del dueño, reingreso de asociados): la antigüedad de quien se retiró y reingresó, por empresa.
        Eleccion(Modulo, OriginacionAntiguedadAlReingresar,
            "Desde cuándo cuenta la antigüedad como asociado de quien se retiró y reingresó (banda de tasas y requisitos de las líneas). "
            + "«Reinicia»: desde la fecha de reingreso. «SumaPeriodos»: lo afiliado hasta el retiro más lo afiliado desde el reingreso; si se retiró "
            + "varias veces, sólo cuenta el último retiro.",
            [AntiguedadReinicia, AntiguedadSumaPeriodos], AntiguedadReinicia, K1, General),
        Entero(Modulo, ReservasDiasDeVigencia, "Días que dura una reserva de cupo para una venta a crédito.", "5", K1, General)
            with { Minimo = 1m, PendienteDeValidar = PendienteContadora },
        Entero(Modulo, GirosDiasSinResultado, "Días sin resultado del giro antes de alertar.", "3", K1, General)
            with { Minimo = 1m, PendienteDeValidar = PendienteContadora },
        // Decisión del dueño del 2026-11-12: la tolerancia y la política de la mora para vender, por empresa y por línea.
        Entero(Modulo, CupoMoraMaximaParaVender,
            "Días de mora con los que todavía se vende a crédito sin más trámite. Con más días rige la política de mora para vender (0: con cualquier "
            + "mora rige la política).", "0", K1, General, Linea)
            with { Minimo = 0m, PendienteDeValidar = PendienteContadora },
        Eleccion(Modulo, CupoPoliticaDeMoraParaVender,
            "Qué pasa si el deudor tiene más días de mora que los que se toleran para vender a crédito: «Bloquear» no vende, «Advertir» vende si quien "
            + "cobra confirma que vio la mora y «Aprobacion» vende con la aprobación de un supervisor presente. El bloqueo automático por días de mora "
            + "manda sobre los tres.",
            ["Bloquear", "Advertir", "Aprobacion"], "Bloquear", K1, General, Linea) with { PendienteDeValidar = PendienteContadora },
        // 2026-11-30 (pedido del dueño, COOFLOPAL): el cupo por defecto de los clientes, para no otorgarlo a mano a cada cliente nuevo.
        SiNo(Modulo, CupoClientesConCupoPorDefecto,
            "Un cliente que no es asociado y no tiene cupo otorgado compra a crédito con el cupo por defecto: el monto de «Cupo.MontoPorDefectoDeClientes» "
            + "menos lo que ya debe. Un cupo otorgado a la persona manda sobre el de defecto. Con «No», al cliente sin cupo no se le vende a crédito. "
            + "La mora, los bloqueos y la autorización de datos se siguen revisando.",
            false, K1, General),
        NumeroDecimal(Modulo, CupoMontoPorDefectoDeClientes,
            "Monto, en pesos, del cupo por defecto de los clientes sin cupo otorgado. Sólo rige si «Cupo.ClientesConCupoPorDefecto» está en «Sí»; "
            + "con 0 no hay cupo por defecto.",
            "0", K1, General) with { Minimo = 0m },
        Entero(Modulo, BloqueosDiasDeMoraParaBloquear, "Días de mora desde los que se bloquea al deudor.", "30", K1, General)
            with { Minimo = 1m, PendienteDeValidar = PendienteContadora },
        Texto(SegregacionIncompatibilidades,
            "Pares de acciones que una misma persona no puede hacer sobre el mismo expediente, en JSON "
            + "[{ \"a\": acción, \"b\": acción, \"activo\": true|false }] (Radicar, Analizar, Decidir, Votar, Desembolsar, "
            + "AnularOrdenDeGiro, ArmarLoteDeCastigo, AplicarCastigo, CargarMigracion, AceptarDiferencias, Aplicar, EditarRadicada). Por defecto (F6, T0290) "
            + "Decidir × Desembolsar activo y sugeridos inactivos Analizar × Decidir, Desembolsar × AnularOrdenDeGiro, "
            + "ArmarLoteDeCastigo × AplicarCastigo y CargarMigracion × AceptarDiferencias.",
            "[{\"a\": \"Decidir\", \"b\": \"Desembolsar\", \"activo\": true}, {\"a\": \"Analizar\", \"b\": \"Decidir\", \"activo\": false}, {\"a\": \"Desembolsar\", \"b\": \"AnularOrdenDeGiro\", \"activo\": false}, {\"a\": \"ArmarLoteDeCastigo\", \"b\": \"AplicarCastigo\", \"activo\": false}, {\"a\": \"CargarMigracion\", \"b\": \"AceptarDiferencias\", \"activo\": false}]", K1, patron: @"(?s)^\s*\[.*\]\s*$")
            with { PermisoAdicional = PermisoDeSegregacion },
        SiNo(Modulo, SegregacionQuienRadicaDecide,
            "Quien radicó una solicitud de crédito también la decide, si tiene la atribución del nivel: para cooperativas donde una sola persona "
            + "atiende el crédito de principio a fin. Con «No», otra persona la decide (regla de segregación de funciones). No cambia los cupos, las "
            + "novedades, las captaciones ni el voto en el comité o el consejo.",
            false, K1, General)
            with { PermisoAdicional = PermisoDeSegregacion },
        // 2026-11-26 (pedido del dueño): una sola persona hace todo el proceso de cada expediente de Cartera.
        SiNo(Modulo, SegregacionUnaPersonaHaceTodo,
            "Una misma persona puede hacer todo el proceso de un expediente de Cartera: radicar, decidir, votar en el comité o el consejo y aplicar "
            + "(solicitudes, cupos, novedades, condonaciones, captaciones), y aprobar el proceso de causación que pidió poner en firme (presente con su "
            + "llave o su código). Para cooperativas donde una sola persona atiende todo. Con «No», quien "
            + "radica no decide, no vota ni aplica lo suyo. No cambia los pares de Segregacion.Incompatibilidades.",
            false, K1, General)
            with { PermisoAdicional = PermisoDeSegregacion },

        Texto(OriginacionGruposEditablesAlDevolver,
            "Qué se puede corregir en una solicitud devuelta para corregir o, si se permite, en una radicada sin devolverla, separado por coma: "
            + "Condiciones (monto, cuotas, fechas), Linea, "
            + "Oficina, Destino, FormaDePago, Seguros, Capacidad (ingresos y gastos del solicitante), Codeudores, Recogidas, ExcepcionDePolitica, "
            + "PreferenciaDeAbono, Documentos y Garantias. El solicitante nunca cambia. De fábrica, todo.",
            Origination.GruposEditablesAlDevolver.Defecto, K1, patron: Origination.GruposEditablesAlDevolver.Patron)
            with { AmbitosAdmitidos = [General, Linea], OpcionesMultiples = Origination.GruposEditablesAlDevolver.Nombres },
        SiNo(Modulo, OriginacionEditarRadicadaSinDevolver,
            "Una solicitud ya radicada (en decisión) se edita sin devolverla: quien tenga el permiso cambia lo que deja «qué se puede corregir», con "
            + "motivo; el cambio queda registrado y se vuelven a correr las validaciones y el enrutamiento. Con «No», hay que devolverla para corregirla.",
            true, K1, General, Linea),
        SiNo(Modulo, AutorizacionesExigenEvidencia,
            "Registrar la autorización de tratamiento general o de trámite de crédito de un titular exige adjuntar el soporte firmado (el "
            + "formato o la grabación). Con «No» se registran sin él. La consulta y el reporte a centrales y el canal de contacto lo exigen siempre.",
            false, K1, General),
        Eleccion(Modulo, AutorizacionesCuentaSinAutorizacion,
            "Qué hacer al abrir una cuenta de ahorro, un CDAT o una cuenta de aportes, o al cambiar sus partes, si al titular o a un cotitular le falta la "
            + "autorización de tratamiento de datos: «Bloquear» no la abre hasta registrarla; «Advertir» la abre, lo avisa en la pantalla y lo deja en la "
            + "auditoría, y la autorización queda por registrar. No cambia los créditos, las centrales de riesgo ni los canales de contacto.",
            [CuentaSinAutorizacionBloquear, CuentaSinAutorizacionAdvertir], CuentaSinAutorizacionBloquear, K1, General),
        SiNo(Modulo, CreditosCambioDePlazo,
            "Desde la página del crédito se puede cambiar el plazo (el número de cuotas) de un crédito que todavía no tiene pagos ni causación: el "
            + "plan se recalcula con las cuotas nuevas y queda como una versión nueva. No es una novedad. Con «No», el plazo sólo cambia con una novedad.",
            true, K1, General, Linea),
        SiNo(Modulo, SegregacionCambioDePlazoPorOtraPersona,
            "El plazo de un crédito sin pagos ni causación lo cambia una persona distinta de quien lo registró (quien desembolsó o vendió a crédito). "
            + "Con «No», quien lo registró también puede corregirlo.",
            false, K1, General)
            with { PermisoAdicional = PermisoDeSegregacion },
        // 2026-11-25 (pedido del dueño; feature 026): la segregación de los cargos masivos.
        SiNo(Modulo, SegregacionCargoMasivoPorOtraPersona,
            "Una corrida de cargos masivos la confirma una persona distinta de quien la preparó. Con «No», quien la preparó también puede confirmarla.",
            false, K1, General)
            with { PermisoAdicional = PermisoDeSegregacion },
        // 2026-11-30 (pedido del dueño): el número de las obligaciones de una corrida por vehículo del parque.
        Texto(CargoMasivoPrefijoDelNumero,
            "Prefijo del número de las obligaciones que nacen de una corrida de cargos masivos por vehículo del parque. El número es el prefijo, el "
            + "período (año y mes) y el lateral del vehículo con ceros hasta seis dígitos: con «43-», el lateral 246 en diciembre de 2026 es "
            + "43-202612000246. Un número que ya existe no se vuelve a cargar. Vacío: el consecutivo de siempre. Hasta ocho letras, dígitos o guiones. "
            + "Rige la línea del cargo.",
            "", K1, patron: PatronDelPrefijoDelNumero, admiteVacio: true)
            with { AmbitosAdmitidos = [General, Linea] },

        // 2026-12-04 (feature 035, pedido del dueño): las notas de ajuste de cartera.
        SiNo(Modulo, AjustesUnaPersonaHaceTodo,
            "Quien registra una nota de ajuste de cartera también la aprueba y la aplica, si tiene la atribución del monto (siguen rigiendo el monto "
            + "máximo de su permiso y el segundo factor, y la auditoría lo marca). Con «No», la aprueba otra persona.",
            false, K1, General)
            with { PermisoAdicional = PermisoDeSegregacion },
        Texto(AjustesAumentarSaldos,
            "Qué puede subir una nota de ajuste de cartera, separado por coma: Capital, Interes, Mora, Seguro, Otros (de un crédito), Aportes y Ahorros "
            + "(consignar sin dinero), SaldoAFavor y Anticipos (crearlos). Vacío: la nota sólo baja o abona. Rige la línea del producto.",
            "", K1, patron: Adjustments.AumentosDeSaldo.Patron, admiteVacio: true)
            with { AmbitosAdmitidos = [General, Linea], OpcionesMultiples = Adjustments.AumentosDeSaldo.Nombres, PermisoAdicional = PermisoDeSegregacion },
        SiNo(Modulo, AjustesCrucesEntrePersonas,
            "Lo de una persona en una nota de ajuste cuadra con líneas de otra persona (pasar valor de un asociado a otro). Con «Sí» basta que cuadre la nota "
            + "y lo que no cuadra por persona sólo se avisa. Con «No», cada persona cuadra sola.",
            false, K1, General)
            with { PermisoAdicional = PermisoDeSegregacion },
        SiNo(Modulo, AjustesCualquierCuentaDelPlan,
            "Ajustes: aceptar cualquier cuenta del plan. Una nota de ajuste de cartera usa cualquier cuenta auxiliar del plan aunque esté inactiva o no "
            + "esté habilitada para el módulo Ajustes: en el buscador, al revisar, en la cuenta que propone el motivo y en el comprobante. Siguen rigiendo "
            + "las demás reglas de la cuenta (tercero, centro de costo, documento). Con «No», sólo cuentas activas y habilitadas para Ajustes.",
            false, K1, General)
            with { PermisoAdicional = PermisoDeSegregacion },
        NumeroDecimal(Modulo, AjustesSoporteDesdeMonto,
            "Total de la nota de ajuste, en pesos, desde el cual se exige adjuntar el soporte. Cero: siempre. El motivo puede exigirlo aunque no alcance.",
            "0", K1, General) with
        {
            Minimo = 0m,
        },
        SiNo(Modulo, AjustesExigeSoporte,
            "La nota de ajuste exige adjuntar el soporte desde el monto de «Ajustes.SoporteDesdeMonto». Con «No» la nota avanza sin soporte y la revisión "
            + "sólo lo avisa; un motivo que exige soporte lo sigue exigiendo.",
            true, K1, General),
        SiNo(Modulo, AjustesUnSoloComprobante,
            "La nota de ajuste se contabiliza en un solo comprobante (el de «Ajustes.TipoDeComprobante»): sus cuentas contables, sus recibos sin caja, sus saldos "
            + "a favor y lo que Cartera contabiliza de cada abono, con el puente a la vista y en cero. Su anulación, en un solo espejo. Con «No», el comprobante de "
            + "la nota y, aparte, el de cada recibo.",
            false, K1, General),
        Entero(Modulo, AjustesMaximoDeLineas,
            "Líneas que admite una nota de ajuste de cartera. Un archivo más grande se parte en varias notas.", "1000", K1, General) with
        {
            Minimo = 1m, Maximo = AjustesTopeDeLineas,
        },
        Texto(AjustesBajarCuentas,
            "Qué cuentas puede bajar una nota de ajuste de cartera sin dinero, separado por coma: Aportes y Ahorros. El valor que se baja va a otra línea de la "
            + "misma persona (un crédito, otra cuenta, un concepto o una cuenta contable). En aportes, nunca deja al asociado bajo el mínimo no reducible ni, si tiene "
            + "créditos vivos, en cero. Vacío: la nota no baja ninguna cuenta. Rige la línea de la cuenta.",
            "", K1, patron: Adjustments.BajasDeCuenta.Patron, admiteVacio: true)
            with { AmbitosAdmitidos = [General, Linea], OpcionesMultiples = Adjustments.BajasDeCuenta.Nombres, PermisoAdicional = PermisoDeSegregacion },
        Texto(AjustesTipoDeComprobante,
            "Código del tipo de comprobante contable de las notas de ajuste de cartera: uno de uso «Módulo» y módulo «Ajustes de cartera», que crea la "
            + "cooperativa en Contabilidad › Tipos de comprobante. Vacío: una nota con líneas de cuenta no se aplica.",
            "", K1, patron: "^[A-Za-z0-9]{0,10}$", admiteVacio: true),

        // ------------------------------------------------------------------------------------------------ libranza (K2) --
        NumeroDecimal(Modulo, LibranzaCapacidadDeDescuento,
            "Fracción del salario o pensión, tras los descuentos de ley, que admite la libranza. Vacío: rige el límite legal.", "", K2, General) with
        {
            AdmiteVacio = true, Maximo = 1m,
            LimitesLegales = [CatalogoDeLimitesLegales.LibranzaCapacidadDescuento],
            PendienteDeValidar = PendienteLimite,
        },
        Entero(Modulo, LibranzaVentanaDeGiroDias, "Días que tiene la pagaduría para girar lo descontado.", "3", K2, General) with
        {
            Minimo = 1m,
            LimitesLegales = [CatalogoDeLimitesLegales.LibranzaVentanaGiroDias],
            PendienteDeValidar = PendienteContadora,
        },
        Entero(Modulo, LibranzaUmbralDeMoraDePagaduria,
            "Días de mora de la pagaduría desde los que se reporta. Sin valor hasta cotejar la Circular Básica Contable y Financiera "
            + "antes de K2 (C71): vacío, rige el límite legal cuando se registre.", "", K2, General) with
        {
            AdmiteVacio = true,
            LimitesLegales = [CatalogoDeLimitesLegales.LibranzaUmbralMoraPagaduria],
            PendienteDeValidar = "Sin valor hasta que el dueño coteje la Circular Básica Contable y Financiera antes de K2 (C71).",
        },

        // --------------------------------------------------------------------------------------------- castigo (K3) --
        // US14 (T0910; FR-095): la política de castigo de la cooperativa, que evalúa RequisitosDeCastigo junto con lo que exige la norma.
        SiNo(Modulo, CastigoExigeDeterioroTotal,
            "El castigo exige que el deterioro individual del último cierre cubra todo el saldo del crédito.", true, K3, General) with
        {
            PendienteDeValidar = "Defecto propuesto (exigir el deterioro total), sembrado pendiente de validar por el dueño y la contadora.",
        },
        Entero(Modulo, CastigoDiasMinimosDeMora,
            "Días de mora mínimos para castigar un crédito. Vacío: no se exige altura mínima.", "", K3, General) with
        {
            AdmiteVacio = true, Minimo = 0m,
            PendienteDeValidar = "Sin valor hasta que el dueño lo fije: mientras esté vacío, el castigo no exige altura mínima.",
        },
        Entero(Modulo, CastigoGestionesMinimas,
            "Gestiones de cobranza registradas mínimas para castigar. Mientras no exista el registro de gestiones (K4), las acredita el informe motivado.",
            "0", K3, General) with
        {
            Minimo = 0m,
            PendienteDeValidar = "Cero hasta K4: sin registro de gestiones, el informe motivado acredita que se agotaron.",
        },

        // ---------------------------------------------------------------- cobranza, aviso previo, mensajes y canales --
        Texto(CobranzaHorarioLunesAViernes,
            "Franja de contacto de cobranza de lunes a viernes (HH:mm-HH:mm), dentro del techo legal. Informativo en K1; se aplica en K4.",
            "07:00-19:00", K1, patron: PatronDeHorario) with
        {
            LimitesLegales = [CatalogoDeLimitesLegales.CobranzaHoraInicioLunesAViernes, CatalogoDeLimitesLegales.CobranzaHoraFinLunesAViernes],
        },
        Texto(CobranzaHorarioSabado,
            "Franja de contacto de cobranza el sábado (HH:mm-HH:mm), dentro del techo legal. Informativo en K1; se aplica en K4.",
            "08:00-15:00", K1, patron: PatronDeHorario) with
        {
            LimitesLegales = [CatalogoDeLimitesLegales.CobranzaHoraInicioSabado, CatalogoDeLimitesLegales.CobranzaHoraFinSabado],
        },
        Entero(Modulo, CobranzaContactosPorDia,
            "Contactos de cobranza por día con el mismo deudor, dentro del techo legal. Informativo en K1; se aplica en K4.", "1", K1, General) with
        {
            Minimo = 1m,
            LimitesLegales = [CatalogoDeLimitesLegales.CobranzaContactosDia],
        },
        NumeroDecimal(Modulo, CobranzaToleranciaDePromesa,
            "Valor, en pesos, que se perdona para dar por cumplida una promesa de pago: la promesa se cumple si lo pagado llega a lo prometido menos "
            + "esta tolerancia. Se sella en la promesa al registrarla.", "0", K4, General) with
        {
            Minimo = 0m,
            PendienteDeValidar = "Defecto de data-model §26.8 (sin tolerancia), sembrado pendiente de validar por el dueño y la contadora (T0962).",
        },
        NumeroDecimal(Modulo, CobranzaTopeGastoPorcentaje,
            "Tope del gasto de cobranza como fracción (de 0 a 1) de la base del gasto: lo vencido o el capital vencido, según la regla de "
            + "la etapa. Ninguna regla de etapa puede tener una tarifa mayor y el gasto propuesto se recorta a él. Vacío: sin tope.", "", K4, General) with
        {
            AdmiteVacio = true, Minimo = 0m, Maximo = 1m,
            PendienteDeValidar = "Sin valor (sin tope) hasta que el dueño y la contadora lo fijen (decisión del dueño del 2026-10-16, K4 bloque D).",
        },
        NumeroDecimal(Modulo, CobranzaTopeGastoValorMaximo,
            "Tope del gasto de cobranza en pesos por gasto propuesto. Con el porcentaje, rige el menor. Vacío: sin valor máximo.", "", K4, General) with
        {
            AdmiteVacio = true, Minimo = 0m,
            PendienteDeValidar = "Sin valor (sin máximo) hasta que el dueño y la contadora lo fijen (decisión del dueño del 2026-10-16, K4 bloque D).",
        },
        Entero(Modulo, AvisoPrevioDiasMinimos, "Días calendario mínimos entre el aviso previo y el reporte negativo.", "20", K4, General) with
        {
            LimitesLegales = [CatalogoDeLimitesLegales.AvisoPrevioDias],
        },
        NumeroDecimal(Modulo, AvisoPrevioUmbralDosComunicaciones,
            "Saldo de la obligación, en veces el SMMLV, hasta el cual (inferior o igual) el aviso previo exige dos comunicaciones en días distintos "
            + "(Ley 2157 de 2021); por encima basta una. Vacío: rige el límite legal.", "", K4, General) with
        {
            AdmiteVacio = true,
            LimitesLegales = [CatalogoDeLimitesLegales.AvisoPrevioUmbralSmmlv],
            PendienteDeValidar = PendienteLimite,
        },
        Entero(Modulo, MensajesReintentos, "Reintentos de un mensaje al deudor que no salió.", "3", K1, General),
        Entero(Modulo, CanalesUmbralDeFallas, "Fallas seguidas de un canal externo antes de abrir el circuito.", "5", K1, General)
            with { Minimo = 1m },
        Entero(Modulo, CentralesDiasDeVigenciaDeConsulta, "Días que vale una consulta a centrales de riesgo.", "30", K1, General, Linea)
            with { Minimo = 1m },
        NumeroDecimal(Modulo, ListasUmbralDeCoincidenciaDeNombre,
            "Similitud mínima (de 0 a 1) para que un nombre cuente como coincidencia en listas restrictivas.", "0.90", K1, General)
            with { Maximo = 1m },

        // ------------------------------------------------------------------------------------------ documentos e informes --
        Texto(DocumentosFirmanteNombre,
            "Nombre de quien firma los documentos de Cartera. Mientras falte, emitir responde Lending.Document.SignerMissing.",
            "", K1, admiteVacio: true),
        Texto(DocumentosFirmanteCargo,
            "Cargo de quien firma los documentos de Cartera. Mientras falte, emitir responde Lending.Document.SignerMissing.",
            "", K1, admiteVacio: true),
        SiNo(Modulo, DocumentosPazYSalvoIncluyeCodeudas, "El paz y salvo incluye los créditos donde la persona es codeudora.", false, K1, General),
        Texto(InformesRangosDeEdad,
            "Límites de los rangos de edad de la cartera, en días y en orden creciente, separados por coma.",
            "30,60,90,180,360", K1, patron: @"^\d{1,4}(,\d{1,4})*$"),
        NumeroDecimal(Modulo, InformesPuntosAlertaUsura,
            "Puntos de tasa efectiva anual bajo la usura desde los que se alerta.", "2.0", K1, General)
            with { PendienteDeValidar = PendienteContadora },
        Entero(Modulo, InformesDiasCarteraVencida,
            "Días de mora desde los que un crédito cuenta como cartera vencida en los indicadores de calidad y el tablero (más de este número).",
            "30", K5, General) with { Minimo = 0m, PendienteDeValidar = PendienteContadora },
        Texto(DocumentosCertificadoTributarioSaldoIncluye,
            "Conceptos que suma el saldo al 31 de diciembre del certificado tributario, separados por coma: Capital, InteresCorriente, InteresDeMora, "
            + "OtrosCargos (seguros, gastos de cobranza y otros cargos) y MenosAnticipo (resta el anticipo). El defecto los lleva todos.",
            SaldoDelCertificadoTributario.Defecto, K5, patron: SaldoDelCertificadoTributario.Patron)
            with { OpcionesMultiples = SaldoDelCertificadoTributario.Nombres },
        // Feature 014, US13 (T196; documentos.md §2.3, §2.4; research E175): los documentos al titular de captaciones.
        SiNo(Modulo, DocumentosCertificadoTributarioIncluyeAportes,
            "El certificado tributario de captaciones incluye el saldo de aportes al 31 de diciembre y la revalorización abonada en el año.", false, K8, General) with
        {
            PendienteDeValidar = "P10: la contadora decide si los aportes van en el certificado tributario de captaciones.",
        },
        Texto(DocumentosLeyendaCertificadoRetencion,
            "Leyenda del certificado de retención en la fuente sobre rendimientos financieros.",
            "Certificado expedido por computador, sin firma autógrafa, según el artículo 1.6.1.12.12 del Decreto 1625 de 2016 (DUR tributario). "
            + "Se expide conforme al artículo 381 del Estatuto Tributario.", K8) with
        {
            PendienteDeValidar = "Texto estándar con la norma citada (research §21): la contadora lo ajusta.",
        },
        Texto(DocumentosTextosDeCaptaciones,
            "Texto propio de la cooperativa que se suma, como leyenda, a cada clase de documento de captaciones y aportes, en JSON { clase: texto } con "
            + "las clases AccountStatement, AccountBalanceCertificate, DepositTaxCertificate, WithholdingCertificate, TermDepositTitle, "
            + "ContributionCertificate, ContributionClearance, MembershipWithdrawalSettlement y GarnishmentResponse.",
            "{}", K8, patron: @"(?s)^\s*\{.*\}\s*$"),
        Texto(DocumentosPeriodicidadDeExtractos,
            "Periodicidad de los extractos de cuenta que emite el lote: Mensual, Trimestral, Semestral o Anual. Informativa: el lote se corre a pedido.",
            "Mensual", K8, patron: "^(Mensual|Trimestral|Semestral|Anual)$") with
        {
            PendienteDeValidar = "Defecto mensual: cada cooperativa la fija según su reglamento de ahorro.",
        },
        Texto(DocumentosLotesProgramados,
            "Los lotes de documentos al titular que se emiten solos cada año o cada mes, en JSON: [{ \"clase\": \"AccountStatement\", \"dia\": 5 }, "
            + "{ \"clase\": \"DepositTaxCertificate\", \"mes\": 3, \"dia\": 1 }]. Sin «mes» corre el «dia» de cada mes; la clase es AccountStatement, "
            + "DepositTaxCertificate o WithholdingCertificate. Vacío o [] = no se programa nada (el lote se sigue lanzando a mano). Un documento ya emitido no se repite.",
            "[]", K8, patron: @"(?s)^\s*\[.*\]\s*$") with
        {
            PendienteDeValidar = "Sin lotes programados por defecto: cada cooperativa elige los días según su reglamento (respuesta 86 del dueño).",
        },
        Texto(CentralesCodigosDeSuscriptor,
            "Código de suscriptor de la cooperativa en cada central de riesgo, como CENTRAL=código separados por punto y coma "
            + "(DATACREDITO=123456;TRANSUNION=ABC123). Sin el de una central, su archivo no se genera.",
            string.Empty, K5, patron: PatronDeCodigosDeSuscriptor, admiteVacio: true),
        Texto(CentralesRangosDeMora,
            "Rangos de mora del reporte a centrales por tipo de cartera (modalidad) y desde qué rango el dato es negativo: TIPO=límite,límite,…|rango "
            + "separados por punto y coma, con * para los tipos que no se nombran (*=30,60,90,120,150,180|1;VIVIENDA=60,120,180|1). El rango 1 va de 1 "
            + "al primer límite, el último queda abierto; por debajo del rango negativo la obligación se reporta en mora con sus días reales, sin marca "
            + "negativa. La altura de mora reportada sale del rango.",
            Regulatory.RangosDeMoraParaCentrales.Defecto, K5, patron: Regulatory.RangosDeMoraParaCentrales.Patron) with
        {
            PendienteDeValidar = "Defecto propuesto (rangos de 30 días, negativo desde el primero: toda mora es dato negativo, como antes del parámetro), "
                                 + "pendiente de validar por el dueño y la contadora (decisión del dueño del 2026-10-16).",
        },
        Texto(SicsesMesesDeCorte,
            "Meses de corte en que la cooperativa reporta el formato de cartera del SICSES, separados por coma (3,6,9,12 si reporta trimestral). "
            + "Vacío: los del documento de tipos de organización para su tipo y nivel. Es informativo: sólo avisa el plazo; no bloquea nada.",
            string.Empty, K5, patron: PatronDeMesesDeCorte, admiteVacio: true),
        Entero(Modulo, SicsesDiasDePlazo,
            "Días calendario de plazo para entregar el SICSES desde el fin del mes cortado, propios de la cooperativa. Vacío: los del documento de "
            + "tipos de organización (con sus plazos especiales). Es informativo: sólo avisa el plazo; no bloquea nada.", "", K5, General) with
        {
            AdmiteVacio = true, Minimo = 1m,
        },
        SiNo(Modulo, AvisoPrevioIncluirCodeudores,
            "El aviso previo al reporte negativo se abre y se envía también a cada codeudor del crédito, con su propia constancia; la central reporta al "
            + "codeudor con dato negativo sólo si su aviso está completo. En «false», los codeudores no se reportan con dato negativo.", false, K5, General),

        // --------------------------------------------------------------- feature 014: captaciones y aportes (T017) --
        // Retención en la fuente sobre rendimientos (R06).
        NumeroDecimal(Modulo, RetencionTarifaAhorro,
            "Tarifa de retención en la fuente sobre los rendimientos del ahorro a la vista, como fracción (0.07 = 7 %).", "0.07", K8, General, Linea) with
        {
            Maximo = 1m, PendienteDeValidar = "Defecto de data-model §9.1 (DUR 1625 de 2016, tarifa residual), pendiente de validar por la contadora.",
        },
        NumeroDecimal(Modulo, RetencionTarifaCdat,
            "Tarifa de retención en la fuente sobre los rendimientos del CDAT, como fracción (0.04 = 4 %).", "0.04", K9, General, Linea) with
        {
            Maximo = 1m,
            PendienteDeValidar = "Defecto de data-model §9.1 (DUR 1625 de 2016 art. 1.2.4.2.83; Decreto 572 de 2025), pendiente de validar por la contadora.",
        },
        NumeroDecimal(Modulo, RetencionTarifaContractual,
            "Tarifa de retención del ahorro contractual, como fracción. Vacío: rige la del ahorro a la vista.", "", K9, General, Linea) with
        {
            AdmiteVacio = true, Maximo = 1m, PendienteDeValidar = "Sin valor (DUR 1625 de 2016): lo fija la contadora.",
        },
        NumeroDecimal(Modulo, RetencionTarifaPermanente,
            "Tarifa de retención del ahorro permanente, como fracción. Vacío: rige la del ahorro a la vista.", "", K8, General, Linea) with
        {
            AdmiteVacio = true, Maximo = 1m, PendienteDeValidar = "Sin valor (DUR 1625 de 2016): lo fija la contadora.",
        },
        NumeroDecimal(Modulo, RetencionUmbralDiarioUvt,
            "Umbral diario de la retención, en UVT: si ningún día del período lo alcanza no se retiene; si alguno lo alcanza, la base es todo el período.",
            "0.055", K8, General) with
        {
            PendienteDeValidar = "Defecto de data-model §9.1 (DUR 1625 de 2016 art. 1.2.4.2.6), pendiente de validar por la contadora.",
        },
        Eleccion(Modulo, RetencionAlcanceDelUmbral,
            "A qué clases de captación aplica el umbral diario de la retención.",
            ["AllDepositClasses", "ExceptTermDeposit", "None"], "ExceptTermDeposit", K8, General) with
        {
            PendienteDeValidar = "Defecto D10 de la spec (el CDAT retiene sin umbral, pregunta P2), pendiente de validar por la contadora.",
        },
        SiNo(Modulo, RetencionComponenteInflacionarioAplica,
            "Al retener a una persona natural no obligada a llevar contabilidad se descuenta el componente inflacionario vigente.", true, K8, General) with
        {
            PendienteDeValidar = "Defecto P27 de la spec (Estatuto Tributario; Decreto 898 de 2026), pendiente de validar por la contadora.",
        },
        // Fase 8 de la feature 014 (US5, research E94): el redondeo de la retención es un defecto configurable por cooperativa, como el del GMF (D54).
        Eleccion(Modulo, RetencionRedondeo, "Redondeo de la retención en la fuente sobre rendimientos y del componente inflacionario: al peso o al centavo.",
            ["Peso", "Centavo"], "Peso", K8, General) with
        {
            PendienteDeValidar = "Defecto al peso, mitad hacia arriba (investigación §3.6: 8,702 sobre 488,088), pendiente de validar por la contadora.",
        },

        // Gravamen a los movimientos financieros (R07).
        NumeroDecimal(Modulo, GmfTarifa,
            "Tarifa del GMF como fracción (0.004 = 4 por mil). Admite cero: desde esa vigencia no se calcula.", "0.004", K8, General) with
        {
            Maximo = 1m, PendienteDeValidar = "Defecto de data-model §9.1 (Estatuto Tributario art. 872), pendiente de validar por la contadora.",
        },
        NumeroDecimal(Modulo, GmfTopeExencionUvt,
            "Tope mensual exento del GMF por persona, en UVT, en la cuenta marcada.", "350", K8, General) with
        {
            PendienteDeValidar = "Defecto de data-model §9.1 (Estatuto Tributario art. 879 num. 1), pendiente de validar por la contadora.",
        },
        Eleccion(Modulo, GmfPoliticaDeExencion,
            "Cómo se aplica la exención del GMF: una cuenta marcada por persona, un tope por titular o no aplica.",
            ["SingleMarkedAccount", "PerHolderLimit", "NotApplicable"], "SingleMarkedAccount", K8, General) with
        {
            PendienteDeValidar = "Defecto P25 de la spec (Estatuto Tributario art. 881-1), pendiente de validar por la contadora.",
        },
        Texto(GmfHechosGeneradores,
            "Qué operaciones generan GMF, en JSON { \"gravados\": [...], \"exentos\": [...] } con las operaciones de la Cartera (D32).",
            "{\"gravados\": [\"Withdrawal\", \"TransferToOtherHolder\", \"TransferBetweenDemandAndTermDeposit\", \"TermDepositRedemptionToAccount\", \"Cancellation\", \"DirectDebit\", \"DeceasedDelivery\", \"UnclaimedPayment\"], \"exentos\": [\"TransferBetweenSameHolderSavings\"]}",
            K8, patron: @"(?s)^\s*\{.*\}\s*$") with
        {
            PendienteDeValidar = "Defecto D32 de la spec (Estatuto Tributario arts. 871 y 879 num. 14; Oficio DIAN 2787 de 2019) y el débito automático gravado "
                + "como un retiro (D54, 2026-10-18), y la entrega por fallecimiento y el pago de no reclamados gravados como un retiro (respuesta 97, "
                + "2026-10-21), pendientes de validar por la contadora.",
        },
        // Decisión del dueño del 2026-10-18 (feature 014, D54): el redondeo al peso es un defecto configurable por cooperativa.
        Eleccion(Modulo, GmfRedondeo, "Redondeo del GMF calculado: al peso o al centavo.", ["Peso", "Centavo"], "Peso", K8, General) with
        {
            PendienteDeValidar = "Defecto al peso (E81 de la feature 014), pendiente de validar por la contadora.",
        },

        // Fondo de liquidez (R25).
        // US15 (T216; research §24, E206): la tabla nace con los defectos del Decreto 976 de 2026 (antes vacía): «*» = régimen general (Sección 1: básica,
        // intermedia, fondos de empleados y mutuales) y «Plena» = madurez residual (Sección 2) con la transición de 42 meses. Cada entidad la ajusta con su
        // vigencia; los pisos legales (LIMITE FONDO_LIQUIDEZ_*) la acotan.
        Texto(FondoDeLiquidezPorcentajesPorCategoria,
            "Reglas del fondo de liquidez por categoría de la entidad (la del perfil regulatorio; «*» para las demás), en JSON: régimen General o PorMadurez, "
            + "porcentaje de los depósitos y del ahorro permanente sólo retirable al desvincularse, bandas de madurez residual, intereses en la base y fin de "
            + "la transición.",
            DefectoDelFondoDeLiquidez, K11, patron: @"(?s)^\s*\{.*\}\s*$") with
        {
            PendienteDeValidar = "Defectos del Decreto 1068 de 2015 con el Decreto 976 de 2026 (10 % y 2 % en el régimen general; 10 %, 5 % y 0 % por madurez "
                + "en la categoría plena, permanente sólo al retiro al 5 %, fin de la transición el 2030-02-06), pendientes de validar por la contadora contra el "
                + "Diario Oficial y las instrucciones de la Supersolidaria.",
        },
        NumeroDecimal(Modulo, FondoDeLiquidezMargenDeAlerta,
            "Colchón sobre el requerido: si el constituido no lo supera, se avisa antes de faltar (fracción del requerido; cero sin aviso previo).", "0.05",
            K11, General) with
        {
            Minimo = 0m, Maximo = 1m, PendienteDeValidar = "Defecto de 5 % (research §24): política interna de la entidad.",
        },
        Eleccion(Modulo, FondoDeLiquidezPeriodicidad,
            "Cada cuánto toma el ciclo diario la foto del fondo de liquidez y mide el riesgo de liquidez (el último día de la semana o del mes).",
            ["Diaria", "Semanal", "Mensual"], "Semanal", K11, General) with
        {
            PendienteDeValidar = "Defecto semanal: la Circular Básica Contable y Financiera (Título IV, Capítulo III, Anexo 1) pide calcular el IRL al menos "
                + "cada semana y el fondo se verifica sobre el cierre del mes; la entidad decide cuándo reporta.",
        },
        Eleccion(Modulo, SeguroDeDepositosRepartoDeCotitulares,
            "Cómo se reparte entre sus titulares el saldo de una cuenta conjunta para medir lo asegurado: PartesIguales, ProporcionRegistrada o AlTitular.",
            ["PartesIguales", "ProporcionRegistrada", "AlTitular"], "PartesIguales", K11, General) with
        {
            PendienteDeValidar = "Defecto de partes iguales mientras Fogacoop no regule las cuentas conjuntas (respuesta 101 C del dueño): se cambia con vigencia al saber su regla.",
        },
        Texto(RiesgoDeLiquidezBandasIrl, "Topes en días de las bandas del indicador de riesgo de liquidez (IRL), en JSON.", "[15, 30, 60, 90]", K11,
            patron: @"^\s*\[[\d\s,]+\]\s*$") with
        {
            PendienteDeValidar = "Defecto de las cuatro bandas del Anexo 1 del Capítulo III del Título IV de la Circular Básica Contable y Financiera.",
        },
        Texto(RiesgoDeLiquidezBandasDeBrecha,
            "Topes en días de las bandas de la brecha de liquidez, en JSON; un null al final es la banda abierta.", "[30, 60, 90, 180, 270, 360, null]", K11,
            patron: @"^\s*\[[\d\s,nul]+\]\s*$") with
        {
            PendienteDeValidar = "Defecto de las siete bandas del Anexo 3 del Capítulo III del Título IV de la Circular Básica Contable y Financiera.",
        },
        NumeroDecimal(Modulo, RiesgoDeLiquidezUmbralIrl, "IRL acumulado mínimo (veces: 1 = 100 %); por debajo, alerta.", "1", K11, General) with
        {
            Minimo = 0m, LimitesLegales = [CatalogoDeLimitesLegales.IrlMinimo],
            PendienteDeValidar = "Defecto del 100 % de la Circular Básica Contable y Financiera, Título IV, Capítulo III, Anexo 1.",
        },
        NumeroDecimal(Modulo, RiesgoDeLiquidezUmbralDePlanDeAjuste, "IRL al que vuelve el plan de ajuste de una exposición significativa (veces).", "1.10",
            K11, General) with
        {
            Minimo = 0m, PendienteDeValidar = "Defecto del 110 % del Anexo 1 (plan de ajuste): informativo.",
        },
        NumeroDecimal(Modulo, RiesgoDeLiquidezFraccionDeRetiroALaVista,
            "Fracción del ahorro a la vista que se espera retirar en la primera banda (salida no contractual); el resto va a la última banda de la brecha.",
            "0.10", K11, General) with
        {
            Minimo = 0m, Maximo = 1m,
            PendienteDeValidar = "Defecto de 10 %: la Circular pide estimarlo con el máximo retiro probable (VaR al 95 %); la contadora lo fija con la historia.",
        },
        Eleccion(Modulo, RiesgoDeLiquidezRetirosALaVistaMetodo,
            "Cómo se estima el retiro esperado del ahorro a la vista: Automatico (estadístico al nivel de confianza cuando hay la historia mínima; antes, la fracción fija) "
            + "o PorcentajeFijo.", ["Automatico", "PorcentajeFijo"], "Automatico", K11, General) with
        {
            PendienteDeValidar = "Respuesta 100 B del dueño: estadístico al 95 % con un año de historia; mientras tanto rige la fracción fija. La contadora valida el método.",
        },
        NumeroDecimal(Modulo, RiesgoDeLiquidezDiasDeHistoriaDelRetiro,
            "Días de historia del libro que hacen falta para estimar el retiro esperado con estadística (un año por defecto).", "365", K11, General) with
        {
            Minimo = 30m, PendienteDeValidar = "Un año de historia (respuesta 100 B del dueño).",
        },
        NumeroDecimal(Modulo, RiesgoDeLiquidezConfianzaDelRetiro,
            "Nivel de confianza (fracción) del máximo retiro probable del ahorro a la vista.", "0.95", K11, General) with
        {
            Minimo = 0m, Maximo = 1m, PendienteDeValidar = "95 % de la Circular Básica Contable y Financiera, Anexo 1; va entre 0 y 1 sin incluirlos (si no, rige la fracción fija).",
        },
        NumeroDecimal(Modulo, RiesgoDeLiquidezFraccionMensualDeRetiroDeAportes,
            "Fracción del ahorro permanente y de los aportes que se espera retirar cada mes (salida no contractual).", "0.01", K11, General) with
        {
            Minimo = 0m, Maximo = 1m,
            PendienteDeValidar = "Defecto de 1 % al mes: la Circular pide el retiro promedio de los últimos meses; la contadora lo fija con la historia.",
        },
        Texto(RiesgoDeLiquidezActivosLiquidosContables,
            "Activos líquidos que se leen de Contabilidad, en JSON: [{ \"prefijo\": \"11\", \"descuento\": 0 }, { \"prefijo\": \"1203\", \"descuento\": 0.20 }]. "
            + "El prefijo es el del código de cuenta (disponible, inversiones negociables) y el descuento el de esa clase. Vacío o []: sólo cuenta el fondo constituido. "
            + "No repita aquí lo que ya registró como fondo constituido: se contaría dos veces.", "[]", K11, patron: @"(?s)^\s*\[.*\]\s*$") with
        {
            PendienteDeValidar = "Respuesta 99 B del dueño: la regla de qué cuentas son activos líquidos la fija la contadora (Circular Básica Contable y Financiera, Anexo 1).",
        },
        NumeroDecimal(Modulo, RiesgoDeLiquidezIndiceDeMora,
            "Índice de mora (fracción) que descuenta las cuotas de cartera por recibir. Vacío: sin descuento.", "", K11, General) with
        {
            AdmiteVacio = true, Minimo = 0m, Maximo = 1m,
            PendienteDeValidar = "Sin valor: la Circular usa el índice de mora de más de 30 días (promedio de 12 meses); lo fija la contadora.",
        },
        Texto(RiesgoDeLiquidezDescuentosPorInstrumento,
            "Descuento (fracción) de cada clase de inversión del fondo al medir los activos líquidos netos, en JSON por clase.",
            "{\"BankDeposit\": 0, \"TermInvestment\": 0.20, \"TrustFund\": 0.20, \"GovernmentBond\": 0.20, \"Other\": 0.20}", K11,
            patron: @"(?s)^\s*\{.*\}\s*$") with
        {
            PendienteDeValidar = "Defecto del 20 % de la Circular (Anexo 1) donde no hay referencia del Banco de la República, y 0 % en cuentas a la vista; "
                + "el Decreto 976 de 2026 fija 20 % al CDT de la categoría plena y deja a la Supersolidaria el factor de los TES.",
        },

        // Aportes (FR-040 a FR-049, FR-080, FR-094).
        // Decisión del dueño del 2026-10-18 (feature 014, D29): 10 % por defecto, configurable por cada entidad con su vigencia; el LIMITE nacional
        // APORTES_TOPE_CUOTA_FONDO_EMPLEADOS (Ley) lo acota y no lo edita la entidad: es de la central.
        NumeroDecimal(Modulo, AportesTopeCuotaFondoEmpleados,
            "Techo de la cuota obligatoria de los fondos de empleados, como fracción del ingreso. Por defecto 10 %; cada entidad lo ajusta con su "
            + "vigencia sin pasar el límite legal. Vacío: rige el límite legal.", "0.10", K7, General) with
        {
            AdmiteVacio = true, Maximo = 1m,
            LimitesLegales = [CatalogoDeLimitesLegales.AportesTopeCuotaFondoEmpleados],
            PendienteDeValidar = PendienteLimite,
        },
        NumeroDecimal(Modulo, AportesFraccionMinima,
            "Fracción mínima de la cuota periódica que va a aportes sociales. Vacío: rige el límite legal.", "", K7, General) with
        {
            AdmiteVacio = true, Maximo = 1m,
            LimitesLegales = [CatalogoDeLimitesLegales.AportesFraccionMinima],
            PendienteDeValidar = PendienteLimite,
        },
        NumeroDecimal(Modulo, AportesLimiteParticipacionPersonaNatural,
            "Fracción máxima del total de aportes que puede tener una persona natural. Vacío: rige el límite legal.", "", K7, General) with
        {
            AdmiteVacio = true, Maximo = 1m,
            LimitesLegales = [CatalogoDeLimitesLegales.AportesLimiteParticipacionPersonaNatural],
            PendienteDeValidar = "Sin valor (pregunta P12, Ley 79 de 1988 a validar): rige el límite legal cuando se registre.",
        },
        NumeroDecimal(Modulo, AportesLimiteParticipacionPersonaJuridica,
            "Fracción máxima del total de aportes que puede tener una persona jurídica. Vacío: rige el límite legal.", "", K7, General) with
        {
            AdmiteVacio = true, Maximo = 1m,
            LimitesLegales = [CatalogoDeLimitesLegales.AportesLimiteParticipacionPersonaJuridica],
            PendienteDeValidar = "Sin valor (pregunta P12, Ley 79 de 1988 a validar): rige el límite legal cuando se registre.",
        },
        NumeroDecimal(Modulo, AportesMinimoIrreducibleEntidad,
            "Mínimo irreducible de aportes de la entidad, en pesos: una devolución que lo perforaría queda pendiente y avisa al gerente. Vacío: sin mínimo.",
            "", K7, General) with
        {
            AdmiteVacio = true, PendienteDeValidar = "Sin valor: lo fijan los estatutos de cada cooperativa (FR-080).",
        },
        SiNo(Modulo, AportesVariasCuentasPorAsociado,
            "Un asociado puede tener varias cuentas de aportes (por ejemplo, una por vehículo). Cada una se numera con la línea, el usuario del "
            + "documento y un número que se elige al abrirla (APORTES-16261749-2). El mínimo no reducible se exige sobre la suma de sus cuentas. Con "
            + "«No», una sola cuenta de aportes viva por asociado.",
            true, K7, General),
        Eleccion(Modulo, AportesOrigenDeLaCuota,
            "De dónde sale la cuota periódica de una cuenta de aportes: «DeLaLinea» toma la cuota de la línea, igual para todas sus cuentas; "
            + "«DeLaCuenta» la pide al abrir cada cuenta (propone la de la línea; 0 = no cobra) junto con el canal de pago (caja, nómina o pagaduría), "
            + "y queda en la cuenta. En los dos modos la periodicidad es la de la línea y la fecha del primer descuento se pide al abrir: su día es el "
            + "vencimiento de cada cuota. Cambiarlo no toca las cuentas ya abiertas.",
            [CuotaDeLaLinea, CuotaDeLaCuenta], CuotaDeLaLinea, K7, General),
        SiNo(Modulo, RiesgoDescuentoAportesDeterioro,
            "Los aportes del deudor descuentan de la base del deterioro individual y del valor expuesto del activo de la pérdida esperada cuando la norma "
            + "lo permite (Anexo 1, num. 5.1; Anexo 2, num. 4.2): la entidad sin pérdidas acumuladas y con solvencia. Forzado en «false» mientras rija D19.",
            false, K7, General),

        // Cuentas: titulares, fecha valor, canje, efectivo, embargos (R22, R23, C14, D11, FR-059).
        Entero(Modulo, CaptacionesMayoriaDeEdadAnios,
            "Edad desde la que el titular menor maneja su cuenta: el proceso cierra la vigencia del representante y avisa.", "18", K7, General) with
        {
            Minimo = 1m, PendienteDeValidar = "Defecto de data-model §9.1 (Código Civil), pendiente de validar.",
        },
        Entero(Modulo, CaptacionesDiasMaximosFechaValor,
            "Días hacia atrás que admite la fecha valor de una operación de cuenta.", "5", K7, General) with
        {
            PendienteDeValidar = "Defecto D11 de la spec (reglamento), pendiente de validar.",
        },
        Texto(CaptacionesDiasDeCanjePorClaseDeMedio,
            "Días hábiles de canje por clase de medio de recaudo, en JSON { clase: días } con «*» para las demás: lo consignado suma al saldo pero no al "
            + "disponible hasta cumplirlos.",
            "{\"Check\": 3, \"*\": 0}", K8, patron: @"(?s)^\s*\{.*\}\s*$") with
        {
            PendienteDeValidar = "Defecto de contracts/contrato-de-cuentas.md (C14), pendiente de validar.",
        },
        NumeroDecimal(Modulo, EfectivoUmbralDeclaracion,
            "Valor en pesos desde el que una consignación en efectivo exige la declaración de origen de fondos. Vacío: no se exige.", "", K7, General) with
        {
            AdmiteVacio = true, PendienteDeValidar = "Sin valor (pregunta P4): lo fija el oficial de cumplimiento con la norma SARLAFT vigente.",
        },
        Texto(EmbargosOrdenDeCuentas,
            "Orden en que se embargan las cuentas de la persona, en JSON [clase, …] con las clases de captación. Sin valor: el orden de apertura.",
            string.Empty, K8, patron: @"(?s)^\s*\[.*\]\s*$", admiteVacio: true) with
        {
            PendienteDeValidar = "Sin valor (pregunta P5): lo fija la cooperativa.",
        },
        // US11 (T188, T189; research §20): el límite inembargable y la respuesta al juzgado, todo por entidad y «pendiente de validar» por el abogado.
        Texto(EmbargosClasesProtegidas,
            "Clases de captación que protege el límite inembargable de los depósitos de ahorro, en JSON [clase, …]. El CDAT no es depósito de ahorro.",
            "[\"Demand\", \"Contractual\", \"Permanent\"]", K8, patron: @"(?s)^\s*\[.*\]\s*$") with
        {
            PendienteDeValidar = "CGP art. 594 num. 2 (depósitos de ahorro): el abogado confirma qué productos de la cooperativa son de ahorro.",
        },
        Texto(EmbargosClasesInembargables,
            "Clases de captación que no se embargan nunca por estatuto o ley, en JSON [clase, …] (en un fondo de empleados, el ahorro permanente). "
            + "Los aportes no se embargan siempre (Ley 79 de 1988, art. 49).",
            "[]", K8, patron: @"(?s)^\s*\[.*\]\s*$") with
        {
            PendienteDeValidar = "Vacío: en un fondo de empleados el abogado debe poner [\"Permanent\"] (Decreto Ley 1481 de 1989, art. 16, modificado por la Ley 2496 de 2025).",
        },
        Texto(EmbargosAplicacionDelLimite,
            "Cómo protege el límite cada autoridad, en JSON { autoridad: AllProtectedAccounts | OldestAccount } con Court, TaxAuthority y OtherPublicEntity.",
            "{\"Court\": \"AllProtectedAccounts\", \"TaxAuthority\": \"OldestAccount\", \"OtherPublicEntity\": \"OldestAccount\"}", K8,
            patron: @"(?s)^\s*\{.*\}\s*$") with
        {
            PendienteDeValidar = "Judicial sobre la suma de las cuentas (D20); coactivo sobre la cuenta más antigua (ET art. 837-1): a validar por el abogado.",
        },
        SiNo(Modulo, EmbargosLimiteSoloPersonasNaturales,
            "El límite inembargable sólo protege a las personas naturales: una persona jurídica se embarga sin límite.", true, K8, General) with
        {
            PendienteDeValidar = "D20 de la spec y ET art. 837-1 (personas naturales): a validar por el abogado para el embargo judicial.",
        },
        Entero(Modulo, EmbargosDiasHabilesParaResponder,
            "Días hábiles desde el recibo del oficio para responder y poner a disposición lo retenido. Informativo: avisa, no bloquea.", "3", K8, General) with
        {
            Minimo = 0m, PendienteDeValidar = "CGP art. 593 num. 10 (tres días): a validar por el abogado.",
        },
        Texto(EmbargosPlantillasDeRespuesta,
            "Texto de cada respuesta al juzgado, en JSON { clase: texto } con las clases Acknowledgement, BalanceReport, ContributionsNotGarnishable, "
            + "ConsignmentNotice y ReleaseAcknowledgement; variables {Oficio}, {Proceso}, {Autoridad}, {Embargado}, {Documento}, {Demandante}, {Valor}, "
            + "{Retenido}, {Consignado}, {Fecha}, {Cuentas}. Sin texto para una clase rige el estándar.",
            "{}", K8, patron: @"(?s)^\s*\{.*\}\s*$") with
        {
            PendienteDeValidar = "Vacío: rigen los textos estándar; el abogado de la cooperativa los ajusta.",
        },

        // Retiro, fallecimiento, no reclamados y abandonadas (FR-038, FR-079, FR-081, FR-082, FR-084; C26).
        Entero(Modulo, CaptacionesAnticipacionAvisoCambioDeTasaDias,
            "Días de anticipación con que se avisa a los titulares un cambio de tasa de una línea a la vista. Vacío: se avisa el día del cambio.", "", K8, General) with
        {
            AdmiteVacio = true, PendienteDeValidar = "Sin valor: lo fija el reglamento de ahorro de la cooperativa (FR-038).",
        },
        Entero(Modulo, CaptacionesDiasPlazoDevolucionAportes,
            "Días del plazo estatutario para devolver los aportes del asociado retirado. Vacío: sin plazo de alerta.", "", K7, General) with
        {
            AdmiteVacio = true, PendienteDeValidar = "Sin valor: lo fijan los estatutos (FR-079).",
        },
        // Decisiones del dueño del 2026-10-18 (D41, D44, D46): lo de estatutos y de cada entidad del retiro del asociado.
        Eleccion(Modulo, CaptacionesOrdenDeFondosAlRetiro,
            "De qué fondos sale primero el cruce al retiro del asociado contra sus créditos: los aportes o los ahorros (lo fijan los estatutos).",
            ["AportesPrimero", "AhorrosPrimero"], "AportesPrimero", K7, General) with
        {
            PendienteDeValidar = "Defecto aportes → ahorros (D41, 2026-10-18): cada cooperativa lo ajusta a sus estatutos.",
        },
        Texto(CaptacionesMotivosDeRetiroDeAsociados,
            "La causa del retiro (Voluntary, Exclusion, Death, Other) y el código del motivo de retiro de Asociados que le corresponde, en JSON "
            + "{ \"Voluntary\": \"código\", … }. Sin código, Asociados registra el retiro sin motivo.",
            "{}", K7, patron: @"(?s)^\s*\{.*\}\s*$") with
        {
            PendienteDeValidar = "Sin mapeo: cada cooperativa lo arma con su catálogo de motivos de retiro (D46, 2026-10-18).",
        },
        // 2026-12-03 (pedido del dueño): el retiro del asociado se decide sin acta donde una sola persona atiende todo.
        SiNo(Modulo, CaptacionesRetiroExigeActa,
            "Aprobar o negar el retiro de un asociado exige el punto del acta cerrada del consejo o la junta que lo decidió. Con «No», quien tenga el "
            + "permiso de aprobar retiros lo decide sin acta (para cooperativas donde una sola persona atiende todo; junto con "
            + "Segregacion.UnaPersonaHaceTodo, la misma persona radica, aprueba, liquida y aprueba la devolución).",
            true, K7, General),
        Texto(CaptacionesDestinatariosReversoTardio,
            "Correos adicionales, separados por coma o punto y coma, que reciben el aviso del reverso tardío de un pago del cruce al retiro (además de "
            + "la gerencia y la revisoría fiscal).",
            string.Empty, K7, admiteVacio: true) with
        {
            PendienteDeValidar = "Sin valor: cada cooperativa pone los suyos (D44, 2026-10-18).",
        },
        // US7 (T182; FR-074): la gracia de una cuota del contractual antes de contar como atrasada, por cooperativa o por línea.
        Entero(Modulo, CaptacionesDiasDeGraciaDeCuotaContractual,
            "Días calendario que una cuota del ahorro contractual puede pagarse después de su vencimiento sin contar como atrasada para la tolerancia de la "
            + "línea (el descuento por nómina o por pagaduría llega unos días después del fin del período).", "5", K9, General, Linea) with
        {
            Minimo = 0m, PendienteDeValidar = "Defecto de 5 días (research §19): cada cooperativa lo ajusta a su reglamento de ahorro contractual.",
        },
        // US12 (T203; research §22): la asamblea. La decisión (porcentaje o valor, fondo, destino) es del acta; lo que la entidad fija una vez, aquí.
        Eleccion(Modulo, AsambleaBaseDeRevalorizacion, "Base por defecto de la revalorización y de los excedentes: el saldo promedio diario del ejercicio o "
            + "el saldo al 31 de diciembre. La decisión de la asamblea puede traer otra.", ["AverageBalance", "YearEndBalance"], "AverageBalance", K10, General) with
        {
            PendienteDeValidar = "Defecto D13 de la spec y CBCF Título I Cap. V num. 5.1 (promedio día/año), pendiente de validar por la contadora.",
        },
        Eleccion(Modulo, AsambleaRedondeo, "Redondeo de lo que la asamblea abona o devuelve a cada asociado: al peso o al centavo (mitad hacia arriba).",
            ["Peso", "Centavo"], "Peso", K10, General) with
        {
            PendienteDeValidar = "Defecto al peso (research §22), pendiente de validar por la contadora.",
        },
        Texto(AsambleaSerieDelIpc, "Serie del valor nacional IPC que limita la revalorización de aportes (la variación anual de diciembre del ejercicio).",
            "ANUAL", K10, patron: @"^[A-Z0-9_\-]{1,60}$") with
        {
            PendienteDeValidar = "Defecto ANUAL (Decreto 3081 de 1990 art. 1: el IPC del año inmediatamente anterior), pendiente de validar por la contadora.",
        },
        Eleccion(Modulo, AsambleaDestinoDeExcedentes, "Destino por defecto de los excedentes que distribuye la asamblea: aportes, una cuenta de ahorro o pago.",
            ["Contributions", "Savings", "Payment"], "Contributions", K10, General) with
        {
            PendienteDeValidar = "Defecto a aportes (research §22); cada cooperativa lo fija según sus estatutos.",
        },
        Eleccion(Modulo, AsambleaClaseDeAporteDeExcedentes, "Clase de aporte en que se capitalizan los excedentes distribuidos a aportes.",
            ["Ordinary", "Extraordinary"], "Ordinary", K10, General) with
        {
            PendienteDeValidar = "Defecto aportes ordinarios (CUIF 310505), pendiente de validar por la contadora.",
        },
        SiNo(Modulo, AsambleaAmortizacionExcluyeDeudores,
            "La amortización de aportes deja fuera a quien tiene créditos vivos: sus aportes respaldan sus obligaciones.", true, K10, General) with
        {
            PendienteDeValidar = "Defecto por FR-044 (los aportes son garantía, Ley 79 art. 49), pendiente de validar con los estatutos.",
        },
        // Respuesta 89 B (E260): la retención en la fuente sobre lo que reparte la asamblea. Nada de esto trae valores legales: sin concepto y sin tarifa no se retiene.
        Texto(AsambleaRetencionConcepto,
            "Concepto de retención en la fuente que se practica sobre la revalorización de aportes y los retornos cooperativos (nombre o código). Vacío: no se retiene.",
            string.Empty, K10, patron: @"^[A-Za-z0-9_\- .]{1,60}$", admiteVacio: true) with
        {
            PendienteDeValidar = "Sin valor (respuesta 89 B del dueño): el concepto, la tarifa y la base los define el tributarista de cada cooperativa.",
        },
        NumeroDecimal(Modulo, AsambleaRetencionTarifaRevalorizacion,
            "Tarifa de la retención sobre la revalorización de aportes, como fracción (0.035 = 3.5 %). Vacío: no se retiene.", "", K10, General) with
        {
            AdmiteVacio = true, Maximo = 1m, PendienteDeValidar = "Sin valor (respuesta 89 B del dueño): lo fija el tributarista de cada cooperativa.",
        },
        NumeroDecimal(Modulo, AsambleaRetencionTarifaExcedentes,
            "Tarifa de la retención sobre los retornos cooperativos (excedentes), como fracción. Vacío: no se retiene.", "", K10, General) with
        {
            AdmiteVacio = true, Maximo = 1m, PendienteDeValidar = "Sin valor (respuesta 89 B del dueño): lo fija el tributarista de cada cooperativa.",
        },
        NumeroDecimal(Modulo, AsambleaRetencionBaseMinimaUvt,
            "Base mínima, en UVT, desde la que se retiene lo que recibe cada asociado de la asamblea. Vacío o cero: sin base mínima.", "", K10, General) with
        {
            AdmiteVacio = true, Minimo = 0m, PendienteDeValidar = "Sin valor (respuesta 89 B del dueño): lo fija el tributarista de cada cooperativa.",
        },
        Entero(Modulo, CaptacionesDiasParaNoReclamados,
            "Días sin cobrar desde los que lo devuelto pasa a no reclamados. Vacío: no se traslada solo.", "", K10, General) with
        {
            AdmiteVacio = true, PendienteDeValidar = "Sin valor: lo fija el reglamento (FR-081).",
        },
        Texto(FallecimientoSoportesDeEntregaSinSucesion,
            "Soportes que exige la entrega de depósitos sin juicio de sucesión, en JSON [soporte, …].",
            string.Empty, K10, patron: @"(?s)^\s*\[.*\]\s*$", admiteVacio: true) with
        {
            PendienteDeValidar = "Sin valor (pregunta P6): lo fija el reglamento (EOSF art. 127, alcance a validar).",
        },
        SiNo(Modulo, CuentasAbandonadasTrasladoHabilitado,
            "Con «true», el saldo de una cuenta inactiva pasa a saldos no reclamados al cumplir los días sin movimiento (regla interna de la cooperativa). En «false» no se traslada.", false, K10, General) with
        {
            PendienteDeValidar = "Defecto P7 de la spec (Ley 1777 de 2016 a validar): la contadora y el abogado confirman si aplica a la cooperativa; hoy es un traslado interno, sin ICETEX.",
        },
        // US14 (T208, T209; research §23): el aviso previo de la inactividad y el plazo de las cuentas abandonadas, por entidad.
        Entero(Modulo, CaptacionesDiasDeAvisoPrevioDeInactividad,
            "Días antes de que una cuenta pase a inactiva en que se avisa al titular. Cero: sin aviso previo.", "30", K10, General) with
        {
            Minimo = 0m, PendienteDeValidar = "Defecto de 30 días (research §23): cada cooperativa lo fija en su reglamento de ahorro.",
        },
        Entero(Modulo, CuentasAbandonadasDiasSinMovimiento,
            "Días sin movimiento del titular desde los que el saldo de una cuenta inactiva pasa a no reclamados (sólo si el traslado está habilitado).",
            "1095", K10, General) with
        {
            Minimo = 1m, PendienteDeValidar = "Defecto de 3 años, el plazo de la Ley 1777 de 2016 art. 2 para los establecimientos de crédito (research §23): "
                + "la Ley no rige a las cooperativas; lo fija el reglamento.",
        },
    ];

    private static DefinicionDeParametro Texto(string clave, string descripcion, string defecto, EntregaDeModulo desde,
        string? patron = null, bool admiteVacio = false) => new()
        {
            Modulo = Modulo, Clave = clave, Descripcion = descripcion, Tipo = TipoDeParametro.Text, DefectoSeguro = defecto,
            Patron = patron, AdmiteVacio = admiteVacio, DisponibleDesde = desde, AmbitosAdmitidos = [General],
        };
}
