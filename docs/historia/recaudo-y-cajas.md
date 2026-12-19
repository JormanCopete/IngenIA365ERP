# Recaudo y cajas

> Historia movida **tal cual** desde `CLAUDE.md` el 2026-12-12 (feature 036, etapa 2): el texto es el que tenía la guía raíz,
> con sus fechas y su estado de entonces. Sólo son nuevos este aviso y los títulos. Índice: [README.md](README.md).

## Caja única y conteo del efectivo

- **Caja única y conteo del efectivo (2026-11-23, pedido del dueño)**: `Caja.FormaDeConteoDelEfectivo` (RCD; `AElegir` por defecto,
  `Denominaciones`, `ValorGlobal`) rige el conteo al abrir y arquear en Recaudo y en el punto de venta; el arqueo muestra por medio sólo su forma de
  contarlo, la diferencia mientras se cuenta y el motivo sólo si hay diferencia. `Caja.SesionUnica` (apagado): la sesión de Recaudo abre la caja del
  punto de venta vinculada (`RCD_CashBoxes.PosCashRegisterPublicId`, `INV_CashSessions.LinkedSessionPublicId`) con base cero y al arquear la cierra
  cuadrada (efectivo a la caja fuerte) y entra lo recibido (`CashMovementKindR.FromPointOfSale`; el efectivo emite `Caja` ← `PuenteDelPuntoDeVenta`)
  para un solo arqueo. Coordinador sin transacción propia, `CajaUnica`, con claves derivadas. Migración aditiva `CajaUnica`. Receta:
  `docs/manual/caja-unica.md`.
  - **Revisión del 2026-11-25** (pedido del dueño: «simple y seguro»):
    - Los parámetros `RCD` se cambian en Recaudo → Configuración → Parámetros (`/api/receipts/parameters`, `Receipts.Setup.*`) y los `TES` en
      Tesorería → Parámetros (`/api/treasury/parameters`, permisos nuevos `Treasury.Parameters.View/Manage`). Antes no tenían pantalla; las dos usan
      `ParametrosDelModulo`. Receta: `docs/manual/parametros-de-recaudo-y-tesoreria.md`.
    - `Caja.SesionUnica` no se enciende sin una caja unida ni sin la cuenta puente (`RequisitosDeLaCajaUnica`).
    - El arqueo se comprueba antes de cerrar el punto de venta (`CheckClosingCountQuery`, sin escribir ni auditar).
    - Entra lo **contado** por ese cierre, y no se pide dos veces.
    - No se abre una segunda caja vinculada en la misma sesión, y un medio en negativo se rechaza antes.
    - El sorpresivo suma lo vendido.
    - La remesa del cierre del día excluye las sesiones vinculadas.

## Caja común y arqueo sencillo

- **Caja común y arqueo sencillo (2026-11-24, pedido del dueño)**: Recaudo y el punto de venta tienen las mismas dos opciones,
  «Mi caja» (`/recaudo/sesiones`, `/pos/sesiones`: abrir y lo del cajero) y «Cajas del día» (`/recaudo/cajas`, `/pos/cajas`: la consulta y lo del
  supervisor), y el mismo arqueo en dos pasos (`…/sesiones/{id}/cierre`), con piezas comunes en `Components/Comunes`.
  - `Caja.ArqueoEstricto` (RCD, **apagado**, lo leen las dos cajas al operar, no se sella): apagado no hay arqueo ciego, el motivo se pide sólo fuera de
    la tolerancia, la diferencia se resuelve al cerrar con el faltante al gasto, no hay testigo ni segundo custodio y los adjuntos son opcionales.
  - Apagado, la base del punto de venta es lo que el cajero contó al abrir, aun con fondo fijo (hasta el 2026-11-25 heredaba la de la sesión anterior).
  - Encendido, rigen los controles de siempre.
  - **Quién abre cada caja (2026-11-25)**: `Caja.SoloCajerosAsignados` (RCD, **encendido**). En Recaudo sólo sus cajeros (como desde la 015); en el punto de
    venta sus cajeros (`INV_CashRegisterCashiers`, migración aditiva `CajerosDeLaCajaDelPuntoDeVenta`, «Cajeros» en Puntos de venta) más los de la caja
    de Recaudo unida; una caja del punto de venta sin cajeros la abre cualquiera del punto. Lo decide sólo `CajerosDeLaCaja`
    (`Inventory.CashSession.CashierNotAssigned`); «Mi caja» muestra las ajenas sin dejarlas elegir.
  - **Al cerrar, a dónde va el efectivo (2026-12-03)**: el arqueo de cierre de Recaudo (`RegisterClosingCountCommand.CashOut`, `SalidaDelEfectivoAlCerrar`)
    y el del punto de venta (`ClosingWithdrawalInput.ToVault`) eligen quedarse, entregar a la caja principal o llevar a la caja fuerte. La caja cierra de una
    vez; la entrega del cierre queda por recibir en la principal, que la cuenta y la diferencia va a quien entregó (`RecepcionDeEntregaDeCierreAsync`), no se
    devuelve, bloquea el cierre de la principal (también los retiros del punto de venta, `EntregasDelPuntoDeVenta.BloqueoDelCierreAsync`) y el cierre del
    día la descuenta de la caja que entregó. Panel «Puntos de venta abiertos» en Mi caja de la principal (`ListOpenPointsOfSaleQuery`). Sin migración.
  - **Corregir el cuadre de una caja cerrada (2026-12-04)**: `Caja.CorreccionDelCuadre` (RCD; `SoloSupervisor` de fábrica, `ElCajeroCorrige`,
    `ReaperturaConAprobacion`, `Ambas`), sólo con el día abierto y sólo en Recaudo. El cajero corrige su arqueo (`POST …/sessions/{id}/count-correction`,
    arqueo `Correction`, el anterior con `RCD_CashCounts.ReplacedAt`; en la contabilidad sólo la diferencia, ajuste `CashierCountCorrection` con
    `EmisionDeRecaudo.Netear(Espejo(antes) + ahora)`) o pide reabrirla (`RCD_CashSessionReopenRequests`): decide el cajero de la caja principal abierta o,
    sin ella, un supervisor; aprobada, el arqueo se anula con su reverso (`ReopeningReversal`) y la caja queda `Open`. La entrega del cierre sin recibir
    vuelve (recepción en 0); recibida o en la caja fuerte, no hay corrección. Toda lectura del arqueo vigente filtra `ReplacedAt == null`; una solicitud
    pendiente bloquea el cierre del día. Las reglas, en `CuadreDeLaSesion`. Migración aditiva `CorreccionDelCuadreDeCaja`.
  - **Movimiento de efectivo del punto de venta como el de Recaudo (2026-12-07)**: la caja del punto de venta usa la misma ventana que Recaudo
    (`Components/Comunes/VentanaDeMovimientoDeEfectivo`), con las opciones que tiene su oficina (`GET /api/inventory/cash-sessions/{id}/cash-destinations`):
    - **con entrega a la caja principal**, sólo «entregar a la caja principal» y «llevar a la caja fuerte» por medio de ella, contado por billetes;
    - **sin ella**, caja fuerte, base, otra caja abierta del mismo punto y consignar.

    Se registra en un paso (`POST /api/inventory/cash-movements/register`: guardar y confirmar, y si la confirmación falla descarta el borrador).
    El servidor exige sólo efectivo y responde `Inventory.CashMovement.GoesToMainCashBox` si se intenta otra salida
    (`ReglasDeMovimientoDeCaja.DeLaPantallaAsync`; lo del sistema, `MovimientosDelSistema.EsDelSistema`, no pasa por ahí). La marca va en
    `INV_CashMovementDetails.ToVault` (migración aditiva `MovimientoDelPuntoDeVentaALaBoveda`) y la recepción de la caja principal viene llena
    con los billetes del punto de venta. Plan: `docs/planes/pos-movimiento-de-efectivo.md`.
  - **Consignar al banco desde la caja (2026-12-04)**: con `Caja.ConsignacionDesdeLaCaja` (RCD; `No` de fábrica, `SoloCajaPrincipal`, `TodasLasCajas`)
    la caja consigna efectivo desde Egresos (`POST /api/receipts/cash-disbursements/bank-deposits`, `Receipts.Disbursements.Register` más
    `Receipts.Vault.Remit`). Es un egreso `BankDeposit` que sale del efectivo de la sesión y deja la remesa en tránsito
    (`IRemesasDeTesoreria.RegistrarAsync`, el egreso como origen). Asiento `EfectivoEnTransito` ← `Caja` sin tercero; Tesorería confirma la remesa como la
    de la bóveda. Se anula sólo en su sesión y con la remesa en tránsito (`IRemesasDeTesoreria.AnularAsync`). Con
    `Caja.ConsignacionConfirmaConConstancia` (No de fábrica) y la constancia del banco, la remesa se confirma en la misma operación
    (`IRemesasDeTesoreria.ConfirmarConConstanciaAsync`, `RemesaConfirmada`). Con `Caja.PuntoDeVentaEnRecaudo` en «Concentrar», el efectivo de
    la caja del punto de venta unida pasa antes a la sesión (`CajaUnica.ConTraspasoAsync`) y el tope ya lo cuenta (`EfectivoPorTraspasarAsync`). Sin migración.
  - **El punto de venta dentro de Recaudo (2026-12-04, fase 2 de las cajas)**: `Caja.PuntoDeVentaEnRecaudo` (RCD; `No` de fábrica, `Ver`, `Concentrar`)
    y `Caja.CierreDelDiaUnico` (`No` de fábrica; exige `Concentrar`). `Ver`: «Cajas del día» muestra el efectivo con la caja unida y las cajas sueltas del
    punto de venta (`GetCashBoxesOverviewQuery`). `Concentrar` (exige una oficina con caja principal; sin ella el punto de venta sigue como siempre): la caja
    suelta cierra sólo a la principal o a la caja fuerte, la principal cierra de última y, en la caja única, el efectivo del punto de venta pasa a Recaudo antes
    de entregar (`CajaUnica.ConTraspasoAsync`). El cierre único: `CierreDelDiaDeLaOficina` cierra con lista de verificación los puntos de recaudo y de venta de
    la oficina y reabre todo junto (`INV_DayCloses.ReceiptsDayClosePublicId`, migración aditiva `CierreDelDiaUnico`).
  - **El traspaso no se adelanta a la salida (2026-12-05, revisión del #416)**: `ConTraspasoAsync` comprueba antes la salida sin escribir
    (`CheckCashMovementQuery`, `CheckCashBankDepositQuery`, con lo que entraría) y, si falla después del traspaso, devuelve el efectivo al punto de venta
    (`CoverLinkedCashSessionCommand`); la nota crédito (`ConReintegrosCubiertosAsync`) devuelve a Recaudo lo traído si no se confirma. La cifra por
    traspasar la da el punto de venta con el mismo criterio con que traspasa (`GetLinkedCashToSweepQuery`, el medio efectivo principal).
  - **Rechazar una entrega del punto de venta (2026-12-19)**: `Caja.RechazoDeEntregasDelPuntoDeVenta` (RCD, lista, **vacía** de fábrica = no se rechaza) deja a la caja
    principal o a un supervisor (`Receipts.Session.RejectPosDelivery`, nunca quien entregó) rechazar entera y una vez la entrega que no llegó: vuelve a la caja
    del punto de venta al abrir su siguiente sesión (`BaseIncome`), entra a la caja fuerte contada o queda como faltante del cajero (`RCD_PosDeliveryRejections`,
    `RejectPosDeliveryCommand`). Migración aditiva `RechazoDeEntregasDelPuntoDeVenta`.
  - Receta: `docs/manual/mi-caja-y-arqueo.md`.
  - **Egresos de caja simples (2026-12-10, pedido del dueño)**: el gasto en efectivo sale sólo por Recaudo (egreso vario). Camino 1, concepto de gasto
    con tope y, opcional, **IVA incluido** (`RCD_MiscConcepts.VatRate`; la caja lo separa con `ReglasDeEgresoDeCaja.IvaIncluido` y lo lleva al rol opcional
    `IvaDeEgresoVario`, cuenta fijada desde el concepto). Camino 2, concepto **«Se legaliza en Contabilidad»** (`SettledInAccounting`, cuenta en tránsito con
    tercero y cruce, «Por recibo» si no trae modo): `/contabilidad/egresos-por-legalizar` lista lo pendiente (lo legalizado = cuenta + tercero + cruce fuera de
    Recaudo, `IContabilidadParaRecaudo.LegalizacionDeEgresosAsync`) y «Legalizar» abre el comprobante prellenado (`?legalizar=`); alerta
    `Recaudo.EgresoPorLegalizar` a los `Caja.DiasParaLegalizar` (5). La **foto de la factura** (adjunto `ReceiptsDisbursementSupport` de la sesión,
    `RCD_CashDisbursements.SupportAttachmentPublicId`) la rige `Caja.SoporteDelEgreso` (`Opcional` de fábrica, `Obligatorio`). Migración aditiva
    `EgresosDeCajaSimples`. Receta: `docs/manual/egresos-de-caja-simples.md`.

## Conceptos varios y revisión de Recaudo

- **Conceptos varios y revisión de Recaudo (2026-12-01, pedido del dueño: SOAT, SOLIDARIA y «varios» dinámicos)**:
  - **El concepto vario elige su cuenta** en su configuración y queda como su regla propia en la matriz de Recaudo, por el puerto de Contabilidad
    (`IContabilidadParaRecaudo.FijarCuentaDeConceptoVarioAsync`), sólo con `Accounting.ReceiptsMatrix.Manage`. Lo que la cuenta exige se respeta al guardar y
    en la caja (`ConfiguracionDeConceptos`).
  - **Documento cruce** `CrossDocumentMode` (opcional, obligatorio, por período `{código}-{aaaamm}` de la fecha valor, que pone el servidor). **Terceros
    permitidos** `RCD_MiscConceptThirdParties` para «el que elija el cajero». El recaudo para terceros admite tercero fijo o de la lista.
  - Lo que entra por banco (`AplicacionNoInteractiva`) y el egreso vario cumplen las mismas reglas.
  - Tesorería paga como cuenta por pagar contable también las cuentas de pasivo de los conceptos varios (`CuentasPorPagarContables`).
  - Revisión de Bóveda, Remesas, Saldos a favor, Reversos y Egresos:
    - la remesa que vuelve del banco cita la remesa en tránsito (`incoming-remittances`);
    - el acta y la constancia son adjuntos disponibles (tipo nuevo `TreasuryRemittanceSupport`);
    - el efectivo no se da de baja como «no recibido»;
    - la aprobación de un retiro sobre la atribución lleva su huella;
    - la devolución por orden lleva forma y cuenta.
  - Migración aditiva `ConceptosVariosConCuentaYTerceros`. Receta: `docs/manual/recaudo-manual-del-supervisor.md`.

## Descuentos por opción en los conceptos varios (feature 032)

- **Descuentos por opción en los conceptos varios (feature 032, rama `feat/032-descuento-concepto-vario`, 2026-12-03, pedido del dueño: las tarifas del SOAT
  en la caja; sin merge)**: cada concepto de ingreso tiene su tabla de opciones (`RCD_MiscConceptDiscountOptions`: porcentaje **o** valor fijo, sólo asociados,
  vigencia; una tarifa nueva cierra la anterior la víspera). El cajero elige una o ninguna; la persona paga valor − descuento y el concepto recibe el valor completo.
  El cálculo vive en **un solo sitio**, `DescuentosDeConceptos.CalcularAsync`, que usan la caja y la confirmación (`DiscountChanged` si cambió). Asiento: débito
  al rol nuevo `DescuentoDeConceptoVario` y crédito al `ConceptoVario` por el descuento; la cuenta se fija desde el concepto como regla propia
  (`FijarCuentaDelDescuentoDeConceptoAsync`, permiso de la matriz). Migración aditiva `DescuentoDeConceptoVario`. Receta: `docs/manual/descuento-de-conceptos-varios.md`.

## Lo vencido y el anticipo en el mismo recibo

- **Lo vencido y el anticipo en el mismo recibo (2026-11-26, pedido del dueño)**:
  - **Qué es mora en la caja.** La caja mira lo **vencido**: lo exigible sin el interés ya causado del período calendario en curso. Cartera lo publica
    como `DueWithoutPeriodInProgress` en el listado y el detalle; `ReglasDeLaCaja.Vencido` lo lee. Así, por período calendario, el asociado al día ya
    no queda limitado a lo exigible, y F4 trae la cuota del período completa.
  - **`Caja.ConMoraPermiteAnticipar`** (RCD, apagado). Con mora, admite las modalidades que cubren primero lo exigible. La cuota específica de una cuota
    futura entra detrás de los ítems del mismo recibo que cubren lo vencido, aunque la línea no deje pagar fuera de orden.
  - **Simulación encadenada.** `SolicitudDeSimulacion.Previous`: Cartera reparte en memoria los ítems anteriores del mismo crédito
    (`AplicacionDePagos.DistribuirAsync`, `previos`). Al confirmar, la segunda porción y las siguientes de un crédito se vuelven a simular antes de
    aplicarse.
  - **Estado de cuenta.** F4 dice cuánto, cuándo y con qué recibo se anticipó cada cuota; F8 y su Excel llevan el recibo.
  - Sin migración. Receta: `docs/manual/recaudo-manual-del-cajero.md` §10.

## Descuento por pago anticipado

- **Descuento por pago anticipado (2026-11-26, pedido del dueño para COOFLOPAL)**:
  - **El descuento lo asume la cooperativa y Cartera no se entera.** La caja descuenta una fracción del interés de una cuota anticipada; Cartera recibe
    la cuota completa en un solo pago. La porción en medios más el descuento van con la última porción del ítem (`ConfirmacionDeRecibo.AlModulo`).
  - **Parámetro.** `Pagos.DescuentoPorPagoAnticipado` (LND, fracción 0..1, por línea con vigencia; 0 de fábrica). Cartera sólo lo informa en el
    detalle (`AdvanceDiscountFraction`, `CuotaDeObligacionDto.InCurrentPeriod`).
  - **Quién lo calcula y lo admite.** Recaudo: `DescuentoPorPagoAnticipado.Calcular` (interés del plan × fracción, al peso) y `ReglasDeLaCaja`.
    Sólo la cuota completa, sin anticipo previo, de un período que no ha empezado, con el crédito al día después de lo que va antes en el recibo
    (`Receipts.Receipt.AdvanceDiscountNotAllowed`). Si cambia entre simular y confirmar: `.AdvanceDiscountChanged`.
  - **Qué queda guardado.** `RCD_ReceiptApplications.AdvanceDiscount`/`AdvanceDiscountFraction` (migración aditiva `DescuentoPorPagoAnticipado`).
  - **Contabilidad.** Rol de Recaudo `DescuentoPorPagoAnticipado` (débito en `ReciboEmitido`; reversado en `ReciboAnulado` y en
    `AplicacionReversadaPorModulo` de la porción que lo llevó). La imputación cubre `AmountToPay` = valor − descuento.
  - Receta: `docs/manual/descuento-por-pago-anticipado.md`.
