# Recaudo: manual del supervisor de caja (R0 y R1)

> Feature 015, entrega R0. Receta para **el supervisor de caja** (plantilla `recaudo.supervisor`). Contrato:
> [contracts/api.md](../../specs/015-recaudo-tesoreria/contracts/api.md); historias US1, US2, US4 parte R0 y US5 de la
> [spec](../../specs/015-recaudo-tesoreria/spec.md).

El supervisor configura y vigila los puntos de recaudo de su oficina: abre y cierra el día, aprueba diferencias y anulaciones,
custodia la bóveda y resuelve el dinero que los módulos devuelven. Lo que aprueba siempre lo registró **otra** persona (segregación).

## 1. Pantallas y permisos

| Qué | Dónde | Permiso |
|---|---|---|
| Sesiones de las cajas, lo esperado, arqueo sorpresa, sesión olvidada, ajustes | `/recaudo/sesiones` | `Receipts.Session.View` · `.ViewExpected` · `.SurpriseCount` · `.CloseForgotten` · `.Adjust` |
| Aprobar la diferencia de un arqueo (con monto) | `/recaudo/sesiones` | `Receipts.Count.ApproveDifference` |
| Cierre del día del punto | `/recaudo/cierre-del-dia` | `Receipts.Day.Close` |
| Bóveda: abastecer cajas, recibir su efectivo, despachar remesas | `/recaudo/boveda` | `Receipts.Vault.View` · `.Move` · `.Remit` |
| Aprobar anulaciones (con monto) | `/recaudo/anulaciones` | `Receipts.Voiding.Approve` |
| Aplicaciones reversadas por Cartera o Captaciones | `/recaudo/reversos-de-modulos` | `Receipts.Reversals.View` · `.Resolve` |
| Saldos a favor de pagadores | `/recaudo/saldos-a-favor` | `Receipts.CreditBalances.View` · `.Resolve` |
| Informes (cierres, recaudo del día, excepciones) | `/recaudo/informes` | `Receipts.Reports.View` · `.Export` |

Un supervisor necesita `Receipts.Count.ApproveDifference`, `Receipts.Day.Close` y `Receipts.Voiding.Approve` (FR-176) y el segundo
factor inscrito; sin un supervisor así, Recaudo no se activa (`SupervisorWithPermissions`).

## 2. El día del punto

- Cada punto tiene su día. El cierre del día exige todas las sesiones cerradas y deja, medio por medio, lo esperado, lo contado y la
  diferencia (informe `day-close`).
- **Reabrir el día** (2026-11-26): en `/recaudo/cierre-del-dia`, «Reabrir el día» con su motivo (`Receipts.Day.Close`). El cierre no se
  borra ni se modifica: queda la reapertura con motivo, quién y cuándo (`RCD_DayCloseReopenings`), el día vuelve a recibir sesiones si es
  el de hoy, y al cerrarlo de nuevo nace la versión 2 (el informe muestra siempre el cierre vigente). Lo ya contabilizado por el lote del día
  no se toca: los recibos de las sesiones nuevas entran al lote siguiente.
- La hora de corte (`Recaudo.HoraDeCorte`, 18:00 por defecto) cae antes del ciclo diario de Cartera. Tras el corte, la tarea
  `recaudo.lote-del-dia` contabiliza los recibos de caja de las sesiones cerradas en un comprobante `RR` por día y punto; un punto con
  el día abierto no detiene a los demás: sus recibos entran al lote siguiente (alerta `Recaudo.DiaDelPuntoAbierto`).
- Una sesión que quedó abierta la marca la tarea `recaudo.sesiones-olvidadas`; ciérrela con arqueo diferido y un testigo. Quien cierra no puede ser el cajero de la sesión, y el testigo es una tercera persona.
- **Una sola persona en la caja** (2026-11-16): con `Caja.CajeroCierraSuSesionOlvidada` en Sí (Parámetros del sistema, módulo Recaudo; de fábrica No),
  el mismo cajero cierra su sesión olvidada desde el recuadro de su sesión con «Arquear y cerrar», sin supervisor ni testigo. Queda como arqueo
  diferido y atiende la alerta de la sesión olvidada. Con `Caja.CajeroApruebaSuDiferencia` en Sí (de fábrica No), quien contó o cerró aprueba
  con motivo su propia diferencia sobre la tolerancia desde «Diferencias»; necesita el permiso `Receipts.Count.ApproveDifference` y su tope de monto
  sigue rigiendo.

## 3. Diferencias de arqueo

La diferencia la aprueba el supervisor con su motivo y, si pasa del monto de su atribución, quien tenga el monto. El faltante va a
cuenta por cobrar al cajero o a gasto según `Caja.TratamientoFaltante`; el sobrante espera `Caja.Sobrantes.DiasAntesDeIngreso` días
antes de pasar a ingreso (sin valor, no pasa solo; **pendiente de la contadora**, P8).

### Cuadrar la caja de un cajero: el informe «Movimiento de caja» (2026-12-01)

En `/recaudo/informes`, «Movimiento de caja» (`cash-box-movement`), con rango de fechas, punto y caja. Sale una sección por sesión (día, punto y
caja, cajero) con:

1. **Saldo inicial**: la base de apertura, en el efectivo.
2. **Cada comprobante en orden de hora**, con su entrada o salida y el saldo que va quedando:
   - recibos de caja, por medio y con el efectivo neto de las vueltas;
   - la anulación de un recibo, en la sesión del recibo como la cuenta el arqueo;
   - egresos y egresos anulados;
   - provisión y traslado a la bóveda;
   - traslados entre cajas;
   - reclasificación de medio;
   - custodia;
   - lo recibido del punto de venta con la caja única.
3. **El arqueo de cierre** por medio (esperado, contado y diferencia; en rojo si hay diferencia) y el saldo final de la sesión.

El último saldo es el mismo que espera el arqueo: lo calcula con las mismas reglas que `SesionesDeCaja.EsperadoAsync`. Se exporta a Excel y PDF.

**Ventas del punto de venta una por una (2026-12-02)**: la casilla «Ver las ventas del punto de venta una por una» (`posDetail=true`, apagada por
defecto) abre, debajo de «Recibido del punto de venta», cada venta y reintegro de la sesión del punto de venta unida (caja única): hora, documento,
cliente, medio y valor, con su total. Lee la misma regla del esperado del punto (documento confirmado, pago vivo) y deja fuera los medios de crédito.
Son **informativas**: ya están en «Recibido del punto de venta», así que no mueven el saldo ni los totales. Si la sesión del punto aún no se ha
recibido en la caja (sigue abierta), salen al final como «aún no recibidas». Comercial las ofrece por el puerto `IVentasDeLaCajaUnida`.

Las ventas de una caja del punto de venta **sin** caja única no entran aquí. Para ellas están «Ventas por sesión de caja» y «Detalle de ventas por
medio de pago» en Ventas. El saldo de la cuenta contable de caja con su saldo inicial está en el libro auxiliar de Contabilidad.

## 4. Bóveda y remesas

Con `Caja.DobleCustodia` (por defecto sí) cada movimiento de bóveda lleva dos custodios. La remesa al banco se despacha desde
`/recaudo/boveda` con el sello de la bolsa y su acta; Tesorería la confirma contra el extracto (`/tesoreria/remesas`).

## 5. Anulaciones y reversos

- **Anular** un recibo es un documento nuevo, aprobado por otra persona; cada módulo reversa su aplicación y el registro de efectivo
  escribe la fila con signo contrario.
- **Reversos de los módulos**: si Cartera o Captaciones reversan una aplicación, el dinero vuelve a Recaudo y queda en
  `/recaudo/reversos-de-modulos`: aplíquelo a otra obligación o déjelo como saldo a favor del pagador.
- **Saldos a favor**: se aplican en un recibo posterior o se devuelven por **orden de pago** a Tesorería. Si Tesorería no la gira
  (rechazada, anulada o cheque no cobrado), el saldo se reabre solo (hecho `DevolucionNoGirada`). Lo mismo pasa con el dinero retenido
  en custodia por una lista no vinculante: la custodia se reabre.

## 6. Lo que vigila la tarea diaria

`recaudo.antiguedad` alerta: partidas por identificar por escalón de antigüedad, saldos a favor viejos, extractos sin cargar, recibos de
contingencia por digitar, la política contable en «advertir» y, tras la salida en vivo, **el cuadre de apertura provisional** pendiente
(`Recaudo.CuadreProvisionalPendiente`, que escala al vencer su fecha límite).

## 7. Lo que trae R1

- **Aprobaciones nuevas**: el egreso vario y la anulación de un egreso (`Receipts.Disbursements.Approve`, con monto). El retiro de ahorro sobre
  la atribución del cajero lo aprueba quien tiene `Lending.Accounts.Withdraw`, presente.
- **Tope diario de egresos** de cada caja (`DailyCashOutCap`): se sella al abrir la sesión.
- **Recaudo pendiente de aplicar** (`/recaudo/pendiente-de-aplicar`): el día que Cartera o Captaciones se activen, aplique cada valor en su
  crédito o cuenta con la modalidad; la fecha valor es la del recibo.
- **Tablero de caja** (`/recaudo/tablero`): cifras del día sin datos personales —recaudo por canal, Nómina y débito automático de sólo
  lectura, egresos, sesiones abiertas y olvidadas, partidas, saldos a favor, pendientes, consignaciones por verificar, anulaciones por
  aprobar y pagadurías morosas—. El detalle está en los informes: `consolidated-collection`, `voidings-with-reissue`,
  `delinquent-paymasters`, `received-checks`, `cash-transactions` y `pending-application-load`.
- **La tarea diaria** suma dos avisos: la consignación reportada que no aparece en el extracto (`Recaudo.ConsignacionReportadaSinVerificar`) y
  el giro de pagaduría pasado su fecha legal (`Recaudo.GiroDePagaduriaTardio`). Los dos son informativos.

## Anticipos de concepto y recaudo para terceros (2026-11-23)

### Anticipos de concepto (la administración pagada antes de causarse)

Lo que antes iba a la cuenta 272095001 y se cruzaba con un informe se lleva ahora como **anticipo** del asociado en un concepto:

1. **Medio de pago del anticipo.** En Maestros › Medios de pago se crea un medio de la clase **«otro»** y sin arqueo, por ejemplo
   `ANT-ADM` «Anticipo de administración». Se habilita en los puntos de recaudo.
2. **Concepto vario del anticipo.** En Recaudo › Configuración › Conceptos varios se crea un concepto de ingreso, por ejemplo `ANTADM`:
   - el tercero es «quien paga» y no exige factura;
   - se marca **«Anticipo»** y se elige su medio.
3. **Matriz contable.** En Contabilidad › Recaudo › Matriz, la contadora lleva a la cuenta del anticipo (p. ej. 272095001), con tercero:
   - el rol «Concepto vario» con el código del concepto;
   - el rol «Medio por cobrar» con el código del medio.
4. **Saldos del sistema anterior.** Se cargan con la plantilla **«Anticipos de concepto al corte»** (`recaudo.anticipos-al-corte`):
   - columnas: documento, concepto, oficina, fecha, valor y referencia;
   - no generan asiento, porque ya están en la apertura.

**En la caja:**

- **Recibir el anticipo.** El cajero agrega el concepto con el valor y cobra como siempre. Queda un saldo a favor del asociado con
  ese concepto.
- **Verlo.** Al elegir la persona, la caja muestra «Anticipos: Anticipo de administración $… (se cruza con el medio ANT-ADM)».
- **Cruzarlo.** Cuando ya existe el cargo (la administración facturada), el cajero lo agrega y en los medios de pago registra el
  medio del anticipo, con una referencia. No pasa de lo disponible (`Receipts.Advance.Insufficient`). Se baja de lo más antiguo a
  lo más nuevo.

**Cruce automático al facturar el cargo (opcional):**

Para que el anticipo se cruce solo, sin pasar por la caja:

1. **La línea que cubre.** En el concepto del anticipo se escribe la **«Línea de Cartera que cubre»**: el código de la línea con
   que se factura el cargo (la misma que tiene el servicio en Transporte, por ejemplo la de administración del vehículo).
2. **El tipo de documento.** En Recaudo › Configuración › Tipos de documento se crea uno de la clase **«Cruce de anticipo»**. Los
   recibos de cruce llevan su propio consecutivo.

Desde ahí, cada vez que Cartera crea la obligación de un cargo a crédito de esa línea, Recaudo hace solo un recibo «Cruce de anticipo»:

- Paga la **cuota del ciclo** con el medio del anticipo, hasta lo disponible. Si el anticipo no alcanza, abona lo que haya y el
  resto lo paga la persona como siempre.
- Baja el anticipo de lo más antiguo a lo más nuevo, como el cruce en la caja.
- No entra dinero: la contabilidad es la misma del cruce en la caja (el rol del medio va a la cuenta del anticipo).
- Lo firma el proceso, y los mensajes quedan a nombre de **quien facturó**.
- Si llegara dos veces el mismo aviso, no cruza dos veces.

Si el cruce no se puede hacer (falta el tipo de documento, Cartera no admite el pago, o el aviso no dice quién facturó), el anticipo
queda intacto y llega la alerta **«Anticipo por cruzar en la caja»** (`Recaudo.CruceDeAnticipoPendiente`): el cajero lo cruza a mano.

**Si se anula la factura** y Cartera reversa el pago que hizo el anticipo, el valor **vuelve al anticipo solo**. En Reversos de los
módulos queda con la causa «Vuelve al anticipo», sin que nadie tenga que confirmar si llegó el dinero. Esto vale también para un
cruce hecho a mano en la caja.

**Anular:**

- **El recibo que cruzó.** Lo cruzado vuelve al anticipo.
- **El recibo que recibió el anticipo.** Lo cancela. Si ya se cruzó en parte, primero se anulan los recibos que lo cruzaron
  (`Receipts.Advance.AlreadyUsed`).

**Lo que no hace un anticipo:**

- No se devuelve ni se aplica como saldo a favor genérico (`Receipts.Advance.NotRefundable`).
- No alerta por antigüedad.
- No entra en el cuadre de saldos a favor de la puesta en marcha.

En Saldos a favor se ve con el origen «Anticipo de concepto».

### Conceptos varios: cuenta, tercero y documento cruce (2026-12-01)

Cada concepto vario se configura en un solo sitio, Recaudo › Configuración › Conceptos varios:

- **Cuenta contable.** Se elige con el buscador. Queda como la regla propia del concepto en la matriz de Recaudo desde hoy; lo ya
  contabilizado no cambia.
  - Hace falta el permiso de la matriz (`Accounting.ReceiptsMatrix.Manage`). Sin él se guarda el concepto, pero no se cambia la cuenta.
  - La cuenta tiene que ser auxiliar, estar activa y estar **habilitada para Recaudo** en el plan de cuentas. Si no lo está, el mensaje
    lo dice.
  - La pantalla muestra lo que la cuenta exige (tercero, documento cruce, centro de costo) y avisa cuando el concepto cae en la regla
    **general** de la matriz, la de todos los conceptos sin regla propia.
- **Tercero contable.** Hay tres modos:
  - quien paga;
  - un tercero fijo, por ejemplo SOLIDARIA;
  - el que elija el cajero, con o sin una **lista de terceros permitidos** (las aseguradoras del SOAT) y uno propuesto. Con lista, la
    caja muestra sólo esos y el servidor rechaza otro (`Receipts.Receipt.ThirdPartyNotAllowed`).
- **Documento cruce.** Hay cuatro modos:
  - opcional;
  - obligatorio: lo digita el cajero;
  - por período: `{código}-{aaaamm}` de la fecha valor. Lo pone el servidor si el cajero no escribe otro. Lo recaudado en el mes se
    **acumula** en una sola cuenta por pagar al tercero;
  - por recibo (2026-12-07): el cajero puede digitar el número de la póliza; si lo deja vacío, el servidor pone el **número del recibo**
    (o del egreso) al confirmarlo. No se exige al registrar aunque la cuenta pida documento cruce, porque nunca queda vacío. Cada pago
    queda como **su propia cuenta por pagar** en Tesorería.

  Si la cuenta exige documento cruce, el concepto no se guarda en «opcional», y la caja lo pide antes de cobrar.
- **Por dónde entra.** El concepto se cobra en la caja con cualquier medio de pago. Lo que entra por banco (partidas identificadas y
  procesos) cumple las mismas reglas.
- **Egreso vario.** Un concepto de egreso sigue las mismas reglas de tercero y de documento cruce.

**Ejemplos:**

| Concepto | Cuenta | Tercero | Documento cruce |
|---|---|---|---|
| SOAT | 24109503 | Lo elige el cajero, de la lista de aseguradoras | Por período, o por recibo si cada póliza se paga aparte |
| SOLIDARIA | 24109504 | Fijo | Por período |
| Varios de ingreso | La que defina la contadora | Quien paga | Opcional |

### Recaudo para terceros (el «solidario»)

Para lo que se recibe de los asociados y después se le paga a un tercero:

1. **Concepto vario.** De ingreso, marcado **«Recaudo para terceros»**. Va a nombre del tercero fijo o del que elija el cajero de la
   lista de terceros permitidos. El documento cruce queda por período (`SOLID-202612`) o, si cada pago se le gira aparte al tercero,
   por recibo (la póliza o el número del recibo).
2. **Cuenta.** La cuenta por pagar al tercero (p. ej. 24109503 o 24109504), elegida en el concepto, de pasivo y habilitada para Recaudo
   y Tesorería. Tesorería la reconoce como cuenta por pagar sin regla adicional en su matriz.
3. **Recaudo › Recaudo para terceros.** Muestra, por tercero, concepto y documento cruce, lo recaudado y lo que dice Contabilidad
   (pendiente y en órdenes).
   - **«Liquidar»** crea en Tesorería la orden de pago al tercero por lo que falta (permiso `Treasury.Payables.Manage`). Se gira
     como cualquier orden.
   - Abajo, y en el centro de informes (vista «Recaudo para terceros»), está quién pagó y cuánto.

### Bóveda, saldos a favor, reversos y egresos (revisión del 2026-12-01)

- **Bóveda** (Recaudo › Bóveda).
  - La abre quien la opera (`Receipts.Vault.View`). Sin bóvedas, la pantalla dice dónde crearlas.
  - El segundo custodio se elige entre los custodios de la bóveda.
  - El acta se sube ahí mismo.
  - **La remesa que vuelve del banco** se elige de las remesas en tránsito: Tesorería la registra en Tesorería › Remesas › «Del banco
    a la bóveda».
  - «Remesa al banco» sólo aparece a quien puede remesar.
  - El conteo muestra la diferencia contra el saldo antes de registrarlo.
- **Tesorería › Remesas.** La constancia del banco se sube en la confirmación de cada remesa.
- **Saldos a favor.** La devolución por orden pide:
  - el valor;
  - la forma: transferencia a una cuenta activa del beneficiario, o cheque. Sin cuenta, Tesorería la completa antes de girar.

  Además:
  - la devolución de un saldo de Cartera se arma con buscadores: deudor, crédito con saldo a favor y oficina;
  - se filtra por persona, y los anticipos de concepto quedan fuera salvo que se pidan;
  - un saldo «En orden de pago» espera el giro.
- **Reversos de los módulos.**
  - Cada reverso se confirma en su cuadro, con su nota.
  - «No se recibió» no se ofrece si se pagó en efectivo (`Receipts.ModuleReversal.CashWasReceived`).
- **Egresos de caja.**
  - Sólo ofrecen créditos con saldo a favor y cuentas de ahorro.
  - La aprobación de un retiro por encima del tope funciona.
  - Hay consulta de los egresos de un día de todas las cajas.

### Una persona, pendientes y saldos a favor en la caja (feature 031)

Ver [recaudo-una-persona-y-saldos-a-favor.md](recaudo-una-persona-y-saldos-a-favor.md): `Caja.UnaPersonaHaceTodo`, los pendientes en el tablero y en «Mi caja»,
«Pagar ahora» desde Recaudo para terceros y Saldos a favor, el medio «Saldo a favor» (`Caja.MedioDeSaldoAFavor`) y el cruce del anticipo al desembolsar.

<!-- asistente: usuario-final | Recaudo | supervisor, anular recibo, cierre del día, diferencias -->
