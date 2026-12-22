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
| Días para avisar los eventos RADIAN | Cuántos días después de la emisión se avisa que faltan (3, si no se cambia). |
| Concepto de retención | El que se propone cuando el proveedor no tiene otro. |

Además, en el plan de cuentas: las cuentas de retención con su **tarifa** y «exige base». Con eso la retención propuesta trae su cuenta.

**Permisos**: ver, digitar, confirmar, anular y configurar van por separado. El operador digita; no confirma.

## Registrar una factura

1. **Leer XML o ZIP** trae proveedor, líneas, impuestos, vencimiento y total. Si el proveedor no existe, **Crear el proveedor** abre su ficha llena. Sin archivo, se digita.
2. En cada línea, **cuenta** y **centro de costo**. Se proponen los valores del proveedor o los de la última vez (ver «Valores del proveedor»). **Usar esta cuenta en todas** pone la misma en todas.
3. Revisar **vencimiento** y **forma de pago**: algunas facturas dicen «contado» y traen un vencimiento a 30 días. La pantalla lo avisa y se corrige.
4. Revisar las **retenciones**. A un autorretenedor no se le propone retención en la fuente.
5. Mirar **el asiento** que va a quedar. **F9** guarda el borrador, **F10** confirma, **F2** agrega una línea.

El XML y el PDF quedan como soportes. Confirmada la factura, no se borran.

## El redondeo, con un ejemplo

Una factura de telefonía con diez líneas que suman 55.696,74, IVA de 10.582,00 e impuesto al consumo de 50,53 da 66.329,27, y el proveedor cobra 66.330,00.
Los 0,73 van a la cuenta de redondeo y la cuenta por pagar queda en 66.330,00.

## Documento soporte: cuando el proveedor no factura

Al elegir el proveedor la pantalla mira en su ficha si está **obligado a facturar**. Si lo está, exige su factura. Si no, el documento pasa a ser un
**documento soporte electrónico**, que es obligatorio. Una factura con CUFE siempre se admite: prueba que el proveedor sí factura.

**Antes de empezar**: en Administración → Facturación electrónica, la emisión activa y una **resolución de documento soporte**. Es la misma de Compras: las dos
toman el número del mismo consecutivo y nunca lo repiten. Si hay varias resoluciones vigentes, en la configuración de Facturas de servicios se escribe
el prefijo que usa Contabilidad. Las notas de ajuste llevan un prefijo propio (**NAS**, se puede cambiar), distinto del de Compras.

- El número se toma **al confirmar**; antes el documento dice «sin número». Confirmar causa el gasto y lo envía a la DIAN. El estado se ve en el documento y en la lista.
- No lleva descuentos ni cargos de encabezado ni redondeo: van en las líneas.
- **Acumulado de la semana**: con la casilla puesta, todo lo de esa semana con ese proveedor y sucursal se suma al mismo borrador, cada línea con su día.
  Desde el último día hábil de la semana llega un aviso si sigue sin confirmar. Es sólo un aviso.
- **Anular** un documento soporte crea su **nota de ajuste** por el total, que reversa el asiento y también va a la DIAN. Para corregir una parte: **Nota de ajuste**, con el motivo de la lista de la DIAN.
- **Si la DIAN lo rechaza**, se arregla en Ventas → Documentos electrónicos, con su mismo número: corregir los datos del proveedor, reemplazarlo o anularlo.

## Eventos RADIAN: el acuse y el recibo del servicio

Una factura **electrónica y a crédito** necesita dos eventos ante la DIAN: el **acuse de recibo (030)** y el **recibo del servicio (032)**. Al confirmarla quedan
pendientes y se ven al final del documento.

- **Emitir acuse y recibo** los envía a la DIAN. Quedan «Emitido» cuando la DIAN los valida; si rechaza uno, el mismo botón lo reintenta.
- **Registrar que se emitió por fuera**: si ya se hicieron en el portal de la DIAN o del proveedor, se anotan la fecha y el CUDE. Se puede corregir.
- Si pasan los días configurados y faltan, llega un aviso. No bloquea nada.

## Valores del proveedor

Junto a las líneas, **Valores del proveedor** fija su cuenta, su centro de costo y su concepto de retención. Pide el permiso de configurar. Lo que se propone en cada
línea sale, en este orden, de la última vez que se usó esa misma descripción, de estos valores y de lo último que se registró con ese proveedor.

## Informe

Centro de reportes → **Facturas de servicios**, por fecha de emisión, tercero y sucursal, con Excel, PDF y Word. La columna **Pendiente** dice qué le falta a cada una:
confirmar, contabilizar, la respuesta de la DIAN o un evento. Un clic abre la factura. Los totales suman lo confirmado y las notas restan.

## Corregir

- **Borrador**: se edita o se descarta.
- **Confirmada**: se **anula** con motivo. Reversa el comprobante y libera el número. No se puede si Tesorería ya la pagó o la tiene en una orden, ni si tiene una nota crédito vigente.
- **Nota crédito del proveedor**: desde la factura, **Registrar nota crédito**, o leyendo el XML de la nota. No puede pasar de lo que queda de la factura.
- El comprobante de una factura no se reversa desde Comprobantes: se anula la factura.

La misma factura no se registra dos veces, ni aquí ni en Compras.
