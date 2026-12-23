# Tesorería: el recorrido de un pago, la bandeja y el egreso directo (features 030 y 034)

Desde la 034 (2026-12-03) Tesorería se lee en **cuatro etapas**. Los estados internos no cambiaron —son la trazabilidad—; las
pantallas los agrupan así:

| Etapa | Qué hay | Dónde se trabaja |
|---|---|---|
| **Por pagar** | Lo causado que todavía no tiene orden: las cuentas por pagar contables | Bandeja, pestaña «Por pagar» |
| **Programado** | Órdenes con fecha de pago (recibidas, pendientes o listas) —las facturas de proveedor a crédito, los giros de otros módulos y las órdenes manuales llegan aquí solas— y lotes en borrador | Bandeja, pestaña «Programado» |
| **En proceso** | Lotes por aprobar, aprobados, con archivo o enviados al banco | Lotes de pago, Archivos de pago |
| **Pagado** | Lo que el banco confirmó; queda el comprobante de pago | Resultados del giro, Comprobantes de pago |

Lo rechazado por el banco, los cheques no cobrados y lo anulado quedan aparte, en **Devuelto o anulado**.

Cada pago tiene su **Recorrido** (botón en la bandeja, en los lotes y en los resultados): de dónde salió, cada paso con su fecha y
quién lo hizo, los lotes de los que salió, los archivos anulados y qué sigue.

## Bandeja de pagos — Tesorería › Giros › Bandeja de pagos

**Cuentas por pagar se unió aquí** (`/tesoreria/cuentas-por-pagar` lleva a la pestaña «Por pagar»). Cada pestaña dice cuántos pagos
tiene; hay filtros por texto y fechas, totales y **Excel** de la pestaña.

- **Por pagar**: marque una o varias cuentas y pulse **Programar pago**. En la ventana se ajusta el valor de cada una (por todo o por
  una parte de lo pendiente), la fecha de pago (desde hoy), la cuenta de salida (opcional) y el concepto. Es todo o nada: si una no se
  puede programar, la ventana dice cuál y por qué y no se programa ninguna.
- **Programado**: las órdenes con su fecha. Las **listas** se marcan y **Pagar seleccionadas** arma un lote por cuenta de salida y
  forma (los cheques van en su propio lote) y lo envía a aprobación; al final dice qué lotes quedaron y qué órdenes no entraron y por
  qué. Las **pendientes** dicen qué les falta —si es la cuenta destino, el enlace «Cuentas del beneficiario» lleva a registrarla— y
  **Volver a validar** las pone listas cuando se resolvió. Abajo, el **calendario de pagos**: cuánto sale cada día.
- **En proceso**, **Pagado** y **Devuelto o anulado**: los lotes con su estado en palabras, el paso que sigue y el enlace a la pantalla
  donde se hace.

## Lotes, archivos y resultados

- **Lotes de pago** (`/tesoreria/lotes`): filtros por estado, cuenta y fecha de pago, totales y Excel. **Aprobar** se confirma;
  **Devolver a borrador** pide el motivo. Enviar por el portal pide quién lo digitó y quién lo autorizó, con los **firmantes** de la
  cuenta como sugerencia. `?lote=` abre un lote.
- **Archivos de pago** (`/tesoreria/archivos-de-pago`): por defecto los que faltan por enviar; quién lo generó, lo descargó y lo
  envió. **Anular** pide el motivo.
- **Resultados del giro** (`/tesoreria/resultados`): «Por confirmar» registra el resultado de una o varias órdenes; la **constancia
  del banco es obligatoria** y antes de registrar se confirma. «Respuesta del banco» carga el archivo de respuesta. «Historial» lista lo
  registrado, con Excel; una fila abre el recorrido.

## Egreso directo — Tesorería › Giros › Egreso directo

Para pagar algo que no llega de otro módulo (honorarios, servicios, gastos):

1. **A quién y desde dónde**: beneficiario, fecha (hasta hoy), concepto, cuenta del banco de origen y forma de pago (portal, archivo o
   cheque). El **tipo de comprobante** de la causación sólo puede ser uno de los del parámetro de Tesorería
   **`Egreso.TiposDeComprobante`** (lista separada por comas; por defecto `CG`). Con uno solo, la pantalla no pregunta. El servidor
   rechaza cualquier otro.
2. **Qué se paga**: una o varias cuentas de gasto o costo con su valor. El **centro de costo** sólo se pide en la cuenta que lo
   exige. Las **retenciones** se eligen de las cuentas de retención (renta, IVA, ICA) con su tarifa vigente: el valor retenido es
   base × tarifa al peso y se puede corregir; «Otra cuenta…» busca en el plan. La **cuenta por pagar** de la contrapartida es una de las
   del rol «Cuentas por pagar contables» de la matriz de Tesorería.
3. **Envío por el portal** (si la forma es portal): quién lo digita y quién lo autoriza en el banco, con los firmantes de la cuenta de
   origen como sugerencia.
4. **Revisar**: el servidor dice, **sin grabar nada**, qué falta junto a cada campo y cada línea —permisos, tipo de comprobante, cuenta
   destino del beneficiario, las reglas de cada cuenta contable (tercero, centro, base, período abierto)—, a quién se paga y qué se
   hará. Si cambia algo después de revisar, hay que volver a revisar.
5. **Registrar egreso** (se confirma): en **una sola operación, todo o nada**, causa y contabiliza el gasto, crea la orden, arma el lote
   y lo envía a aprobación. Con «una persona hace todo» y el permiso de aprobar, lo aprueba y, por el portal, lo deja enviado. Si un
   paso obligatorio falla, **no queda nada grabado** y la pantalla dice por qué. Ya no hay egresos a medias ni botón «Continuar».
6. **Confirmar pagado** (portal, cuando el lote quedó enviado): la fecha, la referencia y la **constancia, obligatoria**. Se
   contabiliza la salida del banco y queda el comprobante de pago. También se puede hacer después desde Resultados del giro.

Con archivo, el egreso sigue en Lotes de pago (generar, cargar en el banco, marcar enviado); con cheque, en Cheques girados.

**Con una orden ya creada** (feature 031, «Pagar ahora»): Recaudo para terceros, al liquidar, y Saldos a favor, al devolver por orden de pago, enlazan a
`/tesoreria/egresos?orden={id}`. La pantalla muestra esa orden, no la causa de nuevo (ya la causó el módulo que la creó), la revalida si no está lista y
«Armar el lote de pago» abre «Pagar seleccionadas», como en la bandeja; de ahí sigue con aprobación, envío y pago como siempre. El enlace sólo aparece con
`Treasury.Payables.Pay`.

Permisos para registrar: digitar y contabilizar comprobantes (`Accounting.Vouchers.Create`, `Accounting.Vouchers.Post`), pagar cuentas
por pagar (`Treasury.Payables.Pay`) y preparar lotes (`Treasury.Batches.Prepare`); con cheque, además, resolver el destino de las
órdenes. Aprobar lotes y marcar enviado son opcionales: sin ellos el lote queda por aprobar. La pantalla dice al abrir qué permiso
falta.

## Una persona hace todo — Tesorería › Parámetros › `UnaPersonaHaceTodo`

**No** por defecto. Con **Sí** (desde la fecha de la vigencia):

- quien prepara un lote o pide un traslado entre cuentas lo aprueba;
- quien preparó o aprobó un lote descarga su archivo y revisa sus órdenes marcadas;
- el resultado lo registra cualquiera con el permiso, aunque `Lotes.TerceraPersonaParaResultado` esté en Sí;
- la orden manual queda aprobada con una sola aprobación, que puede dar quien la preparó.

El beneficiario nunca aprueba su propia orden. El fondo de liquidez, los firmantes y la conciliación siguen con su segregación. La auditoría registra el nombre de
quien hizo cada paso.

## Cuentas por pagar causadas sin documento cruce

Una cuenta por pagar digitada en un comprobante manual **sin documento cruce** aparece en la bandeja con el comprobante como documento (`CG#7`). Su orden
y su pago llevan esa clave y la restan; el pago debita la misma cuenta donde quedó la deuda. Un comprobante reversado no aparece. Lo que llega de otro módulo
sin cruce tampoco (por ejemplo, lo recaudado para terceros: eso se paga con su cruce).

## Reversar un pago confirmado por error (D-04) — Recorrido › «Reversar el pago»

Cuando se confirmó como pagada una orden que **el banco no pagó** (se marcó la orden equivocada, se confirmó antes de tiempo), se
reversa desde su **Recorrido**, con el permiso **«Reversar un pago confirmado por error»** (`Treasury.Payments.Reverse`; lo trae el
perfil sugerido «Aprobador de Tesorería»). Si el banco sí pagó y después devolvió el dinero, eso no es un reverso: es una **nota
bancaria**.

- **Qué se reversa**: las cuentas por pagar contables (también las del egreso directo) y las órdenes manuales, pagadas por
  transferencia o pago a tercero. Una orden pagada dentro de una agrupada se reversa con la agrupada, y se reversan todas juntas.
- **Qué no**: el giro de otro módulo (Cartera, Captaciones, Recaudo) ya avisó «pagado» y el módulo actuó: el dinero devuelto entra
  por Recaudo como giro devuelto y el módulo emite una orden nueva. El cheque va por **Cheques girados** (anular o no cobrado). La
  factura de proveedor ya se informó a Comercial y todavía no se reversa desde Tesorería. Tampoco el pago confirmado con una línea
  del extracto o ya conciliado (el dinero salió de la cuenta; si el cruce fue un error, se deshace primero en la conciliación), ni el
  que Contabilidad rechazó (se resuelve primero en la bandeja de mensajes).
- **Quién**: otra persona que la que confirmó el pago, salvo que la cooperativa tenga encendido `UnaPersonaHaceTodo`.
- **Cómo**: la ventana muestra el pago, qué pasa al reversar y el **espejo contable línea por línea**. Se escribe el motivo (queda en
  el recorrido y en la auditoría), la fecha —entre la del pago y hoy— y se confirma que no se deshace.
- **Qué queda**: un resultado «Pago reversado» con fecha, motivo y quién; la orden en **Reversada** (etapa «Devuelto o anulado»);
  el comprobante de pago **anulado** (la lista lo marca, no se envía y el PDF lleva «ANULADO» con la fecha y el motivo); y en
  Contabilidad el hecho **«Pago girado reversado»** (PGR), el espejo exacto del pago: débito al banco, crédito a la cuenta por
  pagar donde estaba la deuda. Cada línea se resuelve con las reglas del hecho que deshace, así que no pide reglas nuevas; sí pide
  el tipo de comprobante del PGR (se siembra `TP` «pendiente de validar»). Si el pago no pasó a Contabilidad, el reverso tampoco.
- **Y después**: la cuenta por pagar vuelve a «Por pagar» cuando Contabilidad registra el reverso y se programa otra vez; la orden
  manual se registra de nuevo. Una cuenta por pagar admite varias órdenes (pagos parciales o volver a pagarla): cada orden tiene su
  propia identidad y el documento va aparte.

## Lo que no cambió y lo que falta

- El reverso de la factura de proveedor (avisa a Comercial) y el del cheque siguen sus caminos de siempre; ver la sección anterior.
- Especificación: [specs/034-tesoreria-flujo-claro/](../../specs/034-tesoreria-flujo-claro/spec.md); la de la 030 en
  [specs/030-tesoreria-egreso-directo/](../../specs/030-tesoreria-egreso-directo/spec.md).

<!-- asistente: usuario-final | Tesorería | egreso, orden de pago, bandeja, pagar -->
