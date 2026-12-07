# 033 — Integraciones de entrada: pagos de servicios recibidos de sistemas externos

**Rama**: `033-integraciones-de-entrada` · **Creada**: 2026-12-03 · **Estado**: especificada, espera OK para construir
**Base**: Transporte (020: servicios por vehículo, cargos, aviso al sistema externo), Comercial (012: venta y factura),
canal digital (021: API de servicio y app del asociado), bandeja de integración y mensajería (012, 023).

**Entrada** (dueño, 2026-12-03): dos fuentes externas avisan que se pagaron servicios que hay que facturar (en una
cooperativa de transporte: radio y aplicación). (1) El mismo sistema externo que hoy recibe el aviso de activación
puede enviarnos los pagos desde su aplicación; el ERP factura con lo que llega y, según un parámetro interno —que manda—
o uno que llega en la petición, avisa o no al sistema externo. (2) La app web/móvil propia (la de la 021) también
avisa por su canal digital. El medio debe tener colas, webhook al integrador y consulta del estado por identificador y
endpoint; reintentos y registro detallado de todo lo que llega, cada intento, cada procesamiento y cada cambio de
estado; autenticación segura, habilitada desde una opción de administración de integraciones junto a lo que ya existe.

**Decisiones del dueño (2026-12-03, aceptó las recomendaciones del plan preliminar)**:

- **D-01** El documento es **factura de venta** (electrónica si la cooperativa emite) a nombre del **propietario del
  vehículo**; para un vehículo externo, a nombre del pagador que llega por documento, o consumidor final si no llega.
- **D-02** El dinero entra por un **medio de pago «Recaudo por integración»** contra una **cuenta puente por cliente**
  de integración, que se concilia cuando el integrador consigna.
- **D-03** Vehículo o servicio desconocido, dato errado: la transacción queda **En revisión** y se corrige en pantalla;
  **nunca se rechaza** un pago que ya se cobró afuera.
- **D-04** Anulaciones desde el integrador **fuera** de esta versión: se anula en el ERP como hoy.
- **D-05** «Nuestra app» es la **app del asociado de la 021** (PWA + servicio satélite).

## Problema

Hoy el ERP sólo **envía**: cuando un cargo de servicio queda pagado avisa al sistema externo (020). Si el pago ocurre
afuera —en la app del proveedor del servicio o en nuestra app— no hay forma de que el ERP se entere: alguien tiene que
digitar la venta en el POS con la placa o el lateral. No existe una puerta de entrada autenticada para terceros, ni
registro de lo recibido, ni manera de que el integrador sepa si su pago ya se facturó.

## Historias

- **H1 (P1)** Como integrador, envío un pago de servicio con mi identificador de transacción y recibo de inmediato un
  acuse con el estado `Recibido`; si lo reenvío, no se factura dos veces.
- **H2 (P1)** Como cooperativa, cada pago recibido se convierte en una factura de venta pagada, con su cargo de
  servicio pagado, sin que nadie digite.
- **H3 (P1)** Como integrador, consulto el estado de mi transacción por su identificador y veo la factura, su estado
  ante la DIAN, el aviso y la línea de tiempo.
- **H4 (P2)** Como integrador, recibo un webhook firmado cuando mi transacción se factura, queda en revisión o se
  detiene.
- **H5 (P1)** Como administrador, creo y pauso clientes de integración, roto sus secretos, decido qué servicios y
  medios usa y si se le avisa de vuelta, y veo el tablero de lo recibido con su línea de tiempo.
- **H6 (P1)** Como administrador, corrijo una transacción en revisión (asigno vehículo o servicio) y la reproceso.
- **H7 (P2)** Como asociado, pago radio o aplicación desde la app de la cooperativa y el ERP lo factura igual.
- **H8 (P1)** Como maestro, habilito «Integraciones de entrada» por cooperativa.

## Requisitos

### Puerta y autenticación

- **FR-001** Módulo `INT` («Integraciones de entrada») habilitable por el maestro por cooperativa (`ADM_TenantModules`);
  apagado, `/token` no emite (`invalid_client`), las demás rutas responden 403 `Module.NotEnabled` y no se ve el menú.
- **FR-002** Cliente de integración por cooperativa: nombre, estado (activo/pausado), permisos (`pagos:registrar`,
  `transacciones:consultar`), IP permitidas (opcional), límite de peticiones por minuto, política de aviso, webhook.
  El `client_id` es público y único en la plataforma (índice en la base administrativa).
- **FR-003** `POST /api/integraciones/v1/token` (OAuth2 *client credentials*, `client_secret_post` o Basic) entrega un
  token de 15 minutos firmado por el ERP, con la cooperativa, el cliente y los permisos. Credenciales inválidas: 401
  con `invalid_client` sin decir cuál falló. Intentos fallidos limitados por cliente e IP.
- **FR-004** El secreto se genera en el ERP (32 bytes aleatorios), se muestra **una vez**, se guarda sólo su huella
  (SHA-256 con sal: con 256 bits de azar un hash lento no agrega) y admite **dos vigentes** para rotar; el viejo se retira a mano o vence a los 30 días.
- **FR-005** Un token de integración sólo sirve en `/api/integraciones/v1`; el JWT de una persona y el del canal no
  sirven ahí. Cliente pausado o módulo apagado invalidan tokens ya emitidos en la siguiente petición.
- **FR-006** La app de la 021 entra por su API de servicio (`/api/canal/v1`, ES256 ya existente) con el **mismo
  contrato** de pago; se registra como cliente de integración de tipo `Canal` (sin secreto) para tener su
  configuración, política y tablero como cualquier otro.

### Recepción

- **FR-010** `POST /pagos-de-servicio` con `transactionId` (obligatorio, ≤ 64 `[A-Za-z0-9._:-]`, único por cliente),
  vehículo (placa, lateral o número interno; placa adicional si es externo), código de servicio del integrador, valor,
  fecha y hora del pago, referencia y medio del integrador, pagador opcional (tipo y número de documento, nombre),
  `notificarSistemaExterno` opcional y observación.
- **FR-011** Se guarda **antes de responder**: transacción, cuerpo exacto con su SHA-256 y evento `Recibido`. Responde
  **202** con `transactionId`, estado y enlace de consulta. Cuerpo mayor a 64 KB: 413; JSON ilegible: 400 con el sobre
  `Request.BodyInvalid`; campo obligatorio faltante: 400 `Validation.Invalid`.
- **FR-012** Idempotencia por (cliente, `transactionId`): misma huella devuelve 200 con el estado actual; huella
  distinta, 409 `Integracion.TransaccionConOtroContenido`.
- **FR-013** Lo recibido se procesa en segundo plano: una señal por la cola `erp.integracion.entrada` y un barrido que
  recoge lo que la señal no despertó (la base es la verdad, como la 023).

### Procesamiento

- **FR-020** Estados: `Recibido` → `Procesando` → `Facturado` → (`Avisado` | `SinAviso`); desvíos `EnRevision`,
  `Reintentando`, `Detenido`. Ningún estado se borra; cada paso es un evento.
- **FR-021** Validación de negocio: el vehículo se resuelve con la misma regla del POS (`VentasDeServiciosDeVehiculo`:
  placa, lateral o número interno entre los no retirados; externo con lateral y placa); el servicio por la
  **equivalencia** del cliente (código del integrador → servicio de Transporte); el valor > 0. Lo que no cuadra va a
  `EnRevision` con el motivo, sin factura.
- **FR-022** Factura: una venta de Comercial por transacción, una línea por servicio con la referencia del vehículo,
  precio = valor recibido (impuestos incluidos según el producto), cliente según D-01, pagada de contado con el medio
  del cliente (D-02), **sin sesión de caja**. Nace el cargo de servicio pagado (020) por el camino de siempre. La
  referencia externa de la venta es `INT:{clientId}:{transactionId}`: un segundo intento encuentra la venta y no crea
  otra.
- **FR-023** Fallas transitorias (base, concurrencia, emisor de factura caído) pasan a `Reintentando` con espera
  creciente (30 s, 2, 10, 30 min, 2 h…) hasta `IntegracionEntrada.TopeDeIntentos` (por defecto 8); agotadas, `Detenido`
  y aparece en Mensajes muertos con alerta.
- **FR-024** Corregir y reprocesar: en `EnRevision` el administrador elige vehículo o servicio (queda la corrección y
  quién la hizo como evento; el cuerpo original no cambia) y reprocesa. `Detenido` se reintenta a mano. Ambas con
  permiso propio.
- **FR-025** La factura electrónica se emite como cualquier venta (023, asíncrona); su estado se refleja en la
  consulta, no detiene la transacción.

### Aviso al sistema externo (lo interno manda)

- **FR-030** Decisión: (1) `Transporte.AvisoAlSistemaExterno` apagado → no se avisa; (2) encendido → política del
  cliente: `Nunca` | `Siempre` | `SegunLaPeticion`; (3) sólo con `SegunLaPeticion` cuenta `notificarSistemaExterno`
  (ausente = no). Por defecto `Nunca`.
- **FR-031** El cargo guarda por qué no se avisó (`IntegracionSinAviso`), como hoy `NoticeOff`. Si se avisa, el envío
  usa el conector y el tablero `/transporte/envios` de la 020 sin cambios.

### Consulta y webhook

- **FR-040** `GET /transacciones/{transactionId}`: estado, motivo, factura (número, estado DIAN, CUFE si lo hay), cargo,
  aviso (estado del envío del conector) y línea de tiempo (eventos públicos).
- **FR-041** `GET /transacciones?desde=&hasta=&estado=&pagina=`: lista paginada (máx. 200) para conciliar.
- **FR-042** Webhook por cliente (URL https y secreto propio): eventos `transaccion.facturada`,
  `transaccion.en_revision`, `transaccion.detenida`, `transaccion.avisada`. Firma
  `X-Ingenia-Signature: t={unix},v1={hex(HMAC-SHA256(secreto, t + "." + cuerpo))}`, `X-Ingenia-Event-Id` único. Se
  acepta con 2xx en ≤ 10 s; si no, reintento con espera creciente hasta 24 h. Cada intento es un evento.
- **FR-043** El webhook sale por `EjecutorHttpDeConector` (guarda de direcciones: nada a redes privadas, circuito).

### Registro

- **FR-050** `COR_InboundTransactionEvents`, sólo anexar: llegada (IP, agente, cabeceras sin `Authorization`),
  validación, cada intento (inicio, duración, resultado, error y su clase), cada cambio de estado (de → a, quién),
  corrección, reproceso y webhook (URL, código, duración). Nunca guarda secretos ni tokens.
- **FR-051** Auditoría encadenada con módulo `Integration`: cliente creado/pausado/secreto rotado, corrección,
  reproceso. Logs estructurados con `transactionId` y `clientId`; métricas Prometheus de recibidas, procesadas,
  en revisión, detenidas, latencia.

### Administración

- **FR-060** Pantalla `/admin/integraciones-entrada` (pestaña junto a Conectores): clientes, secreto (mostrar una vez,
  rotar, retirar), equivalencias de servicio, medio de pago y cuenta puente, política de aviso, webhook (URL, secreto,
  «Enviar prueba»), IP y límite.
- **FR-061** Tablero `/admin/integraciones-entrada/transacciones`: filtros (cliente, estado, fecha, placa, transacción),
  detalle con línea de tiempo, cuerpo recibido (sin datos sensibles extra), corregir, reprocesar, reenviar webhook.
- **FR-062** Permisos: `Integration.Inbound.View`, `.ManageClients`, `.Reprocess`. Toda pantalla con
  `IndicadorDeCarga`.
- **FR-063** Parámetros por cooperativa (con vigencia): `IntegracionEntrada.TopeDeIntentos`,
  `IntegracionEntrada.DiasDeRetencionDelCuerpo` (por defecto 400), `IntegracionEntrada.TipoDeDocumentoDeVenta`.

## Fuera de alcance

Anulación desde el integrador (D-04); otros tipos de pago que no sean servicios de vehículo (el modelo los admite como
`Kind` nuevo); pagos de obligaciones de Cartera por esta API (la 021 ya los tiene).

## Criterios de éxito

- **SC-001** Un pago válido queda facturado y pagado en menos de 1 minuto con la cola viva, y en menos de 5 con la cola
  caída (barrido).
- **SC-002** 100 reenvíos del mismo `transactionId` producen una sola factura.
- **SC-003** Toda transacción tiene línea de tiempo completa desde la llegada hasta su estado final.
- **SC-004** Ningún secreto, token ni cabecera de autorización aparece en tablas, logs ni pantallas.
- **SC-005** Con `AvisoAlSistemaExterno` apagado ninguna transacción avisa, diga lo que diga la petición.
