# Mi caja, Cajas del día y el arqueo

Desde el 2026-11-24 (pedido del dueño), la caja de **Recaudo** y la del **punto de venta** se abren, se consultan y se arquean igual. Las piezas
son comunes (`Components/Comunes`): `AperturaDeCaja`, `MiCajaAbierta`, `ArqueoDeCaja`, `ResultadoDelArqueo` y `TablaDeCajas`.

## Dos opciones en cada módulo

| Opción | Recaudo | Punto de venta | Para quién |
|---|---|---|---|
| **Mi caja** | `/recaudo/sesiones` | `/pos/sesiones` | El cajero. Sin caja abierta, la abre: el punto (si hay más de uno), la caja libre y la base. Con la caja abierta ve el día, la base, lo movido y lo que debería haber, y tiene tres botones: cobrar o vender, mover efectivo, arquear y cerrar. |
| **Cajas del día** | `/recaudo/cajas` | `/pos/cajas` | El supervisor. Las cajas del día elegido y las pendientes de días anteriores, con un filtro. Desde aquí se cierra la caja de otra persona; en Recaudo también se aprueban diferencias y se hacen el arqueo sorpresivo y el ajuste. |

Si la sesión abierta es de un día anterior, «Mi caja» y las pantallas de cobro lo avisan (`AvisoSesionDeOtroDia`).

## Quién abre cada caja

Desde el 2026-11-25 (pedido del dueño), cada caja sólo la abren sus cajeros. Así nadie abre por error la caja que usa otra persona. Lo rige el
parámetro **`Caja.SoloCajerosAsignados`** (`RCD`), que **viene encendido**. Se cambia en **Recaudo → Configuración → Parámetros**.

| Dónde | Quién la abre |
|---|---|
| **Recaudo** | Sólo sus cajeros vigentes. Se asignan en **Recaudo → Configuración → Cajas y cajeros → «Cajeros»**. Así funcionaba ya desde la feature 015. |
| **Punto de venta** | Sus cajeros vigentes. Se asignan en **Ventas → Puntos de venta → «Cajas» → «Cajeros»**. Una caja **sin** cajeros la abre cualquiera con acceso al punto, para que nada se detenga mientras se configura. |
| **Caja única** | La caja del punto de venta unida a una caja de Recaudo también la abren los cajeros de esa caja de Recaudo. Basta con asignarlos en Recaudo; el diálogo del punto de venta los muestra de sólo lectura. |

- En «Mi caja», las cajas de otros cajeros se ven pero **no se pueden elegir**: dicen de quién son, por ejemplo «(de Leidy Agudelo)». Las propias van
  primero.
- Si alguien intenta abrir una caja que no es suya, el servidor responde `Inventory.CashSession.CashierNotAssigned` en el punto de venta y
  `Receipts.Session.NotCashierOfBox` en Recaudo. El mensaje dice quiénes la abren.
- Asignar a un cajero rige desde hoy. «Retirar» cierra su vigencia ayer, y nada se borra.
- Con el parámetro apagado no se mira la asignación al abrir: en Recaudo abre quien tenga la caja en su alcance, y en el punto de venta, cualquiera
  del punto.
- La lista de cada caja del punto de venta (`INV_CashRegisterCashiers`) sale de
  `GET/POST /api/inventory/points-of-sale/{id}/cash-registers/{registerId}/cashiers` y de `POST …/cashiers/{userId}/retire`. Consultarla pide
  `Inventory.PointsOfSale.View`, y cambiarla, `Inventory.PointsOfSale.Manage`. Quién abre lo decide un solo sitio, `CajerosDeLaCaja`. La tabla
  llegó con la migración aditiva `CajerosDeLaCajaDelPuntoDeVenta`.

## Ver el detalle en una ventana

Desde el 2026-11-25 (pedido del dueño), el detalle se abre en una **ventana** con su resumen. Antes aparecía al final de la página o sólo se podía
descargar. Los faltantes salen en rojo, los sobrantes en ámbar, y cada medio que difiere va en su propia fila con el motivo. La ventana se cierra con
**Esc** o con «Cerrar».

- **Cierre del día del punto de venta** (`/pos/cierre-del-dia` → «Ver», y al cerrar el día): la ventana tiene estas partes.
  - El resumen: punto, fecha, versión, estado con el motivo de la reapertura, y quién cerró y cuándo.
  - Las cifras: sesiones, esperado, contado y diferencia.
  - El detalle por medio de pago, y el de tarjetas por adquirente y datáfono, que avisa si no se registró el lote.
  - **Sesiones y diferencias.** Cada sesión con su caja, cajero, horario, base, esperado, contado, diferencia y quién arqueó. Debajo de cada sesión
    van los medios que difieren, con su tratamiento (sobrante, a cargo del cajero o al gasto) y el motivo que escribió el cajero. Así se ve a quién
    corresponde cada descuadre sin abrir sesión por sesión.
  - La sesión unida a Recaudo (caja única) dice «se arquea en Recaudo».
  - Desde la ventana se imprime (la hoja también lleva las diferencias por sesión) y se exporta a PDF o Excel.
  - Los datos salen de `GET /api/inventory/day-closes/{id}`, cuyas `sessions` traen `openingBase`, `expected`, `counted`, `difference`,
    `countedByName`, `linkedToCollection` y `differences`.
- **Cajas del día de Recaudo** (`/recaudo/cajas` → «Ver»): la ventana tiene estas partes.
  - El resumen: punto, caja, cajero, día, estado, horario y base.
  - Las cifras del último arqueo y lo que falta por aprobar.
  - Lo esperado por medio: base, recibos, anulados, entradas, salidas y esperado. Con arqueo ciego no se muestra hasta contar.
  - Cada arqueo (cierre, sorpresivo o cierre de la caja olvidada) con sus medios, diferencias, tratamiento, motivo y si espera aprobación.
  - El botón «Informe (PDF)» de la caja cerrada se pasó a la ventana.
- **Cierre del día de Recaudo** (`/recaudo/cierre-del-dia`): al cerrar el día, el resultado (código de verificación, cifras y detalle por medio) se
  abre en la ventana, con el informe del cierre.

## El arqueo en dos pasos

`/recaudo/sesiones/{id}/cierre` y `/pos/sesiones/{id}/cierre`:

1. **Cuente.** Un renglón por medio de pago con un solo valor. El efectivo se cuenta con un valor o billete por billete, según
   `Caja.FormaDeConteoDelEfectivo`. Al lado de cada medio se ven lo esperado y la diferencia mientras se cuenta. Desde el 2026-12-03 (pedido del
   dueño), los medios que se cuentan con un total (tarjetas, transferencias, cheques) **vienen llenos con lo esperado**: el cajero cambia sólo lo
   que no cuadre. El efectivo, lo que se cuenta por lote o pago a pago (arqueo estricto) y lo que se cuenta a ciegas empiezan en cero
   (`MedioAContar.ContadoInicial`).
2. **Revise y cierre.** Un resumen por medio. Se pide el motivo donde hace falta, y cada pantalla agrega lo suyo: en Comercial, el retiro de cierre;
   en Recaudo, el testigo y el acta.

En Recaudo la misma pantalla sirve para el arqueo sorpresivo (`?modo=sorpresivo`) y para cerrar la caja olvidada de otro (`?modo=olvidada`).

## A dónde lleva el cajero su efectivo (2026-12-01)

Cada oficina lo dice en **Recaudo → Configuración → Bóvedas** (una por oficina):

| Modo | El cajero, en «Movimiento de efectivo» de Mi caja |
|---|---|
| **Caja principal** | «Entregar a la caja principal»: el sistema toma la sesión que la caja principal tenga abierta ese día. La bóveda queda como **caja fuerte** de la oficina. |
| **Bóveda propia** | «Llevar a la bóveda» y «Sacar de la bóveda». |

En los dos modos la caja fuerte o bóveda guarda el efectivo y su saldo se ve como referencia en el mismo diálogo y en la pantalla Bóveda;
desde ella salen las remesas al banco. Dos parámetros de Recaudo, con vigencia:

- `Caja.QuienUsaLaBoveda` — con caja principal, si llevan y sacan de la caja fuerte todas las cajas (`TodasLasCajas`, el defecto) o sólo la
  principal (`SoloCajaPrincipal`). Con bóveda propia la usan todas.
- `Caja.BovedaConCustodio` — `No` por defecto. Con `Sí`, quien lleva o saca efectivo es custodio vigente o nombra al custodio que lo recibe
  o lo entrega (Bóvedas → Custodios). Con el arqueo estricto rige la doble custodia de siempre.

**Quien recibe confirma** (`Caja.EntregaConConfirmacion`, `Sí` por defecto). La entrega a la caja principal o a otra caja sale de inmediato
de lo esperado de quien entrega, pero entra a la caja que recibe sólo cuando su cajero la cuenta. En Mi caja le aparece «… le entregó X:
Recibir»; el conteo viene lleno con lo entregado y se corrige lo que se cuente distinto.

- **Si cuenta distinto**, escribe el motivo, y la diferencia vuelve al arqueo de quien entregó: si no tiene ese dinero, es su faltante, con su
  tratamiento de siempre.
- **Devolverla.** Quien recibe puede «Devolver sin recibir», y quien entregó puede «Retirar la entrega» mientras nadie la haya recibido. En
  los dos casos vuelve entera a quien la entregó.
- **El cierre.** Ninguna de las dos cajas cierra con entregas por recibir.
- **Contabilidad.** Sólo la recepción contabiliza (Caja ← Caja, por lo recibido).

**Entregar sin tope** (`Caja.MovimientoSinTopeDeEfectivo`, `No` por defecto; 2026-12-04). De fábrica, la entrega a otra caja y lo que se lleva
a la caja fuerte no pasan del efectivo esperado de la caja de Recaudo («La caja sólo tiene X en efectivo esperado»). Con la caja única, el
efectivo de las ventas del punto de venta está en el cajón pero entra a Recaudo sólo al arquear, así que no se podía entregar durante el día.
Con `Sí` se registra el valor que digita el cajero: la caja puede quedar en negativo durante el día y el arqueo del cierre, que suma lo del
punto de venta, muestra la diferencia si la hay. Los egresos siguen sin pasar del efectivo esperado.
- **Con `No`**, el traslado entra de una vez a la otra caja, como antes.

«Pasar a otra caja» sigue, sólo entre cajas de la **misma oficina y el mismo día**. Sin bóveda configurada, el diálogo dice qué falta y
dónde configurarlo (antes respondía «La bóveda de la oficina no existe»).

En el arqueo, en Recaudo y en el punto de venta, aparecen dos cuadros informativos que no entran al cuadre: **Movimientos de efectivo** (lo
entregado a la caja principal o a otra caja, lo recibido, lo llevado a la caja fuerte o sacado de ella; lo esperado ya los cuenta) y
**Ventas a crédito (no se cuentan)**, por medio: lo vendido a crédito no entra a la caja, queda por cobrar en Cartera.

**Las cajas del punto de venta que no están en la caja única** entregan a la caja principal con `Caja.PuntoDeVentaEntregaALaCajaPrincipal`
(`No` de fábrica; rige desde el día en que su vigencia queda en `Sí`). El cajero del punto de venta cierra como siempre, con «Entregar a la
caja principal» (o «Llevar a la caja fuerte»), y el retiro le aparece a la caja principal en Mi caja como «La caja del punto de venta … retiró X:
Recibir».

- La cajera principal lo cuenta y lo confirma, y entra a su caja por lo contado. Lo que no reciba un día le sigue apareciendo al siguiente.
- La contabilidad lleva lo retirado del puente del punto de venta a la caja.
- Si cuenta menos, la diferencia va a la cuenta por cobrar del cajero del punto de venta (con `Caja.FaltanteDelArqueoSencillo = Cajero`) o
  al gasto. Si cuenta más, va a sobrantes.
- No se devuelve, porque la sesión del punto de venta ya cerró. Quien retiró no lo confirma.
- **Desde el 2026-12-03**, la caja principal **no cierra** mientras tenga retiros del punto de venta por recibir (el mensaje dice cuántos y por
  cuánto). Si el cajero eligió «Llevar a la caja fuerte», la cajera principal lo recibe contándolo y en el mismo paso pasa a la caja fuerte, con
  las reglas de siempre de la caja fuerte (quién la usa, el custodio).

## Al cerrar, a dónde va el efectivo (2026-12-03)

Pedido del dueño: el cajero de Recaudo y el del punto de venta eligen, en el arqueo de cierre, a dónde va el efectivo que contaron. Su caja
**cierra de una vez**; no espera a nadie.

| En el arqueo de… | «Al cerrar, el efectivo» |
|---|---|
| Recaudo (Mi caja → Arquear y cerrar) | Queda en la caja · Entregar a la caja principal (sólo si la oficina trabaja con caja principal, está abierta y la atiende otra persona) · Llevar a la caja fuerte o bóveda (si esta caja puede usarla). |
| Punto de venta (Cerrar sesión) | Queda en la caja · Entregar a la caja principal · Llevar a la caja fuerte · Va a consignar. Si la oficina no trabaja con caja principal, las dos primeras van a la caja fuerte, como antes. |

- **Desde el 2026-12-04 viene elegido «Entregar a la caja principal»** (pedido del dueño): en Recaudo cuando esa opción aparece; en el punto de
  venta, siempre. Quien quiera dejarlo en la caja o llevarlo a la caja fuerte lo cambia antes de cerrar.
- **Cuando el cierre se hace al día siguiente (2026-12-17, pedido del dueño).**
  - La caja le entrega a la caja principal de su mismo día, aunque las dos hayan quedado olvidadas. Si esa ya cerró, le entrega a la que la
    principal tenga abierta después.
  - La caja principal ve y recibe los retiros de las cajas del punto de venta de su día, aunque hayan cerrado después, y **no cierra** sin
    recibirlos. Lo de las cajas que abrieron al día siguiente lo recibe en su caja de ese día.
  - Si no hay ninguna caja principal abierta, el arqueo lo avisa antes de cerrar.
- **Sale todo el efectivo contado** (en el punto de venta, con fondo fijo, lo contado menos el fondo).
- **Llevar a la caja fuerte** exige contar el efectivo por billetes y monedas (la caja fuerte lleva su saldo por denominación) y sigue
  `Caja.QuienUsaLaBoveda` y `Caja.BovedaConCustodio`: quien no es custodio elige el custodio que lo recibe.
- **La entrega a la caja principal** queda por recibir en su Mi caja («… cerró su caja y le entregó X: Recibir»). La cajera principal la
  cuenta. Si cuenta distinto escribe el motivo, y como la caja que entregó ya cerró, la diferencia **no vuelve a su arqueo**: va a la cuenta por
  cobrar de quien entregó (`Caja.FaltanteDelArqueoSencillo = Cajero`) o al gasto si contó menos, o a sobrantes si contó más.
- **No se devuelve** la entrega del cierre, y la caja principal **no cierra** mientras la tenga por recibir. Si la caja principal quedó
  olvidada, todavía puede recibirla.
- **El cierre del día** no la cuenta dos veces: lo entregado al cerrar se descuenta de lo esperado y lo contado de la caja que lo entregó y
  queda en la caja principal, que lo contó.
- En los movimientos de efectivo de la caja se ve como «Entregado al cerrar a …» o «Llevado a la caja fuerte al cerrar».

### Panel «Puntos de venta abiertos»

En **Mi caja de la caja principal** (sólo ella) aparece, debajo de la caja, cada caja del punto de venta abierta en la oficina: quién la
atiende, desde qué hora, cuántas ventas y por cuánto, lo vendido por medio (también tarjetas y transferencias, que **sólo se ven**: no se
reciben), el efectivo que debería haber en esa caja, lo que ya retiró y lo que falta por recibir en la principal. Se actualiza solo cada
minuto (sin mantener viva la sesión) y con «Actualizar». Es informativo: el efectivo llega a la principal sólo cuando el punto de venta lo
retira o cierra, y se recibe contándolo. Ruta: `GET /api/receipts/sessions/{id}/points-of-sale`.

## Consignar al banco desde la caja (2026-12-04)

Pedido del dueño: la caja principal hace retiros parciales o totales de su efectivo para consignarlo en el banco, sin llevarlo antes a la caja
fuerte, y lo consignado se ve en su cierre.

- **Se enciende** con `Caja.ConsignacionDesdeLaCaja` (Recaudo → Configuración → Parámetros):
  - `No` es el defecto;
  - `SoloCajaPrincipal` deja consignar sólo a la caja principal de la oficina, la que hace de bóveda en Configuración → Bóvedas;
  - `TodasLasCajas` deja consignar a cualquier caja.
- **Quién.** El cajero de la sesión, con los permisos de registrar egresos (`Receipts.Disbursements.Register`) y de remesar
  (`Receipts.Vault.Remit`).
- **Dónde.** Recaudo → Egresos de caja → «Consignación al banco». Se registra así:
  1. Elegir la cuenta propia de recaudo de la oficina.
  2. Escribir el valor. «Todo el efectivo» propone lo que espera la caja.
  3. Indicar quién lleva el dinero. Por defecto es la persona del cajero.
  4. Opcionales: el sello de la bolsa, el soporte y una observación.
  5. Pulsar «Consignar». Al terminar se descarga el documento del egreso.
- **Qué hace**, todo en una transacción:
  - Sale del efectivo esperado de la caja. No pasa de lo esperado salvo con `Caja.MovimientoSinTopeDeEfectivo`.
  - Con `Caja.PuntoDeVentaEnRecaudo` en «Concentrar», antes pasa a la sesión el efectivo de la caja del punto de venta unida, igual que al entregar
    a la caja principal o llevar a la caja fuerte. Por eso «Todo el efectivo» y el tope ya lo cuentan.
  - Deja la **remesa en tránsito** en Tesorería, con el egreso como origen.
  - Contabiliza el efectivo en tránsito de la oficina contra Caja. Es el comprobante del egreso (tipo `EG`), sin tercero y con la remesa de cruce.
  - No causa GMF y no cuenta para el tope diario de egresos de la caja: lo consignado no agota lo que la caja puede entregar en egresos ese día.
  - Con cierre ciego para el efectivo (`Caja.CierreCiego`), el cajero no ve el efectivo esperado ni el botón «Todo el efectivo», y si pide más de lo
    que hay el rechazo no dice cuánto queda.
- **En el cierre.** En Mi caja y en el arqueo aparece como «Consignado al banco (cuenta …, remesa …)». En el informe «Movimiento de caja» va como
  «Consignación al banco».
- **En Tesorería.** La remesa se confirma igual que la de la bóveda, en Tesorería → Remesas, contra el extracto o con la constancia del banco.
  Mientras no se confirme, el dinero queda en la cuenta de efectivo en tránsito con el número de la remesa. A los `Remesas.DiasParaConfirmar` días
  sin confirmar, el sistema avisa.
- **Confirmar en el acto con la constancia** (`Caja.ConsignacionConfirmaConConstancia`, apagado de fábrica, 2026-12-05). Sirve cuando el cajero ya
  trae el comprobante del banco:
  - adjunta la constancia como soporte y marca «Ya está consignado»;
  - la remesa queda confirmada en la misma operación, y los dos asientos (`EfectivoEnTransito` ← `Caja` y `Banco` ← `EfectivoEnTransito`) salen
    juntos, así que el neto queda en el banco;
  - la remesa guarda la constancia y queda a nombre del cajero que la confirmó.

  Sin la casilla, o sin constancia, sigue en tránsito como siempre. Si falta la regla contable de la remesa confirmada, no se graba nada.
- **Anular.** Se hace desde Egresos de caja y sólo si se cumplen tres condiciones:
  - la sesión que la registró sigue abierta;
  - la remesa sigue en tránsito;
  - lo aprueba otra persona, como cualquier egreso.

  El efectivo vuelve a la caja y Tesorería anula la remesa. Ya confirmada (por Tesorería o con la constancia), no se anula: el efectivo está en el
  banco.
- **Matriz contable.** La regla del rol «Efectivo en tránsito» tiene que servir también para el hecho «Egreso de caja». Si falta, la validación
  previa lo avisa antes de consignar.
- **Rutas.**
  - `GET /api/receipts/cash-disbursements/bank-deposits/options?session=` trae las cuentas, el efectivo y la persona del cajero.
  - `POST /api/receipts/cash-disbursements/bank-deposits` registra la consignación y lleva `Idempotency-Key`.

## El parámetro `Caja.ArqueoEstricto`

Es un parámetro de `RCD` que leen las dos cajas; se cambia en **Recaudo → Configuración → Parámetros** (desde el 2026-11-25). **De fábrica
viene apagado**, y entonces el arqueo es sencillo:

- La base es lo que el cajero cuenta al abrir, con un valor o billete por billete (la suma de los billetes). En el punto de venta con
  `Caja.BaseModo = FondoFijo`, hasta el 2026-11-25 la sesión heredaba en silencio la base de la sesión anterior de la caja: se abría con 30.000
  y el arqueo esperaba 100.000. Con el estricto encendido se sigue heredando el fondo de la caja (sin contar las sesiones de la caja única, que
  abren en cero) y lo digitado distinto sólo se avisa.
- No hay arqueo ciego, aunque `Caja.ArqueoCiego` esté encendido, salvo lo que diga `Caja.CierreCiego` (ver abajo).
- El motivo se pide sólo si la diferencia pasa la tolerancia del medio.
- La diferencia queda resuelta al cerrar, sin que otra persona la apruebe. El faltante va **al gasto**, salvo que `Caja.FaltanteDelArqueoSencillo`
  diga «Cajero» (ver abajo). En Recaudo, la línea queda aprobada por quien cerró con el motivo «arqueo sencillo».
- Tarjetas y transferencias se cuentan con un total, sin lote de datáfono ni cotejo pago por pago.
- La caja olvidada la cierra su cajero, o un supervisor sin testigo.
- El movimiento con la bóveda no pide segundo custodio ni sello. El acta del sorpresivo y los soportes del ajuste y de la reclasificación son
  opcionales; cuando se suben, se suben como archivo (tipo `ReceiptsCashSupport`, dueño: la sesión).

**Encendido**, todo funciona como antes del 2026-11-24, con sus parámetros: `Caja.ArqueoCiego`, `Caja.DobleCustodia`, `Caja.TratamientoFaltante`,
`Caja.CajeroCierraSuSesionOlvidada` y `Caja.CajeroApruebaSuDiferencia`.

El parámetro **no se sella al abrir**: se lee al momento de cada operación, así que cambiarlo rige también para las cajas que ya están abiertas.

### Cierre ciego con el arqueo sencillo (2026-12-02)

Pedido del dueño para COOFLOPAL: que el cajero cuente sin ver lo que el sistema espera, sin traer los demás controles del arqueo estricto (testigo,
segundo custodio, fondo fijo, aprobación de la diferencia).

**`Caja.CierreCiego`** (`RCD`, lo leen las dos cajas al operar) tiene tres valores desde el 2026-12-03. Hasta ese día era sí/no y ocultaba todos los
medios, pero el dueño lo hizo apagar el mismo día: contar a ciegas tarjetas y transferencias era demorado para los cajeros.

| Valor | Qué ve el cajero antes de registrar el conteo |
|---|---|
| **`No`** (de fábrica) | Lo esperado de todos los medios. |
| **`SoloEfectivo`** | Lo esperado de tarjetas, transferencias y demás medios, que además vienen llenos con él. El efectivo se cuenta sin verlo, y el total no se muestra, porque dejaría deducir el efectivo. |
| **`TodosLosMedios`** | Nada: ni lo esperado por medio ni el total. |

- Al registrar el conteo ve lo esperado y la diferencia de todos los medios, y el conteo queda marcado como ciego.
- «Mi caja» muestra lo esperado de los medios que no se ocultan y dice que el efectivo se ve después de contar. En el punto de venta, «Vendido» muestra
  sólo cuántas ventas hubo, sin el valor.
- Lo demás del arqueo sencillo sigue igual: si la diferencia pasa la tolerancia del medio y no escribió el motivo, el sistema lo pide antes de cerrar;
  el faltante va según `Caja.FaltanteDelArqueoSencillo` y nadie más aprueba.
- En el punto de venta, quien tiene `Inventory.CashSessions.ViewAll` (el supervisor) sigue viendo lo esperado de las cajas ajenas; la suya es ciega
  aunque tenga ese permiso (también con el arqueo ciego del estricto), porque en COOFLOPAL los cajeros son administradores.
- Con `Caja.ArqueoEstricto` encendido no cuenta: manda `Caja.ArqueoCiego`, sellado en la sesión al abrir, que oculta todos los medios.
- Se lee al momento de cada operación, como `Caja.ArqueoEstricto`: cambiarlo rige también para las cajas que ya están abiertas.
- Lo decide un solo sitio, `CierreCiego.AlcanceAsync` y `CierreCiego.Oculta` (`Receipts/Common/PoliticaDeArqueo.cs`), que usan Recaudo
  (`SessionExpectedDto.CashHidden`), la caja única y el punto de venta (las líneas de efectivo sin cifras).
- Un valor guardado que no es de los tres (el `true` del 2026-12-02) se lee como `No`.

### Faltante y sobrante a cargo del cajero (2026-11-28)

Pedido del dueño para COOFLOPAL: con el arqueo sencillo, el faltante como cuenta por cobrar al cajero y el sobrante como cuenta por pagar al cajero.

- **`Caja.FaltanteDelArqueoSencillo`** (`RCD`, lo leen las dos cajas al arquear): «Gasto» (de fábrica, como hasta ese día) o «Cajero». Con «Cajero»
  el faltante va al rol «Cuenta por cobrar al cajero» en Recaudo (y queda en Faltantes por cobrar) y al rol «Faltante» en el punto de venta, con el
  cajero como tercero. Un cajero sin persona vinculada sigue al gasto.
- **El sobrante lleva siempre al cajero como tercero**, en el arqueo, en el ajuste de sesión que sube lo contado y cuando el sobrante pasa a ingreso.
  Si es una cuenta por pagar al cajero o un ingreso lo decide la matriz: rol «Sobrantes de caja» en Recaudo, «Sobrante» en el punto de venta.
- La cuenta de cada rol debe estar habilitada para el módulo (Recaudo, Inventario) y, si es por cajero, exigir tercero.
La pantalla lo pregunta en `GET /api/receipts/sessions/count-policy`.

Lo vigilan `ArqueoSencilloTests` (Recaudo) y las pruebas del arqueo sencillo en `CashCommandsTests` (punto de venta). Las e2e de la caja de Recaudo
encienden el estricto en su cooperativa.

## Lo que cambió el 2026-11-26 (revisión de cajas y cierres)

Pedido del dueño: «en Mi caja no me cuenta las ventas que hice por factura de venta, sólo las del POS».

- **Lo vendido cuenta la factura de venta.** La factura que se hace en Ventas y se cobra con un medio que se arquea queda en la caja por su
  pago, no por el documento. «Vendido» (Mi caja, Cajas del día, el arqueo y el detalle de la sesión) y la lista de documentos de la sesión ya
  la cuentan, con la misma regla del informe «Ventas por sesión». La cifra es **neta de notas crédito**, y lo vendido a crédito va aparte en la
  misma línea: «3 venta(s) por 250.000 (a crédito 80.000)».
- **No se cierra con una factura pendiente.** Una factura en borrador o esperando aprobación con un pago en la caja impide cerrarla, como la
  venta suspendida del POS. Antes la caja cerraba con ese dinero como sobrante y confirmar la factura después fallaba.
- **La caja de un día anterior ya no vende.** Como la «olvidada» de Recaudo, la caja del punto de venta abierta desde otro día no abre
  ventas, no retoma, no cobra y la factura no la toma: se cierra en Mi caja y se abre la de hoy. Descartar ventas y cerrar sí se puede.
- **La base contada vale también en Recaudo.** Con el arqueo sencillo, la caja de fondo fijo de Recaudo abre con la base que cuenta el cajero,
  como el punto de venta; con el estricto sigue exigiendo el fondo.
- **Un solo parámetro para las dos cajas.** `Caja.UnaSesionPorCajero` y `Caja.TratamientoFaltante` son los de Recaudo (`RCD`) y los lee
  también el punto de venta, como `Caja.ArqueoEstricto` y `Caja.SoloCajerosAsignados`. Los de Inventario se retiraron. El faltante va al gasto
  por defecto y, con el arqueo sencillo, según `Caja.FaltanteDelArqueoSencillo` (desde el 2026-11-28).
- **El cierre del día del punto de venta** no se hace con diferencias de arqueo esperando aprobación (`Inventory.DayClose.DifferencesPending`).
- **El cierre del día de Recaudo** cuenta los recibos vigentes y, aparte, los anulados (antes las anulaciones salían siempre en cero).

## Movimientos de efectivo impresos y en los cierres (2026-12-03)

Pedido del dueño al probar la entrega de una caja auxiliar a la caja principal en Recaudo.

- **Cada movimiento se imprime.** Al registrar un «Movimiento de efectivo» (entregar a la caja principal o a otra caja, llevar a la caja fuerte o
  sacar de ella) y al recibir o devolver una entrega, sale el comprobante: de qué caja salió y a dónde fue, el valor, el motivo, el estado de la
  entrega, los billetes si se contaron y las firmas de quien entrega y quien recibe. En Mi caja, «Movimientos de efectivo de esta caja» lista
  los del día con «Imprimir» para reimprimirlos (`GET /api/receipts/sessions/{id}/cash-moves/{moveId}/document`).
- **La entrega a otra caja admite un solo valor.** La entrega y su recepción se cuentan como diga `Caja.FormaDeConteoDelEfectivo`, igual que la
  apertura y el arqueo. Con «a elegir», el cajero escoge entre un solo valor y billete por billete, y con «denominaciones» sólo por billetes. La
  recepción viene llena con lo entregado. Lo que entra o sale de la caja fuerte se sigue contando por billetes, porque la caja fuerte lleva su
  saldo por denominación.
- **Los cierres los muestran, informativos.** El cierre de la sesión lleva debajo del arqueo los movimientos de efectivo de la caja, con la otra
  caja y el neto. El cierre del día del punto los lleva como anexo, caja por caja. Lo esperado ya los cuenta: la tabla sólo explica de dónde
  salió y a dónde fue el efectivo.

## El movimiento de efectivo del punto de venta, igual al de Recaudo (2026-12-07)

Pedido del dueño: «que sea sencillo y seguro como se hace en Recaudo». En una prueba, un cajero del punto de venta eligió «Traslado a otra
caja», y el efectivo pasó a otra caja del punto sin que nadie lo contara.

- **La misma ventana.** El punto de venta → Mi caja tiene el botón «Movimiento de efectivo», con la misma ventana que Recaudo → Mi caja
  (`VentanaDeMovimientoDeEfectivo`). Pide el movimiento, el motivo y el conteo, y el conteo sigue a `Caja.FormaDeConteoDelEfectivo`.
  - Sólo se mueve efectivo: la ventana no pide el medio ni el destino.
  - Se registra en un solo paso (`POST /api/inventory/cash-movements/register`). Si no se puede registrar, no queda ningún borrador que
    impida el cierre.
  - El comprobante se imprime en el acto.
- **Las opciones salen de la oficina** (`GET /api/inventory/cash-sessions/{id}/cash-destinations`):
  - **Si el punto le entrega a la caja principal** (`Caja.PuntoDeVentaEntregaALaCajaPrincipal` o `Caja.PuntoDeVentaEnRecaudo` en
    «Concentrar», con caja principal en la oficina), sólo hay dos opciones:
    - «Entregar a la caja principal»;
    - «Llevar a la caja fuerte», que se cuenta billete por billete. La caja principal lo recibe contándolo y lo pasa a la caja fuerte.

    En los dos casos la caja principal recibe el efectivo con los billetes que contó el cajero. Si cuenta distinto, la diferencia es del
    cajero que entregó.
  - **Si no**, las opciones son «Llevar a la caja fuerte», «Sacar de la caja fuerte (base)», «Pasar a otra caja» y «Retiro para consignar».
    «Pasar a otra caja» sólo aparece si hay otras cajas abiertas del mismo punto.
  - **Si la caja está unida a Recaudo y concentra**, la ventana avisa que el efectivo se mueve desde Recaudo → Mi caja.
- **El servidor lo exige**, también a quien llame la API directo (`ReglasDeMovimientoDeCaja.DeLaPantallaAsync`):
  - los retiros y la base sólo con el medio efectivo;
  - con entrega a la caja principal, ni otra caja, ni consignar, ni sacar base: responde `Inventory.CashMovement.GoesToMainCashBox`;
  - la marca de caja fuerte (`INV_CashMovementDetails.ToVault`, migración aditiva `MovimientoDelPuntoDeVentaALaBoveda`) sólo en el retiro a
    la caja fuerte y contado por billetes.

  Lo que arma el sistema (la base del día al abrir, los traspasos de la caja única) no pasa por estas reglas.
- **Movimientos de caja** (`/pos/movimientos-de-caja`) sigue para consultar, reimprimir y reclasificar un medio. La columna Destino dice si
  la caja principal ya recibió la entrega (cuánto contó, quién y cuándo) o si sigue por recibir.

## El ajuste y la reclasificación con aprobación de otra persona (2026-12-04)

El ajuste de una caja cerrada («Cajas del día» → Ajuste) y la reclasificación de un medio («Mi caja») piden que otra persona apruebe en el
mismo equipo, con su correo y su llave o su código. El recuadro de la aprobación sale **dentro de la ventana** del ajuste o de la
reclasificación; aprobada, la operación se registra sola.

Hasta el 2026-12-04 esto no funcionaba en ninguna de las operaciones de caja que piden aprobación presente:
- **las afectadas**: ajuste, reclasificación, recibo con fecha valor anterior, egresos y su anulación, clasificar un abono del extracto y llevar
  una partida a ingreso;
- **el síntoma**: la ventana se quedaba pensando y a los 30 s respondía un error sin guardar nada;
- **la causa**: la solicitud de aprobación se bloqueaba contra la misma operación que la pedía;
- **además**, en el ajuste y la reclasificación el recuadro quedaba detrás de la ventana.

## Corregir el cuadre de una caja cerrada (2026-12-04)

Mientras el día del punto sigue abierto, el cuadre de una caja de Recaudo cerrada se corrige de una de tres formas. El parámetro
`Caja.CorreccionDelCuadre` (Recaudo → Configuración → Parámetros) dice cuáles se usan:

| Valor | Qué permite |
|---|---|
| `SoloSupervisor` (de fábrica) | Sólo el ajuste del supervisor en «Cajas del día», con la aprobación de otra persona presente. Como hasta ese día. |
| `ElCajeroCorrige` | Además, el cajero corrige su propio arqueo. |
| `ReaperturaConAprobacion` | Además, el cajero pide reabrir su caja y otra persona lo aprueba. |
| `Ambas` | Las dos. |

El ajuste del supervisor sigue disponible con cualquier valor.

**El cajero corrige su arqueo.** En «Mi caja», el panel «Mis cajas cerradas de hoy» muestra «Corregir mi arqueo». Abre el mismo arqueo de
cierre lleno con lo que contó. El cajero vuelve a contar, escribe por qué corrige y confirma; nadie más aprueba.
- El arqueo anterior queda **reemplazado**: se sigue viendo en «Cajas del día», marcado «ya no rige».
- Al faltante o sobrante del arqueo anterior lo reemplaza el que resulte ahora.
- En la contabilidad entra **sólo la diferencia** entre los dos arqueos, en un ajuste de la sesión.
- Si el efectivo del cierre estaba por recibir en la caja principal, esa entrega vuelve a la caja y sale otra con lo que contó ahora.
- Corregir con lo mismo que ya contó no procede.

**El cajero pide reabrir su caja.** Sirve cuando falta registrar algo, por ejemplo un recibo cobrado en efectivo. En el mismo panel, «Pedir
reabrir» con un motivo.
- **Quién decide.** La solicitud le llega al cajero de la caja principal abierta de la oficina, en su «Mi caja». Si la caja principal no está
  abierta, la decide un supervisor en «Cajas del día». Quien pidió no la decide.
- **Si se aprueba**, la caja vuelve a quedar abierta:
  - su arqueo de cierre se anula, con su reverso en la contabilidad;
  - la entrega del cierre que no se había recibido vuelve a la caja;
  - el cajero registra lo que faltó y la cierra otra vez.
- **Si se rechaza**, la caja sigue cerrada y el cajero ve el motivo.
- Mientras la solicitud está pendiente, el cajero puede retirarla y **el día del punto no cierra**.

**Cuándo no se puede** (el panel dice por qué; queda el ajuste del supervisor):
- el día del punto ya cerró;
- la caja principal ya recibió el efectivo del cierre, o el efectivo se llevó a la caja fuerte;
- un supervisor ya ajustó la caja, o el faltante o el sobrante ya se movió (abono, cobro, ingreso);
- quien contó no es el cajero de la caja;
- para reabrir: la caja o el cajero tienen otra sesión abierta.

**Alcance.** Esto es para las cajas de Recaudo. Las cajas del punto de venta que no están unidas a una de Recaudo se corrigen como siempre. Con
la caja única, reabrir la caja de Recaudo no reabre la del punto de venta: lo que entró del punto de venta se conserva y lo que faltó se
registra en Recaudo.

## El punto de venta dentro de Recaudo (2026-12-04)

Dos parámetros de Recaudo (Recaudo → Configuración → Parámetros) acercan las cajas del punto de venta a Recaudo. De fábrica los dos están
apagados y todo sigue como antes.

| Parámetro | Valores | Qué hace |
|---|---|---|
| `Caja.PuntoDeVentaEnRecaudo` | `No` (de fábrica), `Ver`, `Concentrar` | Si Recaudo ve las cajas del punto de venta y si recibe todo su efectivo. |
| `Caja.CierreDelDiaUnico` | `No` (de fábrica), `Sí` | Un solo cierre del día por oficina, desde Recaudo. |

**Requisitos.** `Concentrar` exige una oficina con caja principal: su bóveda en modo «Caja principal», activa y con la caja elegida (Recaudo →
Configuración → Bóvedas). `Caja.CierreDelDiaUnico` en `Sí` exige el punto de venta en `Concentrar` desde la misma fecha. Si falta algo, la pantalla
de parámetros dice qué. En una oficina sin caja principal, el punto de venta sigue como siempre aunque el parámetro diga `Concentrar`.

### `Ver`: las cajas del punto de venta en «Cajas del día»

«Cajas del día» de Recaudo muestra, sólo para consultar:
- en cada caja de Recaudo, su efectivo; con la caja única, también el de la caja del punto de venta que va con ella, y el total de las dos;
- las cajas sueltas del punto de venta (las que no van en la caja única) de las oficinas que la persona ve, con su estado, lo vendido y su efectivo.

Con el cierre ciego, el cajero no ve la cifra de su propia caja abierta; las de los demás sí. Un cajero que sólo tiene su caja no ve las del
punto de venta.

### `Concentrar`: todo el efectivo del punto de venta llega a la caja principal

Además de lo de `Ver`:
- **La caja suelta del punto de venta** sólo cierra entregando el efectivo a la caja principal o llevándolo a la caja fuerte; quedarse con él
  ya no se ofrece. El fondo fijo se queda en la caja. La caja principal lo recibe contándolo, como con `Caja.PuntoDeVentaEntregaALaCajaPrincipal`.
- **La caja principal cierra de última**: no cierra mientras quede abierta una caja suelta del punto de venta de su oficina, y dice cuáles.
- **En la caja única**, cuando el cajero entrega a la caja principal o lleva a la caja fuerte desde Recaudo, todo el efectivo de la caja del
  punto de venta pasa antes a su sesión de Recaudo (el «traspaso»). Así lo que puede entregar ya cuenta lo vendido en el punto de venta. Ver
  [caja-unica.md](caja-unica.md#desde-el-2026-12-04). Lo mismo al consignar al banco desde la caja.
  - Antes de traspasar, el sistema comprueba la entrega (o la consignación) con ese efectivo, sin mover nada: si se va a rechazar —no alcanza, falta
    el custodio, la cuenta no sirve—, el efectivo se queda en el punto de venta.
  - Si la entrega falla después del traspaso, el efectivo vuelve a la caja del punto de venta (un ingreso del sistema allá y una salida en Recaudo).
  - La cifra que se muestra antes de consignar es la que se traspasa: lo esperado del medio efectivo principal de la caja del punto de venta.
- **La caja del punto de venta unida** ya no registra retiros ni ingresos de base por su cuenta: su efectivo se mueve desde Recaudo, y su
  «Mi caja» lo dice.

### `Caja.CierreDelDiaUnico`: un solo cierre del día por oficina

En Recaudo → Cierre del día, al elegir el punto aparece la **lista de verificación de la oficina**: cada punto de recaudo con día y cada punto de
venta con cajas, con lo que le falta. Lo que puede faltar:
- una caja abierta (de Recaudo o del punto de venta);
- una diferencia de arqueo por aprobar;
- una solicitud para reabrir una caja sin decidir.

Una entrega del punto de venta que la caja principal todavía no recibió es sólo un **aviso**: no impide cerrar, y la caja principal la recibe en
su próxima sesión.

Con todo listo, el botón «Cerrar el día de la oficina» cierra el día de todos los puntos de recaudo de la oficina y el de sus puntos de venta, sin
remesa (el efectivo ya está en Recaudo). Si falta algo, no cierra nada y dice qué falta. Un punto de recaudo sin cajas ese día también queda
cerrado.

- **En el punto de venta**, «Cierre del día» dice «El día se cierra desde Recaudo» y no deja cerrarlo. Los cierres que hizo Recaudo se ven
  marcados «desde Recaudo».
- **Reabrir** desde Recaudo reabre todo junto: los puntos de recaudo y los puntos de venta. Un cierre que hizo Recaudo no se reabre desde el punto
  de venta.
- Sólo cierra el día de la oficina quien tiene la oficina en su alcance de Recaudo, y nunca un día que no ha llegado.

**Antes de encenderlo en una cooperativa**: probarlo en la copia de pruebas, y apagar `Caja.MovimientoSinTopeDeEfectivo` si estaba encendido para
la caja única (con el traspaso, la entrega ya cuenta lo del punto de venta).

### Por dentro

- Paso 1: `GetCashBoxesOverviewQuery` (`GET /api/receipts/sessions/overview?day=`), que pide al punto de venta `ListPosSessionsForReceiptsQuery`.
- Paso 2: `EntregasDelPuntoDeVenta.SueltasAbiertasAsync` y el error `Inventory.CashSession.ClosingGoesToMainCashBox`.
- Paso 3: `CajaUnica.ConTraspasoAsync` → la comprobación sin escribir (`CheckCashMovementQuery` o `CheckCashBankDepositQuery`, con lo que
  entraría), `SweepLinkedCashSessionCommand` (un retiro del sistema en el punto de venta) y `RegisterPointOfSaleSweepCommand` (la entrada
  `FromPointOfSale` enlazada por el documento, una sola vez), y la salida. Si la salida falla después del traspaso, `CoverLinkedCashSessionCommand`
  devuelve el efectivo. La cifra: `GetLinkedCashToSweepQuery`, con el criterio del traspaso. Las claves de cada paso salen de la de la petición y de
  cuántos traspasos tiene la sesión: repetir tras un fallo vuelve a mover; una petición ya hecha no traspasa. El error
  `Inventory.CashMovement.LinkedSession` impide mover a mano el efectivo de la caja unida.
- Paso 4: `CierreDelDiaDeLaOficina` (`Application/Receipts/Sessions`), coordinador sin transacción propia, con una clave derivada por cada cierre.
  Lista: `GET /api/receipts/collection-points/{id}/days/{date}/office-close`. Del punto de venta: `ListPosDaysForReceiptsQuery` y
  `ExecuteDayCloseCommand`/`ReopenDayCloseCommand` con `DesdeRecaudo`. El cierre del punto de venta guarda
  `INV_DayCloses.ReceiptsDayClosePublicId` (migración aditiva `CierreDelDiaUnico`). Errores `Receipts.Day.OfficeNotReady`,
  `.OfficeOutOfScope`, `.NotYet`, `Inventory.DayClose.ClosesWithReceipts` y `.ReopensWithReceipts`.

## Nota crédito con devolución en efectivo (2026-12-05)

El efectivo que devuelve una nota sale de la caja abierta de **quien hace la nota**, aunque la venta se haya cobrado en otra caja. Si esa caja no
tiene el efectivo (lo esperado confirmado de la sesión), la nota avisa en el borrador y **no confirma** (`Inventory.CreditNote.RefundExceedsCash`,
con lo que falta). Antes de confirmar:

1. el cajero que tiene el dinero (por ejemplo, el que vendió) registra **«Traslado a otra caja»** hacia esta caja en Punto de venta → Movimientos
   de caja, o
2. se registra un **«Ingreso de base»** desde la caja fuerte, o
3. se devuelve por otro medio (transferencia), con el permiso `Inventory.Sales.RefundOtherMeans`.

Sólo aplica al efectivo: la tarjeta se reintegra por el datáfono y el cheque se gira, no sale del cajón. Con el cierre ciego (`Caja.CierreCiego` que oculta el efectivo), el aviso y el rechazo no dicen cuánto tiene la caja ni cuánto falta: así no le revelan al cajero lo que debería contar. La factura no cambia: la nota es
otro documento, y su reintegro queda en negativo en la caja de quien la hizo.

**Caja unida que concentra en Recaudo.** Si la caja del punto de venta está unida a una de Recaudo y la oficina concentra el efectivo
(`Caja.PuntoDeVentaEnRecaudo` = `Concentrar`), su efectivo ya pasó a Recaudo y el borrador cuenta también el de la sesión de Recaudo abierta.
Al confirmar, antes de la nota, el sistema trae de Recaudo lo que falta (**traspaso inverso**): un movimiento de Recaudo «Pasado al punto de
venta (devolución)» —débito a la cuenta puente del punto de venta, crédito a la caja— y un ingreso de base del sistema en la caja del punto de
venta («Efectivo de Recaudo para una devolución (caja única)»), que no se anula a mano. Así la caja del punto de venta nunca queda en negativo, ni
al confirmar ni al cerrar. Si Recaudo tampoco tiene el efectivo, o su sesión no está abierta, no se trae nada y la nota no confirma y lo dice: se
ingresa efectivo a la caja de Recaudo o se devuelve por otro medio. Si la nota no se confirma después de traer el efectivo (por ejemplo, cambió el
total), lo traído vuelve a Recaudo con un traspaso por ese valor (`CajaUnica.ConReintegrosCubiertosAsync`, desde el 2026-12-05).

- **Dos a la vez.** El control se repite al confirmar con la caja bloqueada, así dos notas simultáneas sobre la misma caja no pasan las dos. El
  traspaso inverso revisa Recaudo con su sesión bloqueada y descuenta lo ya traído que todavía no salió de ella: no trae dos veces el mismo
  dinero ni deja Recaudo en negativo.
- **Nota que espera aprobación.** Al aprobarla, el sistema trae antes lo que falte, igual que al confirmar, y si la aprobación no pasa lo traído
  vuelve a Recaudo. Mientras espera, el traspaso a Recaudo deja en la caja del punto de venta el efectivo que esa nota va a devolver, y la cifra
  por traspasar tampoco lo cuenta.
- **Sin acceso a la caja de Recaudo.** Si quien confirma no tiene acceso a la caja de Recaudo de esa oficina, el sistema no puede traer el
  efectivo y la nota lo dice: que la confirme alguien con acceso, o que se devuelva por otro medio.

## Rechazar una entrega del punto de venta que no llegó (2026-12-19)

Con `Caja.PuntoDeVentaEntregaALaCajaPrincipal`, cuando la caja del punto de venta retira o cierra «a la caja principal», la entrega queda por recibir en
la caja principal y la bloquea al cerrar. Si el dinero **nunca le llegó** (el cajero se equivocó de destino, se lo dio a otra persona o lo dejó en su
cajón), la caja principal no tiene que recibir lo que no tiene: con `Caja.RechazoDeEntregasDelPuntoDeVenta` la **rechaza** y dice dónde quedó.

- **Parámetro**: `Caja.RechazoDeEntregasDelPuntoDeVenta` (Recaudo → Configuración → Parámetros), una lista con las salidas que admite la cooperativa.
  **Vacía de fábrica: no se rechaza nada** y todo sigue como antes.
- **Quién**: el cajero de la caja principal, en Mi caja («Rechazar» junto a la entrega), o un supervisor en «Cajas del día» (panel «Entregas del punto de
  venta sin recibir»), aunque la caja principal no esté abierta. Hace falta el permiso `Receipts.Session.RejectPosDelivery`. **Nunca quien entregó**,
  aunque la cooperativa tenga «una persona hace todo».
- **Reglas**: la entrega se rechaza **entera** y **una sola vez**; rechazada, ya no se puede recibir. El motivo es obligatorio (10 caracteres o más). La
  contabilidad va con la fecha del rechazo. Sólo entregas del punto de venta, nunca las de la caja única.

| Lo que pasó | Salida | Qué hace el ERP | Contabilidad |
|---|---|---|---|
| El dinero quedó en el cajón del punto de venta | «Quedó en la caja del cajero» (`VuelveALaCaja`) | Al abrir la **siguiente sesión de esa misma caja** entra como ingreso de base «Entrega rechazada por la caja principal (n.º …)». La pantalla de apertura avisa: cuente la base **sin** ese valor | El espejo exacto del retiro: puente del punto de venta contra la caja |
| El cajero lo llevó a la caja fuerte | «Está en la caja fuerte» (`CajaFuerte`) | Entra a la caja fuerte contado billete por billete. Lo registra un **custodio** de la caja fuerte | Caja fuerte (lo contado) contra el puente (lo retirado); la diferencia al cajero o al gasto, como en `Caja.FaltanteDelArqueoSencillo`, o a sobrantes |
| Nadie tiene el dinero | «A cargo del cajero» (`ACargoDelCajero`) | Queda como **faltante del cajero** del punto de venta, en «Faltantes y sobrantes» | Cuenta por cobrar al cajero (tercero: el cajero) contra el puente |
| El dinero sí llegó | — | Se recibe como siempre («Recibir») | — |
| La caja principal no abrió o ya cerró | Cualquiera | El supervisor la rechaza desde «Cajas del día» | Igual que arriba |

Pendiente: la contadora valida la contrapartida de la salida «caja fuerte»; la autorización de descuento por nómina de un faltante que nace de un rechazo
todavía no se adjunta desde «Faltantes y sobrantes».
