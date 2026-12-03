# Tesorería: egreso directo y bandeja de pagos (feature 030)

## Egreso directo — Tesorería › Giros › Egreso directo

Para pagar algo que no llega de otro módulo (honorarios, servicios, gastos):

1. **A quién y desde dónde**: beneficiario, fecha, concepto, cuenta del banco de origen, forma de pago (portal, archivo o cheque) y el tipo de comprobante
   manual de la causación (`CG` por defecto).
2. **Qué se paga**: una o varias cuentas de gasto o costo con su centro de costo y su valor; las retenciones con su cuenta, base y valor; y la cuenta por pagar
   de la contrapartida (las del rol «Cuentas por pagar contables» de la matriz de Tesorería).
3. **Envío por el portal** (si la forma es portal): quién lo digita y quién lo autoriza en el banco.
4. **Registrar egreso**. La pantalla hace, en orden y por las APIs de siempre:
   causación (borrador y contabilización) → orden de pago → lote → envío a aprobación → aprobación → enviado por el portal.
5. **Confirmar pagado**: cuando el banco pagó, la constancia (opcional), la fecha y la referencia. Queda el comprobante `TP` y el comprobante de pago.

Si un paso no se puede hacer (falta la cuenta bancaria aprobada del beneficiario, otra persona debe aprobar, un error en la imputación), lo hecho queda hecho,
la pantalla dice por qué y a dónde ir, y **Continuar** sigue desde ahí. Con archivo, el egreso llega hasta el lote aprobado y sigue en Lotes de pago; con cheque,
en Cheques girados.

**Con una orden ya creada** (feature 031, «Pagar ahora»): Recaudo para terceros, al liquidar, y Saldos a favor, al devolver por orden de pago, enlazan a
`/tesoreria/egresos?orden={id}`. La pantalla carga esa orden y arranca en «Orden de pago lista»: no causa ni imputa de nuevo, y sigue con lote, aprobación,
envío y pago como siempre. El enlace sólo aparece con `Treasury.Payables.Pay`.

Permisos: digitar y contabilizar comprobantes (`Accounting.Vouchers.Create`, `Accounting.Vouchers.Post`), pagar cuentas por pagar (`Treasury.Payables.Pay`),
preparar y aprobar lotes, marcar enviado y registrar resultados.

## Una persona hace todo — Tesorería › Parámetros › `UnaPersonaHaceTodo`

**No** por defecto. Con **Sí** (desde la fecha de la vigencia):

- quien prepara un lote o pide un traslado entre cuentas lo aprueba;
- quien preparó o aprobó un lote descarga su archivo y revisa sus órdenes marcadas;
- el resultado lo registra cualquiera con el permiso, aunque `Lotes.TerceraPersonaParaResultado` esté en Sí;
- la orden manual queda aprobada con una sola aprobación, que puede dar quien la preparó.

El beneficiario nunca aprueba su propia orden. El fondo de liquidez, los firmantes y la conciliación siguen con su segregación. La auditoría registra el nombre de
quien hizo cada paso.

## Cuentas por pagar causadas sin documento cruce

Una cuenta por pagar digitada en un comprobante manual **sin documento cruce** aparece en Cuentas por pagar con el comprobante como documento (`CG#7`). Su orden
y su pago llevan esa clave y la restan; el pago debita la misma cuenta donde quedó la deuda. Un comprobante reversado no aparece. Lo que llega de otro módulo
sin cruce tampoco (por ejemplo, lo recaudado para terceros: eso se paga con su cruce).

## Bandeja de pagos — Tesorería › Giros › Bandeja de pagos

Cuatro pestañas: **Por pagar** (cuentas por pagar sin orden y órdenes recibidas, pendientes o listas, con sus motivos), **En aprobación**, **Enviado** y
**Pagado** (las últimas 100). Cada fila trae el enlace a la pantalla donde sigue. En **Lotes de pago** cada lote dice su siguiente paso, y desde un lote
enviado se llega a **Resultados del giro** con sus órdenes ya marcadas.
