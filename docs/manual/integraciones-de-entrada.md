# Integraciones de entrada — manual del integrador y de la cooperativa

Feature 033. Un sistema externo (o la app del asociado, feature 021) avisa al ERP que se pagó un servicio de un vehículo
(radio, app…) y el ERP lo **factura** por Comercial o lo **recauda** por Recaudo, con el medio de pago que la cooperativa
definió para conciliar después. Contrato completo: `specs/033-integraciones-de-entrada/contracts/api-integraciones.md`.
Los ejemplos son genéricos.

## 1. Para la cooperativa: poner en marcha

1. **El maestro enciende el módulo** «Integraciones de entrada» (`INT`) para la cooperativa en `/saas/modulos`. Apagado, el
   token no se emite (`invalid_client`) y las demás rutas responden `403 Module.NotEnabled`.
2. **Administración → Integraciones de entrada** (`/admin/integraciones-entrada`, permiso `Integration.Inbound.ManageClients`):
   - **Crear el cliente**: nombre, permisos (`pagos:registrar`, `transacciones:consultar`), IP permitidas (opcional),
     límite de peticiones por minuto y **tipos admitidos** (facturación, recaudo o los dos; un sistema externo, de fábrica,
     sólo facturación).
   - **El secreto** se muestra **una sola vez** («Ya lo copié»). Se entrega al integrador por un canal seguro, nunca por
     correo abierto ni en el repositorio. Hay hasta **dos secretos vivos** para rotar: se crea el nuevo, el integrador lo
     cambia y se retira el viejo (o vence a los 30 días).
   - **Equivalencias**: cada código del integrador (`RADIO`, `APP`…) se liga a un servicio de Transporte (facturación) o a
     un concepto vario de Recaudo (recaudo).
   - **Medio de pago** (facturación) y **medio de recaudo** (recaudo; si falta, el de facturación). Es el que se concilia
     luego contra lo que el integrador deposita. Debe ser un medio **sin arqueo** (transferencia o recaudo, con su banco de
     destino): uno que se cuenta en caja no se admite. Sin medio, lo que llega queda **en revisión**.
   - **Persona responsable** (facturación): un usuario activo de la cooperativa. Las facturas se crean y confirman **a su
     nombre** —Comercial siempre registra quién factura y el proceso no tiene usuario propio— y la auditoría dice «Proceso de
     integración en nombre de …». Conviene que tenga permiso de ventas en la bodega de la política de facturación. Sin
     responsable, lo de facturación queda **en revisión** (`Integracion.ClienteSinResponsable`).
   - **Política de aviso** al sistema externo: `Nunca` (de fábrica), `Siempre` o `Según la petición`. **Manda primero el
     parámetro de la cooperativa** `Transporte.AvisoAlSistemaExterno`: apagado, no se avisa nunca. Con `Según la petición`
     cuenta `notificarSistemaExterno` del pago (ausente = no). El recaudo nunca avisa.
   - **Webhook** (opcional): URL `https`, eventos y su secreto de firma (también se ve una vez). «Enviar prueba» manda un
     evento de prueba firmado.
3. **El cliente del canal (021)** lo crea el ERP solo, al publicar el concepto «Servicios del vehículo» en
   **Canal → Conceptos** con su destino de pasarela: sin secretos, con los dos tipos y sin medio de pago. Si el concepto ya
   estaba publicado, basta con abrirlo y guardarlo. Después, en **Integraciones de entrada**, hay que ponerle las
   equivalencias, los medios y la persona responsable. Sin el concepto o sin equivalencias la app no ofrece servicios.

### Tablero de transacciones

`/admin/integraciones-entrada/transacciones` (permiso `Integration.Inbound.View`): filtros por cliente, estado, fecha, placa y
transacción; el detalle trae la **línea de tiempo** (llegada, validación, cada intento con su duración y error, cambios de
estado, correcciones, webhooks) y el cuerpo recibido. Con `Integration.Inbound.Reprocess`:

- **En revisión** (un dato no cuadra: vehículo, servicio, valor, pagador, medio): se corrige el vehículo o el servicio —el
  cuerpo original no cambia; la corrección queda como evento con quién la hizo— y se reprocesa.
- **Detenido** (se agotaron los intentos, `Integracion.TopeDeIntentos`): también aparece en **Mensajes muertos** con alerta;
  se reprocesa a mano.
- **Reenviar webhook** de una entrega fallida.

Nada se rechaza ni se borra: lo que no cuadra espera a una persona.

## 2. Para el integrador

Base: `https://{host-del-erp}/api/integraciones/v1`. JSON UTF-8, fechas ISO 8601 con zona, valores en pesos.

### 2.1 Token

```http
POST /token
Content-Type: application/x-www-form-urlencoded

grant_type=client_credentials&client_id=cli_ab12cd34&client_secret=…&scope=pagos:registrar transacciones:consultar
```

Responde `{ access_token, token_type: "Bearer", expires_in: 900, scope }`. El token dura **15 minutos**: pida uno nuevo
cuando venza (o al recibir 401), no uno por petición. También se admite el secreto por `Authorization: Basic`.
Credenciales malas: `401 invalid_client`, sin decir cuál falló; muchos fallos seguidos: `429`. El token sólo sirve en
`/api/integraciones/v1`, y deja de servir en la siguiente petición (en cualquier servidor) si la cooperativa pausa el cliente o
apaga el módulo.

### 2.2 Registrar un pago

```http
POST /pagos-de-servicio
Authorization: Bearer eyJ…
Content-Type: application/json

{
  "transactionId": "APP-2026-000123",
  "tipo": "Facturacion",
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

- `transactionId`: suyo, único por cliente, hasta 64 caracteres `[A-Za-z0-9._:-]`. Es la llave de idempotencia.
- `medio.referencia`: el número del pago, para conciliar. Si tiene forma de número de tarjeta (13 a 19 dígitos seguidos) no se guarda en la venta
  ni en el recibo: en su lugar queda el `transactionId` (o `INT-{n}` si también la tiene). El cuerpo recibido la conserva.
- `tipo`: `Facturacion` (o ausente) o `Recaudo`, si su cliente lo admite (si no, `Integracion.TipoNoAdmitido`).
- `vehiculo.referencia`: placa, lateral o número interno. Un vehículo de fuera del parque manda su lateral en `referencia` y
  su placa en `placaExterno`. En recaudo el vehículo es opcional si viene `pagador.numero`.
- El ERP **guarda antes de responder** y procesa en segundo plano: `202` con `{ transactionId, estado: "Recibido", consulta }`.

**Reintentos del integrador.** Ante un error de red o un 5xx, repita **la misma petición con el mismo `transactionId`**:

- mismo contenido → `200` con el estado actual (no se factura dos veces). Se compara la forma canónica, no los bytes: otro
  orden de propiedades u otros espacios son el mismo pago;
- otro contenido con el mismo `transactionId` → `409 Integracion.Transaccion.Conflict`. Use otro `transactionId`.

Otros errores: `400 Validation.Invalid` (con el detalle de los campos), `400 Request.BodyInvalid` (JSON ilegible),
`413` (más de 64 KB), `403 Integracion.Alcance.Forbidden` (el token no trae el permiso), `429 Integracion.Limite`
(peticiones por minuto; espere y repita).

### 2.3 Consultar

`GET /transacciones/{transactionId}` devuelve el estado, el motivo, la factura (número, estado DIAN, CUFE) o el recibo (en
recaudo), el aviso y la línea de tiempo. `GET /transacciones?desde=&hasta=&estado=&pagina=&tamano=` (hasta 200 por página)
sirve para conciliar.

| Estado | Qué significa |
|---|---|
| `Recibido`, `Procesando`, `Reintentando` | En curso; no haga nada. |
| `Facturado` | Facturado y pagado con el medio del cliente. La factura electrónica sigue su curso; su estado DIAN se ve aquí. |
| `Aplicado` | (Recaudo) recibo emitido. |
| `EnRevision` | Un dato no cuadra; la cooperativa lo corrige. No lo vuelva a mandar. |
| `Detenido` | Se agotaron los intentos; la cooperativa lo reprocesa. |

Aviso: `Pendiente`, `Avisado`, `SinAviso` (con el motivo: política, parámetro apagado, recaudo), `Rechazado`.

### 2.4 Webhook y verificación de la firma

Si la cooperativa configuró un webhook, el ERP hace `POST` a su URL con:

```http
Content-Type: application/json
X-Ingenia-Event-Id: 6f1c…
X-Ingenia-Signature: t=1764774904,v1=5d41402abc4b2a76…

{ "evento": "transaccion.facturada", "transactionId": "APP-2026-000123", "estado": "Facturado", "en": "…", "consulta": "…" }
```

Eventos: `transaccion.facturada`, `transaccion.aplicada` (recaudo, con `recibo`), `transaccion.en_revision`,
`transaccion.detenida`, `transaccion.avisada`.

Para verificar:

1. Tome el **cuerpo crudo**, tal como llegó (antes de parsear el JSON).
2. Separe `t` y `v1` de `X-Ingenia-Signature`.
3. Calcule `hex(HMAC_SHA256(secreto_del_webhook, t + "." + cuerpo))` y compárelo con `v1` en tiempo constante.
4. Rechace si `|ahora − t| > 300 s`.
5. Descarte un `X-Ingenia-Event-Id` que ya procesó.

```python
import hmac, hashlib, time

def verificar(secreto: str, cabecera: str, cuerpo: bytes) -> bool:
    partes = dict(p.split("=", 1) for p in cabecera.split(","))
    t, v1 = partes["t"], partes["v1"]
    if abs(time.time() - int(t)) > 300:
        return False
    esperado = hmac.new(secreto.encode(), t.encode() + b"." + cuerpo, hashlib.sha256).hexdigest()
    return hmac.compare_digest(esperado, v1)
```

Responda **2xx en menos de 10 s** y procese después. Si no, el ERP reintenta con espera creciente (1, 5 y 30 min; 2, 6, 12 y
24 h) y luego la deja `Fallida`; la cooperativa puede reenviarla. **El webhook sólo avisa: la verdad es la consulta.**

## 3. La app del asociado (021)

La app no usa `/token`: entra por la API de servicio del canal. En **Mis productos → Servicios del vehículo** el asociado
elige el servicio y el vehículo (de los suyos). **El valor de un servicio facturable lo pone la cooperativa**: el precio
pactado de la suscripción del vehículo o, si no tiene, el de la lista de precios de Comercial con sus impuestos. Para usar la
lista hace falta una política de facturación vigente con tipo de documento y bodega. Si el servicio no tiene precio (no está
en ninguna lista, es de precio digitado sin precio sugerido, o tiene una promoción), la app lo muestra pero no deja pagarlo.
En un concepto de recaudo (el SOAT, por ejemplo) el asociado sí escribe el valor, hasta el máximo del concepto. El pago va aparte de créditos, aportes y facturas y pasa por la
misma pasarela. Aprobado, el ERP arma **un registro por renglón** (`{referencia}-{n}`), de facturación o de recaudo según el
servicio, cada uno con su identificador, y los procesa como cualquier otro. Si el aviso de la pasarela no llega, la
conciliación del archivo de la pasarela arma los mismos registros: nada se registra dos veces.

**Combos (radio + app con descuento).** El descuento es una promoción **Precio de paquete** de Comercial con los productos de
los servicios, cantidad 1 de cada uno. La app la muestra como una opción más de la lista, con lo que cuestan por separado y lo
que se ahorra; si el asociado agrega los servicios uno por uno para el mismo vehículo, el descuento se aplica solo. Se paga en
un renglón, entra un registro (`APP+RADIO`) y sale **una factura con los dos servicios** y el descuento. Para configurarla:

- El precio del paquete va **sin impuestos** y con ellos debe dar pesos enteros (si no, la app no lo ofrece). Para cobrar
  15.000 con IVA del 19 %, el paquete es 12.605,04.
- Todos los servicios del paquete deben estar en las equivalencias del cliente «Canal» y tener precio.
- La promoción vale en toda factura que lleve los dos servicios: la app, la caja y la factura mensual de los vehículos
  suscritos a ambos con el mes completo. La vista previa de la factura mensual no resta el descuento; la factura sí.
- Si la promoción cambia entre el pago y la factura, el registro queda `EnRevision` porque el valor no cuadra.

## 4. Seguridad y registro

- El secreto se guarda sólo como huella; ni el secreto ni el token quedan en la línea de tiempo, en los logs ni en la
  auditoría.
- Las IP permitidas y el límite por minuto son por cliente.
- El webhook sale por la misma salida HTTP de los conectores: nada a redes privadas.
- La auditoría encadenada (módulo `Integration`) registra la creación y pausa de clientes, la rotación de secretos, las
  correcciones y los reprocesos.
