# 031 — Recaudo: una persona, pendientes a la vista y saldos a favor en la caja

**Rama**: `feat/031-recaudo-simple` · **Creada**: 2026-12-02 · **Revisada**: 2026-12-03 (la 030 ya está en develop, PR #365) · **Estado**: construida (fases A y B, 2026-12-03), sin merge ni despliegue
**Base**: la 015 (Recaudo y Tesorería), los conceptos varios del 2026-12-01 (#337), la 030 (Tesorería: una persona, egreso directo y bandeja, PR #365) y el
cierre ciego con la anulación del recibo en un solo `AR` (PR #369).

**Entrada** (dueño, 2026-12-02): «de acuerdo al plan que tiene la sesión Tesorería, valida si también aquí hay que hacer mejoras y hacer que las cosas sean
más fáciles». Tras el análisis: «sí» (especificar ahora y construir cuando la 030 suba su fase 1).

## Problema

1. **La segunda persona es fija.** En la caja, el motivo de la diferencia del arqueo, el recibo con fecha valor anterior, la anulación, el egreso vario, el
   ajuste y la reclasificación de la sesión, la clasificación de partidas y el paso de una partida no identificada a ingreso exigen un aprobador **distinto y
   presente**. Sólo la anulación tiene salida (`Receipts.Voiding.Direct`). Además de esas aprobaciones del motor, hay comprobaciones de «otra persona» sueltas
   en la caja: el arqueo con diferencia, el faltante o sobrante, la entrega entre cajas y desde el punto de venta (la confirma quien recibe), el custodio que
   recibe el efectivo, la doble custodia de la bóveda y la conciliación de convenios. En una oficina con un solo funcionario esas operaciones no se pueden hacer.
2. **Las bandejas están aisladas.** Reversos de los módulos, Saldos a favor, Recaudo pendiente de aplicar y Recaudo para terceros no avisan en la caja ni en
   el tablero: lo pendiente se descubre entrando a cada una.
3. **Recaudo para terceros se queda a mitad.** «Liquidar» crea una orden en Tesorería que queda «Pendiente» si el tercero (la aseguradora) no tiene una cuenta
   destino aprobada, y nadie lo dice al liquidar.
4. **Un saldo a favor no se usa en la caja.** El saldo genérico del pagador (p. ej. un recibo anulado con la caja cerrada) y el saldo a favor de un crédito
   sólo se devuelven; para aplicarlos a otro pago hay que hacer un egreso en efectivo y un recibo en la misma caja.
5. **El cruce automático del anticipo** sólo ocurre cuando la obligación nace de una venta a crédito de Comercial; no al desembolsar un crédito ni con un cargo
   masivo (p. ej. el FDOSOL).

## Requisitos

### Fase A — una persona, pendientes a la vista y pagar en el acto

- **FR-001** Parámetro `RCD/Caja.UnaPersonaHaceTodo` (Sí/No, **No** por defecto, con vigencia, en Parámetros de Recaudo). Encendido, **la misma persona** que
  registró la operación (o el cajero de la sesión) la aprueba o la confirma con su segundo factor en:
  - las aprobaciones del motor de Recaudo: `CashCountDifference`, `CashMeansReclassification`, `ReceiptBackdate`, `CashSessionAdjustment`, `ReceiptVoiding`,
    `BankItemClassification`, `UnidentifiedItemToIncome`, `CashDisbursementApproval`;
  - el arqueo y el faltante o sobrante (`Receipts.Count.SelfApproval`), la anulación (`Receipts.Voiding.SelfApproval`) y la conciliación de convenios
    (`Receipts.AgreementReconciliation.SelfApproval`);
  - la entrega entre cajas y desde el punto de venta (la confirma quien la entregó), el custodio que recibe el efectivo y la doble custodia de la bóveda.

  Apagado, todo sigue como en la 015.
- **FR-002** Lo que no cambia con el parámetro: la **atribución por monto** del aprobador (`SEC_PermissionAmountLimits`), el **segundo factor**, el permiso de
  cada nivel, la liberación de alertas de cumplimiento (SARLAFT: siempre otra persona), la suplencia (supervisor y suplente siguen siendo personas distintas) y
  la sesión olvidada que cierra el supervisor. La auditoría de cada operación hecha por la misma persona lleva `withoutSecondPerson = true`, como la anulación
  directa.
- **FR-003** Una sola puerta, como en Tesorería:
  - en el motor, `ExcepcionesDeAutoaprobacion` (030) gana `Recaudo`: aplica a las solicitudes de la fuente de Recaudo y admite al creador y a los participantes;
    `FuenteDeAprobacionDeRecaudo` deja de rechazar a la misma persona sólo cuando la excepción aplica (la atribución por monto sigue);
  - fuera del motor, toda comprobación de «otra persona» de Recaudo pasa por `SegregacionDeRecaudo`, que gana `UnaPersonaHaceTodoAsync` (como
    `SegregacionDeTesoreria`) y dice en cada llamada si la excepción la alcanza. Cumplimiento y suplencias la llaman sin excepción.
- **FR-004** **Pendientes a la vista**: el tablero de caja y «Mi caja» muestran, con enlace a su pantalla, los reversos de los módulos por confirmar, los
  saldos a favor de más de 30 días, el recaudo pendiente de aplicar y, por tercero y período, lo recaudado para terceros sin liquidar. Sólo lo que el usuario
  puede ver por sus permisos y su alcance; sin datos personales en el tablero.
- **FR-005** **Recaudo para terceros guiado**: antes de «Liquidar», la pantalla dice si el tercero no tiene una cuenta destino aprobada (la orden quedaría
  pendiente en Tesorería) y lleva a registrarla; tras liquidar, enlaza a la orden en la Bandeja de pagos de Tesorería (`/tesoreria/bandeja`, 030).
- **FR-009** **Pagar ahora** (antes fase C; ya no espera a producción): «Liquidar» en Recaudo para terceros y «Devolver por orden de pago» en Saldos a favor
  ofrecen pagar en el acto, cuando el usuario tiene `Treasury.Payables.Pay`. El egreso directo de la 030 (`/tesoreria/egresos`) hoy empieza siempre por la
  causación; gana la entrada `?orden={id}`, que arranca en el paso «Orden de pago lista» con la orden que creó Recaudo y sigue con lote, aprobación, envío y
  pago, sin volver a causar.

### Fase B — saldos a favor y anticipos que se cruzan solos

- **FR-006** **Medio «Saldo a favor» en la caja**: al elegir la persona, la caja muestra sus saldos a favor genéricos y los de sus créditos; el cajero los usa
  como medio de pago en el recibo (cualquier ítem), hasta lo disponible y de lo más antiguo a lo más nuevo. No entra dinero: el asiento debita el pasivo del
  saldo y acredita lo que paga; no cuenta en el arqueo. Anular el recibo devuelve el saldo, también cuando la anulación sale en un solo `AR` (PR #369).
- **FR-007** El saldo a favor de un crédito se usa por el contrato de obligaciones de Cartera (devolución interna del saldo) en la misma transacción del recibo;
  Recaudo no toca tablas de Cartera.
- **FR-008** **Cruce automático del anticipo también al desembolsar y con cargos masivos**: Cartera avisa el nacimiento de toda obligación de una línea que un
  concepto de anticipo cubre (no sólo las de Comercial), y Recaudo cruza la cuota del ciclo como hoy. El cargo masivo cruza dentro de su corrida, sin un recibo
  por persona en la caja.

## Fuera de alcance

- La segregación de Cartera (`Segregacion.UnaPersonaHaceTodo`, 2026-11-26) y la de Tesorería (`TES/UnaPersonaHaceTodo`, 030): ya existen.
- Cambiar quién puede anular sin segunda persona (`Receipts.Voiding.Direct` sigue igual).
- Egresos varios: siguen detrás de `Caja.EgresosVarios`; encenderlo es configuración de cada cooperativa.

## Criterios de éxito

- **SC-001** Con `Caja.UnaPersonaHaceTodo = Sí`, una sola persona abre la caja, cobra, anula un recibo, registra un arqueo con diferencia, entrega el efectivo
  a la bóveda y entrega un egreso vario sin pedir a otra persona; con No, las pruebas de segregación de la 015 siguen verdes sin cambios.
- **SC-005** Desde Recaudo para terceros, una persona con permisos de Tesorería liquida y paga a la aseguradora sin causar de nuevo ni buscar la orden.
- **SC-002** Un supervisor ve en el tablero cuántos reversos, saldos a favor viejos y recaudos para terceros sin liquidar hay, y llega a cada uno en un clic.
- **SC-003** Un saldo a favor genérico y uno de un crédito se aplican a una cuota en un solo recibo, sin egreso, y el arqueo no cambia.
- **SC-004** Al desembolsar un crédito de una línea cubierta por un anticipo, el anticipo del deudor se cruza solo con la primera cuota.

## Decisiones (dueño, 2026-12-03: «realiza todas las fases»; Q1 y Q2 con la propuesta)

- **Q1** El saldo a favor de un crédito sólo pasa a saldo a favor de **su deudor** (no del codeudor ni de otra persona): `Receipts.LendingCreditBalance.NotDebtor`.
- **Q2** En el cargo masivo de un mes ya transcurrido, el anticipo cruza la cuota de ese mes (la simulación de la cuota del ciclo la toma como exigible).

## Cómo quedó (diferencias con el plan)

- **FR-006 sin clase de medio nueva ni semilla**: el medio «Saldo a favor» lo crea cada cooperativa (sin arqueo) y lo nombra el parámetro
  `RCD/Caja.MedioDeSaldoAFavor` (vacío = apagado). La contadora lleva su rol «Medio por cobrar» a la cuenta del «Puente de devolución». Sin migración: el uso
  queda en los movimientos `AppliedByReceipt` con la nota `SaldoAFavorEnLaCaja.Nota`, y la anulación y el reverso del módulo los devuelven.
- **FR-007 en dos pasos**: «Pasar a saldo a favor (usar en la caja)» en Saldos a favor (`POST /api/receipts/lending-credit-balances/to-payer-balance`) resuelve
  el saldo del crédito por el recaudador y lo deja como saldo genérico del deudor; después se usa en la caja con el medio. Se descartó resolverlo dentro de la
  transacción del recibo: duplicaba el flujo de devolución sin ganar nada para el cajero.
- **FR-008 sin mensaje nuevo**: `CreditoDesembolsado` (primer tramo, no un reverso) y `CargoMasivoRegistrado` tienen a Recaudo como destino opcional y los
  consume el mismo `CruceAutomaticoDeAnticipos` (`ConsumeObligationCreatedCommandHandler.Obligacion`). El cargo masivo cruza por cada obligación, como la
  venta (un recibo de cruce por crédito, no uno por corrida).
- **Fuera de la excepción**: la caja única (`CajaUnica`) y la bóveda no tenían comparaciones sueltas de personas fuera de las que ya pasan por la puerta; la
  doble custodia sigue con su propio parámetro (`Caja.DobleCustodia`).
