# Data Model — Feature 039

## M1 · ERP

### `CDG_ChannelOptions` (base de cada cooperativa) — `ChannelOption : AuditableEntity`

| Campo | Tipo | Regla |
|---|---|---|
| `Code` | texto 40, nulo | Código del catálogo; nulo en enlace y página. Único entre vivos |
| `Kind` | entero | `System` 1, `Link` 2, `Page` 3 |
| `Name` | texto 40, nulo | Nulo = el del catálogo. Obligatorio en enlace y página |
| `Icon` | texto 30, nulo | De la lista cerrada. Nulo = el del catálogo |
| `Url` | texto 500, nulo | Sólo en enlace: https absoluta, sin usuario ni clave |
| `Content` | texto, nulo | Sólo en página: Markdown, hasta 20.000 caracteres |
| `SortOrder` | entero | Posición en el menú |
| `QuickAccess` | sí/no | Máximo cuatro, sólo en encendidas |
| `IsEnabled` | sí/no | |

Sin fila, una opción del catálogo toma lo que diga el catálogo (FR-021). Guardar reemplaza la lista entera: orden y accesos rápidos se
validan juntos. Una opción propia que no viene en la lista queda con baja lógica. Máximo 20 propias.

### `ADM_ChannelOptionAvailability` (base administrativa)

`TenantId`, `OptionCode` (40), `IsAvailable`, `ChangedAt`, `ChangedBy`, `Reason`. Única por empresa y opción. Sin fila rige el catálogo.

### `ADM_ChannelPlatformOptions` (base administrativa)

`Zone` (`Public` 1, `Personal` 2), `Kind` (`Link`, `Page`), `Name`, `Icon`, `Url`, `Content`, `SortOrder`, `IsActive`. Mismas reglas.

### Catálogo (código)

| Código | Nombre | Disponible y encendida al nacer | Acceso rápido |
|---|---|---|---|
| `products` | Mis productos | sí | 1 |
| `pay` | Pagar en línea | sí | 2 |
| `payments` | Mis pagos | sí | 3 |
| `documents` | Extractos y certificados | sí | 4 |
| `credit` | Solicitar un crédito | sí | — |
| `vehicle-services` | Pagar servicios del vehículo | sí | — |

Vienen después, no disponibles al nacer: `finances` (M2); `news`, `agreements`, `benefits`, `promotions`, `campaigns` (M3); `cash-code`
(M4); `voting` (M5); `events` (M6). No se agregan al catálogo hasta que funcionen. «Mi perfil», «Cambiar de entidad» y «Salir» no son
opciones: siempre están.

## M1 · Canal (`00008_opciones.sql`)

- `tenants.options jsonb` nulo (R5).
- `tenant_logos`: `tenant_id` PK, `version` uuid, `content_type`, `bytes bytea`, `updated_at`. Hasta 1 MB; PNG o JPEG, los que admite el
  logotipo de los impresos.
- `platform_options`: una fila por zona (`public`, `personal`), `options jsonb`, `updated_at`.

## M2 · Cuenta personal y Mis finanzas (canal)

- `accounts`: `document_type`, `document_number` y `validating_tenant_id` admiten nulo (los dos primeros, juntos); `login_email`
  único en minúsculas cuando está confirmado. El correo de contacto de hoy puede repetirse y no sirve para ingresar hasta confirmarlo.
- `sessions.scope` (`personal`, `tenant`): la personal dura hasta 30 días en equipo de confianza y nunca lleva empresa.
- `account_deletions`: pedida, plazo, suprimida. Un trabajo suprime a los 30 días.
- `fin_accounts`, `fin_categories`, `fin_entries` (gasto, ingreso, traslado; pesos enteros), `fin_budgets`, `fin_budget_alerts` (única por
  presupuesto y período), `fin_recurrences` (`day_of_month` guarda el día pedido; se usa el último si el mes no lo tiene). Todas por
  `account_id`.
- Los totales salen de una sola consulta con las mismas exclusiones, para que las cifras del tablero no se contradigan.

## M3 · Contenidos y campañas (ERP)

- `CDG_Contents`: tipo, título, texto, imagen (adjunto), vigencia, estado (borrador → publicado → retirado) y campos propios.
- `CDG_Campaigns` (empresa) y `ADM_ChannelCampaigns` (plataforma, con sus empresas): ubicación, vigencia, prioridad, destino, suspensión.
- Canal: `campaign_counters` (campaña, día, vistas, toques), sin persona; `campaign_dismissals` (cuenta, campaña).

## M4 · Medios de pago

- ERP: `ChannelPaymentDestination` suma `OfferQr` y admite otra pasarela en `Gateway`. `OfferQr` no se puede encender si la pasarela no
  declara confirmación automática (FR-047); ninguna lo declara hoy.
- Canal: la pasarela sale del sitio de cada intento, no de una global. El intento la guarda (FR-046).
- ERP: `RCD_CashCodes`: código de 10 caracteres sin ambiguos, persona, conceptos sin valores, vence, usado en, recibo.

## M5 · Votaciones (canal)

- `polls`, `poll_questions`, `poll_options`, `poll_roll` (censo congelado; `voted_at` sólo si no es secreta).
- `ballots`: en una secreta sin cuenta, sin fecha y con identificador aleatorio (no v7). Marcar el censo y guardar el voto van en la misma
  transacción; lo único que los une es que ocurrió.
- Estados: borrador → abierta → cerrada → escrutada, con comprobación del estado anterior.

## M6 · Eventos (canal)

- `events`, `event_registrations` (cupo con actualización condicionada), `event_passes` (firma ECDSA P-256, versión), `event_staff`,
  `event_checkins` (identificador del equipo, para no duplicar al sincronizar).
- La llave de firma va cifrada con la llave maestra del canal.
