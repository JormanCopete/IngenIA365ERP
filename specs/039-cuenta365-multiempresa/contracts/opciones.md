# Contratos de M1: opciones

## A. ERP → canal (`/api/canal/v1`, token de servicio)

### `GET /tenants`: cada cooperativa suma dos campos

```json
{
  "brand": { "primary": "#1F4E79", "secondary": null, "logoUrl": null, "logoVersion": "uuid o null" },
  "options": [
    { "code": "products", "kind": "System", "name": "Mis productos", "icon": "wallet", "quick": true },
    { "code": "c-3f0c…", "kind": "Link", "name": "Nuestra página", "icon": "link", "quick": false, "url": "https://…" },
    { "code": "c-91aa…", "kind": "Page", "name": "Horarios", "icon": "info", "quick": false, "content": "# Horarios…" }
  ]
}
```

En orden de menú y sólo las que se muestran. El código de una opción propia es `c-` más su `PublicId`.

### `GET /platform`

`{ "public": [opción…], "personal": [opción…] }`, con la misma forma.

### `GET /tenants/{t}/logo`

El logo de los impresos, con su tipo. 404 `Channel.Logo.NotFound` si no hay.

### Aviso al canal

`POST /internal/v1/tenants/{t}/sync` acepta `{ "directory": true }`: además de las habilitaciones, trae la configuración de la cooperativa.
El ERP lo manda al guardar las opciones. Lo que cambia el maestro llega en la pasada de cada cinco minutos.

## B. Canal → persona (`/api/v1`)

| Ruta | Sesión | Respuesta |
|---|---|---|
| `GET /platform` | no | `{ public: [opción sin content], personal: […] }` |
| `GET /platform/pages/{code}` | no | `{ code, name, content }` |
| `GET /pages/{code}` | con entidad | `{ code, name, content }` |
| `GET /brand/{tenantPublicId}/logo` | no | Imagen; `ETag` = versión; caché de un día |
| `GET /me` | sí | Cada entidad suma `options` (sin `content`) y `brand.logoUrl`; vienen de la última usada a la más antigua |

Opción apagada: **403** `Canal.Opcion.NoDisponible`, «Esta opción no está disponible en tu entidad.»

| Rutas | Las abre |
|---|---|
| `GET /payables` | `products` o `pay` |
| `POST /payables/simulate` | `pay` |
| `GET /vehicle-services` | `vehicle-services` |
| `POST /payments` | `pay`, o `vehicle-services` si el pago es de servicios |
| `GET /payments`, `/payments/pending` | `payments`, `pay` o `vehicle-services` |
| `GET /payments/{id}` y su comprobante | siempre |
| `/documents` | `documents` |
| `/credit/*` | `credit` |

## C. Administración en el ERP

| Ruta | Permiso | Qué hace |
|---|---|---|
| `GET /api/channel/options` | `Channel.Options.View` o `.Manage` | Catálogo y propias, con disponibilidad y lo que falta |
| `PUT /api/channel/options` | `Channel.Options.Manage` | Reemplaza la lista; lleva `Idempotency-Key`; avisa al canal |
| `GET, PUT /api/saas/tenants/{t}/channel-options[/{code}]` | maestro | Disponibilidad, con motivo |
| `GET /api/saas/channel-platform-options`; `PUT, DELETE …/{id}` | maestro | Zonas pública y personal; el `id` lo pone quien crea, así repetir no duplica |

Errores: `Channel.Option.Unknown`, `.NotAvailable`, `.Duplicate`, `.TooManyCustom`, `.NotFound`; los límites de la lista, por validación.

## D. Reglas para la app

- Una opción con un código que no conoce se ignora (FR-020). Un ícono que no conoce se dibuja como genérico.
- Un enlace siempre pasa por el aviso «Vas a salir de Cuenta365», que muestra el dominio.
