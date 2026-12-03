# 031 — Recaudo: una persona, pendientes a la vista y saldos a favor en la caja

**Rama**: `feat/031-recaudo-simple` · **Creada**: 2026-12-02 · **Estado**: especificada; el código espera a que la 030 (Tesorería) esté en develop
**Base**: la 015 (Recaudo y Tesorería), los conceptos varios del 2026-12-01 (#337) y la 030 (Tesorería: una persona, egreso directo y bandeja).

**Entrada** (dueño, 2026-12-02): «de acuerdo al plan que tiene la sesión Tesorería, valida si también aquí hay que hacer mejoras y hacer que las cosas sean
más fáciles». Tras el análisis: «sí» (especificar ahora y construir cuando la 030 suba su fase 1).

## Problema

1. **La segunda persona es fija.** En la caja, el motivo de la diferencia del arqueo, el recibo con fecha valor anterior, la anulación, el egreso vario, el
   ajuste y la reclasificación de la sesión, la clasificación de partidas y el paso de una partida no identificada a ingreso exigen un aprobador **distinto y
   presente**. Sólo la anulación tiene salida (`Receipts.Voiding.Direct`). En una oficina con un solo funcionario esas operaciones no se pueden hacer.
2. **Las bandejas están aisladas.** Reversos de los módulos, Saldos a favor, Recaudo pendiente de aplicar y Recaudo para terceros no avisan en la caja ni en
   el tablero: lo pendiente se descubre entrando a cada una.
3. **Recaudo para terceros se queda a mitad.** «Liquidar» crea una orden en Tesorería que queda «Pendiente» si el tercero (la aseguradora) no tiene una cuenta
   destino aprobada, y nadie lo dice al liquidar.
4. **Un saldo a favor no se usa en la caja.** El saldo genérico del pagador (p. ej. un recibo anulado con la caja cerrada) y el saldo a favor de un crédito
   sólo se devuelven; para aplicarlos a otro pago hay que hacer un egreso en efectivo y un recibo en la misma caja.
5. **El cruce automático del anticipo** sólo ocurre cuando la obligación nace de una venta a crédito de Comercial; no al desembolsar un crédito ni con un cargo
   masivo (p. ej. el FDOSOL).

## Requisitos

### Fase A — una persona y pendientes a la vista

- **FR-001** Parámetro `RCD/Caja.UnaPersonaHaceTodo` (Sí/No, **No** por defecto, con vigencia, en Parámetros de Recaudo). Encendido, en las aprobaciones de
  Recaudo con aprobador presente (`CashCountDifference`, `CashMeansReclassification`, `ReceiptBackdate`, `CashSessionAdjustment`, `ReceiptVoiding`,
  `BankItemClassification`, `UnidentifiedItemToIncome`, `CashDisbursementApproval`) y en la conciliación de convenios, **la misma persona** que registró la
  operación (o el cajero de la sesión) puede aprobarla con su segundo factor. Apagado, todo sigue como en la 015.
- **FR-002** Lo que no cambia con el parámetro: la **atribución por monto** del aprobador (`SEC_PermissionAmountLimits`), el **segundo factor**, el permiso de
  cada nivel, la liberación de alertas de cumplimiento (SARLAFT: siempre otra persona) y las suplencias. La auditoría de cada aprobación hecha por la misma
  persona lleva `withoutSecondPerson = true`, como la anulación directa.
- **FR-003** La excepción entra por la misma puerta que la de Tesorería, `ExcepcionesDeAutoaprobacion` (030), con su conjunto de permisos de Recaudo; la
  fuente `FuenteDeAprobacionDeRecaudo` deja de rechazar a la misma persona sólo cuando la excepción aplica al nivel.
- **FR-004** **Pendientes a la vista**: el tablero de caja y «Mi caja» muestran, con enlace a su pantalla, los reversos de los módulos por confirmar, los
  saldos a favor de más de 30 días, el recaudo pendiente de aplicar y, por tercero y período, lo recaudado para terceros sin liquidar. Sólo lo que el usuario
  puede ver por sus permisos y su alcance; sin datos personales en el tablero.
- **FR-005** **Recaudo para terceros guiado**: antes de «Liquidar», la pantalla dice si el tercero no tiene una cuenta destino aprobada (la orden quedaría
  pendiente en Tesorería) y lleva a registrarla; tras liquidar, enlaza a la orden en la Bandeja de pagos de Tesorería (030).

### Fase B — saldos a favor y anticipos que se cruzan solos

- **FR-006** **Medio «Saldo a favor» en la caja**: al elegir la persona, la caja muestra sus saldos a favor genéricos y los de sus créditos; el cajero los usa
  como medio de pago en el recibo (cualquier ítem), hasta lo disponible y de lo más antiguo a lo más nuevo. No entra dinero: el asiento debita el pasivo del
  saldo y acredita lo que paga. Anular el recibo devuelve el saldo.
- **FR-007** El saldo a favor de un crédito se usa por el contrato de obligaciones de Cartera (devolución interna del saldo) en la misma transacción del recibo;
  Recaudo no toca tablas de Cartera.
- **FR-008** **Cruce automático del anticipo también al desembolsar y con cargos masivos**: Cartera avisa el nacimiento de toda obligación de una línea que un
  concepto de anticipo cubre (no sólo las de Comercial), y Recaudo cruza la cuota del ciclo como hoy. El cargo masivo cruza dentro de su corrida, sin un recibo
  por persona en la caja.

### Fase C — pagar en el acto (después de la 030 en producción)

- **FR-009** «Liquidar» en Recaudo para terceros y «Devolver por orden de pago» en Saldos a favor ofrecen **pagar ahora** con el egreso directo de Tesorería
  (030), sin dejar la orden esperando en la bandeja, cuando el usuario tiene los permisos de Tesorería.

## Fuera de alcance

- La segregación de Cartera (`Segregacion.UnaPersonaHaceTodo`, 2026-11-26) y la de Tesorería (`TES/UnaPersonaHaceTodo`, 030): ya existen.
- Cambiar quién puede anular sin segunda persona (`Receipts.Voiding.Direct` sigue igual).
- Egresos varios: siguen detrás de `Caja.EgresosVarios`; encenderlo es configuración de cada cooperativa.

## Criterios de éxito

- **SC-001** Con `Caja.UnaPersonaHaceTodo = Sí`, una sola persona abre la caja, cobra, anula un recibo, registra un arqueo con diferencia y entrega un egreso
  vario sin pedir a otra persona; con No, las pruebas de segregación de la 015 siguen verdes sin cambios.
- **SC-002** Un supervisor ve en el tablero cuántos reversos, saldos a favor viejos y recaudos para terceros sin liquidar hay, y llega a cada uno en un clic.
- **SC-003** Un saldo a favor genérico y uno de un crédito se aplican a una cuota en un solo recibo, sin egreso, y el arqueo no cambia.
- **SC-004** Al desembolsar un crédito de una línea cubierta por un anticipo, el anticipo del deudor se cruza solo con la primera cuota.

## Preguntas abiertas (para el dueño)

- **Q1** ¿El saldo a favor de un crédito se puede usar para pagar productos de **otra** persona (p. ej. el codeudor) o sólo los del mismo titular? Propuesta:
  sólo los del mismo titular.
- **Q2** En el cargo masivo, ¿el anticipo cruza la cuota del primer período aunque la corrida sea de un mes ya transcurrido? Propuesta: sí, la del período de
  la corrida.
