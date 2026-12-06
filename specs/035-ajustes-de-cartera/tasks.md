# Tareas — 035, entrega A

Decisiones confirmadas por el dueño el 2026-12-04 («inicia»): D1–D5 del plan con la opción recomendada.

## Fase 1 — Datos y configuración

- [x] T001 Entidades `AdjustmentNote`, `AdjustmentNoteLine`, `AdjustmentReason` (Domain/Entities/Adjustments, tablas `AJU_`), enums de estado, alcance, clase de
      línea y operación; configuración EF y `DbSet` en el contexto.
- [x] T002 Migración aditiva `NotasDeAjusteDeCartera` en PostgreSQL y SQL Server, fechada después de `EsquemaBase`.
- [x] T003 Parámetros LND `Ajustes.UnaPersonaHaceTodo` (No), `Ajustes.AumentarSaldos` (vacío), `Ajustes.CrucesEntrePersonas` (No),
      `Ajustes.SoporteDesdeMonto` (0), `Ajustes.MaximoDeLineas` (1.000), `Ajustes.TipoDeComprobante` (vacío).
- [x] T004 Permisos `Lending.Adjustments.Read/Register/Approve/FreeAccount/Backdate/Import/Void`, sembrados por la API; ningún rol los recibe.
- [x] T005 `AccountingModules.Adjustments` y su casilla en el plan de cuentas.
- [x] T006 Recaudo: canal `Adjustment`, clase de documento `AdjustmentReceipt`, medio sembrado `AJUSTE` (clase nueva `PaymentMeansClass.Adjustment = 23`, también en `ClaseDeMedioDeRecaudo`; sin arqueo).

## Fase 2 — Reglas y operaciones

- [x] T010 Motivos de ajuste: CRUD con validación de la cuenta propuesta.
- [x] T011 Borrador: crear y editar el encabezado; guardar las líneas (reemplazo completo de la grilla).
- [x] T012 `ReglasDeLaNotaDeAjuste.RevisarAsync`: forma de cada línea, permisos, parámetros (aumentar, cruces, soporte, máximo, fecha anterior), estado de los
      productos, simulación de los contratos, reglas de cuenta, períodos, matriz, cuadre por persona; resumen, vista previa de comprobantes y huella.
- [x] T013 Enviar a aprobación y aprobar por el motor (fuente nueva, excepción `Ajustes.UnaPersonaHaceTodo`, monto por permiso, segundo factor).
- [x] T014 Aplicar todo o nada: cerrojos, recibo sin caja por persona (canal `Adjustment`), saldos a favor y anticipos, comprobante de la nota con el puente,
      estado `Aplicada` y auditoría.
- [x] T015 Anular: anulación de los recibos, reverso del comprobante de la nota y de los saldos a favor creados; estado `Anulada`.
- [x] T016 Consultas: lista con filtros, detalle con líneas y resultado, y opciones de la grilla (productos de la persona, cuentas habilitadas, motivos).

## Fase 3 — Plano

- [x] T020 Plantilla `lending.adjustments` (movimientos, instrucciones y listas) que llena las líneas del borrador con la columna «nota».
- [x] T021 Guía de la plantilla en PDF, generada desde la definición.

## Fase 4 — API y pantallas

- [x] T030 Endpoints `/api/lending/adjustments` (+ `/reasons`, `/plano`) con permisos e `Idempotency-Key`.
- [x] T031 Cliente y DTOs en Shared.
- [x] T032 `/cartera/ajustes` (lista), `/cartera/ajustes/{id}` (encabezado → grilla → revisión → aprobación/aplicación/anulación), `/cartera/ajustes/motivos`,
      ventana «Cargar desde plano» con la guía; menú.
- [x] T033 Número de nota y motivo en el estado de cuenta; informe `adjustments`. Hecho (2026-12-04): el movimiento del crédito y el de la cuenta dicen
  «Nota de ajuste AJ-… · motivo» (o «Anulación de la nota…») por `MovimientosDeNotasDeAjuste` (la clase del medio `Adjustment` y su referencia) y el
  puerto `INotasDeAjusteEnLosMovimientos`, sin cambiar los contratos ni leer `AJU_` desde Cartera; la vista `adjustments` («Ajustes de cartera»,
  `AdjustmentsReportQuery`, con `Lending.Adjustments.Read`) va en `/cartera/informes`, con los filtros de período, oficina, estado, motivo, usuario,
  documento, clase de línea y cuenta, y abre la nota.

## Fase 5 — Cierre

- [x] T040 Pruebas unitarias de la revisión (cuadre, parámetros, huella) y guardas de arquitectura. Hechas: `ContenidoDeLaNotaTests` (Application),
  `AumentosDeSaldoTests` (Domain) y `LasNotasDeAjusteNoEscribenTablasDeLosModulos`; la reversa desde Comprobantes la cierra `EsDeModulo` (módulo `AJU`).
- [x] T041 e2e del ciclo completo en PostgreSQL y SQL Server (al final). Hecha el 2026-12-05: `NotasDeAjusteDeCarteraTests` (colección «Recaudo y
  Tesorería e2e»). Destapó dos defectos de la A: el ciclo del contenedor (#428) y la clave de las porciones del recibo, que iba sin `REC:`
  (`AjustesEnRecaudo.ClaveDeLaParte`).
- [x] T042 Receta `docs/manual/cartera-notas-de-ajuste.md` y CLAUDE.md.
