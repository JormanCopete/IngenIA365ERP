# Feature 034 — Tesorería con flujo claro

**Rama**: `feat/034-tesoreria-flujo-claro` · **Fecha**: 2026-12-03 · **Pedido**: el dueño, tras probar la 030 en la copia de pruebas.
**Aprobado**: «sí, con tus recomendaciones» (diagnóstico del 2026-12-03).

## Problema

Pagar una cuenta pasa por seis conceptos (cuenta por pagar, orden, lote, archivo, resultado, comprobante de pago), 21 estados y
cinco a siete pantallas; ninguna muestra el recorrido completo ni en qué paso va cada pago. El egreso directo se encadena desde la
pantalla y puede quedar a medias; la bandeja no deja seleccionar varias cuentas; lotes, archivos y resultados no tienen filtros,
totales ni Excel; rechazar un lote y anular un archivo graban un motivo fijo.

## Decisiones del dueño

- D-01 Los tipos de comprobante del egreso directo los fija el parámetro `TES/Egreso.TiposDeComprobante` (lista separada por
  comas, por defecto `CG`) y el servidor lo exige.
- D-02 Cuentas por pagar se une a la Bandeja: la ruta vieja lleva a la bandeja.
- D-03 El egreso directo es **una sola operación del servidor**: o queda todo (causación, orden, lote y, si se puede, aprobación y
  envío por el portal) o no queda nada. Antes de grabar se revisa todo y se muestra lo que falta.
- D-04 Reverso controlado del pago confirmado por error: con permiso, motivo y comprobante espejo (hecho el 2026-12-04, T030). Enmienda
  FR-199 de la 015 sólo para la cuenta por pagar contable y la orden manual (por transferencia o pago a tercero): la orden queda
  «Reversada», su comprobante anulado y Contabilidad recibe el espejo `PagoGiradoReversado`. El giro de un origen, el cheque y la factura
  de proveedor siguen como estaban.

## Modelo de cuatro etapas

Los estados internos no cambian (son la trazabilidad). La pantalla muestra cuatro etapas:

| Etapa | Estados de la orden | Estados del lote |
|---|---|---|
| Por pagar | (cuenta causada sin orden) | — |
| Programado | Recibida, Pendiente, Lista | Borrador |
| En proceso | En lote, Aprobada, Enviada, Agrupada | Por aprobar, Aprobado, Archivo generado, Enviado, Confirmado en parte |
| Pagado / Devuelto | Girada · Rechazada, Cheque no cobrado, Rechazada al llegar, Anulada | Confirmado · Rechazado por el banco, Anulado |

## Requisitos

- FR-01 Recorrido del pago (`GET /api/treasury/payment-orders/{id}/trace`): hitos con fecha, quién y detalle, desde la causación
  hasta el comprobante de pago, incluidos lotes de los que salió, archivos anulados y resultados.
- FR-02 Programar varias cuentas por pagar a la vez (`POST /api/treasury/payables/orders/bulk`): valor parcial, fecha, concepto y
  cuenta de salida por línea; todo o nada, con el error de cada línea.
- FR-03 Egreso directo: `GET /api/treasury/direct-payments/setup`, `POST …/review` (revisión previa sin grabar) y
  `POST /api/treasury/direct-payments` (todo o nada, con `Idempotency-Key`). Exige los permisos de cada paso.
- FR-04 Vistas exportables nuevas: `payables`, `payment-files`, `disbursement-results`; los estados se nombran en español.
- FR-05 Rechazar un lote y anular un archivo piden motivo; las acciones irreversibles piden confirmación.
- FR-06 Bandeja con las cuatro etapas, selección múltiple, «Programar pago» y «Pagar seleccionadas» en ventanas emergentes,
  filtros, totales y Excel; Lotes, Archivos de pago y Resultados con filtros, totales, Excel y Recorrido.
- FR-07 La constancia del pago es obligatoria también en el egreso directo (el servidor ya la exigía).
