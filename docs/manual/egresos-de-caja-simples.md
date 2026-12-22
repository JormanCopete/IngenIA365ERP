# Egresos de caja simples y por legalizar

A veces un gasto no se puede pagar por banco y sale en efectivo de la caja. Para que eso sea **simple y
controlado** hay dos caminos, los dos desde **Recaudo › Egresos › Egreso vario** y los dos dentro del arqueo de la caja.

| Camino | Para qué | Cómo queda en la contabilidad |
|---|---|---|
| **1. Gasto directo** | Gastos pequeños y conocidos: aseo, cafetería, papelería, transporte | Débito al gasto del concepto (y al IVA si el concepto lo tiene), crédito a la caja |
| **2. Por legalizar** | Lo que se conoce después: anticipos, compras con factura por llegar, gastos sin concepto propio | Débito a una cuenta en tránsito a nombre del beneficiario, con documento cruce; Contabilidad lo legaliza después |

Ninguna cuenta de caja se mueve desde Contabilidad ni desde Tesorería: la caja sólo se toca desde Recaudo, así todo lo que sale queda en
el arqueo.

## 1. Preparar (una vez)

1. **Recaudo › Configuración › Parámetros**: encender `Caja.EgresosVarios`.
2. **Recaudo › Configuración › Conceptos varios**: un concepto de **Egreso** por cada gasto. En cada uno:
   - **Cuenta contable**: la del gasto (habilitada para Recaudo).
   - **Valor máximo**: el tope por egreso.
   - **IVA incluido en el valor (%)** (opcional): con tarifa, la caja separa el IVA del valor pagado y lo lleva a la **Cuenta del IVA
     descontable**; la base va a la cuenta del concepto. Ejemplo: 119.000 con 19 % = 100.000 de gasto y 19.000 de IVA.
   - **Se legaliza en Contabilidad** (camino 2): la cuenta debe ser una cuenta en tránsito que exija tercero y documento cruce. Sin modo
     de cruce, el servidor pone «Por recibo» (el número del egreso). Un concepto que se legaliza no lleva IVA: el IVA lo pone Contabilidad
     al legalizar.
3. **Seguridad › Políticas de aprobación**, sujeto **«Egreso de caja»**: el monto desde el cual el egreso necesita un aprobador presente.
   Por debajo, el cajero lo hace solo.
4. **Cajas**: el tope diario de salidas de efectivo (`DailyCashOutCap`) por caja. Rige para las sesiones que se abran después.

## 2. La foto de la factura

Parámetro **`Caja.SoporteDelEgreso`** (Recaudo):

- **Opcional** (de fábrica): el cajero puede subir la foto o el archivo de la factura en el egreso vario, pero no se lo exige.
- **Obligatorio**: el egreso vario no sale sin la factura (`Receipts.Disbursement.SupportRequired`).

La factura se sube a la sesión de la caja y se elige en el egreso; queda guardada con el egreso y no se borra. La ven quien consulta la
sesión de caja y quien consulta comprobantes contables.

## 3. Legalizar (camino 2)

**Contabilidad › Egresos por legalizar** lista los egresos con concepto «Se legaliza en Contabilidad»: valor, lo legalizado, lo pendiente,
los días que lleva y la factura si la hay.

- **Legalizar** abre un comprobante nuevo ya armado: un crédito a la cuenta en tránsito con el beneficiario, el tipo y el número de cruce y
  el valor pendiente, y una segunda línea con el mismo tercero para el gasto. El contador completa el gasto, el IVA y las retenciones y
  contabiliza.
- Lo legalizado se reconoce por **la cuenta, el tercero y el número de cruce**: se puede legalizar en partes y el egreso desaparece de la lista
  cuando queda en cero.
- **Alerta**: el parámetro **`Caja.DiasParaLegalizar`** (5 de fábrica) dice a los cuántos días sin legalizar el proceso diario de Recaudo
  avisa a quien puede digitar comprobantes (`Recaudo.EgresoPorLegalizar`), una vez por egreso.

## 4. Matriz contable

El rol nuevo **«IVA descontable de egresos varios de caja»** (`IvaDeEgresoVario`) es opcional en la completitud de la matriz: se fija desde
el concepto al elegir la cuenta del IVA y sólo se exige en los conceptos con tarifa.

## 5. Anular

Anular el egreso (si el dinero vuelve a la caja) reversa también la línea del IVA. Un egreso por legalizar ya legalizado se anula como
cualquier otro, pero el comprobante de legalización queda: hay que reversarlo en Contabilidad.

<!-- asistente: usuario-final | Recaudo | egreso vario, gasto de caja, por legalizar -->
