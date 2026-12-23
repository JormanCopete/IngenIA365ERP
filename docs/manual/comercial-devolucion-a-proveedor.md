# Devolver a un proveedor y usar el saldo a favor

Feature 039 (2026-12-21). Sirve para devolver mercancía de una compra registrada en el ERP y también de una factura que se
compró en el **sistema anterior** y no está en el ERP. Son tres pasos: la devolución, la nota crédito del proveedor y, si queda
saldo a favor, aplicarlo a otra factura.

| Paso | Dónde | Permiso |
|---|---|---|
| Devolución | Compras → Devoluciones | `Inventory.Purchases.Create` y el de confirmar compras |
| Nota crédito | Compras → Notas de proveedor | los mismos |
| Ver el saldo a favor | Tesorería → Saldos a favor de proveedores | `Treasury.Payables.View` |
| Aplicarlo o retirarlo | Pagar lo causado, Bandeja de pagos o la lista de saldos | `Treasury.Payables.ApplyCredit` |

## El caso, paso a paso

Se compraron en el sistema anterior dos facturas a un proveedor (datos inventados):

| Factura | Compra | Base | IVA 19 % | Retención 2,5 % | Neto | Se devuelve |
|---|---|---|---|---|---|---|
| FV501 | 8 × 8.900 con 10 % | 64.080,00 | 12.175,20 | 1.602,00 | 74.653,20 | todo |
| FV733 | 5 × 9.900 con 10 % | 44.550,00 | 8.464,50 | 1.113,75 | 51.900,75 | 2 de 5: base 17.820,00, IVA 3.385,80, retención 445,50, neto 20.760,30 |

### 1. La devolución

1. **Compras → Devoluciones**. En «Se devuelve de» elija **Factura anterior**, el proveedor, la bodega de donde sale y el motivo.
2. **Digitar factura anterior**: prefijo, número, fecha, IVA y retención de las líneas y «Descuento % de todas» = 10. Agregue el
   producto con su cantidad y su precio. Compare el neto con el papel (74.653,20) y guarde con **F9**. También se puede leer del
   XML del proveedor; la retención se elige a mano porque el XML no la trae. Repita con la otra factura.
   - No mueve inventario ni deja nada por pagar: es sólo la referencia.
   - «Documento cruce en Contabilidad»: si en los saldos de apertura la factura quedó con otro número, escríbalo. Con él cruza la nota.
   - Se corrige o se quita mientras no tenga devoluciones.
3. Las líneas quedan en la devolución (si la factura ya existía, «Devolver de ésta»). Escriba **8** y **2**. No deja pasar de lo
   comprado menos lo ya devuelto.
4. **F10** confirma. Antes le pregunta a Contabilidad: si falta la cuenta de la devolución o la de **ajuste de costo**, lo dice y no
   confirma. La mercancía sale al precio neto de la factura (81.900,00 en total); la diferencia con el costo promedio queda como
   ajuste de costo.

### 2. La nota crédito del proveedor

La devolución queda **Pendiente de nota**: hasta que llegue la nota no se tocan el IVA, la retención ni la deuda, y no hay saldo a favor.

1. Con **F10** (o «Registrar la nota crédito») se abre la nota prellenada. Más tarde, desde la lista, abra la devolución pendiente.
2. Escriba el número, el CUDE y la fecha de la nota que emitió el proveedor, o léala de su XML.
3. **F9** calcula y **F10** confirma. Si la devolución era de dos facturas, sigue con la segunda: es una nota por cada factura.

El asiento de todo el caso (con la mercancía a su costo promedio, sin ajuste de costo):

| Cuenta | Débito | Crédito |
|---|---|---|
| Proveedor (cruce FV501 y FV733) | 95.413,50 | |
| Retención en la fuente | 2.047,50 | |
| Inventario | | 81.900,00 |
| IVA descontable | | 15.561,00 |

El IVA y la retención salen en proporción a los de la factura; no se vuelve a mirar la base mínima de retención.

### 3. El saldo a favor

La nota baja primero lo que se debe de **su propia factura**, sea la orden de pago de una factura del ERP o la cuenta por pagar que
Contabilidad trae de la apertura. Sólo lo que sobra es saldo a favor. Si las dos facturas ya estaban pagadas, quedan
95.413,50 a favor.

1. **Tesorería → Pagar lo causado**, elija el proveedor: arriba del total aparece el saldo. «Aplicar…», la factura y cuánto.
   También se puede desde la Bandeja de pagos y desde **Saldos a favor de proveedores**.
2. Baja lo que se gira. Si la factura queda en cero, la orden se cierra sin giro.
3. Contabilidad mueve el cruce dentro de la misma cuenta por pagar: débito al cruce de la factura que se paga y crédito al de la
   factura de donde salió el saldo. Lo que se debe al proveedor en total no cambia.

**Retirar una aplicación**: en Saldos a favor de proveedores, «Retirar» con motivo, mientras el pago no haya salido.

## Reglas

- Una devolución puede juntar varias facturas anteriores del mismo proveedor, pero no mezclarlas con una recepción del ERP.
- Una factura anterior sólo admite notas **crédito** y por lo que ya se devolvió.
- La devolución no se anula mientras tenga la nota vigente, y la nota no se anula mientras su saldo a favor esté usado: retire
  primero la aplicación.
- Un mismo saldo no se usa dos veces: cada aplicación baja lo disponible y dos personas a la vez no pueden pasarse.
- El reteIVA no se registra en la factura anterior.

## Para la contadora

El uso del saldo llega de Tesorería como el hecho `SaldoAFavorDeProveedorAplicado`, por la matriz de Recaudo y Tesorería: revise que
la regla de la cuenta por pagar a proveedores esté completa antes del primer uso. La diferencia de costo de una devolución usa la
regla «ajuste de costo» de la matriz de Inventario.
