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
  "observacion": "Mensualidad diciembre"
}
```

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

Estados: `Recibido`, `Procesando`, `Reintentando`, `EnRevision`, `Facturado`, `Detenido`. Aviso: `Pendiente`,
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
`transaccion.detenida`, `transaccion.avisada`. El webhook avisa; la verdad es la consulta.

## 5. Canal digital (021)

`POST /api/canal/v1/service-payments` con el cuerpo de §2 y el token ES256 del satélite (`sub` = cooperativa). Las
respuestas son las mismas. El cliente es el de tipo `Canal` de la cooperativa.
