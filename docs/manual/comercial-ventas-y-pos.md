# Comercial: ventas, punto de venta y caja

> Manual funcional de los grupos **Ventas** y **Punto de venta** del menú, y de **Maestros → Medios de pago** (feature
> 012, entregas I3 e I6). Para el asesor de ventas, el cajero, el supervisor de caja y quien parametriza precios y
> cajas. El índice del módulo está en [comercial.md](comercial.md); la parte electrónica de cada venta (DIAN), en
> [comercial-facturacion-electronica.md](comercial-facturacion-electronica.md).

## Qué hace

- **Ventas de oficina**: factura con pagos múltiples, nota crédito (devolución o rebaja), nota débito, entrega por tirilla,
  carta o correo y reimpresión con la marca «COPIA».
- **Ciclo comercial**: cotización (ofrece precios, no mueve nada), pedido (reserva la mercancía), remisión (despacha sin
  facturar) y factura desde remisiones.
- **Precios**: listas de precios con vigencia por cliente, segmento, canal y sucursal; topes de descuento por rol;
  promociones que se aplican solas.
- **Punto de venta (POS)**: la venta en caja con lector y teclado, cobro con uno o varios medios, suspender y recuperar.
- **Caja**: apertura con base, movimientos (retiros, ingresos de base, traslados, reclasificaciones), cierre con arqueo
  por medio de pago y cierre del día por punto.
- **Medios de pago**: efectivo, tarjetas, transferencias, bonos, créditos, con sus franquicias, adquirentes, datáfonos y
  denominaciones del efectivo.
- **Vendedores y canales**, e **informes de ventas y de caja**.

Toda venta descuenta la existencia de su bodega al confirmarse (salvo la que viene de una remisión, que ya la descontó),
y lo confirmado no se edita: se corrige con una nota o se anula.

## Quién lo hace

| Tarea | Permiso |
|---|---|
| Consultar ventas | ver ventas (`Inventory.Sales.View`) |
| Registrar facturas, notas, cotizaciones, pedidos, remisiones | registrar ventas (`Inventory.Sales.Create`) |
| Confirmar | confirmar ventas (`Inventory.Sales.Confirm`) |
| Anular | anular ventas (`Inventory.Sales.Void`) |
| Vender a crédito | vender a crédito (`Inventory.Sales.SellOnCredit`), con su monto máximo |
| Vender en el POS | vender en el POS (`Inventory.Pos.Sell`) |
| Abrir y cerrar caja | abrir sesión (`Inventory.CashSessions.Open`), cerrar sesión (`Inventory.CashSessions.Close`) |
| Movimientos de caja | registrar (`Inventory.CashMovements.Create`), aprobar (`Inventory.CashMovements.Approve`) |
| Cierre del día | cerrar (`Inventory.DayClose.Execute`), reabrir (`Inventory.DayClose.Reopen`) |
| Puntos de venta y cajas | ver (`Inventory.PointsOfSale.View`), cambiar (`Inventory.PointsOfSale.Manage`) |
| Listas de precios y promociones | ver (`Inventory.Prices.View`), cambiar (`Inventory.Prices.Manage`) |
| Topes de descuento | cambiar (`Inventory.DiscountCaps.Manage`) |
| Medios de pago | ver (`Core.PaymentMeans.View`), cambiar (`Core.PaymentMeans.Manage`) |
| Informes y exportación | ver (`Inventory.Reports.View`), exportar (`Inventory.Reports.Export`; con datos de clientes, además `Inventory.Reports.ExportPersonalData`) |

## Paso a paso en pantalla

### Antes de vender

1. **Maestros → Medios de pago**: los medios que acepta la cooperativa y, en sus pestañas, franquicias, adquirentes,
   datáfonos de cobro y denominaciones del efectivo.
2. **Ventas → Canales de venta**: los canales (almacén, domicilios, convenios…).
3. **Ventas → Listas de precios**: al menos la lista **general** (sin ámbito) con los precios de todo lo que se vende.
4. **Ventas → Topes de descuento**: el descuento máximo por línea y por total de cada rol.
5. **Ventas → Puntos de venta**: cada punto con sus cajas y los tipos de documento de cada caja.
6. **Ventas → Vendedores**, si la cooperativa registra quién vende.
7. La facturación electrónica configurada (ver [comercial-facturacion-electronica.md](comercial-facturacion-electronica.md)).

### Medios de pago

**Maestros → Medios de pago** tiene cinco pestañas: Medios, Franquicias, Adquirentes, Datáfonos de cobro y
Denominaciones. Cada una con su botón «Nuevo…». En un medio se define:

- código, clase (efectivo, tarjeta, transferencia, bono, crédito…), la **tecla rápida** del POS y el código DIAN;
- si pide referencia y cuál (el número del bono; con referencia única, un bono no se usa dos veces);
- si da vueltas o admite pago parcial;
- cómo se **arquea** (por denominaciones, por lote del datáfono, por referencias, o no se arquea) y con qué tolerancia;
- la comisión esperada y, en los créditos, plazo, cuotas y periodicidad;
- **dónde se ofrece**: en todos los puntos, canales y tipos de venta, o sólo en los elegidos.

Editar un medio pide motivo y queda en su historia. «Plantilla 11» los carga en bloque. Los medios de crédito sólo
aparecen con un cliente identificado y a quien tiene el permiso de vender a crédito.

**Al vender a crédito** (POS, factura y documentos del ciclo) se piden sólo las **cuotas** y la **fecha de vencimiento
(fecha de primer pago)**, que viene propuesta y se puede cambiar (desde el 2026-11-13). La periodicidad es la del medio y
el plazo lo calcula el sistema: el último vencimiento es el primer pago más (cuotas − 1) × periodicidad, y tiene que caber
en el plazo máximo del medio. Antes se pedían también plazo y periodicidad, y el plazo propuesto (30 días) no crecía con
las cuotas: tres cuotas mensuales no cabían.

### Puntos de venta y cajas

1. **Ventas → Puntos de venta**, «Nuevo punto»: sucursal, canal, bodega por defecto y si **vende en el POS** o cobra en
   oficina.
2. «Cajas» → «Nueva caja»: código, nombre, bodega de la sucursal del punto, datáfono por defecto, impresión (tirilla de
   58 u 80 mm o carta), número de copias y el tipo de documento de cada uno de sus roles: venta POS, factura a pedido del
   comprador, nota de ajuste POS, nota crédito de factura y los dos de contingencia.
3. «Plantilla 10» carga puntos y cajas en bloque.

### Listas de precios y topes de descuento

1. **Ventas → Listas de precios**, «Nueva lista»: ámbito (cliente, segmento, canal, sucursal; vacío es la general),
   vigencia y si los precios incluyen impuestos. El ámbito, el código y si incluye impuestos no cambian después.
2. En la lista, los precios se agregan o cambian por producto y unidad («Agregar al cambio») y se guardan juntos con un
   motivo («Guardar precios»). «Consultar el precio que gana» dice qué precio sale, de qué lista y cuáles compitieron.
3. **Ventas → Topes de descuento**, «Nuevo tope»: por rol, en porcentaje de la línea y del total, con vigencia. A quien
   tiene varios roles le aplica el mayor.
4. «Plantilla 12» (listas con sus precios) y «Plantilla 13» (topes) cargan en bloque.

El precio de una venta sale de la lista **más específica vigente** para ese cliente, su segmento, el canal y la
sucursal; sin ninguna, de la general.

### Promociones

**Ventas → Promociones**, «Nueva promoción»: código, nombre, clase (porcentaje, valor por unidad, lleve N pague M,
precio por cantidad con sus tramos o precio de paquete), vigencia y motivo.

- **Ámbitos**: productos, categorías (con sus subcategorías), segmentos y canales; vacío es todo lo vendido. Entre clases
  de ámbito se exigen todas; dentro de una clase basta una.
- **Acumulable**: entre las no acumulables gana la de mayor descuento. Una línea con promoción no admite descuento
  manual.
- La promoción se aplica sola al vender, en oficina y en el POS, como descuento en la línea que baja la base de los
  impuestos; el documento dice cuál se aplicó.
- Ya usada en un documento confirmado, sólo cambian el nombre, el fin de la vigencia y si está activa.

### Buscar documentos de venta

**Ventas → Documentos de venta** lista facturas, documentos equivalentes POS, comprobantes y notas. A la vista: número,
cliente (documento o nombre, las palabras en cualquier orden y sin importar tildes), fechas, clase y estado. En «Más
filtros»: tipo de documento, punto de venta y caja, vendedor, medio de pago, usuario que lo hizo, estado ante la DIAN,
valor desde y hasta, pendientes de entrega y crédito por validar. El botón dice cuántos de esos están puestos y «Quitar
filtros» los borra todos. La lista dice quién hizo cada documento y, si es electrónico, su estado ante la DIAN.

Los filtros quedan en la dirección de la página: al abrir un documento y volver («Volver a las ventas» o «atrás» del
navegador) la lista sale con los mismos filtros, y un enlace copiado abre la misma búsqueda.

**Exportar a Excel** descarga la lista con los mismos filtros, sin página (hasta 20.000 documentos; si hay más, el
archivo lo dice). Trae fecha, clase, tipo, número, estado, cliente, vendedor, punto y caja, total, por pagar, medios de
pago, estado DIAN y quién lo hizo, con el total de los confirmados. Como trae al cliente, exige los permisos de
exportar informes de Inventario y de sus datos personales (`Inventory.Reports.Export` y
`Inventory.Reports.ExportPersonalData`), y queda en la auditoría como las demás exportaciones.

### Venta de oficina (factura)

1. **Ventas → Nueva factura** (o «Nueva factura» desde Documentos de venta).
2. Tipo, bodega, cliente (F4 lo busca en una ventana), vendedor y productos; el precio sale de la lista que gana y las
   promociones se aplican solas. «Traer documento» (F8) trae remisiones por facturar o una cotización (2026-11-23: «Traer
   el pedido» se retiró; el pedido sigue el camino pedido → remisión → factura). El resto de la cabecera está en «Más
   datos».
3. «Guardar» calcula el total con impuestos y retenciones.
4. Se registran los pagos, uno o varios medios. Los medios que se arquean van a la sesión de caja abierta.
5. «Confirmar». La factura se numera con la resolución DIAN y se transmite (ver el manual de facturación electrónica).
6. En el detalle de la venta: «Entregar» (tirilla, carta en PDF o por correo; la primera entrega sale sin marca) y
   «Reimprimir» (con la marca «COPIA», queda auditada).

**Descuento al total (2026-11-13).** Al volver a abrir un borrador, el campo «Descuento al total (%)» muestra el que
tenía (antes quedaba vacío y el guardado automático siguiente lo borraba). El porcentaje se calcula sobre las líneas sin
promoción —las únicas que reciben parte— y con el redondeo de la cooperativa, igual que en el POS.

**Centro de costo de la factura de oficina.** La venta del POS toma el centro de costo de su punto de venta; la factura
de oficina, el pedido, la remisión y sus notas no tienen punto, y toman el del parámetro
`Ventas.CentroDeCostoSinPuntoDeVenta` (**Inventario → Parámetros**, el código del centro, por ejemplo `3-ALMA`). Si las
cuentas de ingreso exigen centro de costo y sus reglas de la matriz contable llevan centro, sin este parámetro Contabilidad
rechaza la factura. Cuando Contabilidad rechaza una venta, el popup de cobro dice qué falta: la línea, la cuenta y quién
lo corrige.

### Nota crédito (devolución o rebaja)

Desde una venta confirmada, «Nota crédito»: por cantidad (con devolución a una bodega), por valor, o la anulación
total, con los **reintegros** por medio de pago. «Guardar» y «Confirmar».

Un documento electrónico no se anula con un documento contrario: «Anular» emite en una sola confirmación la nota
crédito total (o la nota de ajuste del documento equivalente POS) con la devolución.

### Nota débito

**Ventas → Notas débito**, elija la factura y «Nueva nota débito»: el concepto de corrección (intereses, gastos, un
mayor valor), las líneas, «Guardar» para ver el total, los pagos y «Confirmar». No mueve la existencia y se transmite a la
DIAN como la factura. Validada, no se anula: se corrige con otra nota.

### Cotización, pedido y remisión

- **Ventas → Cotizaciones**, «Nueva cotización»: tipo, bodega, cliente, vendedor, **vigencia** y productos. Confirmarla
  no reserva ni emite nada. Confirmada y vigente, «Convertir en pedido» crea el borrador del pedido con las líneas y
  precios cotizados; se puede convertir más de una vez (pedidos parciales). Vencida, ya no se convierte.
  Desde el 2026-12-04 la cotización muestra el **total mientras se digita**: cada cambio (producto, cantidad, precio,
  descuento, cliente, fecha) recalcula el subtotal, los descuentos, los impuestos, las retenciones, el total de cada línea y
  las promociones, con las mismas reglas de la venta y **sin guardar nada**. **F9** sólo guarda el borrador, si se quiere
  dejar para después; **F10** (Confirmar) la guarda y la confirma de una vez. Si el cálculo no se puede hacer (falta el tipo o
  la bodega, o un dato no es válido), el pie lo dice y la cotización se puede guardar igual con F9.
- **Ventas → Pedidos**, «Nuevo pedido»: cada línea muestra físico, reservado y disponible en la bodega. Confirmado,
  **reserva** lo pedido hasta la fecha de vencimiento de la reserva (que se libera sola). Si no alcanza el disponible, no
  se confirma. Desde el pedido: «Remisionar» despacha sin facturar y «Facturar» factura lo pendiente. Anular libera lo
  que siga reservado.
- **Ventas → Remisiones**, desde un pedido o «Remisión directa»: despacha la mercancía y reconoce su costo sin facturarla.
  La lista dice cuántos días lleva cada una sin facturar. Para facturar, elija remisiones confirmadas del mismo cliente
  y «Facturar remisiones», use «Facturar» en la remisión abierta o «Traer documento» (F8) en la factura: la factura trae
  lo pendiente de cada línea. Desde el 2026-11-23 se factura **en parte** bajando la cantidad de la línea (al precio de la
  remisión; no se sube sobre lo pendiente). La remisión se imprime (Ctrl+P) para que la firme quien recibe. Sin facturar
  se anula (la mercancía vuelve al costo con que salió); facturada, ya no.
- **Los descuentos siguen al documento (2026-11-13)**: lo pendiente de un pedido o de una remisión llega a la remisión
  o a la factura con el descuento manual de su línea origen, en proporción (antes llegaba sólo al precio de lista). Si a
  la fecha de la venta esa línea tiene una promoción, la promoción gana y el descuento heredado se quita. «Cargar
  cotización» pasa también el descuento al total de la cotización vigente. Como cualquier descuento de la venta, se mide
  contra el tope de quien vende y, sobre su tope, pide aprobación.

### Vender en el POS

> 2026-11-23: con la caja única (`Caja.SesionUnica`), la sesión del punto de venta la abre y la cierra la de Recaudo, con un solo arqueo.
> Ver [caja-unica.md](caja-unica.md).

Hace falta una **sesión de caja abierta** en un punto que vende en el POS. Si no la tiene, la pantalla lleva a abrirla.

1. **Punto de venta → Vender en el POS**.
2. **Leer los productos**: el campo de lectura siempre tiene el foco. Enter lee el código exacto (el de un empaque trae su
   unidad); «3*» antes de leer multiplica por 3; un código desconocido abre la búsqueda. Si el producto controla serie, la
   lectura siguiente es su serie; si controla lote, se propone el que vence primero.
3. **Cambiar la venta** con las teclas de la tabla de abajo. **Ctrl+Alt+O** carga una **cotización confirmada** (la misma
   búsqueda de la factura: por número o las del cliente de la venta): sus líneas se agregan a la venta en curso o, sin
   venta, abren una nueva. Vigente, respeta sus precios y descuentos; vencida, toma los de hoy y lo avisa. Si la venta
   no tenía cliente queda a nombre del de la cotización; si tenía otro, no se carga. Después la venta sigue normal.
4. **Cobrar (F10)**: el panel muestra lo que falta, lo que sobra y las vueltas. La tecla rápida o el botón de un medio
   agrega un pago por lo que falta. De la tarjeta sólo se digitan los **últimos cuatro dígitos**; el datáfono se propone
   el de la caja. «Confirmar (F10)» confirma; «Volver (Esc)» regresa a la venta.
5. **Entregar**: la tirilla sale con el cobro y se imprime, y queda a la derecha con «Nueva venta» marcado. Si la venta
   quedó en aprobación, se espera y se entrega al aprobarse. **Enter o Esc** —estén donde estén— dejan la pantalla limpia
   para la siguiente; leer un producto con el lector la empieza de una vez con ese producto.

La pantalla cabe en la ventana: si hay muchas líneas o la tirilla es larga, se desplazan por dentro y la barra de atajos
sigue abajo. Cada atajo de esa barra es también un botón (se ve apagado cuando no aplica). Arriba, el botón **☰** abre el
menú de la aplicación sobre la venta (Esc lo cierra y vuelve a la venta) y la **campana** dice cuántas ventas
suspendidas tiene su caja; un clic en ella es lo mismo que F9.

La venta vive en el servidor desde la primera lectura: un doble clic o una conexión que se cae no venden dos veces.

Atajos del POS:

| Tecla | Qué hace |
|---|---|
| Enter | Lee el código escrito o leído; con la tirilla en pantalla, empieza la venta siguiente |
| F2 | Buscar producto |
| F3 | Cambiar la cantidad de la línea elegida (las flechas eligen la línea) |
| F4 | Cliente: buscarlo o crearlo con su autorización de datos; si el comprador pide factura, la venta pasa a factura |
| F6 | Vendedor |
| F7 | Descuento o precio digitado (de la línea elegida o del total) |
| Supr | Quitar la línea elegida |
| F8 | Suspender la venta con un rótulo |
| F9 | Recuperar una venta suspendida (en cualquier caja del punto; primero salen las de su caja). Con una venta en curso, ofrece suspenderla y abrir la lista |
| F10 | Cobrar; otra vez, confirmar |
| Esc | Cancelar el diálogo o volver a la venta; con la tirilla en pantalla, empieza la venta siguiente; con el menú abierto, lo cierra |
| Ctrl+Alt+R | Reimprimir la última venta con la marca «COPIA» |
| Ctrl+Alt+D | Descartar la venta en curso, con motivo |
| Ctrl+Alt+O | Cargar una cotización confirmada en la venta (o en una venta nueva) |
| Ctrl+Alt+M | Ir a Movimientos de caja |
| Ctrl+Alt+C | Ir al cierre de la caja |

**Descuento sobre el tope**: la línea queda esperando la aprobación de alguien con un tope suficiente, desde su bandeja
de aprobaciones o **en persona en la caja** con su llave (passkey) o el código de su autenticador. Nunca con contraseña.

**La pantalla del POS** (2026-11-17):

- **Tamaño.** Cada cajero elige el tamaño en la barra de arriba: **A** (normal), **A+** (grande) o **A++** (muy grande). Agranda
  los botones de comando, las líneas, el campo de lectura y el total. Se recuerda en el equipo para ese usuario, así que en
  una caja compartida cada cajero ve el suyo.
- **Línea elegida.** La que cambian F3, F7 y Supr lleva fondo de color, bordes y la marca ▶. Al leer un producto o moverse
  con ↑ ↓, la pantalla la trae a la vista aunque haya muchas líneas.
- **Pendientes de entrega.** Las ventas que esperan la validación de la DIAN van en un panel aparte al pie de las líneas.
  Sólo aparece si hay alguna, se oculta o se muestra con su botón y el equipo recuerda la elección. Desplegado tiene un alto
  máximo y se desplaza por dentro, sin quitarle espacio a la venta.
- **Sin desplazamiento.** La pantalla cabe en la ventana: barra, venta, total y atajos son paneles separados, y sin
  productos nada se desplaza.
- **Ventana aparte.** Para consultar algo sin dejar la venta, abra la opción desde el menú del POS en una ventana nueva
  (ver `ventanas-independientes.md`).

### Sesión de caja

1. **Punto de venta → Sesiones de caja**: su sesión abierta aparece arriba. Si no tiene, elija punto y caja libre, cuente
   la base por denominaciones y «Abrir la caja». Una caja tiene una sola sesión abierta y, si la cooperativa lo pide, un
   cajero también.
2. El detalle de la sesión muestra lo pendiente antes de cerrar (ventas suspendidas, en borrador o pendientes de
   entrega, que se entregan desde ahí con «Entregar») y sus movimientos.

### Movimientos de caja

**Punto de venta → Movimientos de caja**, «Nuevo movimiento»: retiro parcial a caja fuerte, traslado a otra caja,
retiro para consignar, ingreso de base o **reclasificación** de un pago entre medios (por ejemplo, de Visa a Mastercard
sin tocar la venta). «Guardar borrador» o «Guardar y confirmar». Si su política lo pide, quedan en aprobación. Cada uno
tiene su comprobante con firmas.

### Cierre de la caja

Desde la sesión o con Ctrl+Alt+C en el POS:

1. Cada medio se cuenta según su forma de arqueo: el efectivo por denominaciones, las tarjetas por el lote de cada
   datáfono, los que se cotejan por referencia marcándolas una a una. Los que no se arquean no se piden.
2. Con **arqueo ciego** el cajero no ve lo esperado.
3. Una diferencia fuera de la tolerancia pide motivo; el sistema decide su tratamiento (sobrante, faltante al cajero o
   al gasto) según la política de la cooperativa.
4. El retiro de cierre lleva el efectivo a la caja fuerte, a otra caja o a consignar. «Cerrar la caja».
5. Cerrada, «Informe del arqueo» descarga el PDF y «Recontar con lo digitado» permite rehacer el conteo.

### Cierre del día

**Punto de venta → Cierre del día**: con todas las sesiones del día cerradas, «Cerrar el día» consolida por medio,
adquirente y datáfono. «Reabrir» pide motivo y el siguiente cierre es otra versión.

### Vendedores y canales

- **Ventas → Vendedores**, «Nuevo vendedor»: la persona se busca en el maestro (o se crea en su diálogo). Dar el rol a
  quien lo tuvo lo **restaura** con el mismo identificador; «Retirar…» pide motivo. «Plantilla» (la 9) los carga en
  bloque.
- **Ventas → Canales de venta**: los canales que usan los tipos de documento, los puntos de venta y las listas de
  precios. Uno en uso no se inactiva.

### Informes de ventas

**Ventas → Informes de ventas**: elija el informe, el rango y el punto, y «Consultar». Están: ventas por sesión de caja,
por caja y por medio de pago, la sesión de caja, el cierre del día, pagos con tarjeta, movimientos de caja, diferencias
de arqueo, bonos redimidos, aprobaciones de descuento e indicios de deterioro. «Excel», «PDF» o «Word» para exportar.
Con un punto elegido se puede elegir también su caja. El **detalle de ventas por medio de pago** filtra además por
cliente (documento o nombre), vendedor, clase de documento (varias), tipo de documento y usuario que hizo la venta, y
dice el vendedor de cada venta. «Consultar» deja los filtros en la dirección: al abrir una venta desde el informe y
volver con «atrás», el informe sale como estaba.

**La caja de una venta.** La venta del punto de venta lleva su caja. La factura de oficina (Ventas › Factura) no la
lleva en el documento sino en sus pagos: el efectivo, la tarjeta o el bono se arquean en la caja abierta de quien
cobra. Todos los informes de ventas la cuentan en **la caja donde se cobró**, y el filtro de punto, caja o sesión la
trae (si se cobró en dos cajas, cuenta en la primera sesión, como en «Ventas por sesión»). La que no pasó por ninguna
caja —a crédito o con medios que no se arquean— no tiene caja: «Ventas por caja» no la muestra y en los demás sale sin
punto ni caja.
Las cifras de margen, rotación y ventas del día también están en el **tablero de inventario**.

#### Informe diario de ventas

Es el primero de la lista. Abre en un solo día (el de «Hasta»); con un rango, suma todo el rango y agrega una sección
«Por día». Se filtra por punto de venta, caja y tipo de documento, y se agrupa por **categoría principal** o por
**subcategoría** del producto (la categoría principal es lo que en otros sistemas se llama «departamento»). Sale en una
sola hoja, con «PDF», «Excel» o «Word»:

- **Encabezado**: fecha y filtros, documentos de venta, anulados, valor de las transacciones, retenciones que
  practicaron los clientes (si hubo), notas crédito y neto (transacciones − notas).
- **Numeración**: por serie (prefijo), el primero y el último número, confirmados y anulados. «En otros documentos» son
  números del rango que usan documentos que no entran en el informe (otro punto, otra fecha u otro tipo); «Sin
  documento», números que nadie usó. Sirve para ver saltos.
- **Por categoría** (o subcategoría): por cada tarifa de IVA, bruto, descuento, base, IVA, otros impuestos (sólo si
  hay) y total.
- **Por tarifa de IVA**: excluido, exento, sin IVA y cada tarifa.
- **Por medio de pago**: transacciones y valor por medio; una venta con dos medios cuenta en los dos.
- **Por punto de venta y caja**: documentos, ventas, notas crédito y neto. La factura de oficina cuenta en la caja
  donde se cobró; la que no pasó por ninguna caja (a crédito, facturación masiva) sale como «Sin caja (oficina o
  crédito)».
- **Notas crédito y devoluciones**: cada nota con la factura que afecta y el medio del reintegro.

Las secciones cuadran entre sí al centavo. Si algo no cuadra, sale un renglón resaltado «Diferencia con…» para
revisarlo. Las cifras son las que guardó cada documento al confirmarse: no se recalculan. Los anulados se cuentan en la
numeración pero no suman, y las notas crédito no se descuentan de cada categoría: se restan en el neto. «Exento»,
«Excluido» o «Sin IVA» sale de cómo está marcado hoy el producto.

Es un informe de control. El comprobante de informe diario dejó de ser obligatorio con el documento equivalente
electrónico (Resolución DIAN 165 de 2023; Oficio DIAN 6259 de 2024), así que no lleva consecutivo propio.

**Cómo se ve.** La pantalla, el PDF y el Excel tienen el mismo diseño, en el morado de la marca: arriba, centrados, el
nombre y el NIT de la cooperativa (los de Maestros › Empresas) y el título; debajo, el resumen entre dos líneas, con la
fecha y los filtros a la izquierda, las cifras a la derecha y el **neto** en negrita. Cada sección lleva su título en
mayúsculas y su tabla con el encabezado en una banda de color, cuadrícula y los totales sombreados; el renglón
«Diferencia con…» sale en ámbar. Los pesos van con «$» y centavos, y las tablas de pocas columnas, más angostas y
centradas. El PDF repite en las páginas siguientes una cabecera corta (cooperativa, informe y fecha) y en el pie dice
dónde está el informe en el menú, la página y la hora en que se generó.

## Reglas importantes

- **El precio no se digita libremente**: sale de la lista que gana. Cambiarlo o dar un descuento sobre el tope del rol
  pide aprobación.
- **Promoción o descuento manual, no los dos** en la misma línea.
- **Porcentaje o valor, no los dos (2026-11-13)**: un descuento de línea o al total va en porcentaje o en valor; los dos
  juntos se rechazan. En el diálogo F7 del POS, escribir uno borra el otro: se manda el último. Un descuento mayor que el
  valor de la línea se rechaza.
- **El pedido reserva**: lo reservado deja de estar disponible para otras ventas hasta que se remisiona, se factura, se
  anula o vence la reserva.
- **Una remisión vieja sin facturar** levanta una alerta y el cierre del período de inventario pide aceptarla con motivo.
- **De la tarjeta sólo se guardan los últimos cuatro dígitos.** Nunca el número completo.
- **La aprobación en persona** se hace con llave (passkey) o código del autenticador del aprobador, nunca con contraseña.
- **Lo confirmado no se edita**: se corrige con nota crédito o débito, o se anula. Un documento ya validado ante la DIAN
  se anula con su nota total.
- **Reimprimir siempre marca «COPIA»** y queda auditado.
- **Venta a crédito**: mientras Cartera no esté activada en la cooperativa, una venta con un medio de crédito va como
  **crédito provisional**: queda en aprobación de alguien con el permiso de vender a crédito y un monto máximo suficiente
  (no el cajero ni quien la creó) y se confirma con la última aprobación. Ver
  [cartera-ventas-a-credito.md](cartera-ventas-a-credito.md).
- **Facturación electrónica simulada**: hoy las facturas, notas y tirillas del POS salen con la leyenda «SIN VALIDEZ
  FISCAL» y no llegan a la DIAN (ver [comercial-facturacion-electronica.md](comercial-facturacion-electronica.md)).

## Preguntas frecuentes

**El lector no encuentra el producto.**
Se abre la búsqueda (F2). Si no existe, hay que crearlo o agregarle el código de barras en Inventario → Productos.

**El cliente quiere factura a su nombre después de pagar en el POS.**
En el detalle de la venta, «Pedir factura»: emite la nota de ajuste del documento equivalente y la factura a nombre del
comprador en una sola operación.

**Me equivoqué de medio de pago (pagó con Mastercard y marqué Visa).**
Movimientos de caja → «Nuevo movimiento» de reclasificación entre medios. No toca la venta.

**Necesito dejar una venta a medias para atender a otro cliente.**
F8 la suspende con un rótulo; F9 la recupera, incluso en otra caja del mismo punto.

**La caja no me deja cerrar.**
Hay ventas suspendidas, en borrador o pendientes de entrega: el detalle de la sesión las muestra. Entréguelas o
descártelas antes.

**El cierre del día no deja cerrar.**
Alguna sesión del día sigue abierta. Todas deben estar cerradas.

**¿Por qué la venta a crédito quedó «en aprobación»?**
Porque es crédito provisional: la aprueba alguien con el permiso de vender a crédito y un monto máximo suficiente. En el
POS la pantalla espera la decisión; en la factura de oficina, la pestaña «Crédito» del documento muestra el estado.

**¿Por qué una factura salió rechazada si los datos están bien?**
Con el canal simulado de facturación electrónica el resultado lo decide el simulador, no la DIAN. Ver las preguntas
frecuentes de [comercial-facturacion-electronica.md](comercial-facturacion-electronica.md).

## Lo que todavía no está

- **Crédito validado por Cartera**: Cartera ya puede recibir las ventas a crédito, pero no está activada; hasta entonces,
  crédito provisional con aprobación.
- **En la factura de oficina**, la espera de la aprobación del crédito no se queda en la pantalla: avisa y lleva al
  documento.
- **Nota crédito sobre facturas expedidas fuera del ERP** (anteriores a la salida en vivo): sin decidir; hoy no se hace.
- **Validez fiscal**: las facturas, notas y documentos equivalentes van por el canal simulado.
- **Impresión de las cajas**: pendiente que el dueño defina impresora (58 u 80 mm) y navegador en modo quiosco.
