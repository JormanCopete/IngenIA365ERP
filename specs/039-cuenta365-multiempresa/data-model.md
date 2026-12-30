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

## M2 · ERP (base administrativa)

- `ADM_ChannelPlatformOptions` gana `Code` (nulo en enlaces y páginas) y el tipo `System`. Único por zona y código. Sólo códigos del catálogo
  de la plataforma: `finances` («Mis finanzas»).
- `ADM_ChannelPlatformLegalTexts`: `Kind` (`Terms`, `DataPolicy`), `Version`, `Content`, `PublishedAt`, `PublishedBy`. Único por tipo y
  versión; no se edita ni se borra. Vigente es la última.

## M2 · Cuenta (canal, `00009_cuenta_personal.sql`)

- `accounts`: `document_type`, `document_number` y `validating_tenant_id` admiten nulo, los tres juntos. Nuevos: `login_email` (único,
  minúsculas), `adult_declared_at`, `merged_into`. `status` suma `deleting`, `deleted` y `merged`; las dos últimas no tienen datos personales.
  Una cuenta viva tiene documento o correo para ingresar.
- `devices.keep_personal`: la persona pidió mantener abierta la zona personal en ese equipo.
- `sessions`: `personal_expires_at` (nulo = sin nivel personal) y `reduced_at` (cuándo bajó; no vuelve a subir). `tenant_id` queda como la
  última empresa usada, para los indicadores y el orden del selector; una sesión reducida no la abre.
- `otp_challenges`: propósitos `register`, `link_document` y `merge`; `requester_account_id` (quién pide unir).
- `legal_acceptances.tenant_id` nulo = texto de la plataforma. `platform_legal_texts`: espejo del vigente, uno por tipo.
- `account_deletions`: `account_id`, `requested_at`, `due_at` (máximo 30 días), `cancelled_at`, `completed_at`. Una abierta por cuenta.

| Estado | Ingresa | Pasa a |
|---|---|---|
| `active` | sí | `locked`, `deleting`, `merged` |
| `locked` | no | `active` |
| `deleting` | sólo para recuperarla o salir | `active`, `deleted` |
| `deleted`, `merged` | no | final |

## M2 · Mis finanzas (canal, `00010_finanzas.sql`)

Llave `(account_id, id)` en todas; las relaciones llevan las dos columnas, así que nada puede apuntar a lo de otra persona. Pesos enteros.

| Tabla | Campos | Reglas |
|---|---|---|
| `fin_accounts` | nombre, tipo (`cash`, `bank`, `card`, `savings`, `other`), saldo inicial, suma en el balance, predeterminada, archivada | El saldo inicial puede ser negativo. Una predeterminada, que no se archiva. Hasta 30 |
| `fin_categories` | tipo (`income`, `expense`), nombre, ícono, color, código inicial, archivada | Íconos y colores de una lista cerrada. Hasta 100 |
| `fin_entries` | tipo (`income`, `expense`, `transfer`), valor, fecha, cuenta, cuenta destino, categoría, nota, recurrente | Valor mayor que cero. Fecha entre 2000 y hoy. Traslado: destino distinto y sin categoría |
| `fin_budgets` | categoría o total de gastos, período (`weekly`, `biweekly`, `monthly`, `yearly`), valor, porcentaje de aviso | Uno por categoría y período. Hasta 50 |
| `fin_budget_alerts` | presupuesto, inicio del período | Única: un aviso por período |
| `fin_recurrences` | como un movimiento, más frecuencia, inicio, fin, modo (`auto`, `remind`), próxima, activa | Empieza hoy o después. Hasta 100 |

Semana de lunes a domingo; quincena del 1 al 15 y del 16 al último día. Archivar conserva los movimientos; no se archiva lo que usa un
recurrente activo ni se borra una cuenta o categoría con movimientos.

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
