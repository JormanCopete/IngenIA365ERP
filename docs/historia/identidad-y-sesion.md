# Identidad, sesión y segundo factor

> Historia movida **tal cual** desde `CLAUDE.md` el 2026-12-12 (feature 036, etapa 2): el texto es el que tenía la guía raíz,
> con sus fechas y su estado de entonces. Sólo son nuevos este aviso y los títulos. Índice: [README.md](README.md).

## Autenticación

- **Auth**: JWT RS256, 4 roles built-in, 40 permisos. El segundo factor es
  **obligatorio también para el administrador maestro**: su login devuelve un
  challenge, nunca una sesión directa. Los fallos de autenticación responden
  401, no 422.

## Identidad con documento (feature 017)

- **Identidad con documento (feature 017, 2026-10-29, en develop)**: se entra con **un solo campo,
  «Correo o usuario»** (`identifier`; `email` sigue como alias). Con `@` sólo sirven correos verificados
  (los de toda cuenta que ya entró o aceptó una invitación se dieron por verificados, D-03). Sin `@` se
  busca el **usuario derivado** del documento.
  - **El usuario se deriva en un solo sitio**, `UsuarioDeDocumento.Derivar` (Domain/Common/Identidad): la
    CC va sin prefijo y los demás tipos con el suyo (`CE987654`, `PAAB123`).
  - **El catálogo de tipos es fijo**, `TiposDeDocumento`, sin pantalla: un tipo nuevo es una versión nueva.
    Longitudes D-17: CC y CE 3–10, PPT y PEP 3–15, TI 3–11, PA 3–16; letras sólo en el PA.
  - **Una sola puerta encuentra la cuenta**, `ResolutorDeIdentificador`. Inexistente y clave errada dan el
    mismo mensaje y el mismo tiempo, y el bloqueo se cuenta **por cuenta**, no por correo.
  - **Las personas de cada cooperativa también tienen usuario** (`COR_People.Username`, migración
    `UsuarioDeLaPersona`), y la unicidad pasa a ese campo: CC 123456 y CE 123456 conviven.
  - **Todo lo que busca personas por el número** pasa por `ResolutorDePersonaPorDocumento`: sin tipo y con
    dos candidatos responde `Person.DocumentAmbiguous`. **La reversa de esa migración falla si ya
    conviven** (runbook §5).
  - **Toda invitación nueva exige documento**, dos veces, con nombres, celular, rol y cargo
    (`Invitation.DocumentRequired`; incluye el primer administrador de `with-admin`, D-18 y D-20). El cargo
    sale del catálogo de la cooperativa (`/api/core/positions`) y es informativo, no da permisos.
  - **Al activar se pide el número.** Agotados los intentos, la invitación queda `UnderReview` y el
    administrador la corrige.
  - **Completar el documento no bloquea** salvo desde la fecha que fije cada cooperativa
    (`ADM_TenantIdentityPolicies.DocumentRequiredFrom`, nula por defecto, hora de Colombia). Lo decide
    **`GuardiaDeDocumento`**, en las mismas puertas que `GuardiaDeMetodos`, y a quien ya tiene documento ni
    lo mira. La política la cambian el administrador o el maestro, sin permiso nuevo (D-19).
  - **Correcciones**: corrige el administrador si la persona sólo está en su cooperativa; si está en varias,
    o para fusionar, el maestro (`/api/saas/identities`, `ADM_DocumentHistory`, `ADM_IdentityCases`). Una
    corrección **no cambia la persona de negocio**: cada cooperativa ve la diferencia y la resuelve (D-08).
  - **El correo lo cambia sólo la persona**: `POST /api/auth/step-up` (clave más TOTP o código de respaldo,
    **no passkey**), código al correo nuevo y aviso al anterior. El maestro rescata con `change-email` y
    motivo; la búsqueda del maestro es exacta.
  - **El administrador ya no fija claves**: `POST /api/admin/users/{id}/reset-password` se retiró sin alias
    y en su lugar está «Enviar enlace de recuperación» (`send-recovery-link`, `ICanalDeRecuperacion`).
  - **Los usuarios existentes no notan nada**: no hay claims nuevos ni se rota ningún sello. Lo único que
    se nota es que quien estaba bloqueado al desplegar queda libre, una vez.
  - Dos migraciones aditivas con guarda: `IdentidadConDocumento` (Admin) y `UsuarioDeLaPersona`
    (cooperativa). La tarea `identidad-documento` del DbMigrator rellena los datos y reporta los conflictos.
  - Lo vigilan `ElUsuarioSeDerivaEnUnSoloSitio`, `LosPrefijosDelUsuarioNoSonPrefijoDeOtro`,
    `NadieBuscaCuentasPorCorreoFueraDelResolutor` y `NadieBuscaPersonasPorNumeroSolo`.
  - Recetas: `docs/operaciones/identidad-con-documento.md` y `docs/manual/usuarios-e-identidad.md`. El
    recorrido a mano en web y MAUI (T099) es del dueño.

## Sesión

- **Sesión**: access de 15 minutos y dos límites configurables en la sección `Sesion`
  de la API (`InactividadMinutos` 30, `DuracionMaximaHoras` 12), publicados en
  `GET /api/auth/session-policy` para que el cliente use los mismos números. **Desde el 2026-11-23 cada
  cooperativa fija su inactividad** (15 a 120 minutos, `ADM_TenantIdentityPolicies.SessionInactivityMinutes`, en su
  política de identidad; nula = la general): la lee sólo `IInactividadDeLaCooperativa`, que usan el refresh y
  `/api/sesion/politica-de-la-cooperativa` (de ahí la toma la pestaña). La
  duración máxima es un tope absoluto desde el ingreso (el refresh rota pero no lo
  corre; pasado, `Identity.RefreshToken.SessionExpired`). La inactividad **el servidor
  la mide entre rotaciones** porque no ve cada petición (`InactivityExpired`); por eso
  la pestaña activa rota sola dos minutos antes de ese límite, y **el corte exacto a
  los 30 lo hace la pestaña**: cinco minutos antes avisa con «Seguir trabajando», a
  cero revoca el refresh y va al login. Una renovación silenciosa **no** cuenta como
  actividad: si contara, la pestaña abandonada se mantendría viva sola. Tampoco cuenta una
  consulta que la pantalla hace sola (`RenovadorDeSesion.DeFondo`, desde el 2026-11-26: el
  aviso del correo en prueba consultaba cada cinco minutos y mantenía viva toda pestaña).
  **El canje del refresh no lo corta ningún reloj del cliente** (2026-11-26): quien pide
  deja de esperar a los 30 s (`EsperaDelCanje`), pero la petición sale sin token de
  cancelación y sin `HttpClient.Timeout`, y lo que el servidor rotó se adopta cuando llegue.
  En una pestaña en segundo plano el navegador despierta los temporizadores una vez por
  minuto; con la espera de 30 s el cliente descartaba la respuesta, volvía a canjear el
  refresh ya rotado y el servidor veía un reuso: la sesión caía a los 20–25 minutos aunque
  la cooperativa tuviera 60. En el cliente
  la sesión la administra **un solo objeto**, `RenovadorDeSesion` (singleton, como
  `ISecureStorage`, porque los handlers HTTP viven en otro scope): renueva cuando al
  access le queda menos de un minuto, ante un 401 inesperado renueva y reintenta una
  vez (cuerpos hasta 8 MB), y una sola renovación en vuelo, porque el refresh rota y un
  segundo canje del mismo token es «reuso» y mata la familia.
  `RenovacionDeSesionHandler` va **primero** en la cadena del cliente `api`. Los dos
  relojes los cuenta `AvisoDeVencimientoDeSesion` en el layout, sin modal y sin
  navegar; `?returnUrl=` devuelve a la pantalla donde se estaba. Hasta el 2026-09-10
  nadie llamaba al refresh y la app expulsaba a los quince minutos; las claves
  `CentralIdentity:AccessTokenLifetimeMinutes/RefreshTokenLifetimeHours` que había en
  `appsettings.json` no las leía nadie y se retiraron. **La cabecera `Authorization` la pone
  sólo el handler**: ningún cliente ni pantalla de Shared la pone a mano
  (`ElTokenDeSesionLoPoneElHandler`; se exceptúan los tokens de desafío y el cierre de sesión).
  Hasta el 2026-09-18 quince clientes tipados (Nómina, Personas, Contabilidad, Permisos…)
  mandaban `CurrentAccessToken` en la cabecera y el handler se apartaba al verla: salían sin
  renovar ni reintentar, y a los quince minutos del último canje decían «La sesión expiró»
  mientras las pantallas con `Http.GetAsync` a secas seguían andando —y al renovar éstas, aquéllos
  volvían solos—. Hoy el handler reconoce el access de la sesión (vigente o recién rotado,
  `RenovadorDeSesion.EsTokenDeSesion`) y lo reemplaza por el vigente.

## Ventanas independientes

- **Ventanas independientes (2026-11-17)**: «Abrir en ventana nueva» (botón al pasar por el menú, Ctrl/Mayús/rueda sobre un
  enlace, botón de la barra) abre una ventana `popup` con `wwwroot/js/ventanas.js`.
  - **La herencia.** Un guion en la cabeza de `App.razor`, antes de Blazor, copia la sesión de `window.opener` si
    `Security.Session.NewWindowInheritsSession` (encendido) lo permite.
  - **El grupo.** Las ventanas de una sesión (también las pestañas duplicadas) forman un grupo (`session_group`, estado en
    `localStorage`): la inactividad es común y cerrar sesión en una cierra todas (`Identity.Session.ClosedInOtherWindow`).
  - **El cierre de sesión** va siempre por `CentralAuthClient.LogoutAsync`.
  - Receta: `docs/manual/ventanas-independientes.md`.

## Segundo factor

- **Segundo factor**: vive en `ADM_MfaCredentials`, una tabla con discriminador
  (TPH) — no en la columna `ADM_CentralUsers.MfaSecret`. Esa columna **sigue
  escribiéndose** como red de rollback mientras dure el traslado, y la
  verificación cae a ella si no encuentra credencial; el log lo marca como
  `[Mfa.LecturaHeredada]`. Vaciarla es una migración destructiva aparte.
  Hay dos tipos de credencial: TOTP y **passkey (WebAuthn)**. Una persona puede
  tener varias de cualquiera de los dos, y al entrar sirve cualquiera.
  El navegador se toca desde **un solo archivo**, `wwwroot/js/webauthn.js`, y
  todo lo que cruza es base64url. Ese formato no lo elige nadie de aquí: lo
  ponen la especificación y Fido2NetLib, y equivocarse en un campo no da error
  sino un «no se pudo verificar la llave» indistinguible del real. Lo fija
  `ElFormatoDeLaRespuestaWebAuthn`, que comprueba las dos mitades. **No hay
  pruebas de navegador en el repositorio**: el interop se prueba a mano.
  `TwoFactorEnabled` es columna almacenada y **sólo la escribe
  `AspNetCoreIdentityProvider`**, derivándola de `ContarActivasAsync` — que
  cuenta TODAS las credenciales, no sólo las TOTP: cuando contaba sólo un tipo,
  retirar un passkey se llevaba por delante el TOTP.

## Passkeys

- **Passkeys**: `RelyingPartyId` va por ambiente (`localhost` en desarrollo,
  `ingenia365.com` en producción) y **cambiarlo invalida todas las llaves ya
  inscritas, sin migración posible**. No tiene valor por defecto a propósito: el
  proceso no arranca si falta. La librería (`Fido2NetLib`) sólo la conoce
  `WebAuthnService`, y una prueba de arquitectura lo fija.

## Pendiente: vaciar la columna heredada del segundo factor

- **Lo que sigue pendiente y NO se ha hecho**: vaciar
  `ADM_CentralUsers.MfaSecret` y retirar el modo compatibilidad de lectura. Es
  destructivo y el Principio XII exige backup y segundo revisor. El orden importa
  y es contraintuitivo — vaciar primero, retirar la lectura después. Ver
  `docs/operaciones/retirada-de-mfasecret.md`.

## Política de métodos

- **Política de métodos**: cada cooperativa decide **qué** métodos acepta
  (`ADM_TenantMfaPolicies.AllowedMethodsMask`, máscara de bits `MetodosMfa`) además
  de si los exige. La decisión vive en **un solo sitio**, `GuardiaDeMetodos.Evaluar`,
  que consultan las siete puertas que acuñan un token con cooperativa resuelta
  —los dos auto-selects, elegir, cambiar, el ascenso tras inscribir, aceptar
  invitación y **el refresh**. Dos reglas que parecen detalles y no lo son: la
  máscara **sólo muerde si la cooperativa exige** segundo factor, y una máscara que
  lo acepta todo **no mira el método** — sin eso, el despliegue expulsa a la vez a
  todas las sesiones vivas, que no llevan el dato. Nunca se rechaza sin salida: el
  veredicto es «adelante» o «te falta inscribir **esto**», con la lista.
  El método usado viaja en el claim `mfa_method`; ausente significa «no consta», y
  el código de recuperación sella eso mismo a propósito.

## Recuperación por correo

- **Recuperación por correo**: apagada por defecto en cada cooperativa
  (`AllowEmailRecovery`). Si el correo puede borrar el segundo factor, el segundo
  factor se degrada al primero, así que las mitigaciones **no son opcionales**: se
  pide desde el desafío —la contraseña ya acertada, no sirve de oráculo—, espera
  las horas que diga la política (mínimo 1, por defecto 24), el aviso trae un
  enlace de cancelar que **no pide nada**, cualquier ingreso correcto la cancela
  sola, y completarla **no devuelve sesión**: recuperar no es entrar. Con varias
  cooperativas manda la más estricta y la demora más larga. El correo sale por
  `IEmailSender` directo, nunca por `SendNotificationCommand` — eso escribe en la
  base de una cooperativa y aquí todavía no hay ninguna elegida.
  - **La tabla es `ADM_MfaRecoveryRequests` desde el 2026-12-22** (migración `RecuperacionMfaConSuConfiguracion`, en par). Su configuración existía
    pero nunca se registró en `AdminDbContext`, así que nació como `MfaRecoveryRequests`, sin índices únicos ni filtro de borrado. La migración la
    renombra con sus filas. Mientras conviven la API anterior y la nueva (los minutos del despliegue) nadie se queda sin entrar, pero en la
    anterior no se puede pedir una recuperación y un ingreso no cancela las vivas ni anula los pases.
  - `LasConfiguracionesAdministrativasSeRegistran` exige que toda configuración de `Configurations/Admin` esté registrada.

## El maestro

- **El maestro**: `ADM_PlatformMfaPolicy` (fila única) decide **qué** métodos
  acepta, nunca **si** los exige. Es la única cuenta sin rescate —`ForceMfaReset`
  exige ser maestro, o sea sólo puede rescatarse a sí mismo— así que existe
  `Mfa:PlataformaSinRestriccion`: puesto a `true` ignora la política guardada y
  acepta todos los métodos. Es el rescate; se escribió antes que la política.

## Pase de ingreso sin segundo factor (feature 027)

- **Pase de ingreso sin segundo factor (feature 027, 2026-11-26, rama `027-pase-ingreso-sin-mfa`, sin merge)**: para quien hoy no tiene su
  app. Un administrador (`Security.Users.GrantMfaBypass`) lo concede con motivo desde la ficha del usuario; el maestro, desde Identidades, también
  a administradores (entre administradores no se dan). Enlace **sólo al correo** del usuario (`/security/login?pase=`), huella en
  `ADM_LoginPasses`, reutilizable hasta 12 h (`ADM_TenantMfaPolicies.AllowLoginPass`, **apagado de fábrica**, y `LoginPassMaxHours`). Reemplaza
  **sólo el código**: se canjea en el desafío (`POST /api/auth/mfa/pass`) tras la contraseña, por `EmisorDeSesionTrasSegundoFactor.EmitirConPaseAsync`,
  que sella `Ninguno` y **ata la sesión a la cooperativa del pase** (claim `login_pass_tenant`, `CentralRefreshSession.PaseDeIngresoCooperativa`;
  `SwitchTenant` responde `Identity.LoginPass.TenantLocked`). No borra autenticadores ni cancela recuperaciones; entrar con el segundo factor
  anula los pases vivos (`CanceladorDeRecuperacionesAlEntrar`). Sello de seguridad distinto, cuenta inactiva, sin membresía u opción apagada lo
  anulan al canjear. Topes 5 por persona en 7 días y 20 por cooperativa al día (`ReglasDelPaseDeIngreso`). Correos por `IAvisosDelPaseDeIngreso`
  (al usuario, a los demás administradores y en cada uso). Migración aditiva `PasesDeIngreso` (admin). Receta: `docs/manual/pase-de-ingreso.md`.

## Cifrado y llavero

- **Cifrado**: el llavero de DataProtection vive en `ADM_DataProtectionKeys`, no
  en el proceso. Cifra los secretos TOTP **y la clave de cada adjunto**. Antes de
  desplegarlo hay que **decidir**, no ejecutar un procedimiento: si no hay adjuntos
  que duelan, aceptar la pérdida es correcto y no cuesta ningún paso manual —la
  clave nueva la genera ASP.NET Core sola. Rescatar las claves pod a pod sólo tiene
  sentido si hay adjuntos que importan, y hay que hacerlo con los pods vivos.
  **En desarrollo nada de esto aplica**: la ejecución por defecto es local —lo dice
  `appsettings.Development.json`—, un solo proceso sin réplicas, y la tabla la crea
  `AutoMigrate` al arrancar. Lo único que cambia en local es que el llavero ahora se
  va con la base administrativa si se recrea. Ver
  `docs/operaciones/llavero-dataprotection.md`.

### Quién hizo: la clave del usuario (2026-12-20)

- **Las columnas de «quién» guardan la clave del usuario**: su correo, o su usuario del documento si no tiene correo (`Actor.Clave`). Nunca
  guardan el nombre.
  - **Por qué:** unos cuarenta sitios guardaban el nombre y apellido del actor. El auxiliar por usuario mostraba a la misma persona dos
    veces, y la segregación de nómina comparaba textos distintos de una misma persona.
- **Cómo se muestra lo decide la cooperativa** (`UsuarioEnImpresos`).
- **Los filtros** eligen por nombre y apellido con `SelectorDeUsuario` y buscan por todas las formas guardadas del usuario
  (`ClavesDeUsuario`).
- **Lo vigila** `QuienHizoSeGuardaConLaClave`.
- **Los datos de antes** se corrigen con la tarea `identidad-quien` del DbMigrator: `docs/operaciones/identidad-quien.md`.
