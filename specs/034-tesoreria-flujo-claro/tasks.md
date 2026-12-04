# Tareas — Feature 034, Tesorería con flujo claro

Estado al 2026-12-03 (rama `feat/034-tesoreria-flujo-claro`).

## Servidor

- [x] T001 Parámetro `TES/Egreso.TiposDeComprobante` (texto, defecto `CG`) y su lectura en el egreso (D-01).
- [x] T002 Egreso directo atómico: `GET /api/treasury/direct-payments/setup`, `POST …/review`, `POST /api/treasury/direct-payments` con
      `Idempotency-Key`; `TransaccionExplicita` con puntos de guardado para aprobar y enviar (D-03, FR-03).
- [x] T003 Programar varias cuentas por pagar (`POST /api/treasury/payables/orders/bulk`, todo o nada, `Treasury.Payable.BulkInvalid`
      con `data.lines`) (FR-02).
- [x] T004 Recorrido del pago (`GET /api/treasury/payment-orders/{id}/trace`) (FR-01).
- [x] T005 Vistas exportables `payables`, `payment-files`, `disbursement-results`; estados en español (`NombresDeTesoreria`) (FR-04).
- [x] T006 Motivo obligatorio al rechazar un lote y al anular un archivo (FR-05).
- [x] T007 Mensajes de error que dicen qué pasó y qué hacer (cuenta por pagar que ya no está, sobre lo pendiente, motivos de admisión).

## Pantallas

- [x] T010 Bandeja en cuatro etapas más «Devuelto o anulado», con cifras, filtros, totales, Excel y ayuda con el glosario (FR-06).
- [x] T011 Cuentas por pagar unida a la Bandeja; la ruta vieja redirige y sale del menú (D-02). Calendario de pagos en «Programado».
- [x] T012 «Programar pago» y «Pagar seleccionadas» en ventanas emergentes con selección múltiple.
- [x] T013 Recorrido del pago en la Bandeja, Lotes y Resultados.
- [x] T014 Lotes: filtros, totales, Excel, `?lote=`, aprobar confirmado, devolver con motivo, firmantes sugeridos para el portal.
- [x] T015 Archivos de pago: «por enviar» por defecto, filtros, quién generó/descargó/envió, Excel, anular con motivo.
- [x] T016 Resultados: pestañas «Por confirmar», «Respuesta del banco» e «Historial»; constancia obligatoria y confirmación.
- [x] T017 Egreso directo sobre la operación atómica: tipos del parámetro, centro de costo sólo si la cuenta lo exige, retenciones con
      tarifa, revisión por campo y línea, confirmación, constancia obligatoria al confirmar el pago (FR-07).

## Documentación y pruebas

- [x] T020 Manual: `docs/manual/tesoreria-egreso-directo.md` reescrito; índice `tesoreria.md`, manual del tesorero y programar pagos.
- [x] T021 Manual en la app (`ManualCatalogo`): «Bandeja de pagos» y «Egreso directo».
- [x] T022 Mapa del menú regenerado.
- [x] T023 Pruebas: programar en bloque, recorrido y revisión del egreso (`FlujoClaroDeTesoreriaTests`).
- [ ] T024 Prueba a mano en la copia de pruebas: egreso por portal de punta a punta, «Programar pago» con varias cuentas, «Pagar
      seleccionadas» con transferencias y cheques, devolver un lote con motivo, anular un archivo, confirmar con constancia.

## Fase aparte

- [x] T030 D-04 Reverso controlado de un pago confirmado por error: permiso nuevo, motivo, hecho contable espejo (débito al banco,
      crédito a la cuenta por pagar), la orden vuelve a «programado» o se anula, el comprobante de pago queda anulado y el recorrido lo
      muestra. Toca el contrato con Contabilidad (hecho y rol de la matriz) y la regla FR-199 de la 015 («un resultado girado no
      cambia»), por eso va en su propia rama.
      **Hecho (2026-12-04, rama `feat/034-d04-reverso-de-giro`)** con estas decisiones: la orden **no vuelve a «programado»**: queda
      `Reversed` (final), porque la UK `(PaymentOrderId, Outcome)` del resultado no admite un segundo «girada»; la cuenta por pagar vuelve
      a «Por pagar» cuando Contabilidad registra el espejo y se programa en una orden nueva (por eso las órdenes de una cuenta por pagar
      contable llevan su propio `OriginOrderPublicId`: con el del documento chocaban en la UK `(Origin, OriginOrderPublicId)`, también en
      los pagos parciales). Alcance: cuenta por pagar contable y orden manual por transferencia o pago a tercero; la agrupada con su
      agrupadora. **FR-199 se enmienda sólo para ellas**: el giro de un origen, el cheque y la factura de proveedor siguen como estaban.
      El espejo es el hecho `PagoGiradoReversado` (PGR, `TP`), con cada línea del pago en el lado contrario y su `originalFactType`:
      Contabilidad la resuelve con las reglas del hecho original. Bloqueos: misma persona que confirmó (salvo `UnaPersonaHaceTodo`),
      confirmado por extracto, conciliado, original rechazado por Contabilidad. Pruebas: `ReversoDelPagoTests` (dominio),
      `ReversoDelPagoConfirmadoTests` y `EspejoDelPagoReversadoTests` (aplicación). Receta: `docs/manual/tesoreria-egreso-directo.md`.
