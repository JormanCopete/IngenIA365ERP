# Tareas — 031

Revisadas el 2026-12-03, con la 030 en develop (PR #365).

## Fase A — una persona, pendientes a la vista y pagar en el acto (lista para construir)

- [x] T001 Parámetro `RCD/Caja.UnaPersonaHaceTodo` (No por defecto) en `ParametrosDeRecaudoYTesoreria` y en la pantalla de Parámetros de Recaudo.
- [x] T002 `ExcepcionesDeAutoaprobacion` gana `Recaudo` (`RecaudoAplica` por la fuente `ReceiptsOperation`); `FuenteDeAprobacionDeRecaudo` cede la
      comparación de personas cuando aplica y conserva la atribución por monto.
- [x] T003 `SegregacionDeRecaudo.UnaPersonaHaceTodoAsync` y `OtraPersonaAsync(…, admiteUnaPersona)`; pasar por ahí arqueo, faltantes y sobrantes, anulación,
      entregas entre cajas y del punto de venta, destinos del efectivo, bóveda, caja única y convenios. SARLAFT y suplencias sin excepción.
- [x] T004 Guarda `LaSegregacionDeRecaudoPasaPorSuPuerta`.
- [x] T005 `withoutSecondPerson` en la auditoría de lo hecho por la misma persona.
- [x] T006 `PendientesDeRecaudoQuery` y avisos en el tablero de caja y en «Mi caja», con enlaces e `IndicadorDeCarga`.
- [x] T007 Recaudo para terceros: aviso de cuenta destino antes de liquidar y enlace a la Bandeja de pagos.
- [x] T008 Pagar ahora: `/tesoreria/egresos?orden={id}` arranca en «Orden de pago lista»; enlaces desde Recaudo para terceros y Saldos a favor.
- [x] T009 Pruebas: aplicación (excepción encendida y apagada por cada sujeto y cada comprobación suelta, SARLAFT y suplencia intactos, atribución intacta),
      arquitectura y Shared verdes; las de segregación de la 015 sin cambios.
- [x] T010 Manual: `recaudo-manual-del-supervisor.md`, `parametros-de-recaudo-y-tesoreria.md` y `tesoreria-egreso-directo.md` (entrada con orden).

## Fase B — saldos a favor y anticipos (tras Q1 y Q2)

- [x] T011 Clase de medio `CreditBalance`, semilla del medio «Saldo a favor» y su rol en la matriz.
- [x] T012 La caja ofrece los saldos de la persona; `ConfirmacionDeRecibo` los baja; la anulación (también en un solo `AR`) los devuelve.
- [x] T013 Saldo a favor de un crédito por el contrato de obligaciones.
- [x] T014 `ObligacionCreada` desde el desembolso y el cargo masivo; cruce del anticipo.
- [ ] T015 Pruebas de aplicación (hechas: `RecaudoSimpleTests`) y e2e del recibo con saldo a favor y del cruce al desembolsar (pendiente, con la corrida final de integración).

## Del dueño

- [x] T016 Responder Q1 y Q2 de la especificación.
- [ ] T017 Prueba a mano en DEV/QA y encender `Caja.UnaPersonaHaceTodo` en la cooperativa que lo pida, tras desplegar (con la 030).
