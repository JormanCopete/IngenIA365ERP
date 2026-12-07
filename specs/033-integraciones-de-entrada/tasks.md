# Tareas — 033 Integraciones de entrada

Nada se empieza hasta el OK del dueño. Compilar con `-m:1`; unitarias en cada entrega; integración **una vez al
final** (I6). Un commit por entrega.

## I0 — Investigación (cerrada: `research.md`)

- [x] T001 R1 precio con impuestos incluidos en la venta por proceso (`PrecioDigitadoEnLaVenta`)
- [x] T002 R2 confirmar venta de contado con medio no efectivo y sin sesión de caja
- [x] T003 R3 actor «Proceso de integración» en venta, auditoría y cargo
- [x] T004 R4 emisión 023 a consumidor final y tope en UVT
- [x] T005 R5 corrida mensual no recobra un servicio ya vendido por integración en el período

## I1 — Plataforma

- [x] T010 Entidades y configuraciones EF (§3.1), migraciones par aditivas `IntegracionesDeEntrada` (admin y cooperativa)
- [x] T011 Módulo `IntegracionesEntrada` en el catálogo de módulos; permisos `Integration.Inbound.*` sembrados por la API
- [x] T012 Secretos: generación, huella, verificación en tiempo constante, rotación (dos vivos), `sv`
- [x] T013 `/token`, esquema `IntegracionesBearer`, tercera rama del selector por ruta, IP, limitadores (JWT ES256 propio de 15 min; identidad del cliente en la base administrativa, `/token` no abre la cooperativa)
- [x] T014 `RegisterInboundServicePaymentCommand` (forma, huella, idempotencia 200/409, evento `Recibido`, señal) — la señal a la cola queda para I2: la transacción nace `Recibido` con `NextAttemptAt` y el barrido de I2 la toma
- [x] T015 Consultas `GET /transacciones/{id}` y lista
- [x] T016 Pruebas: secretos, token, idempotencia, separación de esquemas (arquitectura), registro sin secretos

## I2 — Procesador

- [x] T020 Cola `erp.integracion.entrada` (quorum) + barrido + arrendamiento — `BarridoDeEntradas` (`Integraciones:Procesador`), arrendamiento **por fila** (`ArrendamientoDeEntradas`, `ExecuteUpdateAsync`); sin arrendamiento por cooperativa para no sembrar `NombresDeArrendamiento`
- [x] T021 `ResolucionDeVehiculo` extraída del POS y usada por los dos — **por reutilización**: el procesador llama a `IReferenciaDeLineaDeVenta.ResolverAsync`, la misma puerta de la caja; no hizo falta extraer nada
- [x] T022 Venta por Comercial con `ExternalReference INT:…`, cliente D-01, medio D-02 — `INT:{transacción:N}` (cabe en los 60), borrador → precio → pago → confirmar; fecha del pago o hoy si el mes está cerrado
- [x] T023 `DecisionDeAvisoEntrante` (pura, tabla de verdad completa) y motivo `IntegracionSinAviso` — el motivo es `ChargeReviewFlag.NoticeByIntegration` vía `ContextoDeAvisoEntrante`; el aviso vivo se lee del envío (`AvisoVivo`)
- [x] T024 Reintentos, tope por parámetro, `Detenido` → mensajes muertos, métricas — tope `Integracion.TopeDeIntentos`; `DeadLetterKind.InboundTransaction`; alertas `Integracion.EntradaEnRevision`/`EntradaDetenida`
- [x] T025 Corregir y reprocesar (`EnRevision`, `Detenido`) — `POST /api/integraciones/admin/transactions/{id}/correction|reprocess`
- [x] T026 Pruebas unitarias del procesador y de la decisión — `IntegracionesDeEntradaI2Tests`; la venta completa queda para las e2e de I6

## I3 — Pantallas

- [x] T030 `/admin/integraciones-entrada` (clientes, secreto una vez, servicios, pago, aviso, webhook, IP, límite) — `IntegracionesDeEntrada.razor` sobre `IntegracionesDeEntradaClient`; el secreto (del cliente y de la firma del webhook) se muestra en una tarjeta hasta «Ya lo copié»
- [x] T031 `/admin/integraciones-entrada/transacciones` (tablero, línea de tiempo, corregir, reprocesar) — `TransaccionesDeEntrada.razor`; corregir y reprocesar sólo en `EnRevision`/`Detenido` y bajo `Integration.Inbound.Reprocess`
- [x] T032 Menú y `TodoEnlaceDelMenuTieneSuPagina`; `IndicadorDeCarga` en todas — en Administración dentro de `<ModuloHabilitado Codigo="INT">`; `MapaDelMenu.g.cs` regenerado

## I4 — Webhooks

- [x] T040 `DespachadorDeWebhooks` por `EjecutorHttpDeConector`, firma, reintentos, «Enviar prueba», reenvío — `WebhooksDeEntrada.cs`: la entrega nace en `RegistroDeEntrada.CambiarEstado` (facturada, en revisión, detenida) y en `ConfirmInboundNoticesCommand` (avisada, cuando el envío del conector se resuelve); aviso `entrada.webhook` en la cola de entradas + el mismo `BarridoDeEntradas`; arrendamiento por fila (`ArrendamientoDeWebhooks`); 8 intentos (esperas 1, 5, 30 min, 2, 6, 12, 24 h) y `Fallido`; dirección bloqueada no reintenta; `POST …/clients/{id}/webhook-test` y `…/webhooks/{id}/resend`; entregas en el detalle de la transacción
- [x] T041 Pruebas de firma (vector fijo) y de reintento — `IntegracionesDeEntradaI4Tests` (13); vector `whsec_prueba`, t=1764774904, `{"evento":"prueba"}`

## I5 — Canal 021

- [x] T050 Dos tipos de registro (decisión del dueño del 2026-12-03): `tipo` = `Facturacion` (factura por Comercial) o `Recaudo` (recibo de
  Recaudo al concepto vario, sin factura), cada uno con el medio de pago del cliente para conciliar; `TiposAdmitidos` y medio de recaudo por
  cliente, equivalencias por tipo (servicio o concepto), estado `Aplicado` y webhook `transaccion.aplicada`; migración aditiva
  `IntegracionesDeEntradaRecaudo` (en I6 se fundió con `IntegracionesDeEntrada` al regenerar sobre develop). API de servicio `service-payments`, `service-payment-notices` (un registro por renglón, `{referencia}-{n}`),
  `service-payments/{id}` y `service-catalog`; cliente `Canal` creado solo; concepto publicado `VehicleService` para el destino. La conciliación
  de la pasarela arma los mismos registros (`RegistrosDelPagoDelCanal`) y no hace recibo. `IntegracionesDeEntradaI5Tests` (20)
- [x] T051 Satélite (`erp/servicios.go`, `pagos/servicios.go`: catálogo `GET /api/v1/vehicle-services`, intento sólo de servicios validado contra
  el catálogo, aviso por `service-payment-notices`) y PWA (`/cooperativa/servicios`, `PagarServicios`, el mismo resumen y la misma pasarela;
  el estado es el del intento en «Mis pagos»). Pruebas Go y Vitest. La app externa sólo manda facturación (su cliente admite sólo ese tipo)

## I6 — Cierre

- [x] T060 Manual del integrador `docs/manual/integraciones-de-entrada.md` (token, pago, consulta, verificación de firma) — con la puesta en marcha de la cooperativa
- [x] T061 `CLAUDE.md` (párrafo de la 033) y totales — migraciones regeneradas sobre develop `b29c88d0` como `IntegracionesDeEntradaAdmin` e `IntegracionesDeEntrada` (una por base)
- [x] T062 E2e: pago → factura → cargo → aviso según política; reenvío; revisión y reproceso; webhook firmado
  (`Transport/IntegracionesDeEntradaTests`, verde en PostgreSQL y SQL Server el 2026-12-05). Destapó tres defectos, ya corregidos: Comercial
  exige una persona y el proceso no la tiene (→ responsable del cliente, decisión del dueño; columna `ResponsibleUserId` en la migración de la
  cooperativa), el token pausado seguía 30 s por la caché de vigencia (→ sin caché) y la prueba usaba un medio con arqueo.
- [x] T063 PR a develop
