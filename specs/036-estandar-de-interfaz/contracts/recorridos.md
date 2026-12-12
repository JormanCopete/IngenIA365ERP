# Contrato de los recorridos — 036

Un **recorrido** es la prueba automática de una ventana del piloto: un navegador real abre el producto completo, hace la operación de principio a fin
como la haría una persona y comprueba tres cosas. Se graba contra la versión actual **sin tocarla** (etapa 1) y es la vara con la que se mide la versión
nueva de cada ventana (etapa 4): tiene que pasar igual.

## Qué comprueba todo recorrido

1. **El flujo completo.** La operación termina y deja el resultado que debe (la persona creada, la factura confirmada, el recibo emitido). Se comprueba
   en la pantalla y, donde aporta, por la API.
2. **El guion de teclado.** La misma operación sin ratón: Enter pasa de campo, las teclas F hacen lo suyo y la ráfaga del lector llega al campo que debe.
   Después de cada paso se comprueba **dónde quedó el cursor**.
3. **Las capturas de referencia.** Los momentos clave de la ventana, comparados con la imagen guardada.

## Reglas comunes

| Regla | Valor |
|---|---|
| Navegador | Chromium, sin ventana. |
| Tamaño | 1366×768, escala 1. |
| Zona horaria y región | `America/Bogota`, `es-CO`. |
| Animaciones | Apagadas (transiciones y animaciones de CSS en cero; cursor de texto oculto). |
| Lo que cambia entre corridas | Enmascarado en la captura: fechas, horas, consecutivos, nombres generados, avisos emergentes. |
| Tolerancia de la captura | La que fija `research.md` §capturas. Un fallo guarda la imagen esperada, la obtenida y la diferencia. |
| Regenerar referencias | Sólo a propósito, con `NAVEGADOR_ESCRIBIR_CAPTURAS=1`, y el cambio se revisa en el PR. |
| Ráfaga del lector | Los caracteres del código con menos de 30 ms entre uno y otro, terminados en Enter (como la reconocen `teclado.js` y `pos.js`). |
| Datos | Una cooperativa sembrada para el piloto, creada en la corrida; nunca datos de una cooperativa real. |
| Independencia | Cada recorrido crea lo que necesita y no depende del orden. |
| Esperas | Por estado de la pantalla (el indicador de carga se apagó, el elemento está), nunca por tiempo fijo. |

## Los 10 recorridos

Las teclas son las de [docs/manual/teclado-y-atajos.md](../../../docs/manual/teclado-y-atajos.md).

| # | Ventana | Ruta | Flujo | Guion de teclado | Capturas |
|---|---|---|---|---|---|
| 1 | Personas | `/maestros/personas` | Buscar; crear una persona en el diálogo; verla en la lista; abrirla y cambiar un dato. | Enter recorre los campos del diálogo hasta el botón principal y otro Enter guarda; F1 muestra la ayuda del campo; Esc cierra. | Lista; diálogo vacío; diálogo con error de validación. |
| 2 | Productos | `/inventario/productos`, `/inventario/productos/{id}` | Buscar un producto; abrir su ficha; cambiar un dato y guardar; volver a la lista. | Enter en el filtro busca; Enter recorre la ficha. | Lista; ficha en cada pestaña. |
| 3 | Estado de cuenta | `/cartera/estado-de-cuenta` | Buscar la persona; ver sus créditos, cuentas y aportes; abrir el detalle de un crédito, su plan y sus movimientos. | Documento completo + Enter elige a la persona; ↑ ↓ en el buscador; Esc cierra cada diálogo. | Resumen de la persona; cada uno de los diálogos de detalle. |
| 4 | Sesiones de caja y cierre | `/recaudo/sesiones`, `/recaudo/sesiones/{id}/cierre` | Abrir la caja con su base; ver la sesión abierta; arquear y cerrar. | Enter recorre el conteo; Enter en el botón principal confirma. | Lista de sesiones; apertura; los dos pasos del arqueo. |
| 5 | Compra directa y factura de proveedor | `/compras/compra-directa`, `/compras/facturas-proveedor/nueva` | Proveedor, bodega, tres líneas, guardar y confirmar; la factura del proveedor con sus impuestos. | Producto → cantidad → precio → descuento → producto con Enter; una lectura del lector agrega la línea; la ráfaga que cae en una cantidad vuelve al producto. | Documento vacío; con líneas; confirmado. |
| 6 | Comprobante contable | `/contabilidad/comprobantes`, `/contabilidad/comprobantes/nuevo` | Digitar un comprobante de dos líneas, cuadrarlo y contabilizarlo; encontrarlo en la lista. | Enter por tipo, fecha, descripción y cada campo de la línea; Enter en «Detalle» abre la línea siguiente; F3 línea nueva; F6 balancea; F9 guarda; F10 contabiliza. | Lista; comprobante vacío; con líneas y saldos; contabilizado. |
| 7 | Solicitud de crédito | `/cartera/solicitudes/nueva`, `/cartera/solicitudes/{id}` | Deudor, línea, monto y plazo; simular; radicar; abrir el detalle. | Enter recorre el trámite; el monto se escribe «2.000.000» y «2000000» con el mismo resultado. | Solicitud vacía; con la simulación; detalle radicado. |
| 8 | Nueva factura | `/ventas/facturas/nueva` | Cliente, dos líneas, pago de contado y confirmar. | F4 cliente; F3 producto; lector; F10 medios y F10 confirmar; Enter abre una nueva. | Factura vacía; con líneas; panel de medios; confirmada. |
| 9 | Punto de venta | `/pos` | Leer tres productos, cambiar una cantidad, cobrar en efectivo. | Ráfaga del lector ×3; F3 cantidad; F10 cobrar; tecla del medio; F10 confirmar; Enter empieza la venta siguiente. | Venta vacía; con líneas; cobro; venta terminada. |
| 10 | Caja de Recaudo | `/recaudo/caja` | Buscar al asociado, agregar lo exigible, pagar en efectivo y emitir el recibo. | F2 buscar; F4 lo exigible; F10 medios; tecla del medio; F10 confirmar; Enter abre la operación siguiente. | Caja vacía; con ítems y simulación; medios; recibo. |

## Lo que la versión actual hace distinto (enmienda de la etapa 1, 2026-12-12)

La tabla de arriba se escribió antes de grabar. Al grabar contra la versión actual, estas ventanas resultaron hacer otra cosa; el recorrido graba **lo
que hacen hoy** (es la vara de la etapa 4) y lo que parece un defecto queda en la lista de hallazgos para el dueño, sin corregirse aquí.

| # | Ventana | Lo que hace hoy | El recorrido |
|---|---|---|---|
| 1 | Personas | Enter avanza de campo **y además** intenta guardar el diálogo; la validación sale como aviso emergente, no junto al campo. | Comprueba el aviso; con el diálogo completo, Enter guarda. |
| 2 | Productos | Enter en el filtro no busca: la lista se filtra al escribir (desde 3 caracteres) y Enter pasa al campo siguiente. | Escribe en el filtro y espera la lista. |
| 3 | Estado de cuenta | La persona sembrada tiene créditos y no cuentas ni aportes; cada diálogo toma el cursor un instante después de abrir y Esc no hace nada antes. | Espera el cursor dentro del diálogo antes de Esc. |
| 4 | Sesiones de caja | La caja nace abierta por la siembra: el recorrido arquea y cierra primero y abre después. Con el ratón, un campo de valor no selecciona su contenido. | Llega a cada campo con Enter. |
| 5 | Compras | La compra directa va en tres pasos (abrir, leer los productos, resultado) y confirma con F10; la ráfaga que cae en una cantidad **agrega su línea** y deja el cursor en la cantidad nueva. La factura de proveedor guarda con F9 y, si los productos no tienen recepción, F10 pregunta la bodega y recibe y confirma en una operación. La ventana F4 de la factura sólo busca personas marcadas «Proveedor». | Proveedor con la marca en la siembra; graba los dos documentos. |
| 6 | Comprobante contable | Enter en la cuenta salta lo que la cuenta no pide (tercero, cruce, centro) y va a la sucursal; F10 contabiliza y deja listo un comprobante nuevo con el cursor en la descripción; desde la lista se abre con clic en la fila. | Tres líneas: dos por Enter y una con F3, cuadrada con F6. |
| 7 | Solicitud de crédito | Monto y cuotas son campos numéricos del navegador: «2.000.000» **no** se acepta; sólo «2000000». | Escribe «2000000»; la otra forma queda como hallazgo. |
| 8 | Nueva factura | El borrador se guarda solo y la dirección pasa a llevar el documento; la caja de la persona tiene que estar abierta para cobrar en efectivo. | La siembra abre la caja del punto de venta. |
| 9 | Punto de venta | Cerrar la venta manda la tirilla a imprimir; F3 abre una ventana con la cantidad y «Aplicar». | El navegador de pruebas no abre la impresión: la cuenta y comprueba que fue una. |
| 10 | Caja de Recaudo | A un crédito recién desembolsado no se le debe nada: F4 lo dice; la cuota se agrega con Enter desde lo que puede pagar. | Comprueba el aviso de F4 y agrega la cuota con Enter. |

## Qué hace fallar un recorrido

- El flujo no termina o el resultado no es el esperado.
- Una tecla no hace lo suyo, o el cursor no queda en el campo esperado.
- Una tecla digitada no llega al campo (se compara lo escrito con lo que quedó).
- Una captura difiere de su referencia más que la tolerancia.
- Un error en la consola del navegador o una respuesta 5xx de la API durante el recorrido.

## Cuándo se corren

- **Cada noche y a mano**, en su propio flujo de CI (`navegador-nightly.yml`). No van en `ci.yml`.
- **Antes y después de cada cambio de una ventana del piloto** (etapa 4): la versión partida debe dar capturas idénticas; la versión con el kit debe
  pasar el flujo y el guion de teclado, y sus capturas nuevas se aprueban como referencia de la versión nueva.
- **Antes de integrar el cambio de cultura** (etapa 3, T300).

## Criterio de «hecho» de la etapa 1

Los 10 recorridos pasan **tres veces seguidas** sobre la versión actual, sin reintentos.
