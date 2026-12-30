# Contratos de M2: cuenta personal y Mis finanzas

## A. ERP

- `GET /api/canal/v1/platform` suma `"legalTexts": [{ "kind": "Terms", "version": 1, "content": "…", "publishedAt": "…" }]` (el vigente de cada
  tipo). En las zonas puede venir `{ "code": "finances", "kind": "System", … }`.
- `PUT /api/saas/channel-platform-options/{id}` acepta `kind: System` con `code`. Una función por zona: `Channel.Option.Duplicate`. Un código
  que no existe se rechaza al validar.
- `GET /api/saas/channel-platform-legal-texts`: cada texto con su historia. `PUT …/{kind}/{version}` `{content}` publica esa versión; una ya
  publicada no se cambia: `Channel.PlatformLegalText.VersionTaken`. Sólo el maestro.

## B. Canal: cuenta (`/api/v1`)

| Ruta | Sesión | Qué hace |
|---|---|---|
| `GET /platform` | no | Suma `registrationOpen`. Sin los dos textos publicados no ofrece `finances` |
| `GET /platform/legal` | no | Los textos vigentes de la plataforma |
| `POST /register/start` `{email}` | no | `{challengeId, sentTo, expiresAt}`, igual exista o no. Cerrado: 409 `Canal.Registro.Cerrado` |
| `POST /register/send` | no | Reenvía |
| `POST /register/verify` `{challengeId, code}` | no | `{registrationToken, legalTexts, hasDocumentAccount}` |
| `POST /register/complete` `{registrationToken, firstNames, lastNames, password, adult, acceptances}` | no | Crea la cuenta y abre la sesión |
| `POST /auth/login`, `/auth/recovery/start` | no | Aceptan `{email}` en vez del documento |
| `GET /me` | personal | `account.loginEmailMasked`, `account.hasDocument`, `platformLegalPending`, `personal`, `deletion`, `session.level` |
| `GET, POST /me/legal` | personal | `{pending[], adultDeclared}`; aceptar con `{acceptances[], adult}` y responde lo mismo |
| `POST /me/contact` `{field: "email", value}` | completa | También acepta el correo que ya tiene, si le falta confirmarlo para ingresar con él: no hay novedad para la entidad. De otra cuenta: `Canal.Correo.EnUso` |
| `PUT /session/personal` `{keep}` | completa | Mantener abierta la zona personal en este equipo, si es de confianza (409 `Canal.Sesion.EquipoSinConfianza`) |
| `POST /session/unlock` `{password}` | personal | Cierra esta sesión y abre una completa |
| `POST /me/document/start, send, verify, complete` | completa | Liga el documento, como la activación pero sin clave. Si ya tiene cuenta: `{alreadyActive: true}` |
| `POST /me/merge/start` `{documentType, documentNumber \| email, password, currentPassword}`, `send`, `verify` | completa | `currentPassword` es la de la cuenta de la sesión (422 `Canal.Clave.Incorrecta`). Une y abre sesión en la que queda |
| `POST /me/deletion` `{password}` | completa | Elimina; responde `{dueAt}` y cierra la sesión |
| `POST /me/deletion/cancel` | completa, cuenta en eliminación | La recupera |

`session.level`: `full` o `personal`. Una ruta que exige la completa con una personal responde **403** `Canal.Sesion.PideClave`. Una cuenta en
eliminación recibe **403** `Canal.Cuenta.EnEliminacion` en todo, salvo `/me`, `/session`, exportar, recuperar y salir.

## C. Canal: Mis finanzas (`/api/v1/finances`, nivel personal)

Sin la opción: 403 `Canal.Opcion.NoDisponible`. Sin los textos: 403 `Canal.Textos.PorAceptar`.

| Ruta | Qué hace |
|---|---|
| `GET /catalog` | Cuentas con su saldo, categorías, íconos y colores. La primera vez crea «Efectivo» y las iniciales |
| `GET /summary?from&to` | `income`, `expense`, `balance`, `categories[]`, `accountsBalance`, `recent[]`, `budgets[]`. Sin fechas: todo |
| `GET /entries?from&to&kind&account&category&q&cursor` | De la más nueva a la más vieja, 50 por página |
| `PUT, DELETE /entries/{id}` | Responde `budgetAlerts` cuando un presupuesto llega a su aviso |
| `PUT, DELETE /accounts/{id}`, `/categories/{id}`, `/budgets/{id}`, `/recurrences/{id}` | Crear o cambiar; quitar |
| `GET /budgets`, `/recurrences` | Con lo gastado y el período; con la próxima fecha |
| `GET /export?from&to` | xlsx |

Errores: `Canal.Finanzas.Invalido` (422, con `campo`), `.EnUso` (409), `.Tope` (409), `.NoExiste` (404). Quitar lo que ya no está responde 204;
404 es sólo para un identificador mal formado o ajeno a lo que se cambia. `PUT /recurrences/{id}` también puede traer `budgetAlerts`. Exportar
sirve con la opción apagada, sin los textos aceptados y durante la eliminación.

Ejemplo de movimiento: `{ "kind": "expense", "amount": 25000, "date": "2027-01-15", "accountId": "…", "categoryId": "…", "note": "…" }`.
Traslado: `toAccountId` en vez de `categoryId`.

## D. Puente de la app

`GuardarSesion(token)`, `LeerSesion(motivo)` (pide huella o rostro si el teléfono los tiene), `BorrarSesion()`.

## E. Variables

`CANAL_SESION_PERSONAL_DIAS` (30; 0 la apaga; máximo 90) y `CANAL_ELIMINACION_DIAS` (30; entre 1 y 30).
