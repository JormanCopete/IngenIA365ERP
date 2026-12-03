# Feature 032 — Descuentos por opción en los conceptos varios de Recaudo (el SOAT)

**Estado**: en construcción (2026-12-03), rama `feat/032-descuento-concepto-vario` sobre develop `fc1f2cfa`.
**Pedido del dueño (2026-12-03)**: «en la solicitud de créditos, el SOAT permite tres tarifas de descuento; eso también debería poderse en Recaudo: que al
SOAT se le pueda elegir o no la opción de descuento y que el pago se haga menos el descuento». Decisión del dueño: **el concepto tiene su propia tabla de
opciones** (no toma las de la línea de crédito).

## Qué hace

1. **Opciones de descuento por concepto vario** (tabla propia, `RCD_MiscConceptDiscountOptions`): código, nombre, **porcentaje o valor fijo** (no los dos),
   si sólo aplica a asociados, vigencia (desde / hasta) y estado. Una tarifa nueva del mismo código desde una fecha cierra la anterior la víspera; lo ya
   cobrado no cambia (el recibo guarda lo que descontó). Sin opciones, el concepto funciona como hoy.
2. **La cuenta del descuento** se elige en el concepto, como su cuenta: queda como regla propia del rol nuevo de Recaudo «Descuento de concepto vario» en la
   matriz (por el puerto de Contabilidad, con el permiso de la matriz). Es la cuenta del fondo que asume el descuento.
3. **En la caja**, al cobrar el concepto el cajero elige «Sin descuento» o una opción vigente a la fecha valor. El descuento es el valor fijo (a lo sumo el
   valor) o el valor por el porcentaje, al peso. **La persona paga el valor menos el descuento**; el concepto (la cuenta por pagar a la aseguradora) recibe el
   valor completo. El descuento no puede cubrir todo el valor. Con «sólo asociados», el titular tiene que ser asociado. No aplica a conceptos de anticipo.
4. **Al confirmar** el servidor vuelve a calcular; si la opción cambió o venció, pide repetir (`Receipts.MiscConcept.DiscountChanged`).
5. **Contabilidad** (hecho `ReciboEmitido`): además de lo de siempre, débito al rol «Descuento de concepto vario» (con el titular de tercero) y crédito al
   rol «Concepto vario» por el descuento (tercero y documento cruce del concepto). Anular el recibo (`ReciboAnulado`) lo reversa.
6. **Recibo y tirilla** muestran el descuento y lo pagado; el recibo guarda opción, porcentaje y valor (`RCD_ReceiptApplications`).

## Fuera de alcance (conocido)

- Un cheque devuelto que pagó un concepto con descuento no reversa el descuento (se anula el recibo).
- Tope del fondo por período o por persona: no hay (se puede agregar después).
- Recaudo por banco (partidas del extracto) no ofrece descuento.

## Requisitos

- FR-001 Configurar opciones por concepto (crear, nueva tarifa desde fecha, cambiar nombre/«sólo asociados»/fin de vigencia, inactivar) con permiso
  `Receipts.Setup.Manage`; validaciones de `OpcionesDeDescuento` (porcentaje en [0,1), valor fijo positivo, no los dos).
- FR-002 Elegir y fijar la cuenta del descuento del concepto (regla propia del rol en la matriz de Recaudo).
- FR-003 La caja ofrece las opciones vigentes del concepto y calcula el descuento; los medios cubren el valor menos el descuento.
- FR-004 Confirmar recalcula y rechaza si cambió; guarda opción, fracción y descuento en la aplicación.
- FR-005 Hechos contables del recibo y de su anulación con el descuento; la validación previa pregunta también por el rol del descuento.
- FR-006 El recibo, su PDF y la tirilla muestran el descuento.
- FR-007 De fábrica nada cambia.

## Decisiones tomadas

- Tabla propia del concepto (dueño). Una cuenta de descuento por concepto (si dos fondos pagan opciones distintas del mismo concepto, se crean dos conceptos).
- «Sólo asociados» por opción, encendido al crear (el fondo es de los asociados).
