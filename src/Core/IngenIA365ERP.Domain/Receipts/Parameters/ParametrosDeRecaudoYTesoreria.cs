using IngenIA365ERP.Domain.Common.Parametros;
using IngenIA365ERP.Domain.Treasury;
using static IngenIA365ERP.Domain.Common.Parametros.CatalogoDeParametros;

namespace IngenIA365ERP.Domain.Receipts.Parameters;

/// <summary>
/// Catálogo cerrado de las claves de Recaudo (<c>RCD</c>) y de Tesorería (<c>TES</c>) (feature 015, T0042; data-model §23; FR-009, FR-010,
/// FR-173, FR-178, FR-202; D22, D25, D41). Cada clave con su tipo, valores, <b>defecto</b>, la entrega desde la que existe y, donde data-model
/// dice <b>P</b>, «pendiente de validar» con quién y con qué fuente. Las marcadas <b>sin valor</b> admiten vacío y su defecto es vacío: no se
/// siembran y no rigen hasta que la cooperativa registre una vigencia.
///
/// <para>
/// <b>Sin valores legales en el código</b> (<c>RecaudoYTesoreriaNoTienenValoresLegalesFijos</c>, que exime este archivo por ser donde viven
/// los defectos como dato): los umbrales SARLAFT, la tarifa del GMF, los plazos de cheques y de libranza y los años de conservación son texto
/// configurable con vigencia. Los <b>plazos regulatorios</b> (presentación de cheques, giro de libranza, días sin resultado, extractos sin
/// cargar) se informan y no bloquean salvo la bandera expresa de la cooperativa (<see cref="ChequesBloquearFueraDePlazo"/>); lo que la norma
/// impone —listas vinculantes y fondo de liquidez— <b>no tiene parámetro</b> para dejar de bloquear (FR-010).
/// </para>
///
/// <para>
/// Tres desviaciones de data-model §23, anotadas en decisiones-transversales §2.7: las claves «de plataforma» (<c>CuentasDestino.*</c>) y la de
/// Contabilidad (<c>Contabilidad.CierreExigeConciliaciones</c>, T1) viven en el módulo <c>TES</c>, que es quien las usa, en vez de inventar dos
/// módulos de parámetros sin ruta ni permiso; <c>Gmf.*</c> va sólo en <c>TES</c> en R0/T0 y Recaudo suma en R1 sus propias tarifa, hechos generadores y redondeo para los egresos de caja (la exención de desembolsos no le aplica); y la clave
/// <c>Contabilidad.ModoDePaso</c> va con el defecto de cada módulo (recibos de caja <c>PorLotes</c> en <c>RCD</c>, <c>EnLinea</c> en
/// <c>TES</c>) hasta que exista el ámbito por tipo de hecho.
/// </para>
/// </summary>
public static class ParametrosDeRecaudoYTesoreria
{
    public const string ModuloRecaudo = CatalogoDeRecaudo.Modulo;
    public const string ModuloTesoreria = CatalogoDeTesoreria.Modulo;

    private const string PendienteDueno = "Defecto de data-model §23 pendiente de validar por el dueño (feature 015).";
    private const string PendienteCumplimiento = "Defecto de data-model §23 pendiente de validar por el oficial de cumplimiento (P7).";
    private const string PendienteContadora = "Defecto de data-model §23 pendiente de validar por la contadora (P8, P12).";
    private const string PendienteTributarista = "Defecto de data-model §23 pendiente de validar por el tributarista (P10, P19).";

    // --------------------------------------------------------------------------------------------------------- Recaudo (RCD) --
    public const string RecaudoHoraDeCorte = "Recaudo.HoraDeCorte";
    public const string CajaArqueoCiego = "Caja.ArqueoCiego";
    public const string CajaBaseModo = "Caja.BaseModo";
    public const string CajaUnaSesionPorCajero = "Caja.UnaSesionPorCajero";
    public const string CajaDobleCustodia = "Caja.DobleCustodia";
    public const string CajaTratamientoFaltante = "Caja.TratamientoFaltante";
    public const string CajaSobrantesDiasAntesDeIngreso = "Caja.Sobrantes.DiasAntesDeIngreso";
    public const string CajaAdmiteCheque = "Caja.AdmiteCheque";
    public const string CajaAdmiteChequeDeTercero = "Caja.AdmiteChequeDeTercero";
    public const string CajaAdmitePosfechadoEnCustodia = "Caja.AdmitePosfechadoEnCustodia";
    public const string CajaCobroSoloDeSuOficina = "Caja.CobroSoloDeSuOficina";
    public const string CajaFechaValorAnteriorMaxDias = "Caja.FechaValorAnterior.MaxDias";
    /// <summary>Feature 015, R1 (fase 26; FR-055) (nuevo): los egresos varios por la caja, apagados por defecto.</summary>
    public const string CajaEgresosVarios = "Caja.EgresosVarios";

    // 2026-11-16 (pedido del dueño): las reglas de la caja sobre lo que se paga. Las aplica la pantalla y las vuelve a validar el servidor al guardar los
    // ítems y al confirmar (ReglasDeLaCaja).
    public const string CajaConMoraSoloExigible = "Caja.ConMoraSoloExigible";

    /// <summary>
    /// 2026-11-26 (pedido del dueño): con <see cref="CajaConMoraSoloExigible"/>, si el mismo recibo puede pagar lo vencido y además anticipar, abonar a capital
    /// o usar cualquier otra modalidad, siempre que lo vencido se cubra primero. De fábrica «No»: con mora sólo lo exigible, como hasta ese día.
    /// </summary>
    public const string CajaConMoraPermiteAnticipar = "Caja.ConMoraPermiteAnticipar";

    /// <summary>
    /// 2026-12-01 (pedido del dueño): la caja cobra cada crédito en pesos enteros. Si lo que se paga de un crédito trae centavos, la caja le suma los que
    /// faltan para el peso siguiente y entran al mismo crédito como valor libre (anticipo de la cuota siguiente); si el crédito no tiene dónde recibirlos
    /// (una cancelación), se cobran los centavos. De fábrica «Sí».
    /// </summary>
    public const string CajaRedondeoAlPeso = "Caja.RedondeoAlPeso";
    public const string CajaCajeroCierraSuSesionOlvidada = "Caja.CajeroCierraSuSesionOlvidada";
    public const string CajaCajeroApruebaSuDiferencia = "Caja.CajeroApruebaSuDiferencia";

    /// <summary>
    /// 2026-11-24 (pedido del dueño): el arqueo estricto, en la caja de Recaudo y en la del punto de venta. Apagado (el defecto) el arqueo es sencillo:
    /// sin arqueo ciego, el motivo sólo cuando la diferencia pasa la tolerancia, la diferencia queda resuelta al cerrar (el faltante al gasto, sin que otra
    /// persona la apruebe), la sesión olvidada la cierra su cajero o un supervisor sin testigo, el movimiento con la bóveda sin segundo custodio y los
    /// adjuntos (acta, soporte) opcionales. Encendido, todo eso como hasta ese día, con sus parámetros.
    /// </summary>
    public const string CajaArqueoEstricto = "Caja.ArqueoEstricto";

    /// <summary>
    /// 2026-12-02 (pedido del dueño): el cierre ciego con el arqueo sencillo (<see cref="CajaArqueoEstricto"/> apagado), en la caja de Recaudo y en la del
    /// punto de venta: el cajero cuenta sin ver lo esperado y ve la diferencia al registrar el conteo; lo demás del arqueo sencillo sigue igual. Con el arqueo
    /// estricto manda lo sellado en la sesión (<see cref="CajaArqueoCiego"/>). Se lee al momento de cada operación, así rige también en las sesiones ya
    /// abiertas. 2026-12-03 (pedido del dueño: contar a ciegas tarjetas y transferencias es demorado): pasó de sí/no a tres valores,
    /// <see cref="CierreCiegoNo"/> (el defecto), <see cref="CierreCiegoSoloEfectivo"/> (los demás medios se ven y vienen llenos con lo esperado) y
    /// <see cref="CierreCiegoTodosLosMedios"/> (como el 2026-12-02).
    /// </summary>
    public const string CajaCierreCiego = "Caja.CierreCiego";

    /// <summary>Valores de <see cref="CajaCierreCiego"/>.</summary>
    public const string CierreCiegoNo = "No", CierreCiegoSoloEfectivo = "SoloEfectivo", CierreCiegoTodosLosMedios = "TodosLosMedios";

    /// <summary>
    /// 2026-12-03 (feature 031, pedido del dueño): una sola persona hace todo en la caja de Recaudo. Quien registró una operación (o el cajero de la sesión) la
    /// aprueba o la confirma con su segundo factor: las aprobaciones del motor de Recaudo, la anulación, la diferencia del arqueo y el sobrante, la entrega
    /// entre cajas y desde el punto de venta, el custodio que recibe el efectivo y la conciliación de convenios. No cambian la atribución por monto, el
    /// segundo factor, la liberación de alertas de cumplimiento ni la suplencia. Apagado (el defecto), como en la 015.
    /// </summary>
    public const string CajaUnaPersonaHaceTodo = "Caja.UnaPersonaHaceTodo";

    /// <summary>
    /// Feature 031 (FR-006): el código del medio de pago con que la caja usa los saldos a favor genéricos de la persona (no entra dinero: el medio debita el
    /// pasivo del saldo por la matriz). Vacío = la caja no los ofrece.
    /// </summary>
    public const string CajaMedioDeSaldoAFavor = "Caja.MedioDeSaldoAFavor";

    /// <summary>
    /// 2026-11-28 (pedido del dueño): a dónde va el faltante del arqueo sencillo (<see cref="CajaArqueoEstricto"/> apagado), en la caja de Recaudo y en la
    /// del punto de venta: «Gasto» (el defecto, como hasta ese día) o «Cajero», a la cuenta por cobrar al cajero con él como tercero. El sobrante va siempre
    /// a su rol de sobrantes con el cajero como tercero; la cuenta (por pagar al cajero o ingreso) la decide la matriz.
    /// </summary>
    public const string CajaFaltanteDelArqueoSencillo = "Caja.FaltanteDelArqueoSencillo";

    /// <summary>Valores de <see cref="CajaFaltanteDelArqueoSencillo"/>.</summary>
    public const string FaltanteAlGasto = "Gasto", FaltanteAlCajero = "Cajero";

    /// <summary>
    /// 2026-12-04 (pedido del dueño): cómo se corrige el cuadre de una caja de Recaudo cerrada mientras el día sigue abierto.
    /// <see cref="CorreccionSoloSupervisor"/> (el defecto, como hasta ese día): el ajuste del supervisor con aprobación presente.
    /// <see cref="CorreccionElCajeroCorrige"/>: el cajero corrige su arqueo con motivo y sin aprobación; el anterior queda reemplazado y en la contabilidad sólo
    /// entra la diferencia. <see cref="CorreccionReaperturaConAprobacion"/>: el cajero pide reabrir su caja; la aprueba el cajero de la caja principal o, si
    /// ésta no está abierta, un supervisor. <see cref="CorreccionAmbas"/>: las dos. El ajuste del supervisor sigue en todos los casos.
    /// </summary>
    public const string CajaCorreccionDelCuadre = "Caja.CorreccionDelCuadre";

    /// <summary>Valores de <see cref="CajaCorreccionDelCuadre"/>.</summary>
    public const string CorreccionSoloSupervisor = "SoloSupervisor", CorreccionElCajeroCorrige = "ElCajeroCorrige",
        CorreccionReaperturaConAprobacion = "ReaperturaConAprobacion", CorreccionAmbas = "Ambas";

    /// <summary>
    /// 2026-11-23 (pedido del dueño): cómo se cuenta el efectivo al abrir y al arquear, en la caja de Recaudo y en la del punto de venta:
    /// por billetes y monedas, con un solo valor, o lo elige quien cuenta (el defecto). Los movimientos con la bóveda siguen por denominaciones.
    /// </summary>
    public const string CajaFormaDeConteoDelEfectivo = "Caja.FormaDeConteoDelEfectivo";

    /// <summary>
    /// 2026-11-23 (pedido del dueño): caja única. La sesión de Recaudo abre y cierra con ella la caja del punto de venta que tenga vinculada
    /// (<c>RCD_CashBoxes.PosCashRegisterPublicId</c>): una base, un arqueo. Apagado por defecto.
    /// </summary>
    public const string CajaSesionUnica = "Caja.SesionUnica";

    /// <summary>
    /// 2026-11-25 (pedido del dueño): sólo los cajeros asignados abren la caja, en Recaudo, en el punto de venta y en la caja única, para que nadie abra
    /// por error la caja que usa otra persona. Encendido por defecto. En Recaudo toda caja tiene sus cajeros (como desde la feature 015); en el punto de
    /// venta, una caja con cajeros asignados (<c>INV_CashRegisterCashiers</c>, más los de la caja de Recaudo a la que esté unida) sólo la abren ellos y una
    /// sin ninguno la sigue abriendo cualquiera con acceso al punto. Apagado, no se mira la asignación al abrir.
    /// </summary>
    public const string CajaSoloCajerosAsignados = "Caja.SoloCajerosAsignados";

    /// <summary>
    /// 2026-12-01 (pedido del dueño): si la caja fuerte o bóveda de la oficina tiene custodio. Con «Sí», quien lleva o saca efectivo de ella es uno de sus
    /// custodios vigentes o nombra al custodio que lo recibe o lo entrega. Con «No» (el defecto) cualquier cajero de la oficina la usa y el saldo queda como
    /// referencia.
    /// </summary>
    public const string CajaBovedaConCustodio = "Caja.BovedaConCustodio";

    /// <summary>
    /// 2026-12-01 (pedido del dueño): qué cajas llevan y sacan efectivo de la caja fuerte cuando la oficina trabaja con caja principal
    /// (<c>RCD_Vaults.Mode</c> = caja principal): todas (el defecto) o sólo la caja principal. Con bóveda propia la usan todas.
    /// </summary>
    public const string CajaQuienUsaLaBoveda = "Caja.QuienUsaLaBoveda";

    /// <summary>Valores de <see cref="CajaQuienUsaLaBoveda"/>.</summary>
    public const string BovedaTodasLasCajas = "TodasLasCajas", BovedaSoloCajaPrincipal = "SoloCajaPrincipal";

    /// <summary>
    /// 2026-12-04 (pedido del dueño): qué cajas consignan efectivo directo al banco desde Egresos de caja («Consignación al banco»), sin pasar por la caja
    /// fuerte: «No» (el defecto), «SoloCajaPrincipal» o «TodasLasCajas». La consignación deja la remesa en tránsito en Tesorería y sale del efectivo del arqueo.
    /// </summary>
    public const string CajaConsignacionDesdeLaCaja = "Caja.ConsignacionDesdeLaCaja";

    /// <summary>Valores de <see cref="CajaConsignacionDesdeLaCaja"/>.</summary>
    public const string ConsignacionNo = "No", ConsignacionSoloCajaPrincipal = "SoloCajaPrincipal", ConsignacionTodasLasCajas = "TodasLasCajas";

    /// <summary>
    /// 2026-12-05 (pedido del dueño): con «Sí», la consignación desde la caja que trae la constancia del banco confirma la remesa en el mismo momento
    /// (<c>Banco</c> ← <c>EfectivoEnTransito</c> junto con <c>EfectivoEnTransito</c> ← <c>Caja</c>). Sin constancia sigue en tránsito. Apagado de fábrica. (nuevo)
    /// </summary>
    public const string CajaConsignacionConfirmaConConstancia = "Caja.ConsignacionConfirmaConConstancia";

    /// <summary>
    /// 2026-12-01 (pedido del dueño): la entrega de efectivo de una caja a otra (a la caja principal o a otra caja de la oficina) la confirma quien recibe.
    /// Con «Sí» (el defecto) la entrega sale de inmediato de la caja que entrega pero entra a la que recibe sólo cuando su cajero la cuenta y la confirma; si
    /// cuenta distinto, la diferencia vuelve al arqueo de quien entregó, y ninguna de las dos cierra con entregas por recibir. Con «No» el traslado es de un
    /// solo paso.
    /// </summary>
    public const string CajaEntregaConConfirmacion = "Caja.EntregaConConfirmacion";

    /// <summary>
    /// 2026-12-04 (pedido del dueño): la entrega a otra caja o a la caja principal y lo que se lleva a la caja fuerte no se limitan al efectivo esperado de
    /// la sesión de Recaudo. Con la caja única el efectivo de las ventas del punto de venta entra a Recaudo sólo al arquear, y hasta entonces el tope no
    /// dejaba entregarlo. Con «Sí» la sesión puede quedar en negativo durante el día; el arqueo del cierre cuenta lo que haya. Con «No» (el defecto) rige el
    /// tope.
    /// </summary>
    public const string CajaMovimientoSinTopeDeEfectivo = "Caja.MovimientoSinTopeDeEfectivo";

    /// <summary>
    /// 2026-12-10 (pedido del dueño, egresos de caja simples): la foto o el archivo de la factura del egreso vario. «Opcional» (el defecto) la deja adjuntar;
    /// «Obligatorio» no entrega el egreso vario sin ella (<c>Receipts.Disbursement.SupportRequired</c>). (nuevo)
    /// </summary>
    public const string CajaSoporteDelEgreso = "Caja.SoporteDelEgreso";

    /// <summary>Valores de <see cref="CajaSoporteDelEgreso"/>.</summary>
    public const string SoporteOpcional = "Opcional", SoporteObligatorio = "Obligatorio";

    /// <summary>
    /// 2026-12-10 (pedido del dueño): los días que un egreso de un concepto «se legaliza en Contabilidad» puede quedar sin legalizar antes de la alerta
    /// <c>Recaudo.EgresoPorLegalizar</c> (5 de fábrica; 0 no alerta). Sólo avisa. (nuevo)
    /// </summary>
    public const string CajaDiasParaLegalizar = "Caja.DiasParaLegalizar";

    /// <summary>
    /// 2026-12-01 (pedido del dueño): en una oficina con caja principal, el efectivo que una caja del punto de venta (que no está en la caja única) retira a
    /// la caja fuerte lo recibe y lo cuenta la caja principal de Recaudo. Rige desde el inicio de la vigencia en «Sí»: los retiros anteriores no se piden.
    /// </summary>
    public const string CajaPuntoDeVentaEntregaALaCajaPrincipal = "Caja.PuntoDeVentaEntregaALaCajaPrincipal";

    /// <summary>
    /// 2026-12-04 (pedido del dueño, fase 2 de las cajas): el punto de venta dentro de Recaudo. <see cref="PuntoDeVentaEnRecaudoNo"/> (el defecto, como hasta
    /// ese día): cada uno con lo suyo. <see cref="PuntoDeVentaEnRecaudoVer"/>: las cajas del punto de venta (unidas en la caja única y sueltas) se ven en las
    /// Cajas del día de Recaudo con su estado y su efectivo. <see cref="PuntoDeVentaEnRecaudoConcentrar"/>: además todo el efectivo del punto de venta llega a
    /// la caja principal —la caja única lo pasa a Recaudo al entregar o llevar a la caja fuerte, la caja suelta sólo lo entrega a la principal o lo lleva a la
    /// caja fuerte al cerrar— y la caja principal cierra de última. Se lee al momento de cada operación.
    /// </summary>
    public const string CajaPuntoDeVentaEnRecaudo = "Caja.PuntoDeVentaEnRecaudo";

    /// <summary>Valores de <see cref="CajaPuntoDeVentaEnRecaudo"/>.</summary>
    public const string PuntoDeVentaEnRecaudoNo = "No", PuntoDeVentaEnRecaudoVer = "Ver", PuntoDeVentaEnRecaudoConcentrar = "Concentrar";

    /// <summary>
    /// 2026-12-04 (pedido del dueño, fase 2 de las cajas): un solo cierre del día por oficina, desde Recaudo, que exige todas las cajas de Recaudo y del punto
    /// de venta cerradas y entregadas y cierra con él los días del punto de venta de la oficina. Apagado por defecto (cada uno cierra su día). Sólo se
    /// enciende con <see cref="CajaPuntoDeVentaEnRecaudo"/> en <see cref="PuntoDeVentaEnRecaudoConcentrar"/>.
    /// </summary>
    public const string CajaCierreDelDiaUnico = "Caja.CierreDelDiaUnico";

    /// <summary>
    /// 2026-12-19 (pedido del dueño): las salidas con que la caja principal o un supervisor rechaza una entrega de una caja del punto de venta (fuera de la caja
    /// única) que no llegó: <see cref="RechazoDeEntregasDelPuntoDeVenta.VuelveALaCaja"/>, <see cref="RechazoDeEntregasDelPuntoDeVenta.CajaFuerte"/> y
    /// <see cref="RechazoDeEntregasDelPuntoDeVenta.ACargoDelCajero"/>, separadas por coma. Vacío de fábrica: no se rechaza. Se lee al rechazar.
    /// </summary>
    public const string CajaRechazoDeEntregasDelPuntoDeVenta = "Caja.RechazoDeEntregasDelPuntoDeVenta";

    /// <summary>Valores de <see cref="CajaFormaDeConteoDelEfectivo"/>.</summary>
    public const string ConteoAElegir = "AElegir", ConteoPorDenominaciones = "Denominaciones", ConteoPorValorGlobal = "ValorGlobal";
    public const string CajaAnticipoMinimoUnaCuota = "Caja.AnticipoMinimoUnaCuota";
    public const string CajaPrelacionPorClase = "Caja.PrelacionPorClase";

    /// <summary>
    /// 2026-11-23 (pedido del dueño): si al elegir la persona en la caja lo exigible entra solo a «Qué paga». De fábrica «No»: la caja muestra lo que
    /// puede pagar y lo exigible entra con «Lo exigible» (F4) o «Todo para cancelar» (F7). Con «Sí», como funcionaba desde el 2026-11-16.
    /// </summary>
    public const string CajaCargarExigibleAlElegir = "Caja.CargarExigibleAlElegir";

    /// <summary>Las clases de producto que admite <see cref="CajaPrelacionPorClase"/>, en el orden en que la pantalla las propone. (nuevo)</summary>
    public static IReadOnlyList<string> ClasesDePrelacion { get; } = ["Aportes", "Creditos", "Ahorros", "Facturas", "Conceptos"];
    /// <summary>Feature 015, R1 (fase 27; FR-067, FR-069; D11, D15) (nuevos): la aplicación al cargar lo de referencia exacta y la consignación reportada.</summary>
    public const string IdentificacionAplicarAlCargar = "Identificacion.AplicarAlCargar";
    public const string ConsignacionReportadaModo = "ConsignacionReportada.Modo";
    public const string ConsignacionReportadaDiasParaVerificar = "ConsignacionReportada.DiasParaVerificar";
    public const string ConsignacionReportadaDiasDeVentana = "ConsignacionReportada.DiasDeVentana";
    public const string ReciboOrdenDeImputacion = "Recibo.OrdenDeImputacion";
    public const string ChequesPlazoPresentacionMismaPlaza = "Cheques.PlazoPresentacionMismaPlaza";
    public const string ChequesPlazoPresentacionOtraPlaza = "Cheques.PlazoPresentacionOtraPlaza";
    public const string ChequesBloquearFueraDePlazo = "Cheques.BloquearFueraDePlazo";
    public const string ChequesCargoPorDevolucion = "Cheques.CargoPorDevolucion";
    public const string PartidasEscalonesDias = "Partidas.EscalonesDias";
    public const string PartidasDestinoVencido = "Partidas.DestinoVencido";
    public const string ExtractosDiasHabilesSinCarga = "Extractos.DiasHabilesSinCarga";
    public const string LibranzaDiasHabilesGiro = "Libranza.DiasHabilesGiro";
    public const string SarlaftUmbralDeclaracionOrigenFondos = "Sarlaft.UmbralDeclaracionOrigenFondos";
    public const string SarlaftUmbralTransaccionIndividual = "Sarlaft.UmbralTransaccionIndividual";
    public const string SarlaftUmbralTransaccionesMultiples = "Sarlaft.UmbralTransaccionesMultiples";
    public const string SarlaftFraccionamiento = "Sarlaft.Fraccionamiento";
    public const string SarlaftReporteEstado = "Sarlaft.Reporte.Estado";
    public const string SarlaftReporteAlcance = "Sarlaft.Reporte.Alcance";
    public const string SarlaftReporteExigeAusencia = "Sarlaft.Reporte.ExigeAusencia";

    // Feature 015, segunda ronda del 2026-10-27 (Anexo 2 TRSO): el código de la organización en la UIAF, el usuario SIREL y el código de producto de cada aplicación.
    public const string SarlaftReporteCodigoDeOrganizacion = "Sarlaft.Reporte.CodigoDeOrganizacion";
    public const string SarlaftReporteUsuarioSirel = "Sarlaft.Reporte.UsuarioSirel";
    public const string SarlaftReporteTiposDeProducto = "Sarlaft.Reporte.TiposDeProducto";
    public const string SarlaftPagadorTerceroFrecuenteTitulares = "Sarlaft.PagadorTerceroFrecuente.Titulares";
    public const string SarlaftConsignanteRepetidoPartidas = "Sarlaft.ConsignanteRepetido.Partidas";

    // ------------------------------------------------------------------------------------------------------ comunes (RCD, TES) --
    public const string SarlaftListasNoVinculantesEfecto = "Sarlaft.ListasNoVinculantes.Efecto";
    public const string ContabilidadFaltaDeRegla = "Contabilidad.FaltaDeRegla";
    public const string ContabilidadModoDePaso = "Contabilidad.ModoDePaso";
    public const string ConservacionAnios = "Conservacion.Anios";

    // ------------------------------------------------------------------------------------------------------- Tesorería (TES) --
    public const string GirosDiasSinResultado = "Giros.DiasSinResultado";
    public const string ChequesDiasSinCobrar = "Cheques.DiasSinCobrar";
    public const string ChequesDiasACuentaPorPagar = "Cheques.DiasACuentaPorPagar";
    public const string LotesTerceraPersonaParaResultado = "Lotes.TerceraPersonaParaResultado";
    public const string TesoreriaUnaPersonaHaceTodo = "UnaPersonaHaceTodo";
    /// <summary>Feature 034 (D-01): los tipos de comprobante con que se causa un egreso directo, separados por comas.</summary>
    public const string EgresoTiposDeComprobante = "Egreso.TiposDeComprobante";
    public const string CuentasDestinoDiasDeEspera = "CuentasDestino.DiasDeEspera";
    public const string CuentasDestinoExigeCertificacion = "CuentasDestino.ExigeCertificacion";
    public const string CuentasDestinoQuienPideAprueba = "CuentasDestino.QuienPideAprueba";
    public const string CuentasDestinoDiasDeMarca = "CuentasDestino.DiasDeMarca";
    public const string RemesasDiasParaConfirmar = "Remesas.DiasParaConfirmar";
    public const string ConciliacionDiasDeHolgura = "Conciliacion.DiasDeHolgura";
    public const string ConciliacionDiasPartidaAntigua = "Conciliacion.DiasPartidaAntigua";
    public const string ContabilidadCierreExigeConciliaciones = "Contabilidad.CierreExigeConciliaciones";
    public const string GmfTarifa = "Gmf.Tarifa";
    public const string GmfHechosGeneradoresDeEgresos = "Gmf.HechosGeneradoresDeEgresos";
    public const string GmfExencionDesembolsos = "Gmf.ExencionDesembolsos";
    public const string GmfRedondeo = "Gmf.Redondeo";

    // Feature 015, R2 (fase 38): la referencia de pago y la conciliación de los convenios.
    public const string ReferenciasDigitoDeVerificacion = "Referencias.DigitoDeVerificacion";
    public const string ConveniosToleranciaDeConciliacion = "Convenios.ToleranciaDeConciliacion";

    // Feature 015, T2 (fases 41 a 44): notas bancarias, liquidez y adquirentes.
    public const string NotasBancariasExigenAprobacion = "NotasBancarias.ExigenAprobacion";
    public const string LiquidezSemanasDeProyeccion = "Liquidez.SemanasDeProyeccion";
    public const string AdquirentesToleranciaDeConciliacion = "Adquirentes.ToleranciaDeConciliacion";

    /// <summary>El piso de <see cref="ConservacionAnios"/>: nunca menos de cinco años (Principio X; data-model §23).</summary>
    public const int PisoDeConservacion = 5;

    private static readonly EntregaDeModulo R0 = EntregaDeRecaudo.R0;
    private static readonly EntregaDeModulo R1 = EntregaDeRecaudo.R1;
    private static readonly EntregaDeModulo T0 = EntregaDeTesoreria.T0;
    private static readonly EntregaDeModulo T1 = EntregaDeTesoreria.T1;
    private static readonly EntregaDeModulo R2 = EntregaDeRecaudo.R2;
    private static readonly EntregaDeModulo T2 = EntregaDeTesoreria.T2;

    private static DefinicionDeParametro Pendiente(DefinicionDeParametro d, string quien) => d with { PendienteDeValidar = quien };

    private static DefinicionDeParametro SinValor(string modulo, string clave, string descripcion, EntregaDeModulo desde, string quien) =>
        Entero(modulo, clave, descripcion, string.Empty, desde) with { AdmiteVacio = true, PendienteDeValidar = quien };

    public static IReadOnlyList<DefinicionDeParametro> Definiciones { get; } = Construir();

    private static List<DefinicionDeParametro> Construir()
    {
        var lista = new List<DefinicionDeParametro>
        {
            // ---- caja y recibo (RCD) ----
            new()
            {
                Modulo = ModuloRecaudo, Clave = RecaudoHoraDeCorte, Tipo = TipoDeParametro.Time, DefectoSeguro = "18:00", DisponibleDesde = R0,
                Descripcion = "Hora de corte del día de Recaudo (FR-185): tiene que caer antes del ciclo diario de Cartera; se copia a la configuración al activar.",
            },
            SiNo(ModuloRecaudo, CajaArqueoCiego, "El cajero cuenta sin ver lo esperado (D6).", true, R0),
            Eleccion(ModuloRecaudo, CajaBaseModo, "Cómo se lleva la base de la caja: base diaria o fondo fijo (D7).", ["DailyBase", "FixedFund"], "DailyBase", R0),
            SiNo(ModuloRecaudo, CajaUnaSesionPorCajero, "Un cajero tiene a lo sumo una sesión abierta, en Recaudo y en el punto de venta (D8).", true, R0),
            SiNo(ModuloRecaudo, CajaDobleCustodia, "La bóveda exige dos custodios (D8).", true, R0),
            Eleccion(ModuloRecaudo, CajaTratamientoFaltante,
                "Qué se hace con un faltante aprobado, en Recaudo y en el punto de venta: cuenta por cobrar al cajero o gasto (D34). Con el arqueo sencillo va al gasto.",
                ["CashierReceivable", "Expense"], "Expense", R0),
            SinValor(ModuloRecaudo, CajaSobrantesDiasAntesDeIngreso, "Días que un sobrante espera antes de pasar a ingreso; sin valor, no pasa solo (P8).", R0, PendienteContadora),
            SiNo(ModuloRecaudo, CajaAdmiteCheque, "La caja recibe cheques (D21, D37; P2).", false, R0),
            SiNo(ModuloRecaudo, CajaAdmiteChequeDeTercero, "La caja recibe cheques de terceros (D21).", true, R0),
            SiNo(ModuloRecaudo, CajaAdmitePosfechadoEnCustodia, "La caja recibe cheques posfechados en custodia (D37).", false, R0),
            SiNo(ModuloRecaudo, CajaCobroSoloDeSuOficina, "Un punto cobra sólo las obligaciones de su oficina (D36).", false, R0),
            Entero(ModuloRecaudo, CajaFechaValorAnteriorMaxDias, "Días hacia atrás que admite la fecha valor de un recibo de caja (FR-192).", "0", R0),
            Eleccion(ModuloRecaudo, ReciboOrdenDeImputacion, "Orden en que los medios se imputan a las aplicaciones: inmediatos primero y el cheque al final (D35).",
                ["InmediatosPrimeroChequeAlFinal", "ElegidoEnCaja"], "InmediatosPrimeroChequeAlFinal", R0),

            // ---- reglas de lo que se paga en caja (RCD, 2026-11-16, pedido del dueño) ----
            SiNo(ModuloRecaudo, CajaCajeroCierraSuSesionOlvidada,
                "El mismo cajero cierra su sesión olvidada (la que quedó abierta después de la hora de corte) con «Arquear y cerrar», sin supervisor ni testigo: para cooperativas donde una sola persona atiende la caja. Con «No», la cierra un supervisor con testigo.",
                false, R1),
            Eleccion(ModuloRecaudo, CajaFormaDeConteoDelEfectivo,
                "Cómo se cuenta el efectivo al abrir la caja y al arquear (Recaudo y punto de venta): «Denominaciones» billete por billete, «ValorGlobal» un solo valor, «AElegir» lo decide quien cuenta. Los movimientos con la bóveda siguen por denominaciones.",
                [ConteoAElegir, ConteoPorDenominaciones, ConteoPorValorGlobal], ConteoAElegir, R0),
            SiNo(ModuloRecaudo, CajaSesionUnica,
                "Caja única: quien vende y recauda abre y cierra una sola caja. La sesión de Recaudo abre con ella la caja del punto de venta vinculada a su caja (Configuración de Recaudo → Cajas) y al cerrar la cierra cuadrada y arquea todo junto. El efectivo del punto de venta pasa a la caja fuerte y entra a Recaudo por el rol «Puente de la caja del punto de venta»: configure las dos cuentas iguales.",
                false, R0),
            SiNo(ModuloRecaudo, CajaSoloCajerosAsignados,
                "Sólo los cajeros asignados abren la caja, en Recaudo, en el punto de venta y en la caja única. En Recaudo los cajeros se asignan en Configuración → Cajas y cajeros; en el punto de venta, en Ventas → Puntos de venta → Cajas → «Cajeros» (una caja del punto de venta unida a una de Recaudo también la abren los cajeros de esa caja). Una caja del punto de venta sin cajeros asignados la abre cualquiera con acceso al punto. Con «No» no se mira la asignación al abrir.",
                true, R0),
            SiNo(ModuloRecaudo, CajaBovedaConCustodio,
                "La caja fuerte o bóveda de la oficina tiene custodio: quien lleva o saca efectivo de ella es uno de sus custodios o nombra al custodio que lo recibe o lo entrega (Configuración de Recaudo → Bóvedas → Custodios). Con «No» cualquier cajero de la oficina la usa y su saldo queda como referencia.",
                false, R1),
            Eleccion(ModuloRecaudo, CajaQuienUsaLaBoveda,
                "Cuando la oficina trabaja con caja principal (los cajeros le entregan el efectivo a la caja principal), qué cajas llevan y sacan efectivo de la caja fuerte: «TodasLasCajas» (el defecto) o «SoloCajaPrincipal». Con bóveda propia la usan todas.",
                [BovedaTodasLasCajas, BovedaSoloCajaPrincipal], BovedaTodasLasCajas, R1),
            Eleccion(ModuloRecaudo, CajaConsignacionDesdeLaCaja,
                "Qué cajas consignan efectivo directo al banco desde Egresos de caja («Consignación al banco»), sin llevarlo antes a la caja fuerte: «No» (el defecto), «SoloCajaPrincipal» (la caja principal de la oficina) o «TodasLasCajas». La consignación sale del efectivo del arqueo, deja la remesa en tránsito en Tesorería (que la confirma contra el extracto o con la constancia) y se anula mientras siga en tránsito y la sesión esté abierta. Pide el permiso «Remesar» de la bóveda.",
                [ConsignacionNo, ConsignacionSoloCajaPrincipal, ConsignacionTodasLasCajas], ConsignacionNo, R1),
            SiNo(ModuloRecaudo, CajaPuntoDeVentaEntregaALaCajaPrincipal,
                "En una oficina con caja principal, el efectivo que una caja del punto de venta (que no está en la caja única) retira a la caja fuerte —al cerrar o a mano— lo recibe y lo cuenta la caja principal de Recaudo, en «Entregas por recibir» de Mi caja. Si cuenta distinto, la diferencia va al cajero del punto de venta o al gasto según Caja.FaltanteDelArqueoSencillo, y el sobrante a sobrantes de caja. Rige desde el inicio de la vigencia en «Sí»: los retiros anteriores no se piden.",
                false, R1),
            Eleccion(ModuloRecaudo, CajaPuntoDeVentaEnRecaudo,
                "El punto de venta dentro de Recaudo. «No» (el defecto): cada uno con lo suyo. «Ver»: las cajas del punto de venta —las unidas a una caja de Recaudo y las sueltas— salen en Cajas del día de Recaudo con su estado y su efectivo. «Concentrar»: además todo el efectivo del punto de venta llega a la caja principal: con la caja única, al entregar o llevar a la caja fuerte desde Recaudo el sistema pasa primero a Recaudo el efectivo del punto de venta, y la caja del punto de venta unida ya no registra movimientos de caja por su lado; la caja suelta, al cerrar, sólo entrega a la caja principal o lleva a la caja fuerte (el fondo fijo se queda), y la caja principal no cierra mientras una caja suelta de la oficina siga abierta. «Concentrar» exige una caja principal en la oficina (Configuración de Recaudo → Bóvedas, modo caja principal).",
                [PuntoDeVentaEnRecaudoNo, PuntoDeVentaEnRecaudoVer, PuntoDeVentaEnRecaudoConcentrar], PuntoDeVentaEnRecaudoNo, R1),
            SiNo(ModuloRecaudo, CajaCierreDelDiaUnico,
                "Un solo cierre del día por oficina, desde Recaudo → Cierre del día: muestra cada caja de Recaudo y del punto de venta de la oficina y sólo cierra cuando todas están cerradas, sin entregas por recibir, sin diferencias por resolver y sin solicitudes de reapertura; al cerrar quedan cerrados también los días del punto de venta de la oficina (sin remesa: el efectivo ya está en la caja principal o en la caja fuerte) y reabrir el día de Recaudo los reabre. El cierre del día del punto de venta ya no se hace por su lado. Sólo se enciende con Caja.PuntoDeVentaEnRecaudo en «Concentrar».",
                false, R1),
            new DefinicionDeParametro
            {
                Modulo = ModuloRecaudo,
                Clave = CajaRechazoDeEntregasDelPuntoDeVenta,
                Tipo = TipoDeParametro.Text,
                DefectoSeguro = string.Empty,
                AdmiteVacio = true,
                Patron = RechazoDeEntregasDelPuntoDeVenta.Patron,
                OpcionesMultiples = RechazoDeEntregasDelPuntoDeVenta.Nombres,
                DisponibleDesde = R1,
                Descripcion = "Qué puede hacer la caja principal (o un supervisor desde Cajas del día) con una entrega de una caja del punto de venta que no le llegó, "
                    + "separado por coma: «VuelveALaCaja» (quedó en el cajón del cajero: entra como ingreso cuando se abra la siguiente sesión de esa caja, que cuenta "
                    + "la base sin ese valor), «CajaFuerte» (está en la caja fuerte: entra a ella contada por billetes, con un custodio) y «ACargoDelCajero» (nadie lo "
                    + "tiene: queda como faltante del cajero del punto de venta). Rechazar pide el permiso «Rechazar entregas del punto de venta» y un motivo. Vacío "
                    + "(el defecto): las entregas sólo se reciben.",
            },
            SiNo(ModuloRecaudo, CajaEntregaConConfirmacion,
                "La entrega de efectivo a la caja principal o a otra caja la confirma quien recibe: sale de inmediato de la caja que entrega y entra a la que recibe cuando su cajero la cuenta y la confirma (o la devuelve). Si cuenta distinto, la diferencia vuelve al arqueo de quien entregó. Ninguna de las dos cajas cierra con entregas por recibir. Con «No» el traslado entra de una vez a la otra caja.",
                true, R1),
            SiNo(ModuloRecaudo, CajaConsignacionConfirmaConConstancia,
                "Cuando el cajero consigna desde la caja y adjunta la constancia del banco, la remesa queda confirmada en el mismo momento y el dinero queda en el banco, sin pasar por la confirmación de Tesorería. Sin constancia la remesa queda en tránsito como siempre. Con «No» toda consignación queda en tránsito hasta que Tesorería la confirme.",
                false, R1),
            SiNo(ModuloRecaudo, CajaMovimientoSinTopeDeEfectivo,
                "La entrega de efectivo a otra caja o a la caja principal y lo que se lleva a la caja fuerte se registran por el valor que digita el cajero, aunque pase del efectivo esperado de su caja de Recaudo. Sirve con la caja única: el efectivo de las ventas del punto de venta entra a Recaudo al arquear y, hasta entonces, no se podía entregar. La caja puede quedar en negativo durante el día y el arqueo del cierre muestra la diferencia si la hay. Con «No» no se entrega más de lo esperado.",
                false, R1),
            Eleccion(ModuloRecaudo, CajaSoporteDelEgreso,
                "La foto o el archivo de la factura del egreso vario: «Opcional» (el defecto) se puede adjuntar; «Obligatorio» no se entrega el egreso vario sin ella.",
                [SoporteOpcional, SoporteObligatorio], SoporteOpcional, R1),
            Entero(ModuloRecaudo, CajaDiasParaLegalizar,
                "Días que un egreso de un concepto que se legaliza en Contabilidad puede quedar sin legalizar antes de avisar (alerta «Egreso de caja por legalizar»); 0 no avisa.",
                "5", R1),
            SiNo(ModuloRecaudo, CajaArqueoEstricto,
                "Arqueo estricto en la caja de Recaudo y en la del punto de venta. Con «No» (el defecto) el arqueo es sencillo: se ve lo esperado, el motivo se pide sólo si la diferencia pasa la tolerancia, la diferencia queda resuelta al cerrar con el faltante al gasto, la sesión olvidada la cierra su cajero o un supervisor sin testigo, el movimiento con la bóveda no pide segundo custodio y el acta y los soportes son opcionales. Con «Sí» rigen el arqueo ciego, la doble custodia, el tratamiento del faltante y la aprobación por otra persona.",
                false, R1),
            Eleccion(ModuloRecaudo, CajaFaltanteDelArqueoSencillo,
                "A dónde va el faltante con el arqueo sencillo (Caja.ArqueoEstricto en «No»), en Recaudo y en el punto de venta: «Gasto» (el defecto) o «Cajero», a la cuenta por cobrar al cajero (rol «Cuenta por cobrar al cajero» en Recaudo, «Faltante» en el punto de venta) con él como tercero. El sobrante lleva siempre al cajero como tercero; si va a una cuenta por pagar al cajero o al ingreso lo decide la cuenta del rol «Sobrantes de caja» (Recaudo) y «Sobrante» (punto de venta).",
                [FaltanteAlGasto, FaltanteAlCajero], FaltanteAlGasto, R1),
            Eleccion(ModuloRecaudo, CajaCierreCiego,
                "Cierre ciego con el arqueo sencillo (Caja.ArqueoEstricto en «No»), en Recaudo y en el punto de venta. «No» (el defecto): se ve lo esperado. «SoloEfectivo»: el efectivo se cuenta sin ver lo esperado; tarjetas, transferencias y demás medios muestran lo esperado y vienen llenos con él. «TodosLosMedios»: ningún medio muestra lo esperado. Lo oculto se ve al registrar el conteo. Si la diferencia pasa la tolerancia y no escribió el motivo, el sistema lo pide antes de cerrar. Lo demás del arqueo sencillo sigue igual. En el punto de venta, quien ve todas las sesiones sigue viendo lo esperado de las ajenas, no de la suya. Con el arqueo estricto manda «El cajero cuenta sin ver lo esperado» (Caja.ArqueoCiego).",
                [CierreCiegoNo, CierreCiegoSoloEfectivo, CierreCiegoTodosLosMedios], CierreCiegoNo, R1),
            Eleccion(ModuloRecaudo, CajaCorreccionDelCuadre,
                "Cómo se corrige el cuadre de una caja de Recaudo ya cerrada mientras el día no se ha cerrado. «SoloSupervisor» (el defecto): sólo el ajuste del supervisor, con aprobación presente. «ElCajeroCorrige»: en Mi caja, «Corregir mi arqueo» abre el mismo arqueo con lo que contó; pide motivo y no aprobación, el arqueo anterior queda reemplazado y en la contabilidad sólo entra la diferencia. «ReaperturaConAprobacion»: el cajero pide reabrir su caja con un motivo; la aprueba o la rechaza el cajero de la caja principal o, si ésta no está abierta, un supervisor; aprobada, la caja vuelve a abrir, el arqueo de cierre se anula con su reverso contable y el cajero registra lo que faltó y vuelve a cerrar. «Ambas»: las dos. No se corrige ni se reabre si la caja principal ya recibió el efectivo del cierre, si se llevó a la caja fuerte, si la diferencia ya se cobró o pasó a ingreso o si el supervisor ya ajustó la caja: queda el ajuste del supervisor.",
                [CorreccionSoloSupervisor, CorreccionElCajeroCorrige, CorreccionReaperturaConAprobacion, CorreccionAmbas], CorreccionSoloSupervisor, R1),
            SiNo(ModuloRecaudo, CajaUnaPersonaHaceTodo,
                "Una sola persona hace todo en la caja (feature 031): quien registra una operación también la aprueba o la confirma con su segundo factor —fecha valor anterior, anulación, egreso vario, ajuste y reclasificación de la sesión, diferencia del arqueo, sobrante a ingreso, clasificación de partidas, entrega entre cajas y desde el punto de venta, custodio que recibe el efectivo y conciliación de convenios—. Siguen rigiendo el monto máximo de cada aprobador y el segundo factor; las alertas de cumplimiento (SARLAFT) las sigue liberando otra persona. Queda en la auditoría que se hizo sin segunda persona.",
                false, R1),
            new()
            {
                Modulo = ModuloRecaudo, Clave = CajaMedioDeSaldoAFavor, Tipo = TipoDeParametro.Text, DefectoSeguro = string.Empty, AdmiteVacio = true, DisponibleDesde = R1,
                Patron = @"^[A-Za-z0-9_\-]{1,20}$",
                Descripcion = "Código del medio de pago «Saldo a favor» (feature 031): con él la caja usa los saldos a favor de la persona para pagar cualquier ítem del recibo, de lo más antiguo a lo más nuevo, sin que entre dinero. El medio se crea sin arqueo y su rol «Medio por cobrar» va en la matriz de Recaudo a la cuenta donde viven los saldos a favor (la del rol «Puente de devolución»). Anular el recibo devuelve el saldo. Vacío = la caja no ofrece los saldos a favor.",
            },
            SiNo(ModuloRecaudo, CajaCajeroApruebaSuDiferencia,
                "Quien contó o cerró la sesión aprueba con motivo su propia diferencia de arqueo sobre la tolerancia (sin otra persona): para cooperativas donde una sola persona atiende la caja. El tope del permiso Receipts.Count.ApproveDifference sigue rigiendo.",
                false, R1),
            SiNo(ModuloRecaudo, CajaConMoraSoloExigible,
                "Un crédito con cuotas vencidas (o que vencen hoy) sólo admite en caja la cancelación total, lo exigible o una cuota exigible: no se anticipa ni se abona a capital. El interés ya causado de la cuota del período en curso no cuenta como mora.",
                true, R1),
            SiNo(ModuloRecaudo, CajaConMoraPermiteAnticipar,
                "Con «Con mora sólo lo exigible» encendido, permite que el mismo recibo pague lo vencido y además anticipe cuotas, abone a capital o use otra modalidad. Anticipo, valor libre, cuota del ciclo y abono a capital cubren primero lo vencido; una cuota futura se anticipa sólo detrás de «Lo exigible» por lo vencido, en el mismo recibo.",
                false, R1),
            SiNo(ModuloRecaudo, CajaRedondeoAlPeso,
                "La caja cobra cada crédito en pesos enteros: si lo que se paga trae centavos, suma los que faltan para el peso siguiente y entran al mismo crédito como anticipo de la cuota siguiente. Si el crédito no tiene dónde recibirlos (una cancelación), se cobran los centavos.",
                true, R1),
            SiNo(ModuloRecaudo, CajaAnticipoMinimoUnaCuota,
                "Un crédito sin nada exigible exige en caja al menos una cuota completa en la cuota del ciclo, y en la cuota específica lo que cuesta anticiparla completa.",
                true, R1),
            SiNo(ModuloRecaudo, CajaCargarExigibleAlElegir,
                "Al elegir la persona en la caja, lo exigible entra solo a «Qué paga». Con «No», la caja muestra lo que puede pagar y lo exigible entra con «Lo exigible» (F4) o con «Todo para cancelar» (F7).",
                false, R1),
            new()
            {
                Modulo = ModuloRecaudo, Clave = CajaPrelacionPorClase, Tipo = TipoDeParametro.Text, DefectoSeguro = string.Empty, AdmiteVacio = true, DisponibleDesde = R1,
                Patron = @"^(?!.*\b(\w+)\b.*\b\1\b)(Aportes|Creditos|Ahorros|Facturas|Conceptos)(\s*,\s*(Aportes|Creditos|Ahorros|Facturas|Conceptos))*$",
                Descripcion = "Prelación por clase de producto en caja: clases separadas por coma, sin repetir (Aportes, Creditos, Ahorros, Facturas, Conceptos). Mientras la persona tenga algo exigible de una clase sin cubrir, no se paga nada de las que siguen; vacío = libre.",
            },

            // ---- cheques, partidas, extractos, libranza (RCD) ----
            Pendiente(Entero(ModuloRecaudo, ChequesPlazoPresentacionMismaPlaza, "Días para presentar un cheque de la misma plaza (C. Co. art. 718); informativo.", "15", R0), PendienteDueno),
            Pendiente(Entero(ModuloRecaudo, ChequesPlazoPresentacionOtraPlaza, "Meses para presentar un cheque de otra plaza (C. Co. art. 718); informativo.", "1", R0), PendienteDueno),
            Pendiente(SiNo(ModuloRecaudo, ChequesBloquearFueraDePlazo, "Bloquear el cheque fuera de su plazo de presentación (sin esta bandera, sólo avisa).", false, R0), PendienteDueno),
            Pendiente(SiNo(ModuloRecaudo, ChequesCargoPorDevolucion, "Cobrar el cargo del cheque devuelto (C. Co. art. 731).", false, R0), PendienteDueno),
            new()
            {
                Modulo = ModuloRecaudo, Clave = PartidasEscalonesDias, Tipo = TipoDeParametro.Text, DefectoSeguro = "30,60,90", DisponibleDesde = R0,
                Patron = @"^\d{1,4}(,\d{1,4})*$", PendienteDeValidar = PendienteContadora,
                Descripcion = "Escalones de antigüedad de las partidas por identificar, en días separados por coma (D10).",
            },
            Pendiente(Eleccion(ModuloRecaudo, PartidasDestinoVencido, "Qué pasa con una partida vencida: sigue como pasivo o pasa a ingreso con aprobación (D10, P8).",
                ["SiguenComoPasivo", "Ingreso"], "SiguenComoPasivo", R0), PendienteContadora),
            Entero(ModuloRecaudo, ExtractosDiasHabilesSinCarga, "Días hábiles sin extracto cargado antes de avisar (FR-196); informativo.", "2", R0),
            Pendiente(Entero(ModuloRecaudo, LibranzaDiasHabilesGiro, "Días hábiles que tiene la pagaduría para girar (Ley 1527 art. 6); informativo.", "3", R1), PendienteDueno),

            // ---- egresos de caja y su GMF (RCD, R1, fase 26) ----
            SiNo(ModuloRecaudo, CajaEgresosVarios, "La caja entrega egresos varios por concepto (FR-055); apagado por defecto y, encendido, con aprobación y el tope del concepto.", false, R1),
            Pendiente(NumeroDecimal(ModuloRecaudo, GmfTarifa, "Tarifa del GMF de los egresos de caja como fracción (ET art. 871).", "0.004", R1) with { Maximo = 1m },
                PendienteTributarista),
            Pendiente(Eleccion(ModuloRecaudo, GmfHechosGeneradoresDeEgresos,
                "Qué egresos de caja causan GMF: las devoluciones de saldos a favor (DevolucionesYPartidas), también los varios (Todos) o ninguno; nunca lo que el origen ya liquidó (FR-205).",
                ["DevolucionesYPartidas", "Todos", "Ninguno"], "DevolucionesYPartidas", R1), PendienteTributarista),
            Pendiente(Eleccion(ModuloRecaudo, GmfRedondeo, "Redondeo del GMF de los egresos de caja.", ["AlPeso", "SinRedondeo"], "AlPeso", R1), PendienteTributarista),

            // ---- identificación por reglas y consignación reportada (RCD, R1, fase 27) ----
            SiNo(ModuloRecaudo, IdentificacionAplicarAlCargar,
                "Lo propuesto con referencia exacta por una regla marcada se aplica al cargar el extracto, a nombre de quien lo carga (D15); si no, sólo se propone.", false, R1),
            Eleccion(ModuloRecaudo, ConsignacionReportadaModo, "La consignación reportada en ventanilla queda por verificar hasta el extracto o se aplica de inmediato (D11).",
                ["PorVerificar", "AplicarDeInmediato"], "PorVerificar", R1),
            Pendiente(Entero(ModuloRecaudo, ConsignacionReportadaDiasParaVerificar,
                "Días sin encontrar la consignación reportada en el extracto antes de alertar (FR-069); informativo.", "3", R1), PendienteDueno),
            Entero(ModuloRecaudo, ConsignacionReportadaDiasDeVentana,
                "Días antes del movimiento del extracto en que se busca la consignación reportada que lo confirma (FR-067).", "5", R1),

            // ---- SARLAFT (RCD) ----
            Pendiente(NumeroDecimal(ModuloRecaudo, SarlaftUmbralDeclaracionOrigenFondos, "Valor por operación desde el que se exige la declaración de origen de fondos (P7).", "5000000", R0), PendienteCumplimiento),
            Pendiente(NumeroDecimal(ModuloRecaudo, SarlaftUmbralTransaccionIndividual, "Umbral de la transacción individual del reporte a la UIAF (Anexo 2 del Título V de la CBJ; CE 72 de 2024 prorrogada por CE 95 de 2026).", "5000000", R0), PendienteCumplimiento),
            Pendiente(NumeroDecimal(ModuloRecaudo, SarlaftUmbralTransaccionesMultiples, "Umbral de las transacciones múltiples de un titular en el mes calendario (Anexo 2 del Título V de la CBJ; CE 72 de 2024 prorrogada por CE 95 de 2026).", "30000000", R0), PendienteCumplimiento),
            new()
            {
                Modulo = ModuloRecaudo, Clave = SarlaftFraccionamiento, Tipo = TipoDeParametro.Text, DefectoSeguro = "3;7", DisponibleDesde = R0,
                Patron = @"^\d{1,3};\d{1,3}$", PendienteDeValidar = PendienteCumplimiento,
                Descripcion = "Señal de fraccionamiento: «operaciones;días» bajo el umbral de declaración (3 en 7 días).",
            },
            Pendiente(Eleccion(ModuloRecaudo, SarlaftReporteEstado, "Estado del reporte de transacciones en efectivo por período (la suspensión de 2025 se registra como vigencia).",
                ["Vigente", "Suspendido"], "Vigente", R0), PendienteCumplimiento),
            Pendiente(Eleccion(ModuloRecaudo, SarlaftReporteAlcance,
                "Qué medios entran al reporte a la UIAF: efectivo, cheque y plataforma virtual (Anexo 2 TRSO), efectivo y cheque, o sólo efectivo («Todas» equivale al primero).",
                ["EfectivoChequeYPlataforma", "EfectivoYCheque", "SoloEfectivo", "Todas"], "EfectivoChequeYPlataforma", R0), PendienteCumplimiento),
            Pendiente(SiNo(ModuloRecaudo, SarlaftReporteExigeAusencia,
                "Sin transacciones que reportar, recordar que el reporte de ausencia se presenta en SIREL dentro de los 20 días siguientes al corte (no va en el archivo).", true, R0),
                PendienteCumplimiento),
            new()
            {
                Modulo = ModuloRecaudo, Clave = SarlaftReporteCodigoDeOrganizacion, Tipo = TipoDeParametro.Text, DefectoSeguro = string.Empty, AdmiteVacio = true,
                DisponibleDesde = R0, Patron = @"^[0-9A-Z]{10}$",
                Descripcion = "Código de la organización ante la UIAF, SSTTTCCCCC (sector, tipo y código que asigna la Supersolidaria): va en el encabezado, la cola y el nombre del archivo; sin él no se genera.",
            },
            new()
            {
                Modulo = ModuloRecaudo, Clave = SarlaftReporteUsuarioSirel, Tipo = TipoDeParametro.Text, DefectoSeguro = string.Empty, AdmiteVacio = true, DisponibleDesde = R0,
                Patron = @"^\S{1,60}$",
                Descripcion = "Usuario SIREL con que la cooperativa carga el reporte a la UIAF (ligado a la identificación de quien lo carga); sin él no se genera.",
            },
            new()
            {
                Modulo = ModuloRecaudo, Clave = SarlaftReporteTiposDeProducto, Tipo = TipoDeParametro.Text,
                DefectoSeguro = "Loan=08;Account=01;MiscConcept=17;CommercialReceivable=71;PendingApplication=07;PointOfSale=71", DisponibleDesde = R0,
                Patron = @"^[A-Za-z]+(:[0-9A-Za-z-]+)?=\d{2}(;[A-Za-z]+(:[0-9A-Za-z-]+)?=\d{2})*$", PendienteDeValidar = PendienteCumplimiento,
                Descripcion = "Código de producto del reporte a la UIAF (tabla 7.1 del Anexo 2) por clase de aplicación —Loan, Account, MiscConcept, CommercialReceivable, PendingApplication, PointOfSale—; «Clase:prefijo=código» lo precisa por el prefijo del número del producto (Account:AP=70 para aportes, Account:CD=05 para CDAT).",
            },
            Pendiente(Entero(ModuloRecaudo, SarlaftPagadorTerceroFrecuenteTitulares,
                "Señal de pagador tercero frecuente: titulares distintos para los que una persona entregó efectivo en el mes calendario.", "3", R0) with { Minimo = 1 },
                PendienteCumplimiento),
            Pendiente(Entero(ModuloRecaudo, SarlaftConsignanteRepetidoPartidas,
                "Señal de consignante no identificado repetido: partidas por identificar abiertas del mismo consignante que la levantan.", "2", R0) with { Minimo = 1 },
                PendienteCumplimiento),
        };

        // ---- comunes: una definición por módulo ----
        foreach (var (modulo, desde, modoDePaso) in new[] { (ModuloRecaudo, R0, "PorLotes"), (ModuloTesoreria, T0, "EnLinea") })
        {
            lista.Add(Eleccion(modulo, SarlaftListasNoVinculantesEfecto, "Qué hace una coincidencia en una lista no vinculante: sigue con alerta o retiene (D22). Las vinculantes bloquean siempre.",
                ["Sigue", "Retiene"], "Sigue", desde));
            lista.Add(Eleccion(modulo, ContabilidadFaltaDeRegla, "Sin regla contable para un hecho: bloquear la operación o advertir y seguir (D25).",
                ["Bloquear", "Advertir"], "Bloquear", desde));
            lista.Add(Eleccion(modulo, ContabilidadModoDePaso, "Cómo pasan los hechos a Contabilidad: en línea, por lotes o no pasan (D25).",
                ["EnLinea", "PorLotes", "NoPasa"], modoDePaso, desde));
            lista.Add(Pendiente(Entero(modulo, ConservacionAnios, "Años de conservación de documentos y auditoría (C. Co. art. 60); nunca menos de cinco.", "10", desde)
                with { Minimo = PisoDeConservacion }, PendienteTributarista));
        }

        lista.AddRange(
        [
            // ---- giros, cheques, lotes, cuentas destino, remesas, conciliación (TES) ----
            Pendiente(Entero(ModuloTesoreria, GirosDiasSinResultado, "Días hábiles de una orden enviada sin resultado antes de avisar; informativo.", "3", T0), PendienteDueno),
            Pendiente(Entero(ModuloTesoreria, ChequesDiasSinCobrar, "Días de un cheque girado sin cobrar antes de avisar; informativo.", "30", T0), PendienteDueno),
            Pendiente(Entero(ModuloTesoreria, ChequesDiasACuentaPorPagar, "Días de un cheque sin cobrar antes de proponer pasarlo a cuenta por pagar.", "180", T0), PendienteDueno),
            SiNo(ModuloTesoreria, TesoreriaUnaPersonaHaceTodo,
                "Una sola persona hace todo en Tesorería (feature 030): quien prepara un lote o un traslado también lo aprueba, descarga el archivo del lote y revisa sus órdenes marcadas, y una orden manual queda aprobada con una sola aprobación, que puede dar quien la preparó (nunca el beneficiario). Queda el nombre de quien hizo cada paso en la auditoría.",
                false, T0),
            new()
            {
                Modulo = ModuloTesoreria, Clave = EgresoTiposDeComprobante, Tipo = TipoDeParametro.Text, DefectoSeguro = "CG", DisponibleDesde = T0,
                Descripcion = "Tipos de comprobante con que se causa un egreso directo (feature 034), por código y separados por comas (por ejemplo «CG» o «CG,CEC»). Sólo sirven tipos de uso manual y activos; los demás no aparecen en el egreso.",
            },
            SiNo(ModuloTesoreria, LotesTerceraPersonaParaResultado, "El resultado de un lote lo registra una tercera persona, distinta de quien lo preparó y quien lo aprobó (D18).", false, T0),
            SiNo(ModuloTesoreria, CuentasDestinoExigeCertificacion,
                "La cuenta bancaria de una persona (cuenta destino de giros) exige la certificación bancaria adjunta (PDF) al pedirla. Con «No» se digitan banco y número sin certificación; adjuntarla sigue siendo posible.",
                true, T0),
            SiNo(ModuloTesoreria, CuentasDestinoQuienPideAprueba,
                "Quien pide la cuenta bancaria de una persona también puede aprobarla o rechazarla (sin otra persona): para cooperativas donde una sola persona hace todo. Queda su nombre como quien pidió y quien decidió.",
                false, T0),
            SinValor(ModuloTesoreria, CuentasDestinoDiasDeEspera, "Días de espera desde la aprobación de una cuenta destino hasta poder girarle; sin valor, sin espera (D40, P4).", T0, PendienteDueno),
            SinValor(ModuloTesoreria, CuentasDestinoDiasDeMarca, "Días en que una cuenta destino recién cambiada lleva la marca de cambio; sin valor, sin marca (D40, P4).", T0, PendienteDueno),
            Entero(ModuloTesoreria, RemesasDiasParaConfirmar, "Días para confirmar en el banco una remesa de efectivo antes de avisar.", "2", T0),
            Entero(ModuloTesoreria, ConciliacionDiasDeHolgura, "Días de holgura en la fecha para el cruce automático de la conciliación (FR-216).", "3", T0),
            Pendiente(Entero(ModuloTesoreria, ConciliacionDiasPartidaAntigua,
                "Días de una partida conciliatoria abierta antes de alertar como antigua (Tesoreria.PartidaConciliatoriaAntigua); informativo.", "30", T0), PendienteDueno),
            SiNo(ModuloTesoreria, ContabilidadCierreExigeConciliaciones, "El cierre del mes contable exige las conciliaciones cerradas (D29); hasta entonces sólo avisa.", false, T1),

            // ---- GMF (TES) ----
            Pendiente(NumeroDecimal(ModuloTesoreria, GmfTarifa, "Tarifa del gravamen a los movimientos financieros como fracción (ET art. 871).", "0.004", T0) with { Maximo = 1m },
                PendienteTributarista),
            Pendiente(Eleccion(ModuloTesoreria, GmfHechosGeneradoresDeEgresos, "Qué egresos generan GMF: devoluciones de saldos a favor y partidas gravadas (DUR 1625 de 2016).",
                ["DevolucionesYPartidas", "Todos", "Ninguno"], "DevolucionesYPartidas", T0), PendienteTributarista),
            Pendiente(SiNo(ModuloTesoreria, GmfExencionDesembolsos, "El desembolso al deudor está exento (ET art. 879).", true, T0), PendienteTributarista),
            Pendiente(Eleccion(ModuloTesoreria, GmfRedondeo, "Redondeo del GMF.", ["AlPeso", "SinRedondeo"], "AlPeso", T0), PendienteTributarista),

            // ---- R2 (fase 38): referencias de pago y convenios (RCD) ----
            Pendiente(Eleccion(ModuloRecaudo, ReferenciasDigitoDeVerificacion,
                "Algoritmo del dígito de verificación de la referencia de pago estable de cada producto (FR-090): sin dígito, módulo 10 o módulo 11.",
                ["None", "Modulo10", "Modulo11"], "Modulo10", R2), PendienteDueno),
            Pendiente(NumeroDecimal(ModuloRecaudo, ConveniosToleranciaDeConciliacion,
                "Diferencia sin explicar (en pesos) que admite la conciliación de un convenio sin la aprobación de otra persona (FR-093); cero, toda diferencia sin explicar se aprueba.",
                "0", R2) with { Minimo = 0 }, PendienteDueno),

            // ---- T2 (fases 41 a 44): notas bancarias, liquidez y adquirentes (TES) ----
            Pendiente(SiNo(ModuloTesoreria, NotasBancariasExigenAprobacion, "Una nota bancaria (GMF, comisión, intereses, impuestos) exige la aprobación de otra persona antes de su hecho (FR-130).",
                true, T2), PendienteDueno),
            Pendiente(Entero(ModuloTesoreria, LiquidezSemanasDeProyeccion, "Semanas que proyecta el flujo de caja (FR-138).", "13", T2) with { Minimo = 1 }, PendienteDueno),
            Pendiente(NumeroDecimal(ModuloTesoreria, AdquirentesToleranciaDeConciliacion,
                "Diferencia sin explicar (en pesos) que admite la conciliación de un adquirente sin la aprobación de otra persona (FR-133).", "0", T2) with { Minimo = 0 },
                PendienteDueno),
        ]);

        return lista;
    }
}
