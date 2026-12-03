# Plan — 033 Integraciones de entrada

**Spec**: `spec.md` | **Contrato**: `contracts/api-integraciones.md` | **Tareas**: `tasks.md` | **Estado**: espera OK

## 1. Resumen técnico

Un **núcleo** (transacción recibida + procesador + registro de eventos) y **dos puertas** que lo alimentan con el
mismo contrato:

| Puerta | Ruta | Autenticación | Quién |
|---|---|---|---|
| API de integraciones (nueva) | `/api/integraciones/v1` | OAuth2 client credentials → JWT ES256 del ERP, 15 min | Sistemas externos |
| Canal digital (021, existente) | `/api/canal/v1/service-payments` | JWT ES256 del satélite, 60 s, `jti` de un uso | App del asociado |

Ajuste frente al plan preliminar: la app de la 021 **no** recibe un `client_secret`. Ya tiene una puerta firmada y de
un solo uso; darle otro secreto sería duplicar la confianza. Entra por el canal con el mismo DTO y queda registrada
como cliente de tipo `Canal` (configuración, política, tablero), así el procesamiento es uno solo.

Lo que **no cambia de forma**: Comercial factura como siempre (`SaveInventoryDraftCommand` +
`ConfirmInventoryDocumentCommand`), el cargo de servicio nace por `VentasDeServiciosDeVehiculo`, el aviso sale por
`EmisionDeSolicitudDeConector` y el conector de la 020, la factura electrónica por la 023.

## 2. Estado actual leído (develop `fc1f2cfa`)

- `VentasDeServiciosDeVehiculo` (`Application/Transport/Sales`) resuelve placa/lateral/número interno y externo
  «lateral/placa»; al confirmar la venta crea un cargo `ChargeOrigin.Sale` por línea, reparte lo pagado de contado y
  avisa al cargo cubierto vía `EmisionDeSolicitudDeConector` (gobernado por `Transporte.AvisoAlSistemaExterno`).
- `FacturadorDeVehiculo` es el molde de «Transporte factura por Comercial» (`ElTransporteFacturaPorComercial`): borrador,
  pagos, confirmación, `ExternalReference` con prefijo. **Su contado exige sesión de caja abierta del usuario**
  (`SesionDeCajaAbiertaAsync`): un proceso no tiene caja → ver R2.
- Mensajería: `EmisorDeMensajes` y `COR_IntegrationMessages` son la bandeja **de salida** entre módulos; la cola
  `erp.integracion` despierta a sus consumidores; `TopeDeIntentos`, `erp.muertos`, `/admin/mensajes-muertos`.
- Canal: `CanalServicioAuthentication` (esquema por ruta «ErpOCanal», `PeticionDelCanal.EsRutaDelCanal`), molde para
  el esquema nuevo. `RegisterChannelPaymentCommand` es el molde de «un pago aprobado nunca se rechaza».
- Salida HTTP: `EjecutorHttpDeConector` + `GuardaDeDireccion` (ExternalChannels). Credenciales cifradas:
  `AlmacenDeCredencialesDeConector` (DataProtection).
- Administración: `/admin/conectores`, `/admin/participantes-de-integracion`, `/admin/mensajes-muertos`,
  maestro `/saas/conectores`, módulos por cooperativa `ADM_TenantModules` + `FiltroDeModuloHabilitado`.

## 3. Diseño

### 3.1 Modelo de datos (migración par aditiva, PostgreSQL y SQL Server)

Base administrativa:

- **`ADM_InboundClientIndex`** (`ClientId` varchar(40) único, `TenantPublicId`, `IsActive`): para validar el token
  **antes** de saber la cooperativa. Sin secretos.

Base de la cooperativa:

- **`COR_InboundClients`**: `PublicId`, `ClientId`, `Name`, `Kind` (`Externo`|`Canal`), `Status`
  (`Activo`|`Pausado`), `Scopes` (máscara), `AllowedIps` (texto, CIDR separados), `RateLimitPerMinute`,
  `NoticePolicy` (`Nunca`|`Siempre`|`SegunLaPeticion`), `PaymentMeansId` (medio sin arqueo; su cuenta es la puente, research R2),
  `WebhookUrl`, `WebhookSecretProtected` (DataProtection), `WebhookEvents` (máscara), auditoría y baja lógica.
- **`COR_InboundClientSecrets`**: `ClientId` FK, `Hash`, `Salt`, `Prefix` (6 primeros, para reconocerlo), `CreatedAt`,
  `ExpiresAt` (nulo = vigente), `RevokedAt`. Máximo dos vivos.
- **`COR_InboundServiceMappings`**: `ClientId` FK, `ExternalCode` (varchar 40), `TransportServiceId`; único
  (cliente, código) entre vivos.
- **`COR_InboundTransactions`**: `PublicId`, `ClientId` FK, `ExternalTransactionId` (64), `Kind` (`PagoDeServicio`),
  `Status`, `StatusReason` (código + texto), `PayloadJson`, `PayloadSha256`, `ReceivedAt`, `Attempts`,
  `NextAttemptAt`, `LockedUntil` (arrendamiento del procesador), `SalesDocumentPublicId`, `ServiceChargePublicId`,
  `Notice` (`Pendiente`|`Avisado`|`SinAviso` + motivo), `CorrectionJson` (vehículo/servicio corregidos), auditoría.
  Único (`ClientId`, `ExternalTransactionId`). Índice (`Status`, `NextAttemptAt`).
- **`COR_InboundTransactionEvents`**: `Id` bigint, `TransactionId` FK, `At`, `Type` (`Recibido`, `Validacion`,
  `IntentoIniciado`, `IntentoTerminado`, `CambioDeEstado`, `Correccion`, `Reproceso`, `WebhookIntento`, `Aviso`),
  `FromStatus`, `ToStatus`, `Outcome`, `DurationMs`, `ErrorCode`, `Detail` (JSON, saneado), `ActorUserId` nulo,
  `IsPublic` (lo que ve el integrador). **Sólo anexar** (`IHechoInmutable`).
- **`COR_InboundWebhookDeliveries`**: `EventId` (Guid), `TransactionId`, `EventType`, `Status`, `Attempts`,
  `NextAttemptAt`, `LastHttpStatus`.

### 3.2 Autenticación (`Security/Integraciones`)

- Esquema `IntegracionesBearer`: JwtBearer ES256 con llave propia del ERP (`Integraciones:LlavePrivada`, `Kid`; dos
  `kid` vigentes para rotar), emisor `ingenia365-erp`, audiencia `ingenia365-integraciones`, ClockSkew 30 s. Claims:
  `sub` = clientId, `tid` = tenantPublicId, `scope`, `sv` (versión de seguridad del cliente).
- El selector de esquemas por ruta («ErpOCanal») suma la tercera rama: `/api/integraciones/v1` sólo acepta este
  esquema. `OnTokenValidated` comprueba cliente activo, módulo habilitado, `sv` vigente (pausar o rotar sube `sv`) e IP
  permitida. Prueba de arquitectura: ningún endpoint fuera del grupo acepta el esquema, y el grupo no acepta otro.
- `/token`: busca `ADM_InboundClientIndex`, resuelve la cooperativa con `IEjecutorEnCooperativa`, verifica la huella
  en tiempo constante contra los secretos vivos. Limitador por cliente e IP (10 fallos/5 min → 429).
- Límite de peticiones por cliente (`RateLimiter` particionado por `sub`).

### 3.3 Recepción

`RegisterInboundServicePaymentCommand(clientId, transactionId, cuerpoCrudo, metadatos)`:
validación de forma (FluentValidation, 422), huella, búsqueda por (cliente, transactionId) → 200/409, alta +
evento `Recibido` en **un** `SaveChangesAsync`, señal a `erp.integracion.entrada` **después** del guardado. La puerta del
canal llama al mismo comando con el cliente `Canal` de la cooperativa.

### 3.4 Procesador

`ProcesadorDeTransaccionesEntrantes` (consumidor de la cola + barrido cada minuto por `NextAttemptAt`, arrendamiento
`LockedUntil` para que dos réplicas no tomen la misma):

1. `Procesando` + evento `IntentoIniciado`.
2. Resolver vehículo (la regla del POS, extraída a `ResolucionDeVehiculo` y usada por los dos) y servicio (equivalencia).
   Falla de negocio → `EnRevision` (motivo), fin.
3. ¿Ya existe venta con `ExternalReference = INT:{clientId}:{transactionId}`? Sí → sólo enlaza. No → borrador +
   pago + confirmación (molde `FacturadorDeVehiculo`), cliente según D-01, medio del cliente.
4. Cargo pagado: nace por `VentasDeServiciosDeVehiculo`; el aviso pasa por `DecisionDeAvisoEntrante` (§3.5).
5. `Facturado`, `Notice`, evento, webhook encolado.
6. Excepción transitoria → `Reintentando` con `NextAttemptAt`; agotado → `Detenido` + entrada en mensajes muertos.

### 3.5 Decisión del aviso

`DecisionDeAvisoEntrante.Decidir(avisoEncendido, politicaDelCliente, pedidoEnLaPeticion)` es **pura** y la única. La
venta lleva en su contexto la decisión y `VentasDeServiciosDeVehiculo` se la pasa a `EmisionDeSolicitudDeConector`,
que ya sabe no avisar con motivo; se agrega el motivo `IntegracionSinAviso`.

### 3.6 Webhooks

`DespachadorDeWebhooks` (mismo patrón cola + barrido) firma con el secreto descifrado y sale por
`EjecutorHttpDeConector`. Esperas 1, 5, 30 min, 2, 6, 12, 24 h; después `Fallido` (visible en el tablero, reenvío a
mano).

### 3.7 Pantallas (Shared)

`IntegracionesEntrada.razor` (clientes, detalle con pestañas Credenciales / Servicios / Pago / Aviso / Webhook),
`TransaccionesEntrantes.razor` (tablero + detalle con línea de tiempo, corregir, reprocesar), pestaña en el maestro
`/saas/modulos` ya existente. Menú bajo Administración → Integraciones.

## 4. Riesgos e investigación (se cierran en I0)

- **R1 Impuestos**: el valor recibido es lo pagado; si el producto tiene IVA, el precio de la línea se calcula
  hacia atrás (`PrecioDigitadoEnLaVenta` ya admite precio con impuestos incluidos; confirmar).
- **R2 Contado sin caja**: `FacturadorDeVehiculo` pide sesión de caja para el efectivo. El medio «Recaudo por
  integración» debe ser **no efectivo** contra la cuenta puente (como banco/convenio); verificar que la confirmación
  de venta lo acepte sin sesión; si no, permitirlo por clase de medio, nunca por excepción de proceso.
- **R3 Actor**: la venta la confirma un proceso. Revisar que `IActorActual` y la auditoría admitan «Proceso de
  integración» (la bandeja ya lo hace con `OriginActorKind = Process`).
- **R4 Facturación electrónica**: la venta sin persona en el POS debe emitir por la 023 asíncrona; el consumidor final
  requiere tope de UVT (si se supera, va a `EnRevision` pidiendo pagador).
- **R5 Doble venta**: un servicio vendido por integración y también facturado en la corrida mensual del mismo
  período. La regla: la corrida mensual **ya resta** los cargos no anulados del período (`CalculoDeCargosDelPeriodo`),
  así que no lo vuelve a cobrar. Confirmar con caso de prueba.

## 5. Constitución

Principio IV (una base por cooperativa; el índice de clientes es lo único en la administrativa, sin datos de
negocio), V (el pagador es persona del maestro cuando se identifica), VI (afuera sólo `PublicId` y el
`transactionId` del integrador), XI (eventos inmutables, la corrección no reescribe lo recibido), XII (migración
aditiva). Repositorio público: ejemplos genéricos, ninguna URL ni credencial real.

## 6. Entregas

- **I0** Investigación R1–R5 (lectura y pruebas cortas), sin código de producción.
- **I1** Plataforma: tablas, clientes, secretos, token, esquema, recepción, consulta, registro, permisos, módulo.
- **I2** Procesador: cola, barrido, venta, cargo, decisión de aviso, reintentos, revisión, mensajes muertos.
- **I3** Pantallas de administración y tablero.
- **I4** Webhooks firmados.
- **I5** Puerta del canal (021) y su lado en el satélite y la PWA (pagar radio/app).
- **I6** Manual del integrador, `CLAUDE.md`, pruebas de integración al final (una sola vez), PR.
