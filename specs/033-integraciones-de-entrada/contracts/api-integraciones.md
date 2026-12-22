# Contrato — API de integraciones de entrada v1

Base: `https://{host-del-erp}/api/integraciones/v1`. JSON UTF-8, fechas ISO 8601 con zona, valores en pesos con hasta
2 decimales. Errores con el sobre del ERP (`code`, `message`, `data`). Ejemplos genéricos.

## 1. Token

```http
POST /token
Content-Type: application/x-www-form-urlencoded

grant_type=client_credentials&client_id=cli_ab12cd34&client_secret=…&scope=pagos:registrar transacciones:consultar
```

`200` → `{ "access_token": "eyJ…", "token_type": "Bearer", "expires_in": 900, "scope": "pagos:registrar transacciones:consultar" }`
`401` → `{ "error": "invalid_client" }` · `429` demasiados fallos.

## 2. Registrar un pago de servicio

```http
POST /pagos-de-servicio
Authorization: Bearer eyJ…
Content-Type: application/json

{
  "transactionId": "APP-2026-000123",
  "vehiculo": { "referencia": "ABC123", "placaExterno": null },
  "servicio": "RADIO",
  "valor": 85000,
  "pagadoEn": "2026-12-03T10:15:00-05:00",
  "medio": { "codigo": "PSE", "referencia": "PSE-998877" },
  "pagador": { "tipoDocumento": "CC", "numero": "1000000000", "nombre": "Persona Ejemplo" },
  "notificarSistemaExterno": false,
  "observacion": "Mensualidad diciembre",
  "tipo": "Facturacion"
}
```

- `tipo` (I5): `Facturacion` (o ausente) o `Recaudo`. Cada cliente admite uno o los dos (`TiposAdmitidos`); uno que no admite
  responde `Integracion.TipoNoAdmitido`.
  - **Facturación**: se factura por Comercial a la equivalencia del servicio, con el medio de pago del cliente. Exige el vehículo.
  - **Recaudo**: no factura. Hace un recibo de Recaudo al **concepto vario** de la equivalencia de recaudo (o al de igual
    código), con el **medio de recaudo** del cliente (o el de facturación si no tiene), para conciliar luego. La persona del
    recibo es el propietario del vehículo del parque o, si no hay vehículo, el pagador por su documento. Exige el vehículo o
    `pagador.numero`. No avisa al sistema externo (`aviso.motivo = PorRecaudo`).

- `vehiculo.referencia`: placa, lateral o número interno. Un externo manda su lateral en `referencia` y su placa en
  `placaExterno`.
- `servicio`: el código del integrador; la cooperativa lo liga a su servicio.
- `notificarSistemaExterno`: sólo cuenta si la cooperativa dejó la política `SegunLaPeticion` y tiene el aviso
  encendido.

`202` (nuevo) / `200` (ya existía con el mismo contenido):

```json
{ "transactionId": "APP-2026-000123", "estado": "Recibido", "consulta": "/api/integraciones/v1/transacciones/APP-2026-000123" }
```

`409 Integracion.Transaccion.Conflict` · `400 Validation.Invalid` (campos, con el detalle) · `400 Request.BodyInvalid` (JSON ilegible) ·
`413 Request.BodyTooLarge` (> 64 KB) · `403 Integracion.Alcance.Forbidden` (el token no trae el permiso) · `403 Module.NotEnabled` ·
`429 Integracion.Limite` (peticiones por minuto del cliente).

La idempotencia compara la **forma canónica** del pago (los mismos campos con los mismos valores), no los bytes: un reintento con otros
espacios u otro orden de propiedades es el mismo pago.

## 3. Consultar

`GET /transacciones/{transactionId}` →

```json
{
  "transactionId": "APP-2026-000123",
  "estado": "Facturado",
  "motivo": null,
  "recibidoEn": "2026-12-03T10:15:02-05:00",
  "factura": { "numero": "FE-1234", "estadoDian": "Aceptada", "cufe": "…" },
  "aviso": { "estado": "SinAviso", "motivo": "PoliticaDelCliente" },
  "eventos": [
    { "en": "2026-12-03T10:15:02-05:00", "tipo": "Recibido" },
    { "en": "2026-12-03T10:15:03-05:00", "tipo": "CambioDeEstado", "de": "Recibido", "a": "Procesando" },
    { "en": "2026-12-03T10:15:04-05:00", "tipo": "CambioDeEstado", "de": "Procesando", "a": "Facturado" }
  ]
}
```

`GET /transacciones?desde=2026-12-01&hasta=2026-12-03&estado=EnRevision&pagina=1&tamano=100` → `{ items: [...], total }`.
`desde` y `hasta` se leen en hora de Colombia si no traen zona; una fecha sola en `hasta` incluye todo ese día.

La consulta trae `tipo` y, en recaudo, `recibo` (número y `PublicId`) en lugar de `factura`.

Estados: `Recibido`, `Procesando`, `Reintentando`, `EnRevision`, `Facturado`, `Aplicado` (recaudo), `Detenido`. Aviso: `Pendiente`,
`Avisado`, `SinAviso`, `Rechazado` (el sistema externo no lo aceptó; se resuelve en la cooperativa).

## 4. Webhook

```http
POST {url del integrador}
Content-Type: application/json
X-Ingenia-Event-Id: 6f1c…
X-Ingenia-Signature: t=1764774904,v1=5d41402abc4b2a76b9719d911017c592…

{ "evento": "transaccion.facturada", "transactionId": "APP-2026-000123", "estado": "Facturado", "en": "…", "consulta": "…" }
```

Verificación: `v1 == hex(HMAC_SHA256(secreto, t + "." + cuerpoCrudo))` y `|ahora − t| ≤ 300 s`; descartar `Event-Id`
repetidos. Responder 2xx en ≤ 10 s. Eventos: `transaccion.facturada`, `transaccion.en_revision`,
`transaccion.detenida`, `transaccion.avisada`, `transaccion.aplicada` (recaudo; el cuerpo lleva `recibo`). El webhook avisa; la verdad es la consulta.

## 5. Canal digital (021)

Rutas de la API de servicio (`/api/canal/v1/tenants/{t}/people/{persona}/…`, token ES256 del satélite, `sub` = cooperativa).
El cliente es el de tipo `Canal` de la cooperativa: lo crea el ERP al publicar el concepto «Servicios del vehículo», sin secretos, con los dos tipos y sin medio
de pago (hasta configurarlo, lo que llega queda en revisión).

- `GET …/service-catalog`: los vehículos vivos de la persona (placa, número interno, lateral y el precio de cada
  servicio de facturación: el pactado de la suscripción o, desde el 2026-12-16, el de Comercial con impuestos; sin precio no se paga;
  y `combos: [{ codigo, nombre, codigos, precioNormal, precio }]`, las promociones «Precio de paquete» de esos servicios), los servicios y conceptos del cliente `Canal` (código, tipo, nombre, máximo) y el **destino** de pasarela
  del concepto publicado «Servicios del vehículo» (`ConceptKind.VehicleService`; nulo = no se pagan en la app).
- `POST …/service-payments`: el cuerpo de §2; el pagador lo pone el ERP con la persona.
- `POST …/service-payment-notices`: el aviso de un pago **aprobado** por la pasarela,
  `{ reference, total, approvedAt, authorization, items: [{ conceptKey, amount }] }`, con claves
  `SERVICE:{F|R}:{código}:{vehículo}`. Un combo es un solo renglón con sus códigos unidos por `+` (`SERVICE:F:APP+RADIO:ABC123`):
  un registro y una factura con una línea por servicio. El ERP arma **un registro por renglón** (`{reference}-{n}`, facturación o recaudo según la
  clave) y devuelve la lista de acuses. Repetirlo devuelve los mismos.
- `GET …/service-payments/{transactionId}`: la consulta de §3, sólo si el registro es de esa persona.

Un pago de servicios en la app es un intento **aparte** de créditos, aportes y facturas (`Canal.Pago.ServiciosAparte`). La
conciliación del archivo de la pasarela arma los mismos registros desde el intento (`RegistrosDelPagoDelCanal`): si el aviso no
llegó, los agrega; la línea queda aplicada sin recibo de Recaudo, porque el dinero ya entra por los registros.
