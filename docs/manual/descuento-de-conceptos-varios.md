# Descuentos por opción en los conceptos varios (el SOAT)

**Feature 032, 2026-12-03, pedido del dueño.** En la solicitud de crédito el SOAT tiene tarifas de descuento. Ahora la caja de Recaudo también las
tiene: al cobrar el concepto, el cajero elige «Sin descuento» o una de las opciones del concepto, y la persona paga el valor menos el descuento.

**De fábrica nada cambia**: un concepto sin opciones se cobra como siempre.

## 1. Configurar las opciones

Recaudo → Configuración → Conceptos varios → **Descuentos**. El botón aparece en los conceptos de ingreso que no son anticipo ni del sistema.

Cada opción tiene estos datos:

| Campo | Qué es |
|---|---|
| Código | Hasta 10 letras o números (p. ej. `D50`, `D30`, `F100`). Es lo que queda en el recibo. |
| Nombre | Lo que ve el cajero (p. ej. «Asociado 50 %»). |
| Descuenta | **Un porcentaje** del valor o **un valor fijo**, uno de los dos. El valor fijo se aplica, como máximo, por el valor del concepto. |
| Sólo asociados | Encendido al crear. La persona titular tiene que ser asociada. |
| Desde / Hasta | Vigencia. La caja ofrece las opciones vigentes a la fecha valor del recibo. |
| Estado | Una opción inactiva no se ofrece. |

**La tarifa no se edita.** Para cambiarla se usa «Nueva tarifa» desde una fecha. La tarifa anterior del mismo código se cierra la víspera, y lo ya cobrado
conserva la suya. Sí se pueden cambiar el nombre, «sólo asociados», el fin de la vigencia y el estado.

**La cuenta del fondo que asume el descuento** se elige en la misma ventana. Queda como la regla propia del concepto en el rol **«Descuento de concepto
vario»** de la matriz contable de Recaudo, y hace falta el permiso `Accounting.ReceiptsMatrix.Manage`. Sin esa cuenta, la validación previa no deja
confirmar un recibo con descuento (lo mismo que con cualquier rol sin regla).

## 2. En la caja

1. Agregue el concepto (p. ej. SOAT) con su valor, el tercero y el documento cruce, como siempre.
2. En **Descuento** elija la opción. La caja muestra «−descuento · paga X».
3. Los medios de pago cubren **el valor menos el descuento**.
4. Al confirmar, el servidor vuelve a calcular. Si la opción venció, cambió o se inactivó mientras tanto, rechaza el ítem
   (`Receipts.MiscConcept.DiscountChanged`) y hay que elegir de nuevo.

Reglas:
- El descuento no puede cubrir todo el valor.
- Una opción «sólo asociados» exige que el titular (el beneficiario, o quien paga si no hay beneficiario) sea asociado.
- Un concepto de anticipo no admite descuento.

## 3. Contabilidad

En el hecho `ReciboEmitido`, además de lo de siempre, van dos líneas más:
- **débito** al rol «Descuento de concepto vario» por el descuento (tercero: quien paga);
- **crédito** al rol «Concepto vario» por el descuento (tercero y documento cruce del concepto).

Así **la cuenta del concepto recibe el valor completo**: la cuenta por pagar a la aseguradora queda por lo que se le debe, y el fondo asume el descuento.
Anular el recibo (`ReciboAnulado`) reversa las dos líneas.

## 4. Recibo, tirilla y consulta

- El recibo guarda la opción, el porcentaje y el valor del descuento (`RCD_ReceiptApplications.ConceptDiscount`, `ConceptDiscountOptionCode` y
  `ConceptDiscountFraction`).
- El PDF, la tirilla y el detalle del recibo muestran «Descuentos», que suman el descuento por pago anticipado y el de los conceptos.

## 5. Lo que no hace (todavía)

- Un cheque devuelto que pagó un concepto con descuento no reversa el descuento: se anula el recibo.
- No hay tope del fondo por período ni por persona.
- Lo que entra por banco (partidas del extracto) no ofrece descuento.

Migración aditiva `DescuentoDeConceptoVario`: tabla `RCD_MiscConceptDiscountOptions` y tres columnas en `RCD_ReceiptApplications`.
