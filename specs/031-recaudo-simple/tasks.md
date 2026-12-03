# Tareas — 031

## Fase A — una persona y pendientes a la vista (tras la 030 en develop)

- [ ] T001 Parámetro `RCD/Caja.UnaPersonaHaceTodo` (No por defecto) en Parámetros de Recaudo.
- [ ] T002 `ExcepcionesDeAutoaprobacion`: conjunto de permisos de Recaudo; `FuenteDeAprobacionDeRecaudo` cede la comparación de personas cuando aplica.
- [ ] T003 Arqueo (`Receipts.Count.SelfApproval`) y conciliación de convenios con el mismo parámetro; SARLAFT sin cambios.
- [ ] T004 `withoutSecondPerson` en la auditoría de las aprobaciones de Recaudo hechas por la misma persona.
- [ ] T005 `PendientesDeRecaudoQuery` y avisos en el tablero de caja y en «Mi caja», con enlaces.
- [ ] T006 Recaudo para terceros: aviso de cuenta destino antes de liquidar y enlace a la Bandeja de pagos.
- [ ] T007 Pruebas: aplicación (excepción encendida y apagada por sujeto, SARLAFT intacto, atribución intacta), arquitectura y Shared verdes.
- [ ] T008 Manual: `recaudo-manual-del-supervisor.md` y `parametros-de-recaudo-y-tesoreria.md`.

## Fase B — saldos a favor y anticipos

- [ ] T009 Clase de medio `CreditBalance`, semilla del medio «Saldo a favor» y su rol en la matriz.
- [ ] T010 La caja ofrece los saldos de la persona; `ConfirmacionDeRecibo` los baja; la anulación los devuelve.
- [ ] T011 Saldo a favor de un crédito por el contrato de obligaciones.
- [ ] T012 `ObligacionCreada` desde el desembolso y el cargo masivo; cruce del anticipo.
- [ ] T013 Pruebas de aplicación y e2e del recibo con saldo a favor y del cruce al desembolsar.

## Fase C — pagar en el acto (tras la 030 en producción)

- [ ] T014 «Pagar ahora» desde Recaudo para terceros y Saldos a favor con el egreso directo.

## Del dueño

- [ ] T015 Responder Q1 y Q2 de la especificación.
- [ ] T016 Prueba a mano en DEV/QA y encender `Caja.UnaPersonaHaceTodo` en la cooperativa que lo pida, tras desplegar.
