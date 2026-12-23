# Integraciones de entrada

> Historia movida **tal cual** desde `CLAUDE.md` el 2026-12-12 (feature 036, etapa 2): el texto es el que tenía la guía raíz,
> con sus fechas y su estado de entonces. Sólo son nuevos este aviso y los títulos. Índice: [README.md](README.md).

## Integraciones de entrada (feature 033)

- **Integraciones de entrada (feature 033, rama `033-integraciones-de-entrada`, I0–I6, 2026-12-05; sin merge ni despliegue)**: un sistema
  externo o la app del asociado (021) avisan que se pagó un servicio de un vehículo (radio, app…) y el ERP lo **factura** o lo **recauda**, con el
  medio de pago que la cooperativa definió para conciliar. Módulo habilitable `INT` (`ModulosHabilitables.IntegracionesEntrada`).
  - **La puerta**: `POST /api/integraciones/v1/token` (OAuth2 *client credentials*, secreto en el cuerpo o Basic) da un JWT ES256 propio de
    15 min (`Integraciones:LlavePrivada`; fuera de producción, llave efímera) con cliente, cooperativa y permisos (`pagos:registrar`,
    `transacciones:consultar`). Sólo sirve en `/api/integraciones/v1` y cada petición confirma cliente activo, versión de seguridad, IP y
    módulo (`LaPuertaDeIntegracionesEsExclusiva`). El cliente vive en la base administrativa (`ADM_IntegrationClients`, `ADM_IntegrationClientSecrets`); su secreto es de 32 bytes, se
    muestra una vez, se guarda sólo su huella y admite dos vivos para rotar.
  - **Recibir no es procesar**: `POST /pagos-de-servicio` guarda la transacción, el cuerpo y su huella antes de responder 202 (`COR_InboundTransactions`,
    eventos sólo de anexar en `COR_InboundTransactionEvents`, nunca secretos ni tokens). Idempotencia por cliente y `transactionId` sobre la forma
    canónica: igual, 200; distinto, 409 `Integracion.Transaccion.Conflict`. Lo procesa `ProcessInboundTransactionCommand` por la cola
    `erp.integracion.entrada` y el barrido `BarridoDeEntradas` (`Integraciones:Procesador`), con arrendamiento por fila.
  - **Dos tipos de registro** (decisión del dueño del 2026-12-03): **Facturación** —una venta de Comercial con `ExternalReference INT:{transacción}`,
    el vehículo por la misma puerta del POS (`IReferenciaDeLineaDeVenta`), el servicio por la equivalencia del cliente, pagada con su medio y sin
    caja— y **Recaudo** —un recibo de Recaudo a un concepto vario por `AplicacionNoInteractiva`, con el medio de recaudo del cliente, sin factura ni
    aviso—. Cada cliente admite uno o los dos (`TiposAdmitidos`; el externo, de fábrica, sólo facturación).
  - **La factura la firma una persona** (decisión del dueño del 2026-12-05): Comercial exige `SEC_Users.Id` y el proceso no tiene usuario, así que
    cada cliente tiene su **responsable** (`COR_InboundClients.ResponsibleUserId`) y el intento de facturación corre con su actor
    («Proceso de integración en nombre de …», por `ContextoAmbiental`); sin responsable, `EnRevision` con `Integracion.ClienteSinResponsable`. El
    medio del cliente debe ser **sin arqueo** (`Integracion.MedioNoAdmitido`). El token se revalida en **cada** petición, sin caché: pausar corta ya.
  - **Nada se rechaza**: lo que no cuadra queda `EnRevision` con su motivo y una persona lo corrige (el cuerpo no cambia; la corrección es un evento) y
    lo reprocesa; las fallas transitorias reintentan hasta `Integracion.TopeDeIntentos` y luego `Detenido`, en Mensajes muertos con alerta.
  - **Lo interno manda en el aviso**: `Transporte.AvisoAlSistemaExterno` apagado, no se avisa; encendido, la política del cliente (`Nunca` de fábrica,
    `Siempre`, `SegunLaPeticion` con `notificarSistemaExterno`). La decide `DecisionDeAvisoEntrante` (pura) y el cargo guarda el motivo
    (`ChargeReviewFlag.NoticeByIntegration`).
  - **Webhook** por cliente, firmado `X-Ingenia-Signature: t=…,v1=hex(HMAC-SHA256(secreto, t + "." + cuerpo))` con su propio secreto (cifrado con
    DataProtection), por `EjecutorHttpDeConector`, ocho intentos hasta 24 h y reenvío a mano. Eventos facturada, aplicada, en revisión, detenida y
    avisada. Es un aviso: la verdad es la consulta (`GET /transacciones/{id}` y la lista).
  - **La app (021)**: el cliente `Canal` lo crea el ERP solo; la API de servicio suma `service-catalog`, `service-payments`, `service-payment-notices`
    (un registro por renglón, `{referencia}-{n}`, claves `SERVICE:{F|R}:{código}:{vehículo}`) y `service-payments/{id}`; el destino de pasarela es el
    concepto publicado `VehicleService`. El satélite hace un intento sólo de servicios y la PWA la pantalla `/cooperativa/servicios`. La conciliación
    de la pasarela arma los mismos registros (`RegistrosDelPagoDelCanal`): nada se registra dos veces.
    Desde el 2026-12-16 (decisión del dueño) el asociado **no escribe el valor de un servicio facturable**: es el pactado de la suscripción o el de
    Comercial con impuestos (`PrecioDeServicioDelCanal`); sin precio, `Canal.Pago.SinPrecio`. El cliente `Canal` nace al publicar el concepto.
    **Combos** (decisión del dueño, mismo día): la promoción «Precio de paquete» de Comercial se ofrece en la app y se aplica sola; es un renglón
    `SERVICE:F:APP+RADIO:{vehículo}`, un registro y una factura con una línea por servicio (`CombosDeServicios`). Los centavos del redondeo contra
    lo ya cobrado los ajusta `PedidoDePrecificacion.TotalCobrado`, que sólo pone el servidor.
  - Pantallas `/admin/integraciones-entrada` y `/admin/integraciones-entrada/transacciones`; permisos `Integration.Inbound.View`, `.ManageClients`,
    `.Reprocess`. Migraciones aditivas `IntegracionesDeEntradaAdmin` (admin) e `IntegracionesDeEntrada` (cooperativa). Manual del integrador y de la
    cooperativa: `docs/manual/integraciones-de-entrada.md`; contrato `specs/033-integraciones-de-entrada/contracts/api-integraciones.md`.
