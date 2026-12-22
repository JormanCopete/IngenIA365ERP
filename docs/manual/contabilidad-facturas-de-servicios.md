# Facturas de servicios y gastos

Contabilidad → **Facturas de servicios**. Registra lo que factura un proveedor por un servicio o un gasto (telefonía, software, servicios públicos,
honorarios), lo causa y lo deja por pagar en Tesorería. Lo que entra a bodega se registra en Compras.

## Lo que configura la contadora, una sola vez

En la lista, botón **Configuración**. Cada valor tiene fecha desde la que rige y motivo. Ninguna cuenta viene puesta.

| Parámetro | Qué poner |
|---|---|
| Cuenta por pagar | La cuenta de costos y gastos por pagar. En el plan debe exigir **tercero** y **documento cruce**: así Tesorería la encuentra. **Obligatoria.** |
| Cuenta de redondeo | Donde van los centavos que no cuadran entre las líneas y el total. |
| Tolerancia de redondeo | Lo máximo que se ajusta solo (1 peso). Si la diferencia es mayor, la factura no se confirma. |
| Tratamiento del IVA | **Mayor valor del gasto** (así nace) o **Descontable**. Se puede decir lo contrario en una línea. |
| Cuenta de IVA descontable | Sólo si algún IVA se descuenta. |
| Cuentas de anticipos, descuentos y cargos | Para los anticipos, descuentos y cargos que la factura trae en su encabezado. Sin la cuenta, la factura que los traiga avisa y no se confirma. |
| Causar al confirmar | **Sí** (así nace): confirmar contabiliza. **No**: queda un comprobante en borrador que otra persona contabiliza en Comprobantes; Tesorería la ve sólo entonces. |
| Tipo de comprobante y documento cruce | CG y FC, si no se cambian. |
| Concepto de retención | El que se propone cuando el proveedor no tiene otro. |

Además, en el plan de cuentas: las cuentas de retención con su **tarifa** y «exige base». Con eso la retención propuesta trae su cuenta.

**Permisos**: ver, digitar, confirmar, anular y configurar van por separado. El operador digita; no confirma.

## Registrar una factura

1. **Leer XML o ZIP** trae proveedor, líneas, impuestos, vencimiento y total. Si el proveedor no existe, **Crear el proveedor** abre su ficha llena. Sin archivo, se digita.
2. En cada línea, **cuenta** y **centro de costo**. Se proponen los de la última vez con ese proveedor. **Usar esta cuenta en todas** pone la misma en todas.
3. Revisar **vencimiento** y **forma de pago**: algunas facturas dicen «contado» y traen un vencimiento a 30 días. La pantalla lo avisa y se corrige.
4. Revisar las **retenciones**. A un autorretenedor no se le propone retención en la fuente.
5. Mirar **el asiento** que va a quedar. **F9** guarda el borrador, **F10** confirma, **F2** agrega una línea.

El XML y el PDF quedan como soportes. Confirmada la factura, no se borran.

## El redondeo, con un ejemplo

Una factura de telefonía con diez líneas que suman 55.696,74, IVA de 10.582,00 e impuesto al consumo de 50,53 da 66.329,27, y el proveedor cobra 66.330,00.
Los 0,73 van a la cuenta de redondeo y la cuenta por pagar queda en 66.330,00.

## Corregir

- **Borrador**: se edita o se descarta.
- **Confirmada**: se **anula** con motivo. Reversa el comprobante y libera el número. No se puede si Tesorería ya la pagó o la tiene en una orden, ni si tiene una nota crédito vigente.
- **Nota crédito del proveedor**: desde la factura, **Registrar nota crédito**, o leyendo el XML de la nota. No puede pasar de lo que queda de la factura.
- El comprobante de una factura no se reversa desde Comprobantes: se anula la factura.

La misma factura no se registra dos veces, ni aquí ni en Compras.
