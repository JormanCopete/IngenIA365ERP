# Teclado y atajos

El ERP se puede trabajar sin ratón. Esto aplica en toda la aplicación, y sobre todo en la Caja de Recaudo, el Punto de venta y la factura de oficina.

## En cualquier pantalla

| Tecla | Qué hace |
|---|---|
| **Enter** | Pasa al siguiente campo. En el último campo lleva al botón principal (Guardar, Confirmar…); otro Enter lo ejecuta. |
| **Shift+Enter** | Vuelve al campo anterior. |
| **Tab** | También pasa al siguiente campo. |
| **F1** | Muestra cómo se usa el campo donde está el cursor. Esc o F1 otra vez la cierran. |
| **Esc** | Cierra lo que esté abierto: una lista, la ayuda o un diálogo, aunque acabe de abrirse. Nunca cancela una operación. |

Al entrar a un campo, su contenido queda seleccionado: lo que escriba lo reemplaza.

Si prefiere el comportamiento normal del navegador, apague **Perfil › Preferencias › Teclado › «Enter pasa al siguiente campo»**. El cambio se guarda en su cuenta.

Los valores y las cantidades se escriben sin separar los miles: «50000». El punto, como la coma, es el decimal: «12.5». Si se escribe
«50.000» donde no caben esos decimales, el campo no lo acepta y dice qué escribir.

## Buscar personas

Es el mismo buscador en todas las pantallas.

- Escriba el documento, el nombre o el apellido. La lista aparece mientras escribe y no importan las mayúsculas, las tildes ni el orden de las palabras.
- **↑ ↓** recorren la lista y **Enter** elige.
- Con el documento completo, **Enter** elige a la persona sin pasar por la lista.
- **↓** con el campo vacío muestra las personas recientes de ese usuario en ese equipo.
- **Alt+N** crea la persona si no existe, con el documento ya escrito.

En la Caja de Recaudo también acepta el número del crédito o de la cuenta.

## Medios de pago

El panel de medios funciona igual en el POS, la factura, las notas, los demás documentos de venta y la Caja.

- En la barra de medios, la **tecla del medio** lo agrega por lo que falta. Es la letra o el número que aparece en el botón y se configura en Maestros › Medios de pago. **← →** marcan un medio y **Enter** lo agrega.
- Al agregarlo, el cursor queda en el **valor**: escriba otro valor para pagar el resto con otro medio.
- **Enter** recorre los datos del medio:
  - efectivo: recibido;
  - tarjeta: datáfono, aprobación, lote y últimos 4;
  - transferencia o consignación: cuenta propia y referencia;
  - cheque: banco, número, cuenta, fecha, plaza y girador;
  - bono: número;
  - crédito: cuotas, plazo, periodicidad y primer vencimiento.
- Al terminar, el cursor vuelve a la barra si falta dinero, o va a Confirmar si no.
- Efectivo: **Alt+0** pone el valor exacto y **Alt+1…** los billetes del catálogo. Las vueltas se ven al instante.
- **↑ ↓** en la barra eligen un pago y **Supr** lo quita.
- El datáfono usado se recuerda en el equipo.

En ventas, la transferencia y la consignación piden la cuenta propia donde entró el dinero, entre las habilitadas para el punto de venta (Ventas › Puntos de venta). Si no hay cuentas habilitadas, la venta funciona como antes. El cheque pide un cliente identificado.

## Caja de Recaudo

Trabaja a pantalla completa.

| Tecla | Qué hace |
|---|---|
| F2 | Buscar persona o número |
| ↑ ↓ y Espacio | Recorrer lo que puede pagar y agregarlo |
| F4 | Agregar todo lo exigible |
| F7 | Todo para cancelar: cada crédito por su cancelación, las cuotas de las cuentas y las facturas |
| F8 | Observaciones del recibo (hasta 500 caracteres), que se imprimen al final de la tirilla y de la carta (desde el 2026-12-20) |
| F10 | Ir a los medios; con los medios completos, confirmar |
| Ctrl+Alt+X | Cancelar la operación (pide confirmación) |
| Enter | Tras el recibo, abrir una operación nueva |
| Ctrl+P / Ctrl+Shift+P | Imprimir la tirilla o la carta |

La simulación se actualiza sola y la imputación se hace al confirmar.

## Punto de venta

Conserva sus teclas: F2 buscar, F3 cantidad, F4 cliente, F6 vendedor, F7 descuento, F8 suspender, F9 recuperar, F10 cobrar y confirmar, Supr quitar línea, Esc volver. **Ctrl+Alt+O** carga una cotización (en la factura de oficina es F8, que en el POS ya es suspender).

- Cada tecla es también un **botón** en la barra de abajo, que siempre está a la vista: hace lo mismo que la tecla y se ve apagado cuando no aplica (por ejemplo, F3 sin una línea elegida).
- Después de cobrar, **Enter o Esc** empiezan la venta siguiente, sin tener que volver al campo de lectura; leer un producto con el lector también la empieza con ese producto.
- F2 abre la búsqueda con lo que ya se había escrito.
- La lista de productos muestra el precio que aplica, el disponible y los empaques.
- Los diálogos se aplican con Enter.

## Ventanas de Comercial (factura, cotización, pedido, remisión, nota débito)

Desde el 2026-11-23 todas usan la misma ventana, la del comprobante contable. Arriba va un encabezado
compacto; lo secundario (vencimiento, referencia, descuento al total, notas y campos de la cooperativa) queda en «Más
datos». Las líneas se desplazan solas y el pie, con los totales, los botones y la barra de atajos, siempre se ve. Cada
atajo es también un botón de la barra; si no aplica en ese momento sale gris, con el motivo al pasar el ratón.

| Tecla | Qué hace |
|---|---|
| F1 | Ayuda del campo |
| F2 | Buscar producto (según `Comercial.BusquedaDeProductos`: la ventana por nombre o el campo) |
| F3 | Ir al campo de producto para una línea nueva |
| F4 | Buscar el cliente en una ventana: se escribe el documento o el nombre, ↑ ↓ recorren y Enter elige |
| F8 | Traer documento (factura): remisiones por facturar del cliente o una cotización |
| F9 | Guardar el borrador (la factura además se guarda sola; la cotización calcula su total sin guardar y F9 sólo la deja como borrador) |
| F10 | Medios de pago y, con los pagos completos, confirmar. Sin pagos (cotización, pedido, remisión), confirmar |
| Ctrl+Supr | Quitar la línea donde está el cursor |
| Ctrl+P | Imprimir: la factura confirmada; la cotización, el pedido y la remisión, en cualquier momento |
| Esc | En cotizaciones, pedidos, remisiones y notas débito, volver a la lista |

**Las líneas.** El recorrido es el mismo en todas: producto → (placa, si el producto la pide) → cantidad → precio →
descuento → otra vez el producto. Enter y Tab hacen lo mismo; Shift+Tab devuelve.

- Al elegir el producto (digitado y Enter, de la lista o de la ventana F2), el cursor va a su cantidad. Con «3*código»
  la cantidad ya va y el cursor se queda en el producto.
- La lectura del lector de códigos que cae en una cantidad vuelve sola al campo de producto.
- Si el mismo producto vuelve a entrar con la misma unidad y el mismo precio, y no pide lote, serie ni placa, se suma
  su cantidad a la línea que ya lo tiene. Si no, va en una línea nueva.

**Factura desde remisiones o cotización.** «Traer el pedido» se retiró. La factura trae documentos con **F8**:

- **Remisiones por facturar.** Se eligen una o varias del mismo cliente y se abre la factura desde remisiones, que
  trae lo pendiente de cada línea. Para facturar en parte se baja la cantidad (al precio de la remisión); subirla
  sobre lo pendiente no se puede. Si la factura en curso ya tenía líneas, queda guardada como borrador.
- **Cotizaciones.** La de siempre: vigente con sus precios, vencida con los de hoy.

La remisión confirmada tiene **Imprimir** y **Facturar** (mientras tenga algo por facturar). Los pedidos siguen su
camino: pedido → remisión → factura.

**Factura de oficina, además:** el borrador se guarda solo y el título dice si quedó guardado. Tipo, bodega y vendedor se
proponen como en la última factura del equipo. Al confirmar, Enter abre una nueva y Ctrl+P imprime en carta.

## Comprobante contable

**Contabilidad › Comprobantes › Nuevo** (2026-11-16). La ventana ocupa la pantalla: sólo las líneas se desplazan, y el pie con totales, botones y atajos siempre se ve. Cada atajo es también un botón de la barra de abajo.

| Tecla | Qué hace |
|---|---|
| F1 | Ayuda del campo donde está el cursor |
| F2 | Buscar en el campo: cuenta, tercero, tipo de documento cruce, centro, sucursal o tipo de comprobante |
| F3 | Línea nueva debajo de la activa; repite tercero, centro, sucursal y detalle |
| F4 | Buscar el tercero de la línea activa (en el campo o en la ventana, según el parámetro) |
| Ctrl+D | Duplicar la línea activa, sin los importes (hasta el 2026-11-23 era F4) |
| F6 | Balancear: poner en la línea activa lo que falta para cuadrar |
| F7 | Terceros con saldo en la cuenta de la línea activa (desde el 2026-12-02) |
| F8 | Documentos cruce del tercero de la línea activa, con su saldo (desde el 2026-12-02) |
| Ctrl+E | Escribir el detalle de la línea activa (desde el 2026-12-21) |
| Ctrl+Supr | Quitar las líneas seleccionadas o, si no hay selección, la activa. Si son varias, pide confirmación |
| F9 | Guardar el borrador. Desde ese momento cada cambio se guarda solo. Es el botón «Guardar borrador» del pie |
| F10 | Contabilizar: guarda, toma el número y deja listo un comprobante nuevo con el mismo tipo y fecha. Es el botón «Contabilizar» del pie |
| Ctrl+P | Imprimir el comprobante abierto o, en uno nuevo, el último contabilizado |

**Enter.** Pasa de campo en campo: tipo, fecha, descripción y después cada campo de la línea. Al elegir una cuenta o un tercero, el cursor sigue al campo siguiente. Las columnas ocultas se saltan. En el último campo —el crédito o, si va en la línea, el detalle— Enter pasa a la línea siguiente; en la última línea abre una nueva.

**F2 en el campo o en una ventana.** Lo decide el parámetro `Accounting.VoucherSearchMode`, en **Administración › Parámetros del sistema**:

- `EnElCampo` (el defecto): la lista sale debajo del campo mientras se escribe.
- `VentanaF2`: en la cuenta se digita el código exacto y Enter lo toma. Si el código no existe, o con F2, se abre una ventana para buscar por nombre. En tercero, centro, sucursal y documento cruce, F2 abre la ventana de búsqueda de ese campo.

**Selección.** La línea activa se marca con una barra a la izquierda. Para seleccionar varias líneas:

- clic en el número de la línea;
- **Shift+clic** marca un rango;
- **Ctrl+clic** suma o quita una línea;
- **Shift+↑/↓** extiende la selección;
- un clic en «#» del encabezado selecciona todas o ninguna.

**Lo que se pone solo.**

- La sucursal de la primera línea es la de la oficina por defecto de quien digita o, sin ella, la principal. Si sólo puede usar una, la lista sólo muestra esa.
- Cada línea nueva repite la sucursal de la anterior.
- El centro de costo y el tipo de documento cruce se ponen solos cuando hay uno solo.
- El tipo de comprobante es el último usado en el equipo.

F9 y F10 no se repiten en la barra de atajos (desde el 2026-12-02): ya son los dos botones principales del pie. Las teclas siguen funcionando.

**Lo que se revisa antes de contabilizar (desde el 2026-12-02).**

- La **descripción** es obligatoria. El borrador se guarda sin ella, pero no se contabiliza.
- La **fecha** no puede ser futura y tiene que caer en un período contable abierto. Si no, la ventana lo avisa debajo del encabezado y «Contabilizar» queda deshabilitado. El aviso dice qué meses están abiertos. La apertura tiene su propio rango y no pasa por esta regla.
- Mientras la ventana carga o guarda, los botones que escriben quedan deshabilitados. Un comprobante contabilizado se abre de sólo lectura: sólo se imprime, se baja a Excel, se le agregan soportes o se anula (reversa).

**Saldos bajo la línea que se digita (desde el 2026-12-03).** Debajo de la línea en la que está el cursor sale una segunda línea, de sólo lectura, con el saldo de cada campo debajo de él. Los saldos son a la fecha del comprobante:

- bajo **Cuenta**, el saldo de la cuenta;
- bajo **Tercero**, el del tercero en esa cuenta, si la línea lo tiene;
- bajo **Doc. cruce**, el del documento, si la línea tiene tercero y documento;
- bajo **Centro**, el del centro de costo, si la línea lo tiene;
- bajo **Débito** y **Crédito**, cómo quedaría la cuenta con lo que suma este comprobante.

Al pasar a otra línea, la segunda línea se va con el cursor: cada línea ya digitada queda en un solo renglón. Los saldos van por la naturaleza de la cuenta, así que un número negativo está contra su naturaleza. Si el valor deja la cuenta sobregirada, la línea lo avisa. **Es sólo informativo: no impide guardar ni contabilizar.** Sólo cuenta lo contabilizado: los borradores no suman.

**Panel de saldos (opcional).** El botón **Panel de saldos** abre a la derecha un panel con los mismos saldos de la línea activa, en tabla: lo que suma este comprobante y cómo quedaría cada uno. Arranca oculto porque ocupa espacio. El mismo botón lo oculta, y el equipo recuerda lo elegido.

**Buscar la cuenta (desde el 2026-12-03).** Desde el cuarto carácter, el campo de la cuenta trae la lista de cuentas que coinciden por código o por nombre, como el buscador de personas del estado de cuenta. Las flechas se mueven por la lista y Enter elige. Si lo escrito es un código exacto, Enter toma esa cuenta. En el modo «ventana», si no hay ninguna marcada, abre la ventana de búsqueda (F2).

**Terceros con saldo (F7).** En una cuenta que exige tercero, el botón ≡ del tercero o F7 abre una ventana con los terceros que tienen saldo en esa cuenta a la fecha. Van de diez en diez, del mayor saldo al menor, y se buscan por documento o nombre. **Otro tercero** busca entre todas las personas, aunque no tengan saldo, y permite crear una nueva.

**Documentos cruce (F8).** En una cuenta que exige documento cruce, con el tercero ya elegido, el botón ≡ del documento o F8 abre los últimos diez documentos del tercero en esa cuenta, con su saldo. **Más** trae diez más, y **Sólo con saldo** oculta los que están en cero. Al elegir uno:

- con un clic, quedan en la línea su tipo y su número;
- con **Elegir y cancelar el saldo**, además queda en la línea el valor que lo deja en cero.

**Documento cruce nuevo** pone en la línea un tipo, un número, un valor y si va al débito o al crédito.

**Avisos (desde el 2026-12-21).** Lo que falta por corregir no se escribe dentro de las celdas: la celda se marca en rojo (error) o en ámbar (aviso) y el motivo se lee al pasar el mouse o al poner el cursor. Encima de las líneas hay una franja que dice cuántos hay, por ejemplo «3 por corregir · 1 aviso». Al abrirla sale la lista, y cada renglón lleva al campo exacto. Que a la línea le falte el débito o el crédito no se avisa mientras se digita esa línea, sólo al salir de ella.

**Columnas y detalle (desde el 2026-12-21).** Cada línea ocupa un renglón y la grilla muestra sólo lo que hace falta:

- **Sucursal** y **Centro** se ocultan si sólo hay una opción, que se pone sola.
- **Base** sale cuando alguna cuenta la pide.
- El **detalle** se escribe en una ventana, con el botón de la línea o Ctrl+E. El botón queda marcado si hay texto.

El botón **Columnas** deja elegir otras columnas, poner el detalle en la línea u ocultarlo, y **Volver a lo automático**. Cuenta, Débito y Crédito siempre se ven. Una columna oculta vuelve a salir si la cuenta la exige, si tiene un error o si ya lleva un dato distinto del propuesto.

**Saldos a la vista (desde el 2026-12-22).** Al pasar a otra línea, la grilla baja hasta mostrar también los saldos que van debajo de ella.

**Tamaño (desde el 2026-12-21).** El botón **Tamaño** cambia por separado el ancho de los campos, el texto y los botones de abajo, en cinco pasos de «muy pequeño» a «muy grande». Sólo cambia esta ventana. Las columnas y los tamaños se guardan por usuario.

Los pasos y la ayuda de la derecha van ocultos. **Pasos y ayuda** los muestra, y el equipo lo recuerda. Los soportes se adjuntan desde el botón **Soportes** del pie.

La impresión sale en carta vertical, con el mismo número, fecha y estado del comprobante y las firmas de quien elaboró, contabilizó y revisó. Un borrador lleva la marca de agua «BORRADOR».

## Lista de comprobantes

**Contabilidad › Comprobantes** (desde el 2026-12-02).

- **Ordenar.** Un clic en un encabezado ordena por esa columna, de menor a mayor, sobre todas las páginas. El segundo clic invierte el orden y el tercero vuelve al de siempre, el más reciente primero.
- **Columnas.** El botón **Columnas** elige las que se ven. Comprobante, fecha, descripción y débitos van siempre. Lo elegido queda guardado para el usuario en cualquier equipo. El ancho de cada columna se ajusta a su contenido.
- **Más filtros.** Además de fecha, tipo, estado, origen y descripción:
  - tercero;
  - cuenta, por código o prefijo;
  - sucursal;
  - número de documento cruce;
  - rango de números;
  - rango de valor, sobre el total débito;
  - usuario que registró o contabilizó;
  - clase: normal, apertura, cierre o reversión.

  Enter en cualquier filtro busca.
- **Excel.** Baja la lista con los mismos filtros, el mismo orden y todas las columnas, hasta 20.000 comprobantes. Si hay más, el archivo lo dice.

<!-- asistente: usuario-final | Mi cuenta y acceso | teclado, atajos, enter, f1, esc, buscar persona -->
