# Tesorería

> Historia movida **tal cual** desde `CLAUDE.md` el 2026-12-12 (feature 036, etapa 2): el texto es el que tenía la guía raíz,
> con sus fechas y su estado de entonces. Sólo son nuevos este aviso y los títulos. Índice: [README.md](README.md).

## Tesorería con flujo claro (feature 034)

- **Tesorería con flujo claro (feature 034, 2026-12-03)**: las pantallas hablan en **cuatro etapas** (por pagar, programado, en proceso,
  pagado, más «devuelto o anulado»); los estados internos no cambian y los nombra **un solo sitio** por lado (`NombresDeTesoreria` en
  Application, `EtapasDeTesoreria` en Shared). Cuentas por pagar se unió a la Bandeja (`/tesoreria/cuentas-por-pagar` redirige); programar
  varias es `POST /api/treasury/payables/orders/bulk`, **todo o nada** con `data.lines`. Cada orden tiene su recorrido
  (`GET /api/treasury/payment-orders/{id}/trace`), armado de sus tablas, sin leer la auditoría. El **egreso directo es una sola operación
  del servidor** (`/api/treasury/direct-payments`: `setup`, `review` sin grabar, y el registro con `Idempotency-Key`) dentro de
  `TransaccionExplicita`: aprobar y enviar son pasos opcionales con punto de guardado; si un paso obligatorio falla no queda nada. Su tipo de
  comprobante lo fija `TES/Egreso.TiposDeComprobante` (defecto `CG`) y lo exige el servidor; vive en `Application/Egresos` porque Tesorería
  no conoce Contabilidad. **Reverso controlado (D-04, 2026-12-04)**: `GET/POST /api/treasury/payment-orders/{id}/reversal`
  (`Treasury.Payments.Reverse`, motivo, fecha entre la del pago y hoy, otra persona que la que confirmó salvo `UnaPersonaHaceTodo`) sólo
  para cuenta por pagar contable y orden manual por transferencia o pago a tercero (la agrupada con su agrupadora); **enmienda FR-199
  sólo para ellas**: el giro de un origen, el cheque y la factura de proveedor no se reversan aquí, ni lo conciliado, lo confirmado por
  extracto o lo que Contabilidad rechazó. Deja un resultado `Reversed` (la orden queda `Reversed`, final: la UK `(PaymentOrderId, Outcome)`
  no admite otro «girada»), el comprobante de pago anulado (sin columna: lo dice el resultado) y el hecho `PagoGiradoReversado` (PGR, `TP`),
  el espejo exacto de los hechos del pago con `originalFactType` por línea: Contabilidad la resuelve con las reglas del hecho original. Las
  órdenes de una cuenta por pagar contable llevan su propio `OriginOrderPublicId` (con el del documento chocaban en la UK
  `(Origin, OriginOrderPublicId)`, también en pagos parciales); el documento va en `SourceDocumentPublicId`. Pendiente: la prueba a mano.
  Receta: `docs/manual/tesoreria-egreso-directo.md`.
