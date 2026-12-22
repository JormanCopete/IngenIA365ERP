# Recaudo simple: una persona, pendientes a la vista y saldos a favor en la caja (feature 031)

Especificación: `specs/031-recaudo-simple/`. **De fábrica nada cambia**: todo lo de aquí se enciende por parámetro en Recaudo › Configuración › Parámetros.

## 1. Una persona hace todo — `Caja.UnaPersonaHaceTodo` (No de fábrica)

Para la oficina con un solo funcionario. Encendido, quien registró una operación de la caja (o el cajero de la sesión) también la aprueba o la confirma con su
segundo factor:

- las aprobaciones del motor de Recaudo: diferencia del arqueo, reclasificación de medios, fecha valor anterior, ajuste de la sesión, anulación del recibo,
  clasificación de partidas, partida no identificada a ingreso y egreso vario;
- las comprobaciones sueltas de «otra persona»: el arqueo con diferencia, el faltante o sobrante, la anulación, la entrega entre cajas y desde el punto de
  venta (la confirma quien la entregó), el custodio que recibe el efectivo y la conciliación de convenios.

**No cambia**: el monto máximo de cada aprobador (atribución por permiso), el segundo factor, el permiso de cada nivel, las alertas de cumplimiento (SARLAFT:
siempre otra persona) y la suplencia. Lo hecho por la misma persona queda en la auditoría con `withoutSecondPerson = true`.

Por dentro: en el motor, `ExcepcionesDeAutoaprobacion.Recaudo` (como la de Tesorería de la 030) para la fuente `ReceiptsOperation`; fuera del motor, toda
comparación de personas pasa por `SegregacionDeRecaudo` (`EvaluarAsync`, `ImpideAsync`). Lo vigila `LaSegregacionDeRecaudoPasaPorSuPuerta`.

## 2. Pendientes a la vista

El **tablero de caja** y la franja de «Mi caja» y «Cajas del día» muestran, con su enlace («Atender»), lo que espera a alguien: saldos a favor de más de 30 días,
recaudo pendiente de aplicar, reversos de los módulos por confirmar, recaudo para terceros sin liquidar, anulaciones por aprobar, partidas por identificar y
consignaciones reportadas. Sólo lo que el usuario ve por su alcance, sin datos personales.

## 3. Recaudo para terceros y «Pagar ahora»

Antes de **Liquidar**, la pantalla avisa si el tercero no tiene una cuenta destino aprobada (la orden quedaría pendiente en Tesorería). Tras liquidar, enlaza a
la **Bandeja de pagos** y, con `Treasury.Payables.Pay`, a **Pagar ahora**: el egreso directo de Tesorería arranca con esa orden, sin causar de nuevo (ver
[tesoreria-egreso-directo.md](tesoreria-egreso-directo.md)). Saldos a favor hace lo mismo al devolver por orden de pago.

## 4. El saldo a favor como medio de pago — `Caja.MedioDeSaldoAFavor` (vacío de fábrica)

Para que el saldo a favor de una persona (un recibo anulado con la caja cerrada, un reverso del módulo con el dinero recibido, un sobrante, el saldo de un
crédito) pague otra cosa **sin egreso ni dinero**:

1. **Configuración (una vez).** Crear en Maestros › Medios de pago un medio, p. ej. `SAF` «Saldo a favor», **sin arqueo** (forma de arqueo «Ninguna», sin
   vueltas), ofrecido en los puntos de recaudo. Escribir su código en `Caja.MedioDeSaldoAFavor`.
2. **Contabilidad (la contadora).** En la matriz de Recaudo, el rol «Medio por cobrar» de ese medio va a **la misma cuenta** del rol «Puente de devolución»
   (donde viven los saldos a favor). Así el recibo debita el pasivo del saldo y acredita lo que paga.
3. **En la caja.** Al elegir la persona, la caja dice «Saldo a favor: N disponibles». El cajero agrega el medio en los medios de pago por el valor que quiera,
   hasta lo disponible; el servidor lo vuelve a comprobar bajo el cerrojo de la persona (`Receipts.CreditBalance.MeansInsufficient`). Se usan de lo más
   antiguo a lo más nuevo. **No cuenta en el arqueo.**
4. **Anular el recibo** devuelve el saldo a los mismos saldos (también con la anulación en un solo comprobante). Si el módulo reversa una porción pagada con el
   medio, el valor vuelve al saldo sin que nadie confirme dinero.

Los **anticipos de concepto** no entran aquí: siguen con su propio medio.

### El saldo a favor de un crédito

En Recaudo › Saldos a favor, «Devolver un saldo a favor de Cartera» tiene además **Pasar a saldo a favor (usar en la caja)**
(`POST /api/receipts/lending-credit-balances/to-payer-balance`, `Receipts.CreditBalances.Resolve`). Cartera resuelve el saldo por el recaudador y nace un saldo
a favor del deudor en Recaudo, con el hecho `SaldoAFavorDeCarteraDevuelto` (puente de Cartera contra «Puente de devolución»). **Sólo el deudor** del crédito, no
el codeudor ni otra persona (decisión Q1 del dueño, `Receipts.LendingCreditBalance.NotDebtor`). Después se usa en la caja como cualquier otro saldo.

## 5. El anticipo se cruza solo también al desembolsar y con el cargo masivo

Además de la venta a crédito de Comercial, el **desembolso** de un crédito (primer tramo) y el **cargo masivo** (p. ej. el FDOSOL) avisan a Recaudo
(`CreditoDesembolsado` y `CargoMasivoRegistrado` con Recaudo como destino opcional). Si un concepto de anticipo cubre la línea y el deudor tiene anticipo,
Recaudo cruza la cuota del ciclo como siempre (recibo de la clase «Cruce de anticipo»). En un cargo masivo de un mes ya pasado se cruza la cuota de ese mes
(decisión Q2 del dueño). Lo que impide el cruce deja la alerta «Anticipo por cruzar en la caja», igual que hoy.

<!-- asistente: usuario-final | Recaudo | saldo a favor, pendientes -->
