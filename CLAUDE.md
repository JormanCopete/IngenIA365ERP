# CLAUDE.md — IngenIA365ERP

## Ubicaciones del Proyecto
- **Proyecto activo**: D:\OneDrive - INGENIA 365\PSNL\AplicacionesWeb\IngenIA365ERP\
- **Constitución del proyecto**: `.specify/memory/constitution.md` (doce principios vinculantes — leer antes de cualquier cambio significativo; desde la v2.1.0 del 2026-11-08, también la sección «Sistemas satélite», que rige al canal digital `canal/` de la feature 021)
- **Documentación completa**: docs/ (ver docs/INDICE-DOCUMENTACION.md)
- **Proyecto original VB.NET**: D:\OneDrive - INGENIA 365\PSNL\AplicacionesDesktop\SOLIDO\solido.sln
- **ERP.Core (Fase 1)**: D:\OneDrive - INGENIA 365\PSNL\AplicacionesDesktop\SOLIDO\Plugins\PluginsComplete\ERP.Core\ (también copiado a `legacy/ERP.Core/`)
- **Base de datos DDL**: database/schema/ — **CONGELADO**, referencia histórica.
  El esquema vivo son las migraciones EF por proveedor
  (`src/Infrastructure/IngenIA365ERP.Persistence.Migrations.*`); esos .sql no se
  aplican ni se mantienen.
- **Migraciones consolidadas (2026-11-15)**: el árbol operativo empieza en `EsquemaBase`, una por motor
  (`20261115190150` en PostgreSQL, `20261115190204` en SQL Server), que absorbió las 90 anteriores. Esas 90 siguen en
  git, con la etiqueta `migraciones-historicas-2026-11`.
  - **Lo congelado** es la base, su Designer, sus complementos (`EsquemaBase.Complementos.cs`: `pg_trgm`, 16 valores por
    defecto heredados y las filas fijas que sembraban las absorbidas) y su lista de absorbidas
    (`EsquemaBase.Absorbidas.cs`). Lo vigila `LasMigracionesCongeladasNoSeRegeneran`.
  - **Todo cambio de esquema es una migración nueva, nunca una regeneración de la base**, y se fecha después de ella:
    `Ninguna_migracion_operativa_se_ordena_antes_de_la_base` rechaza una rama vieja que no se regeneró con marca nueva.
  - **Las bases existentes sólo reciben la fila de la base**; las nuevas llevan sellado el historial completo. Lo decide
    `ConsolidacionDeMigraciones` antes y después de cada `MigrateAsync`, en el arranque, el aprovisionador y el
    DbMigrator.
  - **Una base a medias se rechaza** sin escribir (`[Database.ConsolidacionIncompleta]`).
  - **`DbMigrator consolidacion`**, de sólo lectura, dice el estado de cada base. Se corre antes de sincronizar cada
    ambiente.
  - **Se reconsolida** al pasar de unas 30 migraciones o cada trimestre, con el mismo procedimiento.
  - El árbol administrativo no se consolidó.
  - Propuesta, evidencia y pasos por ambiente: `docs/operaciones/consolidacion-de-migraciones.md`. Guiones para
    regenerar: `tools/scripts/consolidar-migraciones/`.
- **Scripts migración datos**: database/migration/

## Visión General
IngenIA365ERP es un ERP financiero SaaS multi-tenant para cooperativas colombianas, migrado desde el sistema desktop SOLIDO (VB.NET WinForms) a una arquitectura web moderna.

## Stack Tecnológico
- **Backend**: .NET 10.0.5, Minimal APIs con Carter, CQRS con MediatR
- **Frontend**: Blazor Hybrid MAUI + Web + WebAssembly, Syncfusion 33.2.8 **por paquetes
  de componente** (`Syncfusion.Blazor.Grid`, `.Inputs`, `.Buttons`… en `Shared.csproj`;
  Web y Web.Client sólo `Syncfusion.Blazor.Core`). El meta-paquete `Syncfusion.Blazor`
  **no se referencia**: es una sola DLL de 27 MB con toda la suite que el cliente
  WebAssembly descargaba entera y que hacía tardar ~8 min el publish (desde el
  2026-09-13; hoy los ensamblados Syncfusion pesan 9 MB, 2,4 MB en Brotli). Al usar un
  componente nuevo se agrega su paquete, misma versión en todos. En `App.razor` todo CSS
  y JS va con `@Assets[...]` (URL con huella, `immutable`): sin huella, Cloudflare
  cacheaba 4 h y tras cada despliegue se veían los estilos viejos.
- **BD**: PostgreSQL / SQL Server (transaccional) + MongoDB (auditoría) + Redis (caché)
- **Auth**: JWT RS256, 4 roles built-in, 40 permisos. El segundo factor es
  **obligatorio también para el administrador maestro**: su login devuelve un
  challenge, nunca una sesión directa. Los fallos de autenticación responden
  401, no 422.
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
- **Ventanas independientes (2026-11-17)**: «Abrir en ventana nueva» (botón al pasar por el menú, Ctrl/Mayús/rueda sobre un
  enlace, botón de la barra) abre una ventana `popup` con `wwwroot/js/ventanas.js`.
  - **La herencia.** Un guion en la cabeza de `App.razor`, antes de Blazor, copia la sesión de `window.opener` si
    `Security.Session.NewWindowInheritsSession` (encendido) lo permite.
  - **El grupo.** Las ventanas de una sesión (también las pestañas duplicadas) forman un grupo (`session_group`, estado en
    `localStorage`): la inactividad es común y cerrar sesión en una cierra todas (`Identity.Session.ClosedInOtherWindow`).
  - **El cierre de sesión** va siempre por `CentralAuthClient.LogoutAsync`.
  - Receta: `docs/manual/ventanas-independientes.md`.
- **JSON de la API**: los enums **entran por nombre o por número y salen como número**
  (`Application/Common/Json/EnumPorNombreONumero`, registrado en `ConfigureHttpJsonOptions`).
  Las pantallas mandan el nombre («Earning», «Monthly») y los DTOs de Shared leen `int`; hasta
  el 2026-09-18 System.Text.Json sólo aceptaba números y crear un concepto o un plan de nómina
  desde la pantalla respondía un 400 vacío —sin sobre, sin log— antes de llegar al handler. Un
  enum con su propio `[JsonConverter]` (`TipoDeColumna`, que viaja por nombre) queda fuera del
  convertidor global: en STJ el de las opciones pisa al atributo del tipo, y el 2026-09-19
  Reportes de nómina volvió a caer por eso. Un cuerpo que no se puede leer responde **400 con el
  sobre** `Request.BodyInvalid` y el motivo («“Lunar” no es un valor de PayrollPeriodicity.
  Admite: …»): `RouteHandlerOptions.ThrowOnBadRequest = true` en todos los ambientes y el
  manejador de excepciones lo traduce; antes era un 400 vacío en producción y un 500 en Development.
- **Menú**: todo `NavLink` del menú apunta a una página con `@page`
  (`TodoEnlaceDelMenuTieneSuPagina`); una ruta sin página muestra «Página no encontrada» con el
  layout mínimo y parece que la app se sale. Los informes contables (E2) y Beneficiarios no
  tienen enlace hasta que exista la pantalla.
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
- **Passkeys**: `RelyingPartyId` va por ambiente (`localhost` en desarrollo,
  `ingenia365.com` en producción) y **cambiarlo invalida todas las llaves ya
  inscritas, sin migración posible**. No tiene valor por defecto a propósito: el
  proceso no arranca si falta. La librería (`Fido2NetLib`) sólo la conoce
  `WebAuthnService`, y una prueba de arquitectura lo fija.
- **Lo que sigue pendiente y NO se ha hecho**: vaciar
  `ADM_CentralUsers.MfaSecret` y retirar el modo compatibilidad de lectura. Es
  destructivo y el Principio XII exige backup y segundo revisor. El orden importa
  y es contraintuitivo — vaciar primero, retirar la lectura después. Ver
  `docs/operaciones/retirada-de-mfasecret.md`.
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
- **El maestro**: `ADM_PlatformMfaPolicy` (fila única) decide **qué** métodos
  acepta, nunca **si** los exige. Es la única cuenta sin rescate —`ForceMfaReset`
  exige ser maestro, o sea sólo puede rescatarse a sí mismo— así que existe
  `Mfa:PlataformaSinRestriccion`: puesto a `true` ignora la política guardada y
  acepta todos los métodos. Es el rescate; se escribió antes que la política.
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
- **Multi-tenancy**: Una base de datos por cooperativa (constitución v2.0.0, Principio IV).
  El aislamiento es físico. La base administrativa `IngenIA365ERP_Admin` es una sola y
  vive fuera de toda base de cooperativa. Desde la 013 guarda también los **valores nacionales** con vigencia
  (`ADM_NationalValues`: usura, UVR, topes, tipos de organización, Anexo 2) y sus soportes (`ADM_RegulatoryDocuments`),
  que se replican a `COR_` de cada cooperativa.
- **Códigos de catálogo** (desde el 2026-09-12): en todo catálogo el código es la
  nomenclatura de la cooperativa —alfanumérico, en mayúsculas, sin espacios, único en su
  tabla— y nunca un identificador del sistema (para eso están `Id` y `PublicId`). Lo
  fija `CodigoDeCatalogo` (Application/Common/Catalogos): 10 caracteres, 20 en centros
  de costo. En nómina (EPS, ARL, pensiones, cesantías, cajas, causas de retención) es
  `Code`, obligatorio; en Core es `LegacyCode`, opcional (índice único filtrado). Las
  clases ARL siguen numéricas 1..5 porque el motor las traduce. Un duplicado responde
  `Catalogo.CodigoDuplicado` con el nombre del existente, y la pantalla lo consulta
  antes (`GET /api/catalogos/{catalogo}/codigo/{codigo}`, componente `CampoCodigo`).
- **Personas y roles (feature 008, 2026-09-13)**: la persona se escribe desde la interfaz en
  **un solo sitio**, `Components/Personas/PersonaDialog` sobre `PersonasClient`; Empleados y
  Asociados muestran a la persona existente **de sólo lectura** («Editar datos de la persona»
  abre ese diálogo) y con persona nueva registran persona y rol en **un paso**
  (`POST /api/payroll/employees/with-person`, `/api/core/associates/with-person`: un comando, un
  `SaveChangesAsync`, un evento de auditoría). Las banderas `IsEmployee/IsAssociate/IsSalesperson`
  **no están en el contrato** (`PersonInput`): las escribe sólo el handler que crea o retira la
  fila hija; hasta esa fecha `UpdatePersonCommand` sobrescribía las ocho y registrar un empleado
  apagaba «Asociado». Las otras cinco se editan en Personas. El documento es único **incluso
  frente a eliminadas**: `Person.TaxIdDeleted` y `POST /api/core/people/{id}/restore` (misma fila,
  permiso `Core.People.Delete`); una carrera entre dos usuarios se traduce a `Person.TaxIdDuplicate`.
  El **reingreso** de un empleado retirado es una **ficha nueva** (`UK_PAY_Employees_PersonId`
  filtrado a fichas vivas; `by-person` devuelve sólo la viva). `/api/core/people`, `/associates` y
  `/payroll/employees` exigen `Core.People.*`, `Core.Associates.*`, `Payroll.Employees.*`
  (Operador crea y edita; eliminar/restaurar y terminar contrato son del administrador; todo rol
  existente conserva la lectura); el cliente los conoce por `GET /api/admin/permissions/mine`
  (`PermisosDelUsuario`) y `PermissionGate` vive en `Shared` —antes estaba en `Web.Client`,
  `Shared` no lo veía y era inerte—. `GET /api/core/people/{id}` devuelve la persona **completa**:
  antes faltaban 13 campos y editar en Personas los borraba. **Fase 2 (2026-10-30)**: Vendedores
  también en un paso (`POST /api/inventory/salespeople/with-person`, con `Idempotency-Key`); Proveedores,
  Clientes y Terceros son **marcas sin pantalla maestra** y su alta desde Compras, el POS y las líneas de
  comprobante abre `PersonaDialog` con `RolSimpleInicial` (antes Compras y el POS creaban la persona sin
  la marca); elegir una existente no la marca. No queda ningún buscador ad-hoc. Receta:
  `docs/manual/alta-de-persona-desde-modulos.md`. Lo fijan `LaPersonaSeEscribeEnUnSoloSitio`,
  `LosEndpointsProtegidosExigenPermiso` y la e2e `AltaDePersonaEnUnPasoTests`.
  De paso: `PAY_Employees.TerminationCause` era el `varchar(4)` del código SOLIDO y la pantalla lo
  pedía como texto libre (500 con cualquier motivo real); pasó a 120 con validador
  (`MotivoDeRetiroComoTexto`).
  **Feature 029 (2026-11-28, rama `029-ficha-persona-con-rol`, sin merge)**: Asociados, Empleados y Vendedores corrigen la persona
  **en la misma ficha** (con `Core.People.Update`; sin él, campos bloqueados con aviso) y guardan persona y rol en **un paso**
  (`PUT …/{id}/with-person`, `POST …/for-person`: un comando que llama al manejador del rol directo dentro de `EdicionConPersona`, un
  `SaveChangesAsync`, un evento). Las reglas de editar persona viven en `EdicionDePersona` (las usa también `UpdatePersonCommand`), que
  no sella `UpdatedAt` si nada cambió. Las lecturas devuelven `version` (`VersionDeRegistro`) y una versión vieja responde 409
  `*.ChangedMeanwhile`. Las cuatro secciones de persona (con Datos tributarios) van primero en las tres fichas, que abren en la pestaña
  del rol al editar. Sin migración.
- **Reingreso del asociado (2026-12-09, pedido del dueño)**: «Reingresar…» en la pestaña Afiliación de Asociados › Registro
  (`POST /api/core/associates/{id}/rejoin`, `Core.Associates.Rejoin`, sólo el administrador, con motivo y `Idempotency-Key`). Deja `Status = "A"`
  con `RejoinDate` y **conserva** `WithdrawalDate`; sacar de «Retirado» editando la ficha o por plantilla responde `Associate.UseRejoin`. En la
  misma transacción Cartera, por el puerto `IReingresoEnCartera`, desiste el retiro radicado o aprobado sin liquidar, levanta el bloqueo
  `AssociateWithdrawal` y avisa si no hay cuenta de aportes (no la abre); un retiro liquidado o por rehacer lo impide
  (`Lending.MembershipWithdrawal.SettledBlocksRejoin`). **«Retirado» es una sola regla**, la de la ficha (`Associate.RetiradoEn`, y
  `RetiradoPorFechasEn` para cortes pasados), que leen originación, ventas a crédito, cargos masivos, Transporte, el ciclo diario, la pérdida
  esperada y la carga de captaciones. La antigüedad del reingresado la decide `Originacion.AntiguedadAlReingresar` (`Reinicia` de fábrica,
  `SumaPeriodos`). Sin migración. Receta: `docs/manual/reingreso-del-asociado.md`.

- **Contabilidad (feature 009, en la rama `009-contabilidad-niif`, entrega E1)**: contabilidad
  NIIF nueva sobre 29 tablas `ACC_*`; las 33 heredadas se retiran con la migración par
  `ContabilidadNiif`, que es **destructiva con guarda** (falla si `ACC_JournalEntries` o
  `ACC_Documents` tienen filas; marcador `MIGRACION-DESTRUCTIVA-APROBADA` con respaldo y
  segundo revisor) y **vacía `PAY_ConceptDefinitionAccounts`**: tras iniciar la contabilidad
  hay que reparametrizar las cuentas por concepto. Reglas que no se negocian: **un solo
  camino al libro**, `AccountingPoster` (`Application/Accounting/Posting`) —nadie más hace
  `new AccountingDocument`/`JournalEntry` ni toca `VoucherType.NextNumber`; lo vigila
  `NingunModuloEscribeMovimientosFueraDelContrato`—; **no hay saldos guardados** (todo es una
  suma sobre `ACC_JournalEntries` con `IsPosted`); **las reglas viven en la cuenta**
  (módulos habilitados, exige tercero/documento/centro/sucursal, bancaria, de impuesto con
  tarifas) y las evalúa `AccountLineRules`; lo contabilizado **no se edita ni se borra**: se
  reversa, y sólo el módulo dueño reversa lo suyo (`Accounting.Document.ModuleOwned`). «Fecha
  ≤ hoy» sólo aplica al digitar: un módulo fecha según su operación (la nómina, al fin del
  período). El borrador manual se guarda con errores, se valida al salir de cada campo
  (`POST /documents/validate`, errores con `lineNumber`/`field`) y contabilizar es otro
  permiso (`Vouchers.Post`; cuatro ojos opcional por empresa). Toda línea lleva sucursal (la
  propuesta si no viene); el tercero es una **persona** y las entidades institucionales
  (EPS, ARL, fondos, cajas, bancos) se vinculan a la suya (`PersonId`, FR-088). Semillas
  JSON embebidas: PUC solidario —el **CUIF oficial** de la Supersolidaria, formato SIAC 2023-11-03,
  2.110 cuentas, desde el 2026-09-18; antes era una transcripción con 695 códigos, varios
  inexistentes— y comercial (1.869), **pendientes de validar por el contador**; un catálogo
  sembrado se pone al día al cambiar `version` (`SincronizacionDeCatalogo`: en su sitio, sin
  duplicar, y el plan se vuelve a copiar sólo si sigue intacto). Los códigos son regla fija por
  nivel (`LongitudDeAuxiliar`: 2/4/6 exactos; nivel 5 de 7 a 9; nivel 6 de 10 a 12) y **donde el
  catálogo no trae hijos** (127 cuentas y 6 grupos del CUIF: reservas, fondos, provisiones,
  excedentes, contras de orden) la empresa crea **cuentas propias** del nivel siguiente; donde sí
  los trae, no, salvo que la cooperativa encienda `Accounting.OwnAccountsUnderCatalog` en Parámetros del
  sistema (apagado por defecto; `CuentasPropiasBajoCatalogo`, pedido del dueño para COOFLOPAL el 2026-11-04):
  esas cuentas no existen en el CUIF. 69 rubros NIIF, 18 tipos de comprobante, 8 documentos cruce, 30 permisos
  (`Operator` digita y exporta, no contabiliza). El ingreso a cada opción del ERP queda en
  la auditoría con módulo `Navigation` (`RegistroDeAccesos` → `POST /api/audit/access`).
  Entregas: E1 (núcleo, esta rama), E2 consultas/cierres/apertura, E3 los otros seis módulos
  sobre el contrato (sus escritores muertos llevan el marcador `E3 (feature 009)`), E4
  conciliación, impuestos, exógena, activos. Recetas:
  `docs/manual/contabilidad-contrato-de-contabilizacion.md` y
  `docs/operaciones/contabilidad-primer-ejercicio.md`.
  **E2 consultas e informes + presupuesto (rama `009-e2-consultas-presupuesto`, 2026-09-20; US5
  completa y US9 adelantada de E4; US6 y US13 el 2026-09-21, abajo)**: todo saldo es una suma sobre `ACC_JournalEntries` con `IsPosted` por **un solo
  punto de lectura**, `MovimientosContables` (`Application/Accounting/Reports`): alcance de
  sucursal, todos los filtros combinables (`FiltrosDeInforme`), la **apertura siempre es saldo
  inicial**, el **cierre del ejercicio consultado queda fuera salvo `includeClosing`** (los de años
  anteriores siempre cuentan), y la reversa muestra original y espejo. `JerarquiaDelPlan` agrega
  hacia arriba en memoria (no hay saldos guardados, FR-046); los signos van **por naturaleza de la
  cuenta** y el encabezado lo dice. Trece vistas en `/api/reports/accounting/{vista}?format=`
  (`ledger` con `node=` para clase → … → auxiliar → tercero → documento cruce → comprobante →
  línea; `trial-balance`, `journal`, `general-ledger`, `voucher-list`, `third-party-statement`,
  `pending-documents`, `daily-average`, `financial-position`, `income-statement`,
  `equity-changes`, `cash-flow`, `budget-execution`; filtro `niifItem` para llegar del rubro del ESF/ERI al
  libro; rango de hasta 5 años), todas `TablaExportable` con **columnas
  ocultas** (`Clave` que empieza con `_`: `_nodo`, `_cuenta`, `_comprobante`, `_tipo`, `_rubro`)
  que la pantalla y los exportadores omiten; `Accounting.Reports.View` para json y
  `Accounting.Reports.Export` para archivo (`RequirePermissionWhenExporting`, mismo 404), cada
  exportación audita `Accounting.Report.Exported`. Los estados financieros salen del rubro NIIF
  de cada cuenta de movimiento (`SaldosPorRubro`, que mide cada cuenta **por el lado que el rubro
  espera** —clase del código, invertida si `Sign < 0`—, no por la naturaleza de la cuenta: 3510,
  1899 o 6220 descuadraban); el ESF inyecta el resultado del ejercicio en
  `ESF-PT-REJ` y deja las cuentas de orden como memorando; ECP y EFE indirecto se derivan del ESF
  con mapeos fijos (`RubrosNiif`). Presupuesto (`/api/accounting/budgets`, `ACC_Budgets` por
  versión: modificar uno aprobado exige motivo y crea otra versión) sobre cuentas de movimiento, en
  pesos, con alcance de sucursal; la ejecución compara con la vigente y muestra la inicial, y se
  sirve también bajo `Accounting.Budget.View` (`/api/accounting/budgets/execution`). Pantallas en el módulo
  (`/contabilidad/libro-auxiliar` con migas de pan, `/informes?vista=`, `/estados-financieros?estado=`,
  `/terceros?person=` —la vista consolidada del tercero—, `/presupuesto`), enlazadas desde
  `/reportes`; `TodoEnlaceDelMenuTieneSuPagina` ahora también revisa los `NavigateTo` del Centro
  de Reportes (hasta esa fecha cinco tarjetas contables llevaban a «Página no encontrada»). Dos
  defectos que las e2e destaparon fuera del módulo: **`ICurrentUserService.TenantId` es el Id
  interno** de la cooperativa («3»); la auditoría se escribe y se lee por el **PublicId** de
  `ICurrentTenantService`, así que `AccountingAuditEmitter` y `PayrollAuditEmitter` usaban la base
  Mongo equivocada y ninguna exportación ni evento explícito de nómina aparecía en la consola; y
  `COR_Branches.TenantBranchPublicId` (el vínculo sucursal contable → oficina, del que depende el
  alcance de sucursal FR-035) no lo escribía ningún comando: `CreateBranch`/`UpdateBranch` ya lo
  aceptan (una oficina, una sola sucursal: `Branch.OfficeAlreadyLinked`) y la pantalla de Agencias
  (`/maestros/agencias`) lo elige, quita y avisa qué agencias no tienen oficina; la oficina de otra
  agencia sale con su nombre y deshabilitada (`VinculoAgenciaOficina`, 2026-10-30). Una agencia sin
  oficina queda **fuera** del alcance de quien tiene oficinas asignadas (no la ve ni digita en ella);
  quien no tiene asignaciones no tiene restricción. Los filtros de los informes contables
  (`FiltrosDeInforme`) dicen el alcance (`GET /api/reports/accounting/branch-scope`,
  `MiAlcanceDeSucursalQuery`) y, si queda vacío, por qué los informes salen vacíos (2026-10-31). **No hay
  pantalla para asignar oficinas a un usuario**: sólo `POST /api/admin/users/{id}/branches`, sin quitar.
  **E2 cierre del ejercicio y saldos de apertura (2026-09-21, US6 y US13; con esto E2 está completa
  y las cinco e2e que E1 dejó pendientes —T056, T066, T077, T084, T091— escritas y verdes)**: el
  **cierre** (`CloseFiscalYearCommand`, `POST /api/accounting/periods/years/{year}/close`) exige los
  doce meses cerrados, el anterior cerrado y `AccountingSetup.ResultAccountId`, y genera por el
  contrato un `CI` (`Kind = Closing`) **fechado el 31/12 en período cerrado** —el poster lo admite
  sólo por su clase, y también le perdona «fecha futura» y el alcance de sucursal— que cancela lo
  acumulado en las clases 4 a 7 **por sucursal y centro de costo** y lleva el excedente a la cuenta de
  resultado sucursal por sucursal; sin resultados cierra sin comprobante. `ContextoDeReglas` lleva
  ahora el `DocumentKind`: al cierre no se le exige cuenta activa/habilitada, tercero, cruce ni base
  gravable (cancela lo que ya pasó), a la apertura sólo se le perdona «habilitada para el módulo».
  Reabrir (`/reopen` con motivo) reversa el CI **en su misma fecha y de su misma clase** (el reverso
  es `Closing`: las consultas lo tratan igual y todo sigue neteando), deja los meses cerrados y sólo
  admite el último ejercicio cerrado (`NotLast`); el CI no se reversa desde Comprobantes
  (`Accounting.Document.IsClosing`) y una reversión de cualquier clase tampoco (`ReversesDocumentId`).
  La **apertura** (`Application/Accounting/Opening`, `/api/accounting/opening`, pantalla
  `/contabilidad/apertura`, permiso `Accounting.Opening.Manage`) importa la plantilla —`PlantillaDeImportacion`
  escribe **sólo encabezados en la fila 1** y las instrucciones en otra hoja, porque el exportador de
  informes pone el título arriba y el lector no lo entendería— o se digita con `voucherTypeCode = "AP"`;
  cada fila pasa por las reglas de cuenta y **con un error no se guarda nada** (422 `Opening.Invalid`
  con `row`/`column`), el descuadre no es error de importación, el borrador queda `Kind = Opening`
  **fechado la víspera del primer período y sin período**, se contabiliza por `/documents` (una sola
  vigente: `Opening.AlreadyExists`; `PostDocumentCommand` la referencia en `OpeningDocumentId`) y su
  reversión es también `Opening` de la misma fecha y suelta la referencia. Las e2e que cambian todo el
  libro corren en **cooperativas aisladas del mismo host** (`ContabilidadE2E.CooperativaAisladaAsync`:
  «cierre» con primer ejercicio 2025, «apertura» con 2026), no en la compartida. Receta: runbook §7a.
  **Implantación (2026-09-22, pedido del dueño al implantar COOFLOPAL)**: (1) **carga masiva de
  auxiliares** (`ImportAccountsCommand`, `GET/POST /api/accounting/accounts/template.xlsx|import`,
  botones en `/contabilidad/plan-de-cuentas`) con la mecánica de la apertura —plantilla con
  encabezados en la fila 1, todo-o-nada, `data.errors[] { row, column }`— y **las mismas reglas que
  crear una a una**, porque reusa `CreateAccountCommandHandler.AplicarReglasAsync`: el padre es la
  cuenta viva cuyo código es el prefijo más largo (una propia y su auxiliar pueden ir en el mismo
  archivo: se ordenan por código), un código que ya existe **actualiza** —con movimientos sólo el
  nombre (`Account.Locked`), del catálogo nunca (`FromCatalog`)— y una cuenta que no recibe
  movimiento no admite reglas. (2) **la apertura se fecha donde el corte real de SOLIDO**: la
  víspera del primer período es sólo la propuesta y la fecha se mueve hasta el fin del primer
  ejercicio, nunca a un mes cerrado (`Opening.DateOutOfRange` / `.DateClosed`, en
  `AccountingPoster.FechaDeAperturaInvalidaAsync` para que el contrato y el borrador digan lo mismo);
  su `PeriodId` sigue **nulo** aunque la fecha caiga dentro de un período, que es lo que la mantiene
  como saldo inicial y fuera del cierre mensual. El borrador se edita entero hasta contabilizarlo
  (líneas por `PUT /documents/drafts/{id}` con tipo `AP`, fecha, descartar) y **volver a importar
  reemplaza sus líneas** conservando el mismo comprobante (las viejas quedan de baja, Principio XI).
  **E3 cerrada y E4 (2026-10-30, rama `claude/009-e4-contabilidad-8d71c2`, sin merge)**: E3 la absorbieron las features 012–015 (ningún
  escritor con el marcador quedó; sólo faltaban el enlace del resumido de Recaudo y validar `COR_Banks.AccountingAccountCode` como
  cuenta de Tesorería). La **conciliación bancaria es de Tesorería** (enmienda E-04 de la 015). **Activos** (`Application/Accounting/Assets`,
  `/contabilidad/activos`, módulo `ACT`, tipo `DP`): **las cuotas pendientes no se guardan** —`CalculoDeDepreciacion` (puro) reparte el
  neto en los meses que quedan, así cambiar vida útil o residual es prospectivo y un mes sin correr se acumula—; una corrida por período,
  en orden, sólo se reversa la última con su período abierto (la reversada y sus cuotas quedan de baja lógica `Reversed` para liberar el
  índice único); el activo con historia entra con `OpeningAccumulated`/`OpeningElapsedMonths`. **Impuestos** (`Application/Accounting/Taxes`):
  `TaxKind` gana `VatWithholding` e `IcaWithholding` (los certificados salen sólo de cuentas de retención; la matriz de Inventario las
  acepta para ReteIVA/ReteICA), vistas `withholdings`, `vat`, `ica`, `gmf`, `tax-form/{code}`; formularios por prefijos con selectores
  `Base|Amount|Debit|Credit|BaseDebit|BaseCredit` y 350/300 sugeridos por catálogo (semilla JSON validada); **certificados** con consecutivo por clase,
  huella del libro (desactualizado → reexpedir anula el anterior), PDF y envío, **sin los módulos de `AccountingSetup.CertificatesExcludedModules`**
  (defecto `CAR`: Captaciones certifica lo suyo). **Exógena** (`Application/Accounting/Exogenous`): formatos por año con la disposición
  como dato (`ACC_ExogenousFormats.LayoutJson`), semilla embebida `exogena-2026.json` (1001, 1003, 1005–1010, 1012; validada por la contadora el
  2026-10-31; la 1019/1020 son de la 014 y la 2276 no está) según el catálogo, menores cuantías, inconsistencias bloqueantes y avisos,
  Excel y XML `Dmuisca_…` ISO-8859-1 guardado como adjunto `ExogenousRun`. **Se siembran la primera vez y cada empresa los
  ajusta** (2026-10-31): `InitializeAccountingCommand` siembra los formularios y la exógena de los años con semilla; desde ahí, en pantalla
  (formularios, formatos nuevos con su disposición, conceptos y cuentas) o con el **plano** (`/forms/plano.xlsx|import`,
  `/exogenous/formats/{year}/plano.xlsx|import`: se baja lleno, se sube con la mecánica de la carga de auxiliares, todo o nada, y cada
  formulario o formato del archivo se reemplaza por la misma puerta que la pantalla). Una migración aditiva, `ContabilidadSatelites`. Receta:
  `docs/manual/contabilidad-satelites.md`; runbook §7d.
- **Adjuntos**: se guardan por `IBlobStore`, que tiene dos implementaciones y se elige con
  `AttachmentStorage:Provider`: `Local` (disco, desarrollo) y **`S3`** (`S3BlobStore`, 2026-09-22, los
  tres ambientes del clúster). **El archivo no pasa por el servidor** (feature 011, entrega E3,
  2026-09-23): una persona pide una autorización firmada (`POST /api/attachments/uploads`: clave, tipo,
  tamaño exacto y huella, 5 minutos), el navegador sube directo al bucket con
  `Shared/wwwroot/js/adjuntos.js` —los bytes nunca cruzan a .NET; nada de `InputFile`— y `/confirm` revisa
  lo que llegó con `FirmaDeContenido` sobre los primeros 8 KiB: `Available`, `Rejected` (motivo; el objeto
  va a la papelera) o, vencida la autorización sin objeto, `Incomplete` (se reintenta sobre la misma
  fila y clave con `/upload-url`). Bajar es un enlace firmado de 60 s (`/download-link`, auditado) que
  obliga a guardar con nombre y tipo; PILA y dispersión tienen el suyo con su `charset`. Lo que generan
  los módulos se guarda tal cual, `Direct` y ya `Available`. Hay **dos formatos**: `Direct` (todo lo
  nuevo, cifrado por el bucket, SSE-S3) y `AppEncrypted` (lo escrito antes en DEV y QA, cifrado por
  `AttachmentEncryptionService` y DataProtection), que **no se migra** y se sigue bajando por la API
  (`GET /api/attachments/{id}`, `…/file`); a un `Direct` esas rutas le responden 409
  `Attachments.UseDownloadLink`. Tamaño, tipo y vacío los responde el **handler** (`Validation.Attachments.*`,
  400, `data.maxBytes`), no el validador. Ninguna ruta de adjuntos recibe el archivo salvo `local-blob`
  (`LosAdjuntosNoPasanPorElServidor`). **El bucket necesita CORS** para los orígenes web (lo pone
  `crear-bucket-adjuntos.ps1`); sin él la subida falla en el navegador aunque la API autorice.
  El bucket de adjuntos (`ingenia365-erp-attachments`) es **otro** que el de respaldos (aquél tiene
  Object Lock a 40 días). La clave es `{prefijo del ambiente}/{cooperativa}/{aaaa}/{mm}/{guid}.bin` y
  **el prefijo no se guarda en la base** (`StoragePath` lleva la referencia sin él), así se puede mover
  el prefijo o el bucket sin invalidar lo escrito.
  **Nada se borra solo (feature 011, rama `011-adjuntos-s3-prefirmadas`, entrega E1, 2026-09-23)**:
  borrar es el acto de una persona con `Attachments.Delete`, auditado, y `DeleteAttachmentCommand`
  retira **primero el objeto y después la fila** (si la baja falla, reintentar completa; al revés
  quedaba un objeto vigente sin nada que lo nombrara). La credencial del ERP no borra **versiones**:
  el objeto queda en la **papelera de 90 días** (regla de ciclo de vida `papelera-90-dias`, la única
  purga automática, y sólo alcanza a lo ya borrado); recuperarlo o suprimirlo por Habeas Data son
  recetas de soporte con la credencial administrativa, no botones. Hasta ese día la documentación
  prometía un «GC programado» que nunca existió y borrar sólo daba de baja la fila;
  `NadieBorraAdjuntosPorSuCuenta` fija quién puede llamar a `IBlobStore.DeleteAsync`. Las reglas por
  dueño viven en **un solo sitio**, `AdjuntosDeModulo`: lo que genera un módulo (definitiva,
  dispersión, PILA) no se borra ni recibe subidas; el soporte de un comprobante exige
  `Accounting.Vouchers.View` para leerlo, `Vouchers.Create` y que el comprobante exista para subirlo,
  y **no se borra si está contabilizado o reversado** (`Attachments.OwnerLocked`; antes sólo la
  pantalla escondía el botón —ahora lo decide `canDelete` del servidor—); cualquier otro dueño no
  admite subidas todavía. Descartar un borrador con soportes pide confirmarlo
  (`Accounting.Document.HasAttachments`, `?deleteAttachments=true`). `POST /api/attachments`
  (multipart) **se retiró sin alias**: permitía colgar un archivo de cualquier dueño. El grupo lleva
  el limitador de concurrencia `adjuntos` (32 + 64 en cola por réplica, 429 `Attachments.Busy`).
  Con `Provider = Local` y fuera de Production el almacén local **imita a S3** con tokens de
  DataProtection y rutas anónimas `/api/attachments/local-blob/{token}`. **E2, credenciales temporales**
  (IAM Roles Anywhere, sin costo): **activo en los tres ambientes** (DEV y QA desde el 2026-09-23,
  producción desde el 2026-09-24 con `release e0c97b9`; no queda ninguna llave permanente). La API toma una sesión
  de una hora del sidecar `aws_signing_helper serve` (en `127.0.0.1:9911`, imitando al IMDSv2), con
  un rol por ambiente acotado a su prefijo, sin listar ni versiones. Piezas:
  - `tools/scripts/crear-certificados-adjuntos.ps1`: CA propia fuera del repo y del clúster, un certificado
    por ambiente que vence en un año; al instalar reinicia la API porque el sidecar lee el certificado sólo
    al arrancar;
  - la pila `docs/operaciones/plantillas/adjuntos-roles-anywhere.yaml`;
  - el componente de GitOps `components/adjuntos-roles-anywhere`, **sin sondas**, porque `serve` sólo
    escucha en 127.0.0.1;
  - `probar-credencial-adjuntos.ps1`: 14 comprobaciones de permisos desde un pod de prueba;
  - `revocar-certificado-adjuntos.ps1`: la CRL.

  La receta del paso a producción, con su tropiezo, en `docs/operaciones/despliegue-adjuntos-directos.md`. Falta la verificación en MAUI (E4);
  `specs/011-adjuntos-s3-prefirmadas/`. Hasta ese día los tres ambientes escribían en un PVC `local-path` sin
  redundancia, fuera de los respaldos y `ReadWriteOnce` —con un segundo nodo, una de las dos
  réplicas de la API no habría podido montarlo—; se migró con el volumen vacío en producción, y el PVC `erp-attachments` se retiró de los tres
  ambientes el 2026-09-24 (vacíos; GitOps `431092b`). El
  health check `blobstore` **escribe y borra** un objeto (listar no prueba que se pueda escribir) y
  se lo pregunta al almacén (`IBlobStore.ProbarAsync`), no al disco. Receta:
  `docs/operaciones/adjuntos-en-s3.md`.
- **Actualización masiva de productos (feature 016)**: un solo camino, `ActualizadorDeProductos`. La plantilla
  `inventory.products-update` y el formulario (`/inventario/actualizacion-masiva`) terminan ahí; el formulario arma filas de la
  plantilla y corre por `EjecutorDeImportacion.EjecutarFilasAsync`, con la misma revisión, el mismo todo o nada y la misma auditoría.
  **Este repositorio es público**: `tools/implantacion/cooperativas/*/` lleva documentos y saldos y no se sube.
- **Tesorería con flujo claro (feature 034, 2026-12-03)**: las pantallas hablan en **cuatro etapas** (por pagar, programado, en proceso,
  pagado, más «devuelto o anulado»); los estados internos no cambian y los nombra **un solo sitio** por lado (`NombresDeTesoreria` en
  Application, `EtapasDeTesoreria` en Shared). Cuentas por pagar se unió a la Bandeja (`/tesoreria/cuentas-por-pagar` redirige); programar
  varias es `POST /api/treasury/payables/orders/bulk`, **todo o nada** con `data.lines`. Cada orden tiene su recorrido
  (`GET /api/treasury/payment-orders/{id}/trace`), armado de sus tablas, sin leer la auditoría. El **egreso directo es una sola operación
  del servidor** (`/api/treasury/direct-payments`: `setup`, `review` sin grabar, y el registro con `Idempotency-Key`) dentro de
  `TransaccionExplicita`: aprobar y enviar son pasos opcionales con punto de guardado; si un paso obligatorio falla no queda nada. Su tipo de
  comprobante lo fija `TES/Egreso.TiposDeComprobante` (defecto `CG`) y lo exige el servidor; vive en `Application/Egresos` porque Tesorería
  no conoce Contabilidad. **Reverso controlado (D-04, 2026-12-04)**: `GET/POST /api/treasury/payment-orders/{id}/reversal`
  (`Treasury.Payments.Reverse`, motivo, fecha entre la del pago y hoy, otra persona que la que confirmó salvo `UnaPersonaHaceTodo`) sólo
  para cuenta por pagar contable y orden manual por transferencia o pago a tercero (la agrupada con su agrupadora); **enmienda FR-199
  sólo para ellas**: el giro de un origen, el cheque y la factura de proveedor no se reversan aquí, ni lo conciliado, lo confirmado por
  extracto o lo que Contabilidad rechazó. Deja un resultado `Reversed` (la orden queda `Reversed`, final: la UK `(PaymentOrderId, Outcome)`
  no admite otro «girada»), el comprobante de pago anulado (sin columna: lo dice el resultado) y el hecho `PagoGiradoReversado` (PGR, `TP`),
  el espejo exacto de los hechos del pago con `originalFactType` por línea: Contabilidad la resuelve con las reglas del hecho original. Las
  órdenes de una cuenta por pagar contable llevan su propio `OriginOrderPublicId` (con el del documento chocaban en la UK
  `(Origin, OriginOrderPublicId)`, también en pagos parciales); el documento va en `SourceDocumentPublicId`. Pendiente: la prueba a mano.
  Receta: `docs/manual/tesoreria-egreso-directo.md`.
- **Cotejo con cifras de referencia (2026-11-28, implantación)**: menú «Implantación», `/implantacion/cotejo/{cuentas|terceros|creditos|cuentas-de-asociados|asociados}`,
  un permiso por área (`Implantacion.Cotejo.Contabilidad/.Cartera/.Captaciones/.Asociados`, los siembra la API y los trae el rol integrado `Implantacion`, que sólo tiene esos cuatro). Se sube el archivo de la cooperativa,
  el ERP calcula al corte y dice partida por partida cuadra / diferencia / sólo en el ERP / sólo en la referencia; resumen por grupo, detalle y Excel.
  **Sin estado y sin migración**: no guarda el archivo; cada cotejo deja `Implantacion.Cotejo.Realizado` con la huella SHA-256. Motor puro
  `Application/Implantacion/Cotejo/MotorDeCotejo` y una `IFuenteDeCotejo` por opción, que leen por los puntos únicos de siempre (`MovimientosContables`,
  `CarteraAlCorte`, el libro de cuentas). Receta: `docs/manual/cotejo-cifras-de-referencia.md`.
- **Canal IngenIA Conecta (feature 028, `specs/028-canal-conecta/`)**: la facturación electrónica sale por Conecta,
  la plataforma propia de facturación (repositorio hermano `Conecta365`, que este repositorio **no** modifica).
  Por cooperativa hay tres modos:
  - `SIMULADO`;
  - `CONECTA-PRUEBAS`: sólo `Testing`, con el tenant de Conecta en `Habilitation`;
  - `CONECTA`: sólo `Production`, sólo en un proceso de producción con la sección
    `ElectronicInvoicing:Channels:CONECTA`, con el permiso `ElectronicInvoicing.Settings.ActivateProduction` y la
    confirmación `PRODUCCION`.

  El client id y el secret van **sólo** en el Secret `erp-fe-credenciales` (`{tenant}.{canal}.json`). La vigencia
  guarda el tenant de Conecta y la **clave** de un extremo de la lista blanca de `appsettings`, nunca la URL, así el
  secreto no viaja a un host leído de la base. El ERP sigue numerando: Conecta lo acepta desde su v0.1.4
  (2026-11-28, pedido D1) en los prefijos con `clientAssignsNumber`, y la compuerta `ConectaAceptaNumeroDelErp` está encendida sólo
  para `CONECTA-PRUEBAS` en PDN. Un 409 de número ocupado sólo se adopta si el total coincide. La vigencia elige la **representación
  gráfica** (`GraphicRepresentationBy`, sellada en cada documento, migración aditiva `RepresentacionDelProveedor`): con la del proveedor el
  seguimiento baja el PDF de Conecta (`/pdf`), lo guarda como la del documento y lo adjunta; si no la hay tras tres seguimientos, la del ERP. §15 de
  `dian.md` se reescribió: el «servicio central» de la 010 se retiró y Conecta hace de software propio o de
  proveedor.
- **Reportes**: QuestPDF (16 reportes)
- **Nómina (feature 005)**: el cálculo es un **motor puro en Domain**
  (`Payroll/Calculation/PayrollCalculationEngine`) que recibe todo por parámetro
  —período, empleado con su historial de salarios, novedades, definiciones de
  conceptos y parámetros legales vigentes— y devuelve líneas con explicación. **No hay
  un solo valor legal escrito en el código**: salario mínimo, auxilio, UVT,
  porcentajes y tablas viven en `PAY_PayrollLegalParameters` con vigencia, y la prueba
  de arquitectura `LaNominaNoTieneValoresLegalesFijos` sólo admite en `Domain/Payroll` y
  `Application/Payroll` los literales decimales `0, 1, 2, 0.5, 12, 15, 30, 100, 360`.
  Cinco formas de cálculo (valor fijo, porcentaje sobre base, cantidad × unidad, tabla
  por rangos, suma de conceptos), sin fórmulas libres. Los **casos dorados** son JSON en
  `tests/IngenIA365ERP.Domain.Tests/Payroll/Calculation/Casos/` con valores calculados a
  mano. Las corridas (`PAY_PayrollRuns`, `…RunEmployees`, `…RunLines`, bajo
  `Entities/Payroll/Transactions`) son **inmutables** (Principio XI): recalcular crea
  una versión y deja la anterior `Superseded`; aprobar genera el comprobante `NM` en la
  misma transacción; reversar deja un asiento espejo y reabre el período. La semilla
  deja plan por defecto, 40 conceptos, 33 parámetros con vigencia 2026, las cinco clases
  de riesgo ARL y el `NM`; lo que no deja (cuentas por concepto, período contable, la
  clase ARL de cada ficha) está en `docs/operaciones/nomina-primer-periodo.md`. La ficha
  guarda la **fila** de `PAY_WorkRiskRates`, no la clase: la clase es su `Code`, y hasta
  el 2026-09-11 el cargador tomaba el Id como clase y nadie sembraba la tabla ni la
  pantalla dejaba elegirla, así que toda liquidación salía «sin clase de riesgo ARL». La
  ficha también guarda fondo de cesantías (`SeveranceFundId`, entero desde el 2026-09-12)
  y caja de compensación (`FamilySubsidyId` → catálogo `PAY_FamilyCompensationFunds`,
  sin semilla). La **tabla de retención propia de un plan** (`/nomina/parametros-retencion`,
  `PAY_WithholdingParameters.PayrollPlanId`, desde el 2026-09-19) entra al cálculo por
  `TablaDeRetencionDelPlan`: si el plan del período tiene tramos, reemplazan a
  `RETEFTE_TABLA_UVT` sólo para esa corrida; sin tramos, la tabla legal. Hasta entonces la
  pantalla escribía sobre la «empresa nómina» del legado y la liquidación no la miraba. La **fecha de ingreso** se corrige desde la ficha (`UpdateEmployeeCommand.HireDate`,
  nula = no cambia) mientras no haya nómina aprobada del período, novedad en período cerrado
  antes ni cambio de salario anterior (`Employee.HireDateLocked`); el cambio de salario inicial
  se mueve con ella. Hasta el 2026-09-18 el PUT no la llevaba y la pantalla la mostraba editable.
  **Feature 006 (2026-09-12)**: periodicidades `TenDay=10` y `Weekly=7` (el valor del enum ES la
  base de proporción); cada período lleva `SubPeriodNumber` e `ImputationYear/Month`
  (`PeriodCalendar` los propone y valida la duración); las recurrentes tienen `ApplyOn`
  (cada período / primero / último del mes; **la misma orden no se registra dos veces**:
  `RecurrenteRepetida` rechaza otra recurrente activa del mismo empleado y concepto con vigencia
  cruzada si el concepto no admite repetirse, o idéntica en cantidad y valor si lo admite; el
  materializador aplica la misma regla a las ya registradas —entra la más antigua, el cálculo avisa—
  y **no vuelve a generar una novedad anulada por una persona** en ese período, sólo la anulada por
  el descarte del borrador. El 2026-09-19 en producción quedó una deducción registrada dos veces porque
  «Nueva recurrente» abría con el buscador y los resultados del empleado anterior —los tres diálogos de
  Novedades comparten `_buscarEmpleado`/`_empleadosEncontrados` y ése no los limpiaba—, salía doble en
  cada cálculo y anularla no servía); «Descartar borrador» deja la corrida `Superseded`
  con `DiscardedAt/By/Reason` y el período en `Open`; el centro de reportes
  (`/api/reports/payroll/{vista}?format=`) produce `TablaExportable` y la exporta con
  ClosedXML, OpenXML y QuestPDF desde `API/Reports/Exportadores`. El **cálculo preliminar** anterior
  (`POST /api/payroll/process`, salud y pensión fijas al 4 %) se retiró sin alias.

- **Nómina (feature 010, entrega N1, rama `010-nomina-prestaciones-pila-dian`, 2026-09-21)**: prima
  de servicios, cesantías e intereses del año, vacaciones y liquidación definitiva por retiro. Las
  corridas llevan **`Kind`** (`Ordinary`, `ServiceBonus`, `Severance`, `Vacation`, `Settlement`),
  `CutoffDate`, `PayDate` y período nulo en las especiales; el cálculo es **otro motor puro**,
  `Domain/Payroll/Settlements/SettlementCalculationEngine` (casos dorados en
  `Domain.Tests/Payroll/Settlements/Casos/`), sobre el mismo `Explanation` y las mismas listas
  `Required` de parámetros por proceso (`GET /api/payroll/legal-parameters/missing?process=`).
  **Un ciclo común** en `Application/Payroll/Settlements/Common` (`SettlementRunPersister`,
  `SettlementRunWorkflow` con gancho `antesDeGuardar`; `SettlementAccountingPoster` con
  `SourceType` por tipo, comprobante fechado al **corte**, D-04) y una ruta, un permiso y una
  pantalla por tipo (`/nomina/prima`, `/nomina/cesantias-anuales`, `/nomina/vacaciones`,
  `/nomina/liquidacion-definitiva`); las rutas ordinarias `approve/reverse/discard` rechazan
  `Kind != Ordinary` (`Payroll.Settlement.UseSettlementRoute`). Reglas que no se negocian:
  las **políticas de la empresa** viven en `PAY_CompanyPolicies` **con vigencia** (11 claves de
  `CompanyPolicyKeys`; `PayrollPolicyReader` es el único lector y la fila sembrada manda sobre
  `COR_SystemSettings`, por eso `NominaE2E` abre la vigencia `AllowSameUserApproval`); toda
  liquidación se contabiliza **contra la provisión acumulada** del empleado y la diferencia va
  al gasto o se libera (`*_AJUSTE_PROV`; `ProvisionBalanceReader` informa siempre las cuatro
  provisiones, en cero si no hay historia: si no, la provisión quedaba en negativo); el
  **saldo inicial** de prestaciones es la **fila vigente**, no la suma de ajustes; **un solo
  pagador del último tramo** (D-29): el retirado con definitiva aprobada dentro del período no
  entra a la ordinaria, la definitiva liquida el tramo con las novedades del período abierto y
  los dos borradores se marcan `Stale` entre sí; las vacaciones se pagan anticipadas por
  **días del calendario comercial** (D-01, D-31) y la ordinaria recibe `AUSENCIA_VACACIONES`
  informativa (sin período que la cubra, aprobar responde `PeriodMissing`); la definitiva
  propone los **descuentos de Cartera** (crédito y libranza por `DeduccionAlRetiroModo`; cuotas
  causadas con la regla `ApplyOn`) que sólo se bajan con motivo auditado, recauda por
  obligación dentro de la misma unidad de trabajo, cierra la ficha y genera el documento para
  firma; `POST /api/payroll/employees/{id}/terminate` **se retiró sin alias**. Semillas:
  16 conceptos (`WellKnownConceptCodes.SettlementOnly`, sin cuentas), ~40 parámetros con
  `Source`, 9 motivos de retiro (Order 72), festivos Ley 51 2026–2028 (74), políticas (75);
  los permisos (`Payroll.ServiceBonus/Severance/Vacations/Settlements/BenefitBalances/CompanyPolicies/Holidays`
  y los de N2–N4) los siembra la API al arrancar, **no el DbMigrator**. Dos migraciones
  aditivas (`NominaPrestacionesYDian`, `SettlementDeductionsUnicosEntreVivas`). Receta:
  `docs/manual/liquidaciones-especiales.md`; runbook `docs/operaciones/nomina-primer-periodo.md` §4d.
  N3 (nómina electrónica: servicio central **sin estado**, modo «software propio» de cada
  cooperativa primero) sigue pendiente.

- **PILA y procedimiento 2 (feature 010, entrega N2, misma rama, 2026-09-21)**: la planilla de
  aportes (Res. 2388/2016, archivo tipo 2, planilla E) y el porcentaje fijo semestral del art. 386.
  **El layout es dato versionado**, un JSON embebido con vigencia
  (`Application/Payroll/Pila/Layouts/at2-v30-2026-07-24.json`, 22 campos / 358 posiciones y 98 / 693;
  `PilaLayoutCatalog` elige el vigente por fecha): una versión nueva del anexo es un archivo nuevo,
  no lógica. Todos sus campos llevan `verified = false` hasta que el dueño lo coteje con el anexo
  v30 y una planilla pagada (T094); mientras tanto **sí es vigente** y generar deja la alerta
  `Pila.LayoutSinCotejar` (D-43). **Otro motor puro**, `Domain/Payroll/Pila/PilaBuilder` (+
  `PilaValidator`, `PilaWriter`; casos dorados en `Domain.Tests/Payroll/Pila/Casos/` con el archivo
  `.esperado.txt` byte a byte, regenerable sólo a propósito con `PILA_ESCRIBIR_ESPERADO=1`): una
  línea base por cotizante y una por cada novedad con IBC propio (IGE, LMA, VAC, SLN, IRL), ING y
  RET en la misma línea, IBC ≥ 1 SMMLV proporcional y ≤ 25, integral al 70 %, al peso superior,
  aportes al múltiplo de 100 superior, ARL 0 en IGE/LMA y por política en VAC, SLN sólo pensión
  del empleador, FSP con la tabla vigente o **la de transición según la ficha** (Ley 2381 desde
  2027-04), exoneración del art. 114-1 = política **y** lo **devengado** bajo 10 SMMLV (no el IBC).
  Sin valores legales en el código: `PilaParameterCodes.Required` con vigencia. Datos nuevos:
  `PilaCode` (6, admite guion) en EPS, pensiones (+ `IsAccai`), ARL, cesantías y cajas —distinto
  del `Code` de la cooperativa—, `PAY_PilaSettings` (clase de aportante, forma, ARL, operador,
  DIVIPOLA y actividad de la sede). Reglas: **validar no guarda** y lista las inconsistencias con
  la taxonomía del operador (bloqueante / alerta), campo, empleado y ruta; **generar con
  bloqueantes deja una generación `Validated` sin archivo** con las inconsistencias guardadas;
  con alertas exige reconocerlas; regenerar crea la versión siguiente y deja la anterior
  `Superseded` con su archivo; el **cuadre** (FR-027) compara el archivo con los conceptos de
  aportes de las corridas del mes por subsistema **antes de descargar** y con diferencia la
  descarga exige reconocerla —una diferencia de redondeo en la ARL es normal: la ordinaria
  redondea al múltiplo más cercano y la planilla al superior—; marcar cargada anota el radicado y
  el período ya no se regenera (planillas N y A se digitan en el operador). El **procedimiento 2**
  es `Domain/Payroll/Withholding/FixedRateCalculator` sobre la misma `DepuracionDeRetencion` y
  `RangeTableLookup` de la ordinaria: doce meses anteriores (prima sí, cesantías e intereses no),
  aportes reales, secuencia por política `P2SecuenciaDepuracion`, ÷ `RETEFTE_P2_DIVISOR` o los
  meses de vinculación, tabla vigente o del plan; aprobar **cierra** la vigencia anterior de la
  ficha la víspera y abre la nueva con `Origin = Calculated` (R8, D-44: `SetEmployeeWithholding`
  también cierra en vez de reemplazar). Rutas `/api/payroll/pila` (`Payroll.Pila.*`) y
  `/api/payroll/withholding-rates` (`Payroll.WithholdingRate.*`); pantallas `/nomina/pila` y
  `/nomina/retencion-procedimiento-2`; vistas `pila-lineas`, `pila-cuadre`,
  `pila-inconsistencias`, `retencion-p2`. Migración aditiva `NominaPilaYNominaElectronica` (trae
  también las cuatro tablas de N3, D-12). Lo que sigue siendo del dueño: cotejar el layout y pasar
  el `.txt` por el validador de Aportes en Línea (SC-004), cargar los códigos PILA y confirmar la
  secuencia del procedimiento 2 (8h). Recetas: `docs/operaciones/pila-primera-planilla.md`,
  `docs/manual/retencion-procedimiento-2.md`.

- **Dispersión bancaria (feature 010, entrega N4, misma rama, 2026-09-21)**: la nómina paga por
  archivo plano y «marcar enviado» deja pagados a todos los del archivo en una transacción
  (`PayrollPayment` con `BankDisbursementFileId`, medio `Transfer`, la misma referencia; la corrida ya
  no se reversa). **El formato es un dato de Core ligado al banco, no de nómina** (D-42, pedido del
  dueño para que los planos de otros bancos y los pagos de tesorería y contabilidad usen lo mismo):
  `COR_BankFileFormats`/`COR_BankFileFormatFields` con `BankId` nulo = genérico, `Scope`
  (`PayrollDisbursement`, `SeveranceDeposit`, `SupplierPayments` reservado) y vigencia; **un solo motor**,
  `Application/Common/BankFiles/FlatFileWriter`, que no conoce la nómina —recibe contexto (empresa,
  cuenta origen, lote) y líneas con orígenes genéricos `Payee*`/`Amount`/`Concept`; los `Employee*`,
  `NetAmount`, `PaymentConcept` del contrato son sinónimos—; nómina aporta `PayrollDisbursementLines` y
  guarda sus archivos inmutables en `PAY_BankDisbursementFiles`/`Lines` (adjunto no borrable con
  SHA-256, subido **antes** de guardar la fila); la consignación de cesantías por fondo ya escribe con
  el mismo motor. Reglas: dos formatos activos del mismo banco y ámbito no se cruzan en el tiempo
  (los genéricos tampoco entre sí, `Core.BankFileFormat.Overlaps`); uno que ya generó archivos **no
  cambia de estructura** (`InUse`: se cierra la vigencia y se crea la versión nueva); la cuenta origen
  no va en el formato sino que se elige al generar entre las cuentas bancarias del plan
  (`GET /api/accounting/accounts/bank-accounts`) y debe ser del banco del formato; un empleado va a lo
  sumo a un archivo no anulado de su corrida; un archivo `Sent` no se anula (las marcas se retiran una a
  una). **D-10 resuelto**: `COR_Banks.TransferCode` **es** el código ACH (el `codtras` de SOLIDO); sin él
  el empleado queda en pendientes (`BankCodeMissing`), igual que sin cuenta (`NoBankAccount`). Rutas
  `/api/core/bank-file-formats` (`Core.BankFileFormats.View/Manage`) y `/api/payroll/disbursements`
  (`Payroll.Disbursement.View/Generate/MarkSent`); pantallas `/maestros/formatos-bancarios` (campo a
  campo o JSON pegado, vista previa con una corrida real) y `/nomina/dispersion`; botón «Archivo de
  dispersión» en las cinco relaciones de pago; vista `dispersion` del centro de reportes. Semilla
  `CSV-GENERICO` (Order 76); `AVVILLAS-1` inactivo y sin campos sólo si hay un banco «VILLAS»: el layout
  real de AV Villas lo aporta el dueño (T147) y se carga como dato. Migración aditiva
  `NominaDispersionBancaria` (su scaffold arrastró un cambio de índice de vacaciones ya hecho y se
  limpió antes de salir). Receta: `docs/manual/dispersion-bancaria.md`; runbook §4e.

- **Cuenta contable por entidad (2026-11-12, pedido de COOFLOPAL)**: EPS, fondos de pensiones, ARL, fondos de
  cesantías y cajas tienen `PayrollAccountId` opcional (migración par aditiva `CuentaContablePorEntidadDeNomina`).
  Si la entidad de la línea lo tiene, **reemplaza la cuenta crédito del concepto** en `PayrollAccountingPoster` (ordinaria
  y especiales) con la entidad como tercero del crédito; el débito sigue siendo el del concepto. Qué líneas son de una
  entidad lo decide **un solo sitio**, `TercerosDeNomina.EntidadDeLaCuenta`: aportes y provisiones con entidad y las
  deducciones de ley (`SALUD*`, `PENSION*` salvo voluntaria, `FSP`, `FDO_SOLID*`), cuyo débito sigue con el empleado. La
  cuenta se valida como la del concepto (`CuentaDeEntidad.ResolverAsync`) y el diálogo de cuentas de Conceptos avisa
  (`GET /api/payroll/concept-definitions/{code}/entity-accounts`). Receta: `docs/manual/cuenta-contable-por-entidad.md`.

- **Inventario comercial (feature 012, rama `012-inventario-comercial`, entrega I1, 2026-09-26; rama
  local, sin merge ni despliegue)**: un módulo comercial nuevo en reemplazo del traslado a medias de
  SOLIDO, por entregas (I1 núcleo; I2 integración con Contabilidad; I3 ventas y POS; I4 documentos
  electrónicos DIAN; I5 compras completas y costeo avanzado; I6 comercio ampliado; IC crédito con
  Cartera, bloqueada por D-02). **I1 construyó**: catálogo (unidades con conversiones, categorías,
  marcas, grupos contables con vigencia por producto, productos con códigos de barras e impuestos,
  causas de ajuste, canales), bodegas con ubicaciones y **bodega de tránsito por sucursal**, kardex y
  existencias, costo promedio ponderado (cooperativa o bodega), períodos con cierre y reapertura,
  saldo inicial y **activación bodega por bodega** con cifras de referencia (`/inventario/cifras-de-referencia`; ninguna pantalla nombra al sistema anterior) y comparativos, compra directa,
  recepción, factura y notas del proveedor, devolución y eventos RADIAN, traslados en dos pasos con
  diferencias aprobadas, movimiento entre ubicaciones, conteo físico con foto y ajuste aprobado, reorden
  y quiebre, nueve vistas en `/api/reports/inventory/{vista}` (`kardex`, `stock`, `valuation`,
  `legacy-comparison-kardex`, `legacy-comparison-valuation`, `radian-events`, `count-differences`,
  `documents`, `reorder-alerts`), vendedores como rol (`RolDeVendedor`, `/ventas/vendedores`), y la
  **plataforma** en `Application/Common` que no sabe de inventario: bandeja de salida de mensajes
  (`COR_IntegrationMessages`), ejecución por cooperativa (`IEjecutorEnCooperativa`, actor «Proceso de
  integración», `ProgramadorDeTareas`, arrendamientos `COR_BackgroundLeases`), idempotencia
  (`Idempotency-Key` → `COR_OperationKeys`), parámetros con vigencia (`COR_ParameterVersions`, un
  lector y un escritor), aprobaciones multinivel con montos por permiso (`COR_Approval*`,
  `SEC_PermissionAmountLimits`, aprobador presente con passkey o TOTP), alcance por bodega, alertas
  (`COR_Alerts` sobre `COR_Notifications`), catálogo tributario de Core, perfil tributario de la
  persona, DIVIPOLA, dieciséis plantillas de importación con revisión previa y auditoría con entrega
  garantizada y **cadena de sellos**. Tres migraciones pares: `RetiroDelInventarioHeredado`
  (**destructiva con guarda**: borra 23 tablas `INV_*` heredadas, conserva `INV_Salespeople`, se niega
  si alguna tiene filas sin la fila `COR_SystemSettings` `INV.RetiroHeredado.Aprobado`; diagnóstico del
  2026-09-25: 0 filas en todas las bases de DEV, QA y PDN), `PlataformaParaInventario` (19 tablas de
  plataforma y columnas en `COR_People`, `COR_Cities`, `COR_Branches`, `COR_Notifications`) e
  `InventarioComercialNucleo` (39 tablas `INV_`, `pg_trgm` para la búsqueda). Semillas Order 77–83
  (unidades, tipos de bodega, causas, un tipo de documento por clase con su consecutivo, tributario,
  DIVIPOLA, tipos de alerta); los permisos `Inventory.*` los siembra la API al arrancar, enteros desde
  I1. Rutas de pantalla `/inventario/*` (31), `/compras/*` (9), `/ventas/canales`, `/ventas/vendedores`,
  `/maestros/impuestos`. Reglas que no se negocian:
  **Inventario no escribe asientos ni conoce cuentas** (Q2 B): no lee ni escribe tablas de
  Contabilidad ni de Cartera (`InventarioNoConoceContabilidadNiCartera`); lo que cruza, cruza por
  **mensajes nacidos en la misma transacción** que el documento, por el único escritor
  `EmisorDeMensajes`, que nunca guarda (T7–T12); el mensaje lo origina la persona, nunca el proceso.
  En I1 **no hay despachador**: los mensajes quedan `Pending`/`InBatch` hasta I2, y el modo de paso
  (`EnLinea`, `PorLotes`, `NoPasa`) se sella al confirmar. **Sin contabilidad iniciada el defecto es
  `NoPasa`** (`ModoDePasoVigente`, decisión del dueño del 2026-09-26; lo pregunta
  `IContabilidadParaInventario.SinIniciarAsync`): con el defecto «en línea» una cooperativa nueva no
  confirmaba nada; un modo guardado a propósito se respeta. **Todo lo que mueve inventario es un
  `INV_Documents`** con su clase (34, fijas en `ClasesDeDocumento`, no son columna) y un tipo de la
  cooperativa; **un solo flujo de confirmación**, `ConfirmacionDeDocumento` (relectura → aprobación →
  guardia fiscal y validación previa → cerrojo → efecto de la clase → número → mensajes → un
  `SaveChanges`), con una estrategia `IEfectoDeClase` por clase. **El kardex es un hecho y las
  existencias son proyección**: `RegistroDeKardex` es su único escritor (más la reconstrucción, que no
  toca el kardex; `NadieEscribeElKardexFueraDelRegistro`), rechaza todas las líneas que no caben antes
  de escribir, y la verificación nocturna `inventario.integridad` compara. **Cerrojo pesimista en orden
  fijo** (setup → bodegas → orígenes → costo/existencias/detalle → numeración, por `Id`, igual en los
  dos motores) **y la numeración al final** por `Numerador` (`SoloElNumeradorNumera`; el borrador y lo
  que queda en aprobación no consumen número) (T15, T16). Lo confirmado **no se edita ni se reversa**:
  la **anulación es un documento nuevo** (`Voiding`, con su fecha, al costo del original, con
  `AjusteDeCostoReconocido` si la entrada ya promedió; `LoDeInventarioNoSeReversa`). Retroactivo
  rechazado en I1 salvo el saldo inicial de una bodega `NotActivated` y los ajustes de conteo
  (excepción de puesta en marcha, caso dorado 17). Precisión por alias (`PrecisionDeInventario`:
  cantidad 18,4; costo y factor 18,6; monto 18,2; tarifa 9,6 como fracción;
  `LasCantidadesYCostosTienenSuPrecision`). Toda escritura con `Idempotency-Key`
  (`LosComandosDeInventarioLlevanClave`); todo trabajo de fondo por `IEjecutorEnCooperativa`
  (`NingunTrabajoDeFondoOperaSinCooperativa`); la segregación compara `SEC_Users.Id`, nunca el entero
  del token (`LaSegregacionNoUsaUserIdDelToken`); sin valores legales en el código
  (`ElComercioNoTieneValoresLegalesFijos`, `LaUvtSeLeeEnUnSoloSitio`). **En producción ninguna bodega
  se activa en I1**: sin la consulta de saldos de I2, `POST …/activation` responde
  `Inventory.Activation.AccountingUnavailable` (fuera de producción se activa aceptando la diferencia
  con permiso y motivo). Para las entregas que siguen quedan fijadas en el diseño —sus puertos todavía
  no existen en el código; sí las pruebas de arquitectura que los vigilan—: **la factura por el puerto
  `ICanalDeEmisionElectronica`** con modelo canónico propio y el proveedor tecnológico sólo en su
  adaptador (`ElProveedorTecnologicoSoloLoConoceSuAdaptador`, `LasCredencialesDeFacturacionNoTocanLaBase`),
  **crédito provisional hasta IC** (consultas a Cartera por `IConsultasDeCartera`, sin HTTP), y el
  número de tarjeta que no se guarda (`LosPagosNoGuardanElNumeroDeTarjeta`). La auditoría de los módulos
  encadenados (Inventory, ElectronicInvoicing, Integration, Approvals, Alerts, Parameters, Taxes,
  PaymentMeans, Navigation; **Accounting fuera**, C1) va por `COR_AuditOutbox` en la transacción y la
  sella y lleva a Mongo `AuditOutboxForwarder`, con anclas HMAC de una clave propia (`AnchorKeyVersion`,
  nunca `dev-v1`; la de desarrollo tiene su secreto en el repositorio); la verificación es manual
  (`POST /api/audit/integrity/verify`, pestaña «Integridad» de `/admin/auditoria`): **no hay verificación
  nocturna de la cadena**. Verde al cierre de I1: e2e «Inventario e2e» en PostgreSQL y SQL Server (398
  pasan y 6 omitidas con motivo en cada motor). Recetas: `docs/manual/inventario-documentos-y-kardex.md`,
  `docs/manual/plataforma-de-integracion.md`, `docs/manual/plantillas-de-importacion.md`; runbooks
  `docs/operaciones/inventario-retiro-heredado.md`, `docs/operaciones/inventario-puesta-en-marcha.md`,
  `docs/operaciones/auditoria-cadena-de-sellos.md`. Pendiente del dueño antes de promover: segundo
  revisor y respaldos por base (T985), usuario de Mongo sólo de inserción y clave de anclas propia en
  producción (T986), confirmar D8/D9/C10 (T987), QA en DEV/QA y MAUI a mano (T996, T997).

- **Caja única y conteo del efectivo (2026-11-23, pedido del dueño)**: `Caja.FormaDeConteoDelEfectivo` (RCD; `AElegir` por defecto,
  `Denominaciones`, `ValorGlobal`) rige el conteo al abrir y arquear en Recaudo y en el punto de venta; el arqueo muestra por medio sólo su forma de
  contarlo, la diferencia mientras se cuenta y el motivo sólo si hay diferencia. `Caja.SesionUnica` (apagado): la sesión de Recaudo abre la caja del
  punto de venta vinculada (`RCD_CashBoxes.PosCashRegisterPublicId`, `INV_CashSessions.LinkedSessionPublicId`) con base cero y al arquear la cierra
  cuadrada (efectivo a la caja fuerte) y entra lo recibido (`CashMovementKindR.FromPointOfSale`; el efectivo emite `Caja` ← `PuenteDelPuntoDeVenta`)
  para un solo arqueo. Coordinador sin transacción propia, `CajaUnica`, con claves derivadas. Migración aditiva `CajaUnica`. Receta:
  `docs/manual/caja-unica.md`.
  - **Revisión del 2026-11-25** (pedido del dueño: «simple y seguro»):
    - Los parámetros `RCD` se cambian en Recaudo → Configuración → Parámetros (`/api/receipts/parameters`, `Receipts.Setup.*`) y los `TES` en
      Tesorería → Parámetros (`/api/treasury/parameters`, permisos nuevos `Treasury.Parameters.View/Manage`). Antes no tenían pantalla; las dos usan
      `ParametrosDelModulo`. Receta: `docs/manual/parametros-de-recaudo-y-tesoreria.md`.
    - `Caja.SesionUnica` no se enciende sin una caja unida ni sin la cuenta puente (`RequisitosDeLaCajaUnica`).
    - El arqueo se comprueba antes de cerrar el punto de venta (`CheckClosingCountQuery`, sin escribir ni auditar).
    - Entra lo **contado** por ese cierre, y no se pide dos veces.
    - No se abre una segunda caja vinculada en la misma sesión, y un medio en negativo se rechaza antes.
    - El sorpresivo suma lo vendido.
    - La remesa del cierre del día excluye las sesiones vinculadas.

- **Autorización general y cambio de plazo (2026-11-24, pedido del dueño)**: «Autorización general (todas las finalidades)», preseleccionada en
  Autorizaciones del titular, registra en un paso **una decisión por finalidad y canal** (`AutorizacionGeneral`, `POST …/authorizations/general`): con
  soporte, todas; sin él, sólo las que no lo exigen, y dice cuáles quedaron por fuera. El tratamiento general **nunca implica** las centrales: cada
  consumidor sigue preguntando por su finalidad. El alta de persona ofrece «todas las finalidades» (suma el trámite de crédito). «Cambiar el plazo»
  del crédito (`ChangeLoanTermCommand`, `Lending.Loans.ChangeTerm`) cambia las cuotas de un crédito **sin pagos ni causación**: operación
  `TermsChange` con mecanismo `TermCorrection` y fecha valor del desembolso (no es novedad ni modificación), versión nueva de condiciones y plan, sin
  filas en el libro ni hechos. Parámetros `Creditos.CambioDePlazo` (Sí) y `Segregacion.CambioDePlazoPorOtraPersona` (No). Sin migración. Receta:
  `docs/manual/cartera-novedades-y-condonaciones.md` §3a.

- **Caja común y arqueo sencillo (2026-11-24, pedido del dueño)**: Recaudo y el punto de venta tienen las mismas dos opciones,
  «Mi caja» (`/recaudo/sesiones`, `/pos/sesiones`: abrir y lo del cajero) y «Cajas del día» (`/recaudo/cajas`, `/pos/cajas`: la consulta y lo del
  supervisor), y el mismo arqueo en dos pasos (`…/sesiones/{id}/cierre`), con piezas comunes en `Components/Comunes`.
  - `Caja.ArqueoEstricto` (RCD, **apagado**, lo leen las dos cajas al operar, no se sella): apagado no hay arqueo ciego, el motivo se pide sólo fuera de
    la tolerancia, la diferencia se resuelve al cerrar con el faltante al gasto, no hay testigo ni segundo custodio y los adjuntos son opcionales.
  - Apagado, la base del punto de venta es lo que el cajero contó al abrir, aun con fondo fijo (hasta el 2026-11-25 heredaba la de la sesión anterior).
  - Encendido, rigen los controles de siempre.
  - **Quién abre cada caja (2026-11-25)**: `Caja.SoloCajerosAsignados` (RCD, **encendido**). En Recaudo sólo sus cajeros (como desde la 015); en el punto de
    venta sus cajeros (`INV_CashRegisterCashiers`, migración aditiva `CajerosDeLaCajaDelPuntoDeVenta`, «Cajeros» en Puntos de venta) más los de la caja
    de Recaudo unida; una caja del punto de venta sin cajeros la abre cualquiera del punto. Lo decide sólo `CajerosDeLaCaja`
    (`Inventory.CashSession.CashierNotAssigned`); «Mi caja» muestra las ajenas sin dejarlas elegir.
  - **Al cerrar, a dónde va el efectivo (2026-12-03)**: el arqueo de cierre de Recaudo (`RegisterClosingCountCommand.CashOut`, `SalidaDelEfectivoAlCerrar`)
    y el del punto de venta (`ClosingWithdrawalInput.ToVault`) eligen quedarse, entregar a la caja principal o llevar a la caja fuerte. La caja cierra de una
    vez; la entrega del cierre queda por recibir en la principal, que la cuenta y la diferencia va a quien entregó (`RecepcionDeEntregaDeCierreAsync`), no se
    devuelve, bloquea el cierre de la principal (también los retiros del punto de venta, `EntregasDelPuntoDeVenta.BloqueoDelCierreAsync`) y el cierre del
    día la descuenta de la caja que entregó. Panel «Puntos de venta abiertos» en Mi caja de la principal (`ListOpenPointsOfSaleQuery`). Sin migración.
  - **Corregir el cuadre de una caja cerrada (2026-12-04)**: `Caja.CorreccionDelCuadre` (RCD; `SoloSupervisor` de fábrica, `ElCajeroCorrige`,
    `ReaperturaConAprobacion`, `Ambas`), sólo con el día abierto y sólo en Recaudo. El cajero corrige su arqueo (`POST …/sessions/{id}/count-correction`,
    arqueo `Correction`, el anterior con `RCD_CashCounts.ReplacedAt`; en la contabilidad sólo la diferencia, ajuste `CashierCountCorrection` con
    `EmisionDeRecaudo.Netear(Espejo(antes) + ahora)`) o pide reabrirla (`RCD_CashSessionReopenRequests`): decide el cajero de la caja principal abierta o,
    sin ella, un supervisor; aprobada, el arqueo se anula con su reverso (`ReopeningReversal`) y la caja queda `Open`. La entrega del cierre sin recibir
    vuelve (recepción en 0); recibida o en la caja fuerte, no hay corrección. Toda lectura del arqueo vigente filtra `ReplacedAt == null`; una solicitud
    pendiente bloquea el cierre del día. Las reglas, en `CuadreDeLaSesion`. Migración aditiva `CorreccionDelCuadreDeCaja`.
  - **Movimiento de efectivo del punto de venta como el de Recaudo (2026-12-07)**: la caja del punto de venta usa la misma ventana que Recaudo
    (`Components/Comunes/VentanaDeMovimientoDeEfectivo`), con las opciones que tiene su oficina (`GET /api/inventory/cash-sessions/{id}/cash-destinations`):
    - **con entrega a la caja principal**, sólo «entregar a la caja principal» y «llevar a la caja fuerte» por medio de ella, contado por billetes;
    - **sin ella**, caja fuerte, base, otra caja abierta del mismo punto y consignar.

    Se registra en un paso (`POST /api/inventory/cash-movements/register`: guardar y confirmar, y si la confirmación falla descarta el borrador).
    El servidor exige sólo efectivo y responde `Inventory.CashMovement.GoesToMainCashBox` si se intenta otra salida
    (`ReglasDeMovimientoDeCaja.DeLaPantallaAsync`; lo del sistema, `MovimientosDelSistema.EsDelSistema`, no pasa por ahí). La marca va en
    `INV_CashMovementDetails.ToVault` (migración aditiva `MovimientoDelPuntoDeVentaALaBoveda`) y la recepción de la caja principal viene llena
    con los billetes del punto de venta. Plan: `docs/planes/pos-movimiento-de-efectivo.md`.
  - **Consignar al banco desde la caja (2026-12-04)**: con `Caja.ConsignacionDesdeLaCaja` (RCD; `No` de fábrica, `SoloCajaPrincipal`, `TodasLasCajas`)
    la caja consigna efectivo desde Egresos (`POST /api/receipts/cash-disbursements/bank-deposits`, `Receipts.Disbursements.Register` más
    `Receipts.Vault.Remit`). Es un egreso `BankDeposit` que sale del efectivo de la sesión y deja la remesa en tránsito
    (`IRemesasDeTesoreria.RegistrarAsync`, el egreso como origen). Asiento `EfectivoEnTransito` ← `Caja` sin tercero; Tesorería confirma la remesa como la
    de la bóveda. Se anula sólo en su sesión y con la remesa en tránsito (`IRemesasDeTesoreria.AnularAsync`). Con
    `Caja.ConsignacionConfirmaConConstancia` (No de fábrica) y la constancia del banco, la remesa se confirma en la misma operación
    (`IRemesasDeTesoreria.ConfirmarConConstanciaAsync`, `RemesaConfirmada`). Con `Caja.PuntoDeVentaEnRecaudo` en «Concentrar», el efectivo de
    la caja del punto de venta unida pasa antes a la sesión (`CajaUnica.ConTraspasoAsync`) y el tope ya lo cuenta (`EfectivoPorTraspasarAsync`). Sin migración.
  - **El punto de venta dentro de Recaudo (2026-12-04, fase 2 de las cajas)**: `Caja.PuntoDeVentaEnRecaudo` (RCD; `No` de fábrica, `Ver`, `Concentrar`)
    y `Caja.CierreDelDiaUnico` (`No` de fábrica; exige `Concentrar`). `Ver`: «Cajas del día» muestra el efectivo con la caja unida y las cajas sueltas del
    punto de venta (`GetCashBoxesOverviewQuery`). `Concentrar` (exige una oficina con caja principal; sin ella el punto de venta sigue como siempre): la caja
    suelta cierra sólo a la principal o a la caja fuerte, la principal cierra de última y, en la caja única, el efectivo del punto de venta pasa a Recaudo antes
    de entregar (`CajaUnica.ConTraspasoAsync`). El cierre único: `CierreDelDiaDeLaOficina` cierra con lista de verificación los puntos de recaudo y de venta de
    la oficina y reabre todo junto (`INV_DayCloses.ReceiptsDayClosePublicId`, migración aditiva `CierreDelDiaUnico`).
  - **El traspaso no se adelanta a la salida (2026-12-05, revisión del #416)**: `ConTraspasoAsync` comprueba antes la salida sin escribir
    (`CheckCashMovementQuery`, `CheckCashBankDepositQuery`, con lo que entraría) y, si falla después del traspaso, devuelve el efectivo al punto de venta
    (`CoverLinkedCashSessionCommand`); la nota crédito (`ConReintegrosCubiertosAsync`) devuelve a Recaudo lo traído si no se confirma. La cifra por
    traspasar la da el punto de venta con el mismo criterio con que traspasa (`GetLinkedCashToSweepQuery`, el medio efectivo principal).
  - Receta: `docs/manual/mi-caja-y-arqueo.md`.
  - **Egresos de caja simples (2026-12-10, pedido del dueño)**: el gasto en efectivo sale sólo por Recaudo (egreso vario). Camino 1, concepto de gasto
    con tope y, opcional, **IVA incluido** (`RCD_MiscConcepts.VatRate`; la caja lo separa con `ReglasDeEgresoDeCaja.IvaIncluido` y lo lleva al rol opcional
    `IvaDeEgresoVario`, cuenta fijada desde el concepto). Camino 2, concepto **«Se legaliza en Contabilidad»** (`SettledInAccounting`, cuenta en tránsito con
    tercero y cruce, «Por recibo» si no trae modo): `/contabilidad/egresos-por-legalizar` lista lo pendiente (lo legalizado = cuenta + tercero + cruce fuera de
    Recaudo, `IContabilidadParaRecaudo.LegalizacionDeEgresosAsync`) y «Legalizar» abre el comprobante prellenado (`?legalizar=`); alerta
    `Recaudo.EgresoPorLegalizar` a los `Caja.DiasParaLegalizar` (5). La **foto de la factura** (adjunto `ReceiptsDisbursementSupport` de la sesión,
    `RCD_CashDisbursements.SupportAttachmentPublicId`) la rige `Caja.SoporteDelEgreso` (`Opcional` de fábrica, `Obligatorio`). Migración aditiva
    `EgresosDeCajaSimples`. Receta: `docs/manual/egresos-de-caja-simples.md`.

- **Conceptos varios y revisión de Recaudo (2026-12-01, pedido del dueño: SOAT, SOLIDARIA y «varios» dinámicos)**:
  - **El concepto vario elige su cuenta** en su configuración y queda como su regla propia en la matriz de Recaudo, por el puerto de Contabilidad
    (`IContabilidadParaRecaudo.FijarCuentaDeConceptoVarioAsync`), sólo con `Accounting.ReceiptsMatrix.Manage`. Lo que la cuenta exige se respeta al guardar y
    en la caja (`ConfiguracionDeConceptos`).
  - **Documento cruce** `CrossDocumentMode` (opcional, obligatorio, por período `{código}-{aaaamm}` de la fecha valor, que pone el servidor). **Terceros
    permitidos** `RCD_MiscConceptThirdParties` para «el que elija el cajero». El recaudo para terceros admite tercero fijo o de la lista.
  - Lo que entra por banco (`AplicacionNoInteractiva`) y el egreso vario cumplen las mismas reglas.
  - Tesorería paga como cuenta por pagar contable también las cuentas de pasivo de los conceptos varios (`CuentasPorPagarContables`).
  - Revisión de Bóveda, Remesas, Saldos a favor, Reversos y Egresos:
    - la remesa que vuelve del banco cita la remesa en tránsito (`incoming-remittances`);
    - el acta y la constancia son adjuntos disponibles (tipo nuevo `TreasuryRemittanceSupport`);
    - el efectivo no se da de baja como «no recibido»;
    - la aprobación de un retiro sobre la atribución lleva su huella;
    - la devolución por orden lleva forma y cuenta.
  - Migración aditiva `ConceptosVariosConCuentaYTerceros`. Receta: `docs/manual/recaudo-manual-del-supervisor.md`.

- **Descuentos por opción en los conceptos varios (feature 032, rama `feat/032-descuento-concepto-vario`, 2026-12-03, pedido del dueño: las tarifas del SOAT
  en la caja; sin merge)**: cada concepto de ingreso tiene su tabla de opciones (`RCD_MiscConceptDiscountOptions`: porcentaje **o** valor fijo, sólo asociados,
  vigencia; una tarifa nueva cierra la anterior la víspera). El cajero elige una o ninguna; la persona paga valor − descuento y el concepto recibe el valor completo.
  El cálculo vive en **un solo sitio**, `DescuentosDeConceptos.CalcularAsync`, que usan la caja y la confirmación (`DiscountChanged` si cambió). Asiento: débito
  al rol nuevo `DescuentoDeConceptoVario` y crédito al `ConceptoVario` por el descuento; la cuenta se fija desde el concepto como regla propia
  (`FijarCuentaDelDescuentoDeConceptoAsync`, permiso de la matriz). Migración aditiva `DescuentoDeConceptoVario`. Receta: `docs/manual/descuento-de-conceptos-varios.md`.

- **Lo vencido y el anticipo en el mismo recibo (2026-11-26, pedido del dueño)**:
  - **Qué es mora en la caja.** La caja mira lo **vencido**: lo exigible sin el interés ya causado del período calendario en curso. Cartera lo publica
    como `DueWithoutPeriodInProgress` en el listado y el detalle; `ReglasDeLaCaja.Vencido` lo lee. Así, por período calendario, el asociado al día ya
    no queda limitado a lo exigible, y F4 trae la cuota del período completa.
  - **`Caja.ConMoraPermiteAnticipar`** (RCD, apagado). Con mora, admite las modalidades que cubren primero lo exigible. La cuota específica de una cuota
    futura entra detrás de los ítems del mismo recibo que cubren lo vencido, aunque la línea no deje pagar fuera de orden.
  - **Simulación encadenada.** `SolicitudDeSimulacion.Previous`: Cartera reparte en memoria los ítems anteriores del mismo crédito
    (`AplicacionDePagos.DistribuirAsync`, `previos`). Al confirmar, la segunda porción y las siguientes de un crédito se vuelven a simular antes de
    aplicarse.
  - **Estado de cuenta.** F4 dice cuánto, cuándo y con qué recibo se anticipó cada cuota; F8 y su Excel llevan el recibo.
  - Sin migración. Receta: `docs/manual/recaudo-manual-del-cajero.md` §10.

- **Descuento por pago anticipado (2026-11-26, pedido del dueño para COOFLOPAL)**:
  - **El descuento lo asume la cooperativa y Cartera no se entera.** La caja descuenta una fracción del interés de una cuota anticipada; Cartera recibe
    la cuota completa en un solo pago. La porción en medios más el descuento van con la última porción del ítem (`ConfirmacionDeRecibo.AlModulo`).
  - **Parámetro.** `Pagos.DescuentoPorPagoAnticipado` (LND, fracción 0..1, por línea con vigencia; 0 de fábrica). Cartera sólo lo informa en el
    detalle (`AdvanceDiscountFraction`, `CuotaDeObligacionDto.InCurrentPeriod`).
  - **Quién lo calcula y lo admite.** Recaudo: `DescuentoPorPagoAnticipado.Calcular` (interés del plan × fracción, al peso) y `ReglasDeLaCaja`.
    Sólo la cuota completa, sin anticipo previo, de un período que no ha empezado, con el crédito al día después de lo que va antes en el recibo
    (`Receipts.Receipt.AdvanceDiscountNotAllowed`). Si cambia entre simular y confirmar: `.AdvanceDiscountChanged`.
  - **Qué queda guardado.** `RCD_ReceiptApplications.AdvanceDiscount`/`AdvanceDiscountFraction` (migración aditiva `DescuentoPorPagoAnticipado`).
  - **Contabilidad.** Rol de Recaudo `DescuentoPorPagoAnticipado` (débito en `ReciboEmitido`; reversado en `ReciboAnulado` y en
    `AplicacionReversadaPorModulo` de la porción que lo llevó). La imputación cubre `AmountToPay` = valor − descuento.
  - Receta: `docs/manual/descuento-por-pago-anticipado.md`.

- **Editar la solicitud radicada sin devolverla (2026-11-25, pedido del dueño)**: `PUT /api/lending/applications/{id}/submitted` (permiso
  `Lending.Applications.EditSubmitted`, motivo obligatorio) en `Submitted`/`PendingDecision`, si `Originacion.EditarRadicadaSinDevolver` (sí de
  fábrica, por cooperativa o línea) lo deja y en los grupos de `Originacion.GruposEditablesAlDevolver`. Vuelve a correr validaciones y
  enrutamiento, deja la fila en `LND_CreditApplicationEdits` (lo muestra el detalle), la intervención `EditarRadicada` (segregable con `Decidir`)
  y el evento `Lending.Application.EditedAfterSubmission`; `EditsAfterSubmission` entra a la huella, así que quien decide con la versión vieja
  recibe `Lending.Decision.ContentChanged`. Migración aditiva `EdicionDeSolicitudRadicada`. Receta: `docs/manual/cartera-originacion.md`.

- **Documentos para firma (2026-11-18, pedido del dueño)**: la solicitud aprobada genera en un PDF el pagaré con espacios en blanco, su carta de
  instrucciones y la libranza cuando el crédito se paga por nómina, desde **plantillas por cooperativa** (`LND_SignatureDocumentTemplates`, por canal
  de pago y línea) con campos del sistema (`CamposDelSistema`) y **campos propios** (`LND_SignatureDocumentFields`: fijos o digitados al generar).
  El lenguaje es puro (`PlantillaDeFirma`: `{{CAMPO}}`, `{{BLANCO:n}}`, `{{#SI}}`, `{{#CADA CODEUDORES}}`, `{{FIRMAS}}`). Generar crea el pagaré
  **físico** con el número de la solicitud si no lo había; cada juego guarda su PDF no borrable (`LND_SignatureDocumentSets`). Las plantillas base
  **no están validadas por un abogado**: cambiar el texto quita la validación. Migración aditiva `DocumentosParaFirma`, permiso
  `Lending.SignatureTemplates.Manage`. Receta: `docs/manual/cartera-documentos-para-firma.md`.

- **Unidades, precios y campos de venta (2026-11-15, pedido del dueño)**: con `Productos.VariasUnidades = NoPermitir` (el
  defecto) un producto sólo tiene su unidad base; el alta toma `Productos.UnidadBasePorDefecto` (UND). **El precio acompaña a la
  unidad**: cambiar la base (sin movimientos) mueve sus precios en todas las listas y retirar una alterna retira los suyos
  (`UnidadesDelProducto`; hasta ese día la actualización masiva sólo avisaba y los precios quedaban huérfanos — COOFLOPAL 07/11). La
  compra y la venta validan el uso de la unidad (`Inventory.Unit.NotForOperation`) y una alterna retirada ya no entra. La lista de
  precios se cambia en la ventana del producto (buscador único desde 3 caracteres) y cada cambio deja su fila en
  `INV_PriceListItemHistory`, escrita sólo por `HistoriaDePrecios`. La cotización se confirma sin cliente salvo
  `Comercial.CotizacionExigeCliente`. Campos adicionales de venta (`/ventas/campos-adicionales`, la placa): sellados por documento,
  obligatorios al confirmar, impresos en las notas del documento electrónico. Migración aditiva `HistoriaDePreciosYCamposDeVenta`.
  Receta: `docs/manual/unidades-precios-y-campos-de-venta.md`.

- **Costo de venta al cierre del mes (2026-11-18, pedido del dueño)**: `Contabilidad.CostoDeVenta` (INV, general o por tipo, sellado al
  confirmar en `INV_Documents.CostAtPeriodClose`): con `AlCierreDelPeriodo` la venta y la compra pasan en línea y el costo no.
  - **Qué se difiere.** El costo propio de un documento con parte comercial (venta, POS, nota con devolución) y todo
    `AjusteDeCostoReconocido` de un documento diferido. La remisión no se difiere.
  - **Dónde espera.** En `INV_DeferredCosts`, tal cual habría viajado; la anulación deja su espejo.
  - **El cierre del mes de inventario** lo suma en un solo `CostoDelPeriodoReconocido` (origen `INV_PeriodCostPostings`). Contabilidad
    desglosa cada parte como su tipo, con la matriz de siempre: cambia cuándo pasa, no el asiento.
  - **Reapertura y cierre contable.** Reabrir el mes lo reversa. El cierre contable bloquea con `Accounting.Period.InventoryCostPending`
    mientras quede costo sin enviar (`CostoPendienteParaElCierre`, por `IEstadoOperativoParaElCierre`).
  - Migración aditiva `CostoDeVentaAlCierre`. Receta: `docs/manual/costo-de-venta-al-cierre.md`.

- **Informe diario de ventas (2026-12-09, pedido del dueño)**: primera vista de `/ventas/informes` (`daily-sales`,
  `DailySalesReportQuery`, con `Inventory.Reports.View/Export`, sin migración). Un día (o un rango consolidado con «Por día»), filtrable por punto,
  caja y tipo, agrupado por categoría principal o subcategoría (`categoryLevel`); encabezado y bloques: numeración por serie con saltos, por
  categoría y tarifa de IVA, por medio de pago, por punto y caja y notas crédito, que se restan en el neto. Usa las cifras selladas en cada documento
  y cuadra al centavo; lo que no cuadra sale como renglón «Diferencia con…». Para eso `TablaExportable` ganó `Encabezado`, `Bloques`, `ContarFilas()` y
  el tipo `MonedaConCentavos`. `TablaDeReporte` y los tres exportadores los pintan, y las tablas sin bloques no cambian. Es un informe de control, sin
  consecutivo (el comprobante de informe diario dejó de ser obligatorio con el documento equivalente electrónico). Receta:
  `docs/manual/comercial-ventas-y-pos.md` § Informes de ventas.
  **Diseño (mismo día, pedido del dueño)**: la tabla compuesta lleva `Membrete` (nombre y NIT de la empresa), `Ubicacion`, `GeneradoEl` y el dato
  `Destacado` (el neto). Su PDF y su Excel los arma `DisenoDeInformeCompuesto` (API/Reports/Exportadores) en el morado de la marca: membrete centrado,
  resumen enmarcado en dos columnas, bandas de color, cuadrícula, totales sombreados, «$» y pie con la ubicación; la pantalla hace lo mismo con
  tokens (`.informe-compuesto`).
  **La caja de la venta (mismo día, pedido del dueño)**: la factura de oficina guarda la caja sólo en sus pagos; todas las vistas de ventas y caja
  la cuentan en la caja donde se cobró (`DatosDeVentasYCaja.LugaresAsync`, la menor sesión como `VentasDeLasSesiones`) y los filtros de punto, caja y
  sesión la traen. Sin pago en una caja va «Sin caja (oficina o crédito)». No cambia el documento, la DIAN, la contabilidad ni el cierre.

- **Cartera financiera (feature 013, rama `013-cartera-financiera`, K1 a K6b construidas (fases 1–23) y Polish local (fase 24,
  2026-10-17); rama local, sin merge ni despliegue)**: Cartera desde cero (créditos del sector solidario) en reemplazo de la heredada, por entregas K1–K6b; K1
  es el mínimo para salir en vivo y **no sale sin Recaudo y Tesorería** (en prueba, un recaudador y una tesorería de
  prueba, que no existen en producción). Hasta aquí: plataforma y retiro de las tablas `LND_` de crédito heredadas
  (fases 1–3), gobierno y seguridad (US17), líneas y usura (US1), originación (US2), desembolso, garantías y pagaré
  (US3), causación diaria y liquidación (US4), pagos por el **contrato de obligaciones** —Cartera no aplica pagos por
  pantalla— (US5), ventas a crédito de Comercial (US6) y la **integración contable** (US7, fase 11). Reglas que no se
  negocian de US7: **Cartera no conoce cuentas ni escribe asientos** —emite hechos `CAR → Accounting` en la misma
  transacción que su operación, ningún hecho lleva una cuenta, y Contabilidad sólo conoce a Cartera por
  `IDimensionesDeCartera` y la bandeja (`CarteraNoConoceContabilidad` en las dos direcciones,
  `LosHechosDeCarteraNoLlevanCuentas`)—; el destino `Accounting` sigue con **un solo consumidor**, `DestinoContabilidad`
  (mudado a `Application/Accounting/Integration` con lo común de los dos emisores), que es un **enrutador de dos
  emisores**: `INV` a los comandos de Inventario sin cambios, `CAR` a `PostLendingFactsCommand` /
  `PostLendingSummaryGroupCommand`, siempre por `AccountingPoster`; la **matriz** `ACC_LendingPostingRules` resuelve
  hecho × rol (26 roles) × dimensiones **por código** (exigidas por igualdad; opcionales con pesos Línea 512, Empleado
  256, Gracia 128, Sub-segmento 64, Reestructurado 32, PorCuentaDelAsociado 16, Sucursal 4 y Hecho 2 **sólo en los roles
  de resultado**; el hecho va en `*` en los roles de saldo, orden, pasivo, puente, diferido y contingentes; el centro de
  costo se asigna y no pesa, C77), con vigencia y sin retroactividad sobre lo contabilizado, plantilla con **filas
  sugeridas sin cuenta** (no se siembra ninguna regla) y completitud; **un comprobante por unidad** (una operación y su
  modo; los acompañantes sellan el del principal y el tipo sale del hecho principal: `DS`, `RC`, `DN` si recauda Nómina,
  `CA`, `PV` y el nuevo `CN` —24 tipos sembrados, 40 permisos contables—) y la causación **por lotes resumida**: un `CA`
  por día con la sucursal en cada línea y una línea por crédito donde la cuenta exige tercero o cruce; los reversos
  heredan el modo de su original; la **validación previa** (`IContabilidadParaCartera.EvaluarAsync`) la gobierna el
  parámetro `Contabilidad.FaltaDeRegla`, que **arranca en «Bloquear»** (A8, decisión del dueño del 2026-10-14): si falta
  la regla, la pantalla no confirma (`Lending.Prevalidation.NotPostable`), el contrato rechaza el pago, Nómina no
  aprueba (`Payroll.LoanDeductionNotPostable`), la venta de Comercial queda en reproceso y el proceso detiene su tanda y
  alerta (`Cartera.HechoNoContabilizable`); con «Advertir» todo se aplica, sella y alerta, y sin contabilidad iniciada o
  con el hecho en «no pasa» nada se bloquea. `.PoliticaSinRespuesta` (Contabilidad no responde) sigue bloqueando sólo
  en pantalla; lo de
  Cartera **no se reversa desde Comprobantes** (`Accounting.Document.ModuleOwned` con mensaje propio y
  `Accounting.Document.LendingCorrectsWithNewVoucher` en `PrepareReversalAsync`): se corrige con un **comprobante
  nuevo** de su propio hecho y fecha, con las dimensiones vigentes del saldo; Contabilidad **no cierra un mes que
  Cartera, activada, no cerró** (`Accounting.Period.LendingNotClosed`, sin reconocimiento; avisos reconocibles
  `LendingPending` y `LendingLoadWillExpire`), leyendo sólo recibos `ACC_LendingPostings` y entregas; la conciliación
  compara **por conjuntos de cuentas** y explica cada diferencia hecho por hecho; `DESC_CARTERA` vuelve a contabilizar
  en Nómina contra el puente «recaudos por nómina para Cartera» (enmienda D-08 de la 010). La 009 quedó enmendada en
  sus artefactos (E-01, 2026-10-13). **Las migraciones de K1 se congelaron el 2026-10-15 (T0802)**:
  `CarteraNucleo` (93 tablas `LND_`), `CarteraRiesgo` (7) e `IntegracionContableDeCartera` (cuatro `ACC_`), en ese orden
  detrás de `RetiroDeLaCarteraHeredada`, todas aditivas. Desde el 2026-11-15 están absorbidas en `EsquemaBase` (ver
  «Migraciones consolidadas»), y todo cambio de esquema es una **migración nueva**, nunca una regeneración. **K2, libranza (fase 15,
2026-10-15)**: migración aditiva `CarteraLibranza` (8 tablas, 6 columnas nulas en tablas de K1, adopción por `CAR` de
`EnvioDeDescuentosConfirmado` y `ResultadoDeDescuentos`); convenios de pagaduría versionados con formatos de ida y vuelta
elegidos **por referencia** (ámbitos 5 y 6 de `COR_BankFileFormats`, genéricos, sin cruce de vigencias; `FlatFileReader` es
el inverso de `FlatFileWriter`), archivo de descuentos inmutable por pagaduría y período que va a Recaudo como
`DescuentosPorPagaduria`, y lo **descontado y no girado no causa mora** al deudor mientras la pagaduría esté dentro del
umbral `LIBRANZA_UMBRAL_MORA_PAGADURIA` (sin valor sembrado: sin él nunca se imputa); el giro se aplica por el contrato con
`DeductionFileLinePublicId` y fecha valor del descuento. Receta: `docs/manual/cartera-libranza-y-pagadurias.md`.
**K3 (fases 16–17, 2026-10-15)**: migración aditiva `CarteraNovedades` (9 tablas; mecanismo y causa en
`LND_AttributionRules`). Las novedades se clasifican por su **causa** (reestructuración o modificación,
`ClasificadorDeNovedad` sobre el `Anexo1`) y regeneran el plan; novación y refinanciación **trasladan** el saldo a un crédito
enlazado (`TransferToLinkedLoan`/`FromLinkedLoan`), no lo recogen por pago, y no giran dinero nuevo (decisión del dueño);
la excepción de cobertura la aprueba **otra persona**; el fracaso de la insolvencia mantiene el bloqueo (se levanta a mano)
y el acuerdo lo levanta solo. Castigo por **lote** que decide el consejo: al aplicar, el crédito que ya no cumple se
excluye y el resto se castiga; el castigado sigue causando en suspenso y concilia contra cuentas de orden. La evaluación
de cartera (comité y consejo) entra al cierre desde su mes de efecto y la última aplicada reemplaza a las anteriores.
Recetas: `docs/manual/cartera-novedades-y-condonaciones.md`, `docs/manual/cartera-castigo-y-evaluacion.md`.
**K4, cobranza (fase 18, 2026-10-16)**: migraciones aditivas `CarteraCobranza` (11 tablas) y `CarteraCobranzaSalida`
(`CollectorUserId` nulo en gestiones y asignaciones). Etapas versionadas por días de mora (semilla de cuatro «pendiente de
validar», Order 92), reparto por reglas, agenda, gestiones, promesas, acuerdos de pago, cobro jurídico, campañas, aviso
previo por episodio y reclamos ante centrales; el paso de cobranza es el paso 7 del ciclo diario (`CobranzaDelCicloDiario`).
Reglas: la **ventana de la Ley 2300 cuenta también las gestiones con contacto directo**; la cobranza nunca contacta
referencias; el ciclo **propone** el gasto y lo avisa (`GASTOCOBR`), y lo **causa una persona** sólo tras el aviso
`Sent`/`Delivered` (`Charge` por `RegistroDeCartera`); el tope del gasto es parámetro (`Cobranza.TopeGasto.Porcentaje` y
`.ValorMaximo`, sin semilla = sin tope); el crédito que se pone al día **sale de la cobranza** (historia `Source = Exit`,
gestión de sistema `LeftCollection` no anulable, asignación cerrada) y si recae es un episodio nuevo; el proceso jurídico
suspendido por insolvencia se reanuda **a mano** (`/resume`, nunca mientras la insolvencia negocia); la etapa migrada se
registra con una corrida (`process-runs` con `kind: MigratedCollectionStages` y motivo, o la tarea de una sola vez
`cartera.etapas-migradas-k4`), no con la semilla. SMS y WhatsApp reales siguen `SIMULADO` hasta que haya proveedor
(T0931/T0952). Recetas: `docs/manual/cartera-cobranza-y-aviso-previo.md`, `docs/operaciones/cartera-despliegue-k4.md`.
**K5, documentos, informes y regulatorios (fases 19–21, 2026-10-16)**: migraciones aditivas `CarteraInformes`
(`LND_RegulatoryFiles` y `LND_RegulatoryFileLines`) y `CarteraComprobanteDeCargue` (`ReceiptAttachmentPublicId` nulo).
Documentos al deudor: **extracto** de un período y **certificado tributario** del año (sólo créditos donde la persona es
deudora; el anticipo aplicado a intereses cuenta sólo si **ingresó** en el año; el saldo al 31/12 por conceptos según
`Documentos.CertificadoTributario.SaldoIncluye`, por defecto los cinco = el saldo de siempre, rige el vigente al emitir).
Informes `quality`, `vintages`, `concentration` (datos del deudor sólo agrupada por deudor o grupo), `issued-documents` y
`bureau-exclusions`, y el **tablero** `GET /api/lending/dashboard` (`/cartera/tablero`, sin datos personales); «vencida» es
más que `Informes.DiasCarteraVencida` (30, pendiente de validar). El **SICSES** (formato 9027, del cierre mensual vigente;
plazo por nivel de supervisión en `sicsesReport` de `TiposDeOrganizacion`, pendiente de validar) y los **archivos de
centrales** (novedades desde el último `Uploaded`; sólo con autorización `CreditBureauReport` con evidencia y, si el dato es
negativo, aviso previo `Complete` del titular —el codeudor recibe el suyo sólo con `AvisoPrevio.IncluirCodeudores`—; la mora
se reporta por **rangos configurables por modalidad**, `Centrales.RangosDeMora`, y es negativa desde el rango que diga; los
demás quedan excluidos con su motivo) salen de un motor genérico puro, `Domain/Common/Layouts` (la PILA no lo usa), sobre
layouts JSON embebidos con vigencia desde 2026-12-01 que **están sin cotejar** (`verified = false`): cada generación lleva
`Lending.Regulatory.LayoutSinCotejar` y la marca D28 va como advertencia, nunca dentro del archivo. Con bloqueantes queda una
versión `Validated` sin archivo (422 `BlockingIssues`); regenerar deja `Superseded`; marcar cargado con radicado y
comprobante cierra el período. Suscriptor por central en `Centrales.CodigosDeSuscriptor`. Rutas `/api/lending/regulatory`
(`RegulatoryFiles.Read`, nunca un `View`), pantallas `/cartera/sicses` y `/cartera/centrales`. Recetas:
`docs/manual/cartera-documentos-al-deudor.md`, `docs/manual/cartera-informes-y-tablero.md`,
`docs/operaciones/cartera-sicses-y-centrales.md`; cotejar los layouts es del dueño (T1011). **Las e2e de K5 están escritas
y se corren una sola vez al final de todas las fases** (decisión del dueño).
**K6a, pérdida esperada (fase 22, 2026-10-17)**: migración aditiva `CarteraPerdidaEsperada` (`LND_ImpairmentModelElections`,
`LND_ArrearsHistoryLoads` y siete columnas nulas de PE en `LND_MonthlyCloseLoans`, para el 9083) y `EntregaVigente = K6a`.
Consumo con y sin libranza y comercial de persona natural se deterioran por el **Anexo 2** (CE 68 de 2024) en las obligadas
desde su primer cierre y en las que lo adoptan: Z → puntaje logístico en `decimal` (`FuncionLogistica`, redondeo E9) → PI
de la tabla del tipo de organización (o `VOLUNTARIA`) × PDI por garantía (con varias, la mayor) × exposición, con la
calificación homologada (`MotorDePerdidaEsperada`). **No hay hechos contables nuevos**. Una obligada no activa sin el Anexo 2
ni el historial de mora completo (`RequirementsMissing`); los meses que faltan entran por la plantilla
`lending.arrears-history` y lo que siga faltando lo completa el cierre con la regla de meses faltantes y lo marca. La no
obligada adopta o desiste con acta, estudio y aviso subidos a la propuesta (pestaña «Modelo de deterioro» de
`/cartera/cierres`). El Anexo 2 sembrado va `verified = false` y **sin la PI voluntaria** (nadie adopta hasta registrarla);
el 9083 espera instructivo. Recetas: `docs/operaciones/cartera-perdida-esperada.md`, `docs/manual/cartera-perdida-esperada.md`.
**K6b, vivienda Ley 546 y UVR (fase 23, 2026-10-17)**: migración aditiva `CarteraVivienda` (15 columnas, ninguna tabla).
Con `EntregaVigente = K6b` se abre la modalidad Vivienda (reglas `LND-2026.2`): tasa fija bajo el menor entre
`TOPE_TASA_VIVIENDA` y la usura, sin mora sobre intereses, prepago sin penalidad; plazo, financiable general y VIS
(`IsSocialHousing`) y cuota-ingreso son cinco `LIMITE` sembrados «pendiente de validar»; el desembolso exige hipoteca de
primer grado (`MortgageRank`). Un crédito en **UVR** (sin tramos) se lleva en UVR a la diezmilésima y se valora en pesos con
la UVR de cada día, registrada **un valor por día** en la central (sin semilla); sin la UVR del día ese crédito no se causa
(`NationalValues.Missing`). La corrección monetaria diaria es el hecho masivo `CorreccionMonetariaUvrCausada` (CMU,
comprobante `CA`; propuesta por defecto de E12). Las respuestas ganan `housing`, `uvr`, `denominationUnit` e
`isSocialHousing` opcionales (api.md §29). Recetas: `docs/manual/cartera-vivienda-y-uvr.md`,
`docs/operaciones/valores-nacionales.md` §3a.
**Reglas transversales de la 013 (cierre local, 2026-10-17)**: **un solo escritor del libro de Cartera**,
`RegistroDeCartera` (`NadieEscribeElLibroDeCarteraFueraDelRegistro`); **una sola fuente de saldos**,
`ReconstruccionDeCredito` (no hay saldos guardados que no salgan de ella); los pagos entran sólo por el **contrato de
obligaciones v1**; los **valores nacionales** (usura, UVR, topes, tipos de organización, Anexo 2) se registran una vez en la
base administrativa (`ADM_NationalValues`, `ADM_RegulatoryDocuments`) y se **replican** a `COR_` de cada cooperativa; corregir
una USURA o una UVR ya replicada encola la corrida `NationalValueCorrection`, que corrige desde el día afectado hasta la última
marca con filas nuevas (nunca edita lo aplicado) y manda el reparto en pesos de un pago de ese día en su propio hecho
`PagoRedistribuidoPorValorNacional` (PRN, comprobante `CA`; decisión del dueño); los **cierres son inmutables**; el modelo de
deterioro va por cooperativa y segmento; **los layouts son dato** con cotejo (`verified`); los documentos al deudor llevan
código de verificación; los permisos `Lending.*` los siembra la API al arrancar; las pruebas de DT §2.25 tienen nombre fijo.
Verde al cierre local: e2e en PostgreSQL y SQL Server (Lending 108 pasan y 7 omitidas de rendimiento; todo el proyecto 585 y
16). Índice de recetas: `docs/manual/cartera.md`. Pendiente del dueño o de ambiente: cotejar layouts y Anexo 2, PI voluntaria,
UVR y topes reales en la central, T1078–T1089 (QA, MAUI, despliegue).
**Decisiones del dueño del 2026-10-18 (T1091–T1097, sin migración)**: el reparto de un pago se corrige con
`PagoRedistribuidoPorValorNacional` (PRN) también en la corrida de una **usura** (el saldo a favor que deja un pago viaja
ahí; mismo asiento neto que C93), y las `reallocations` de `PagoAplicado`/`PagoReversado` se asientan **en el comprobante
del pago o del reverso** con el constructor de PRN (`contabilidad.md` §30–§31). En las centrales, la mora bajo el rango
negativo de `Centrales.RangosDeMora` va **con sus días reales y sin marca negativa**. Plazos y periodicidades regulatorias
son **informativos**: nada se bloquea por ellos; la evaluación de cartera fuera de periodicidad avisa
(`PortfolioEvaluationOutsidePeriodicity`); cada cooperativa fija su periodicidad del SICSES con
`Sicses.MesesDeCorte`/`Sicses.DiasDePlazo`, y el último día hábil descuenta los `FESTIVO` (`ICalendarioHabil`). El
certificado tributario lleva en renglones aparte el **anticipo recibido** en el año y pendiente al 31/12 y la **corrección
monetaria UVR** del año. Los **requisitos de la activación se exigen en todos los ambientes** (no hay `Waived`); fuera de
producción sólo cuentan como recaudador y tesorería los dobles `TST`/`TES`, y las e2e los cumplen con
`CarteraE2E.RequisitosDeActivacionAsync`. Confirmado: SOLIDO sin créditos en UVR, un solo tope de vivienda, UVR sin
tramos, avisar al cargar y bloquear al activar el historial faltante (`78926dd2`); el pago que cambia de cancelar por la
UVR sigue a soporte.
Rutas `/api/accounting/lending/*`, `/api/accounting/regulatory-indicators`,
  `/api/lending/accounting/*` y `/api/lending/messages`; pantallas `/contabilidad/cartera/{matriz, tipos-de-comprobante,
  completitud, lotes, lotes/{id}}`, `/contabilidad/indicadores-regulatorios`, `/cartera/conciliacion-contable`, la
  pestaña «Emitidos» de `/cartera/bandeja-de-mensajes` y los reconocimientos de Cartera en `/contabilidad/periodos`.
  Recetas: `docs/manual/contabilidad-contrato-de-contabilizacion.md` §9 y `docs/manual/cartera-integracion-contable.md`
  (para la contadora, con lo pendiente de validar); las de fases anteriores, `docs/manual/cartera-*.md`.

- **Causación por período y tasa mensual (feature 025, rama `025-causacion-por-periodo`, fases 1–5, 2026-11-24; sobre la 024)**: Cartera
  trabaja como las herramientas de origen sin cambiar el cálculo día a día, y **de fábrica nada cambia**. (1) La «Cuota» del estado de cuenta
  es la **cuota regular** del plan (la más frecuente entre las no extra ni de gracia), no la primera. (2) La tasa se pacta en **mensual vencida**
  (`RateBasis`/`MonthlyRate`, migración `TasaMensual`): diaria MV/30, lineal y sólo en 30/360; la usura compara la E.A. derivada y la mora sigue
  en E.A. (3) La clase `CutoverRecalculation` del proceso recalcula desde el corte los créditos cargados: pasa a la MV redonda si está a menos de
  0,005 puntos y carga sin mora, en la primera cuota sin vencer, el interés que la carga dejó por fuera (`CutoverInterestAdjustment`, hecho
  `InteresDelCorte`/`IDC`, marca `LND_LoanControls.CutoverAdjustedAt`, migración `AjusteDelCorte`); una vez por crédito. (4) La carga
  `CauseFullInProgressPeriod` (sí por defecto, migración `CargaConPeriodoCompleto`) causa completo al activar el período en curso. (5)
  **`Causacion.Periodo`** (`CicloDeLaCuota` / `PeriodoCalendario`, general y por línea): el período de una cuota es el tramo del calendario que
  contiene su vencimiento (`PeriodoDeCausacion.TramoQueContiene`); se reconoce el primer día del tramo, el proceso por rango toma las que
  **vencen** en él (`PeriodNotStarted`), la caja ofrece la del tramo en curso (pagada, la siguiente es anticipo), un abono cubre primero lo causado
  del tramo y la cancelación nunca cobra lo de un tramo sin empezar (`InteresNoCobrado` → `RecognitionRelease`); cada pago lo sella
  (`AccrualPeriod`). `Pagos.InteresesAlPagarAntesDelVencimiento` se lee «¿Devuelve los días no corridos al cancelar?» (Sí `Corrido` / No
  `CuotaCompleta`). El reconocimiento admite los filtros de la herramienta anterior —forma de pago, cuotas con o sin extras, ciclo de descuento—
  (migración `FiltrosDelProcesoDeCausacion`; las otras clases los rechazan). Casos dorados 40–49; receta `docs/manual/cartera-causacion-y-liquidacion.md`
  §9.7–§9.9. Pendiente de la contadora validar los casos y la matriz del `IDC`.

- **Cargos masivos (feature 026, rama `026-cargos-masivos`, 2026-11-25; sin merge ni despliegue)**: una corrida crea, por asociado, una obligación
  de una línea marcada «Admite cargo masivo» (`CreditLineVersion.AllowsBulkCharge`, incompatible con codeudores, garantías, documentos, vínculo
  laboral y centrales), **sin solicitud ni giro**, y la contabiliza en **un solo comprobante `CO`** (el caso: `FDOSOL` de COOFLOPAL cada mes).
  - **Nace como cualquier crédito** por `NacimientoDeCargoMasivo` (copia del nacimiento de la venta a crédito): `Origin = BulkCharge`, operación
    `Disbursement` con forma `Charge` (no emite orden de giro), condiciones `BulkCharge`, plan del simulador, posición y vínculo de forma de pago,
    todo por `RegistroDeCartera`.
  - **Contabilidad**: hechos `CargoMasivoRegistrado` (`CMS`) y `CargoMasivoAnulado` (`CMA`), capital contra el rol nuevo **`ContrapartidaDelCargo`**
    con el tercero de la corrida (el deudor o un proveedor). La corrida **sella su modo** (`Batch`, alcance `CargoMasivo:{run}`) y al terminar crea
    el lote con sus entregas: un comprobante. `CM` ya era la mora: el tipo nuevo es `CO`.
  - **La corrida** (`LND_BulkChargeRuns`/`Lines`): borrador con vista previa y huella (no crea nada, no reserva), confirmar recalcula y exige la
    misma huella (`PreviewChanged`), reserva el período (índice único por línea, persona y período sobre `HoldsPeriod`) y encola un
    `LendingProcessRun` `BulkCharge` que conduce `ConductorDeCorridasDeCartera` por tandas, una transacción por asociado. Excluye retirados,
    fallecidos y retiro en trámite (`ReglasDeCargoMasivo`), no el cobro jurídico. Plano `lending.bulk-charges` sobre un borrador «plano».
  - **Anular** sólo sin movimientos (`AnulacionDeCargoMasivo`: espejo del capital, `Active → Voided`, libera el período); la corrida entera en
    segundo plano (`BulkChargeVoid`), un comprobante. Centrales y cobranza dejan fuera estos créditos salvo que la línea diga lo contrario
    (`CargosMasivosFuera`; de fábrica, fuera).
  - Permisos `Lending.BulkCharges.Read/Run/Void`, parámetro `Segregacion.CargoMasivoPorOtraPersona`, pantallas `/cartera/cargos-masivos`. Migración
    aditiva `CargosMasivos`. Receta: `docs/manual/cartera-cargos-masivos.md`. E2e `CargosMasivosTests` verde en PostgreSQL y SQL
    Server. Pendiente: la cuenta de contrapartida de `FDOSOL` (contadora) y la exportación a Excel y PDF del detalle.
  - **Por vehículo** (2026-11-30, pedido del dueño): el origen «Vehículos del parque» (`BulkChargeSource.ChargeUnits`) crea una línea y una obligación por
    vehículo activo con su dueño como deudor, por el puerto **`IUnidadesDeCobroPorReferencia`** (`Common/Integration/Transport`, lo implementa
    `VehiculosComoUnidadesDeCobro`; sin Transporte encendido, `Lending.BulkCharge.ChargeUnitsUnavailable`; lo vigila `LaCarteraNoConoceTransporte`). La
    línea guarda la placa en `Reference` y la unicidad pasa a línea + persona + período + referencia (vacía en los demás orígenes). Migración aditiva
    `CargoMasivoPorUnidad`. **El número** (mismo día): con `CargoMasivo.PrefijoDelNumero` en la línea (vacío de fábrica = el consecutivo `CR-…`), la
    obligación nace con prefijo + aaaamm + lateral en seis dígitos (`ReglasDeCargoMasivo.NumeroPorUnidad`, `43-202612000246`, como el sistema
    anterior); la vista previa lo guarda en `LND_BulkChargeLines.LoanNumber` y un número que ya existe en Cartera queda omitido como ya cargado (así no
    se cobra otra vez el mes migrado). Migración aditiva `NumeroDelCargoPorUnidad`.

- **Notas de ajuste de cartera (feature 035, entrega A, 2026-12-04; en develop por el PR #412, sin despliegue)**: una nota
  (`/cartera/ajustes`) abona créditos, cuentas, facturas y conceptos **sin dinero**, crea o usa saldos a favor y anticipos y lleva la contrapartida a
  cuentas contables, con D1–D5 del dueño.
  - **Cuadra por persona**: no se pasa valor entre asociados (D4). El lado lo fija `ContenidoDeLaNota.Lado`.
  - **Se aplica entera o nada al aprobar.** Aprobar exige otra persona salvo `Ajustes.UnaPersonaHaceTodo` (D1) y es la fuente `AdjustmentNote` del
    motor de aprobaciones, con monto por atribución. «Otra persona» que **quien la armó, cambió, revisó o envió** (2026-12-05): la nota los anota en
    `ParticipantUserIdsJson` (migración aditiva `ParticipantesDeLaNotaDeAjuste`) y enviar los pasa al motor como participantes.
  - **La fuente pide Recaudo, las reglas y la aplicación al aprobar** (`IServiceProvider`), nunca en su constructor (2026-12-05): el motor recibe todas
    las fuentes y ese grafo vuelve a él por `IContratoDeCuentas`. El ciclo pasaba por fábricas, el contenedor no lo detectaba y la primera solicitud de
    crédito o borrador de venta se colgaba para siempre. Lo vigila `ElContenedorNoTieneCiclos`, que arma el grafo de Application con las fábricas.
  - **El orquestador vive fuera de los módulos**, en `Application/AjustesDeCartera`:
    - `ReglasDeLaNotaDeAjuste` revisa sin grabar, ensaya los recibos en un ámbito aparte que se revierte y sella la huella que exigen enviar y
      aprobar;
    - `AplicacionDeNotaDeAjuste` toma primero los cerrojos de Recaudo de todos y emite, por persona, un recibo sin caja (canal `Adjustment`, clase de documento
      `AdjustmentReceipt`, medio sembrado `AJUSTE` de la clase nueva `PaymentMeansClass.Adjustment = 23`, también en `ClaseDeMedioDeRecaudo`, firmeza
      inmediata; clave `AJU:{nota}:{persona}`, y sus porciones con `REC:` delante por `AjustesEnRecaudo.ClaveDeLaParte`: sin el prefijo los contratos
      rechazaban los abonos a créditos y cuentas, hasta el 2026-12-05) por el puerto `IAjustesEnRecaudo`;
    - los saldos los mueve el hecho nuevo `SaldoAFavorAjustado` (SFJ);
    - las cuentas van en un comprobante del módulo contable nuevo `AJU`, que no se reversa desde Comprobantes. Su tipo lo fija
      `Ajustes.TipoDeComprobante` (uso «Módulo», módulo «Ajustes de cartera») y su puente es el rol de Recaudo `PuenteDeAjustes`, en cero por persona.
      Ese rol es **opcional** en la completitud de la matriz (`MatricesDeRecaudoYTesoreria.RolesOpcionales`: se muestra y no cuenta), así que activar
      Recaudo no lo exige; lo exige la revisión de la nota.
  - **El motivo propone la cuenta** (D3); otra cuenta pide `Lending.Adjustments.FreeAccount`. Las cuentas deben estar habilitadas para
    `AccountingModules.Adjustments`.
  - **Subir saldos** sólo con `Ajustes.AumentarSaldos` (D2, vacío de fábrica).
  - **Soporte** adjunto a la nota (`LendingAdjustmentNoteSupport`, no borrable).
  - **Plano** `lending.adjustments` con ventana de pasos y guía en PDF (`GuiaDePlantilla`/`GuiaDePlantillaReport`, de la misma definición).
  - Siete permisos `Lending.Adjustments.*`, ningún rol los trae.
  - Migración aditiva `NotasDeAjusteDeCartera` (`AJU_AdjustmentNotes`, `…NoteLines`, `…Reasons`).
  - **El movimiento dice la nota** (T033): el libro del crédito y el de la cuenta reconocen la nota por la clase del medio `Adjustment` y su referencia
    (`MovimientosDeNotasDeAjuste`) y piden el motivo al puerto `INotasDeAjusteEnLosMovimientos`, que implementan las notas: los contratos no cambian y
    Cartera no lee `AJU_`. Informe `adjustments` («Ajustes de cartera», `AdjustmentsReportQuery`, con `Lending.Adjustments.Read`).
  - **e2e** `NotasDeAjusteDeCarteraTests` (T041, 2026-12-05): revisar, aprobar otra persona, aplicar entera y anular entera, verde en PostgreSQL y SQL Server.
  - **Entrega D (2026-12-08, `specs/035-ajustes-de-cartera/entrega-d.md`)**: con `Ajustes.UnSoloComprobante` (No de fábrica) la nota va en **un solo
    comprobante** `AJU`: al aprobar, el orquestador guarda, toma los mensajes a Contabilidad emitidos en la unidad (`EmisorDeMensajes.Marca`/`AContabilidadDesde`)
    y `Accounting/Ajustes/ComprobanteUnicoDeAjuste` los arma con los constructores de siempre, los suma a las líneas propias y registra sus recibos
    (`ACC_ReceiptsPostings`/`ACC_LendingPostings`), así el despachador los ve ya procesados; anular reversa entero si los hechos espejan, o arma uno nuevo.
    `Ajustes.ExigeSoporte` (Sí) deja la nota sin soporte con aviso. La grilla: `BuscadorDeCuenta` con fuente propia (`Buscar`), validación de la línea al
    salir (`POST …/{id}/lines/validate`), ventana `EstadoDeCuentaEnAjuste` (`GET …/persons/{p}/loans/{l}`) y teclas F2–F9 con `BarraDeAtajos`. Sin migración.
  - **Entrega E (2026-12-09, `specs/035-ajustes-de-cartera/entrega-e.md`)**: la grilla del comprobante (`grilla-lineas`, nueve columnas fijas, sin
    desplazamiento horizontal; la columna del valor dice la operación, `TextosDeNotasDeAjuste.OperacionAlDebito/AlCredito`) con un medio renglón bajo la activa:
    del producto, saldo y «quedaría»; de la cuenta contable, tercero (F7), cruce con tipo (F8), centro y sucursal con sus saldos. Los componentes del
    comprobante (`VentanaDeTercerosConSaldo`, `VentanaDeDocumentosCruce`, `FilaDeSaldosDeLinea` por `LecturaDeSaldosDeLinea`) leen de una
    `IFuenteDeSaldosContables`: de fábrica Contabilidad; la nota, `ContabilidadClient.FuenteEn(NotasDeAjusteClient.RutaDeSaldos)`, rutas
    `/api/lending/adjustments/accounting/entry-balances[/third-parties|/cross-documents]` y `…/cross-types` que mandan las mismas consultas de Contabilidad
    con `Lending.Adjustments.*` y sólo para cuentas habilitadas para Ajustes. El cruce lleva tipo (`AJU_AdjustmentNoteLines.CrossDocumentType`, migración
    aditiva `TipoDeCruceEnNotaDeAjuste`, columna `tipoDeCruce` del plano; sin tipo, `OT` y la misma huella de antes). La modalidad se sugiere en el cliente
    (`ModalidadDeCreditoSugerida`/`ModalidadDeCuentaSugerida`) mientras no se cambie a mano. «Revisar» avisa sin bloquear de lo volteado o sobregirado
    (`SaldosQueDejaLaNota`, `RevisionDeSaldosDeLaNota`: créditos, cuentas por cuotas y cuentas contables por cruce, tercero o cuenta, a lo sumo 60
    consultas). Teclas: F7 terceros, F8 cruces, F9 guardar, F10 revisar, Ctrl+Alt+P plano.
  - **Imprimir (2026-12-10, pedido del dueño)**: `GET /api/lending/adjustments/{id}/print` (`Lending.Adjustments.Read`, auditada como exportación) baja la nota
    en PDF en cualquier estado (`PrintAdjustmentNoteQuery` → `NotaDeAjusteReport`): líneas por persona con subtotal, firmas y marca de agua si no está aplicada.
  - **Bajar aportes y ahorros (2026-12-10, pedido del dueño)**: operación `Withdraw` («Bajar», al débito) en las líneas de cuenta, sólo si
    `Ajustes.BajarCuentas` (vacío de fábrica; `Aportes`, `Ahorros`, por línea) lo deja. No va en el recibo: la aplica Captaciones por el puerto
    `IAjustesEnCuentas` (`AjustesEnCuentasDeCartera`, recaudador `AJU` de la clase nueva `ClaseDeRecaudador.Adjustment = 7`, clave
    `AJU:{nota}:L{línea}`, número `AJC-…` en `ReceiptNumber`) con `RetiroDeCuenta` en modo `PorNota`: sin GMF, cargos, topes ni gratuitos; en aportes,
    nunca bajo el mínimo del asociado ni el de la entidad, ni en cero con créditos vivos (`PorcionesDeAportes`). Se aplica después del recibo de la persona
    y antes de sus saldos, y anular la nota la reversa por la clave. El hecho `RetiroDeCuentaAplicado` abona `RecaudoPorAplicar` del recaudador
    «Adjustment», que la revisión exige igual a la cuenta del puente de ajustes (`ComprobanteDeLaNota.PuenteDeLasBajasAsync`). Sin migración.
  - Receta: `docs/manual/cartera-notas-de-ajuste.md`. Pendiente: la entrega B (conceptos de un crédito).

- **Recogida de créditos y productos en el desembolso (feature 028, rama `028-recogida-de-creditos`, E1–E4, 2026-11-27; sin merge ni
  despliegue)**: un crédito nuevo cancela o abona («recoge»), con su desembolso y **en la misma transacción**, créditos vivos del mismo deudor
  y, si `Recogida.ProductosAdmitidos` lo dice, cuotas o abonos de aportes y ahorros y facturas a crédito de Comercial. Reemplaza «desembolsar y
  cancelar en caja con F7». **De fábrica nada cambia.** Decisiones D1–D13 del dueño = las recomendadas (`research.md` §3), enmiendas E-01 a E-16.
  - **Una sola liquidación**: `Lending/Payoffs/LiquidacionDeRecogida` (`LiquidarCreditoAsync(Loan, D, R)`) la usan la consulta de productos
    (`POST /api/lending/payoffs/candidates`, `Lending.Payoffs.Read`, audita `Lending.Payoff.Viewed`; PDF de la simulación), la solicitud
    (`RecogidasDeLaSolicitud`) y el desembolso (`RequisitosDelDesembolso`): proyección, vista previa y aplicación dicen lo mismo al peso
    (`LaRecogidaSeLiquidaEnUnSoloSitio`). Bloqueos: mora = `Lending.Payoff.RequiresRestructuring` (es reestructuración, D10); castigado,
    insolvencia, sin saldo, no vigente = `Lending.Payoff.NotPayable`; el CDAT no se lista.
  - **La solicitud guarda la proyección** en filas (`LND_CreditApplicationPayoffs`: producto, modo, valor pedido, tratamiento de la cuota,
    modo de intereses, desglose, D, R, huella); `PayoffRequest` se conserva sin escribirse (la migración la copió a filas sin proyección).
    Capacidad, descuento, endeudamiento, cupo y concentración miden **después de recoger** (`RecogidaEnLaValidacion`, `releasedByPayoffs`); el
    enrutamiento sigue con el bruto. Se corrige con el grupo «Recogidas» de `Originacion.GruposEditablesAlDevolver`.
  - **El desembolso toma todas las recogidas de la solicitud** (D9; otra lista = `Lending.Payoff.MustMatchApplication`; sólo el primer tramo),
    las **recalcula** a la fecha valor con causa por concepto (`PayoffDifferenceCause`), omite lo ya cancelado, exige
    `AcknowledgedPayoffDifferences` con cualquier diferencia u omitido, bloquea sobre `Recogida.ToleranciaDeDiferencia` y relee bajo el cerrojo
    (`PreviewChanged`, defensa `AppliedDiffers`). Lo aplicado queda en `LND_DisbursementPayoffs` y **la orden sale por bruto − aplicado**. El
    parcial abona a capital con la preferencia de abono (D7). El giro nuevo lleva las mismas recogidas vivas; anular el crédito nuevo reversa
    todas con su clave derivada. Las garantías del recogido quedan en firme al **girar** el nuevo (`Lending.Collateral.PendingNewLoanDisbursement`).
  - **Los pagos entran por los contratos de siempre**: créditos por `IContratoDeObligaciones` (`CAR`/`OwnLoanPayoff`, clave
    `CAR:{desembolso:N}:{obligación:N}`; `La_recogida_del_desembolso_paga_por_el_contrato`), cuentas por `ConsignacionEnCuentas` +
    `RegistroDeCuentas` con el camino interno (`RecogidaDeCuentas`), facturas por un recibo sin caja de Recaudo por el puerto nuevo
    **`IRecogidaEnRecaudo`** (`Common/Integration/Receipts`, cuatro métodos con `TomarCerrojosAsync`: Cartera toma los cerrojos de Recaudo antes
    que los suyos; canal `LoanDisbursement`, clase de documento `LoanDisbursementReceipt` que **cada cooperativa crea** en Tipos de documento, medio
    sembrado `RECOGIDA` de la clase `InternalOffset`, `ReciboEmitido`).
  - **El DS acredita «desembolsos por girar» por el neto** y el puente `RecaudoPorAplicar`/`OwnLoanPayoff` por cada recogida (tercero el deudor,
    cruce el recogido con el tipo de su recibo, sucursal del recogido): el mismo rol y dimensiones que debita la recogida, **el puente cuadra
    solo**. El `DRV` es su espejo; la conciliación cuenta como abiertas sólo las órdenes `Issued`. Excepción: las facturas, dos matrices (rol de
    Recaudo `RecogidaEnElDesembolso`; aviso `Accounting.LendingRule.InvoicePayoffBridgeMismatch`). Un comprobante opcional:
    `Accounting.LendingDisbursementWithPayoffsInOneVoucher` (`COR_SystemSettings`, `ACC`, `false`). Cartera sigue sin conocer cuentas.
  - **La cuota causada y la enviada** (E2): modalidad del contrato `PayoffExceptCurrentInstallment = 8` («todo menos la cuota causada»: corta el
    plan tras ella y la congela). `Recogida.CuotaCausada` (`Incluir` de fábrica/`Excluir`/`Preguntar`, línea del **recogido**) y en la caja
    `Pagos.CuotaEnviadaAlCancelar` (igual; F7 la propone). **La ley**: dentro del tope legal del prepago (Ley 1555) o sin los valores para saberlo,
    la cuota se deja con el interés proporcional (`InteresesAlCancelar.CuotaDejadaAsync`, E-15); fuera, tal como se envió (D13-A); vivienda, nunca se
    deja. `CuotaEnviadaDelCredito` dice si la cuota está enviada sin respuesta, descontada pendiente de giro o en la nómina propia; ésta por el
    puerto nuevo de Nómina **`IDescuentosDeNominaParaCartera`** (`Common/Integration/Payroll`, un método; Cartera no lee `PAY_`). El resultado de
    libranza sobre un crédito cerrado sella `LoanClosedAtResult` y no deja no aplicado, aviso, pendiente de giro, alerta ni centrales; lo que la
    pagaduría gire después sigue `Recogida.GiroPosteriorDeCreditoRecogido` (`SaldoDeLaPagaduria` de fábrica, `AlCreditoNuevo`,
    `AFavorDelAsociado`; el rechazo del contrato trae el sucesor).
  - **Parámetros** (todos con su defecto = lo de siempre): además de los anteriores, `Recogida.InteresesProporcionales` (`ComoAlCancelar`/`Si`/`No`,
    línea del recogido), `Recogida.ProductosAdmitidos` (`Creditos:Total,Parcial`, línea del nuevo), `Recogida.AlDesembolsar`
    (`Recalcular`/`MantenerLoProyectado`, línea del nuevo) y `Recogida.ToleranciaDeDiferencia` (vacía = sólo avisar). Sin permisos nuevos.
  - Informe `payoffs` («Recogidas», `/cartera/informes?vista=payoffs`), vínculos «Recogido por / Recogió» en el detalle del crédito
    (`VinculosDeRecogida`). Pantallas: `ProductosParaRecoger`, `LoQueRecoge`, `RecogidasDelDesembolso`, aviso de cuota enviada en la caja.
    Migraciones aditivas `RecogidaDeCreditos` y `CuotaDejadaALaPagaduria`. Recetas: `docs/manual/cartera-recogida-de-creditos.md`, runbook
    `docs/operaciones/recogida-de-creditos-despliegue.md` (diagnóstico antes de promover). Pendiente: e2e T096–T099, la contadora (puente propio o
    el mismo, reglas de los productos admitidos), el dueño (vivienda en pesos, `GiroPosterior` de COOFLOPAL).

- **Captaciones y aportes (feature 014, rama `014-ahorros-aportes-cdt`, K7 a K11 y Polish, 2026-10-19; rama local, sin
  merge ni despliegue)**: ahorro a la vista, permanente, contractual, CDAT y aportes sociales **dentro de la Cartera de la
  013**, en reemplazo de las captaciones heredadas, retiradas con `RetiroDeCaptacionesHeredadas` (destructiva con guarda;
  el dueño autorizó y es el segundo revisor, D15) junto con `/api/savings` y sus pantallas. **La línea es común**
  (`LND_CreditLines.Nature`: colocación, captación, aportes) con versión de condiciones propia por naturaleza, y la cuenta
  es una sola entidad, `MemberAccount`. Reglas que no se negocian: **un solo escritor del libro de cuentas**,
  `RegistroDeCuentas`, y **una sola fuente de saldos**, `ReconstruccionDeCuenta` (a la fecha D con lo conocido hasta R);
  **los movimientos de caja entran sólo por el contrato de cuentas** (`IContratoDeCuentas` v1: consignar, retirar,
  trasladar, reversar), como los pagos por el contrato de obligaciones —la cancelación en efectivo por el contrato sigue
  rechazada hasta que exista Recaudo—; **Captaciones no conoce cuentas**: emite hechos por la misma matriz
  `ACC_LendingPostingRules` y `DestinoContabilidad` (17 roles, 5 dimensiones nuevas que no pesan, comprobantes `MA`, `CC`,
  `TD`, `AO`, `RA`) con la validación previa de `Contabilidad.FaltaDeRegla`; el ciclo diario corre por
  `PasoDeCaptaciones`/`ISubpasoDeCaptaciones` y `CicloDelCdat`; lo que sale de la transacción (el correo de una reversión
  tardía) va por `TareasTrasElCommit`; **sin valores legales en el código** (componente inflacionario, inembargable, tope
  del seguro de depósitos y tope de entrega sin sucesión son valores nacionales; lo demás, parámetros con vigencia);
  motores puros con **67 casos dorados** (`Domain.Tests/Lending/Deposits/Casos`, recalculados con `calcular.py`);
  requisitos de activación en **todos** los ambientes (D14), activación por naturaleza y roles sugeridos `DeCaptaciones`
  (D18). Entregas: **K7** aportes, cuota, recaudo por Nómina y pagadurías, retiro del asociado con cruce de deuda; **K8**
  ahorro a la vista, intereses, retención con componente inflacionario, GMF, cargos, débito automático, bloqueos,
  embargos con límite inembargable, documentos al titular; **K9** CDAT (título no negociable, tasa negociada) y ahorro
  contractual; **K10** revalorización, excedentes y amortización de asamblea, inactividad, no reclamados y fallecimiento;
  **K11** fondo de liquidez (Decreto 976 de 2026), IRL y brecha, depósitos asegurados, SICSES 9026, 9068, 9013, 169 y
  9067 y exógena 1019 y 1020, **sin cotejar** (`verified = false`; plazos informativos, como en la 013).
  **`EntregaVigente = K11`**: las cinco salen juntas y ninguna va a producción sin Recaudo y Tesorería reales.
  **Migraciones**: una sola par, `CaptacionesAportes` (53 tablas `LND_`, SQL a mano para T044, `NOM` y `ASO`),
  **congelada el 2026-10-19 (T225)** con `RetiroDeCaptacionesHeredadas` y las de la 013. Desde el 2026-11-15 está absorbida
  en `EsquemaBase` (ver «Migraciones consolidadas»); todo cambio de esquema es una migración nueva. 180 rutas nuevas bajo `/api/lending/...` (`Endpoints/Lending/Deposits/`), permisos `Lending.*` (163,
  los siembra la API); pantallas `/cartera/captaciones/*`, `/cartera/fondo-de-liquidez`,
  `/cartera/captaciones/reportes-regulatorios`; la ficha de la persona muestra sólo lo del titular y las cuentas como
  cotitular salen aparte (`GET /api/core/people/{id}/co-held-accounts`). Recetas: `docs/manual/cartera-captaciones.md`
  (índice y ocho temáticos), `contabilidad-contrato-de-contabilizacion.md` §10, runbooks
  `docs/operaciones/captaciones-puesta-en-marcha.md`, `captaciones-despliegue.md` y `captaciones-retiro-heredado.md`.
  Pendiente del dueño: medir el piloto (T234), validar con la contadora la matriz y sus cuentas CUIF, los casos dorados y
  los siete layouts (T235), promover (T236), MAUI a mano y cargar los valores nacionales sin semilla; preguntas abiertas
  en `specs/014-ahorros-aportes-cdt/research.md`.

- **Corridas masivas de aportes (2026-12-01, pedido del dueño)**: «Cuotas masivas de aportes» (`/cartera/cuotas-de-aportes`, `Lending.Accounts.BulkInstallments`)
  y «Apertura masiva de aportes» (`/cartera/apertura-de-aportes`, `Lending.Accounts.BulkOpen`): borrador con filtros o plano, vista previa con huella,
  confirmar con motivo (`LND_ContributionBulkRuns`/`Lines`, `APM-…`, migración aditiva `CorridasMasivasDeAportes`).
  - **Actualización**: poner un valor, subir o bajar un porcentaje, volver a la cuota de la línea o sólo el canal, desde un mes. El mes en curso se aplica
    al confirmar (la cuota ya generada no cambia); el futuro queda `Scheduled` y lo aplica `CuotasMasivasProgramadas` al empezar el paso de captaciones del
    primer día del mes, antes de generar la cuota (`IInicioDelDiaDeCaptaciones`). La cuenta que cambió desde la vista previa queda fuera. Se deshace mientras
    ninguna cuenta haya generado cuota después (`LastPeriodAtApply`).
  - **Apertura**: cada cuenta por `AperturaDeCuentas.AbrirAsync`, por tandas (`/next`), la línea marcada dentro de la transacción de la apertura.
  - La versión nueva de una línea de aportes con otra cuota avisa cuántas cuentas tienen cuota propia (`own-installments`) y abre la actualización llena.
    Receta: `docs/manual/cartera-captaciones-corridas-masivas.md`.

- **Transporte y conectores (feature 020, rama `020-transporte-servicios-conectores`, 2026-11-08; sin merge ni despliegue)**: vehículos,
  propietario, documentos, conductores, servicios por vehículo facturados cada mes por Comercial y el aviso a sistemas externos al quedar
  pagado un servicio. Reglas que no se negocian:
  - **Módulos habilitables por cooperativa** (nace aquí): el maestro los enciende en `/saas/modulos` (`ADM_TenantModules`). Tres capas:
    `FiltroDeModuloHabilitado` (403 `Module.NotEnabled`, también al maestro; `TransportGroup` y `RequireModulo`), `RecorteDePermisosPorModulo`
    y `enabledModules` en `/permissions/mine` (`ModuloHabilitado.razor` en el menú). Encender **no escribe en la cooperativa**: lo deja listo la
    tarea `modulos.aprovisionar` (`IProvisionadorDeModulo`), idempotente. Apagar no borra ni cierra el participante: los pagos siguen.
    Lo vigila `LosModulosHabilitablesTienenSuFiltro`.
  - **Destinos opcionales en la bandeja** (`TipoDeMensaje.DestinosOpcionales`): `PagoAplicado`, `PagoReversado`, `ReciboEmitido`,
    `ReciboAnulado` y `DocumentoAnulado` van también a `TRN` si la cooperativa tiene el participante; sin él no queda rastro. Cartera,
    Recaudo y Comercial no conocen Transporte.
  - **Transporte factura sólo por Comercial** (`ElTransporteFacturaPorComercial`): una factura por vehículo y período, una forma de pago a
    crédito por servicio (cada una una obligación de Cartera), `ExternalReference = TRN:{vehículo}:{aaaamm}`; no se factura dos veces
    (índice único de `TRN_ServiceCharges` entre no anulados). El precio pactado entra como precio de lista (`AgreedPrice`, `[JsonIgnore]`).
    La corrida masiva la avanza la pantalla por tandas.
  - **El aviso**: `ApplyChargeAllocationsCommand` (por `DestinoTransporte`) asigna los pagos a los cargos —el mismo mensaje no asigna dos
    veces—; el que queda saldado emite **una sola** `SolicitudDeConector` v1 (`TRN → CON`, `AdmiteProceso`) con las variables resueltas al
    pagar y la versión sellada. Pago anulado tras avisar: envío `PaymentVoided`, marca y alerta (el externo no deshace); el repago no avisa.
  - **Conectores como dato**: el maestro define y versiona (`/saas/conectores`, `ADM_Connectors*`, versiones inmutables con huella) y
    habilita por cooperativa; la copia `COR_Connectors*` la hace la tarea `conectores.replicar`. Plantillas `{{var:int|dec2|date(…)}}`,
    `cred.*` sólo en la autenticación, mapa de respuestas en orden (lo no previsto es revisar). **Una sola salida HTTP**:
    `EjecutorHttpDeConector` en `ExternalChannels`, sin redirecciones ni reintentos propios, con `GuardaDeDireccion` en el `ConnectCallback`
    (ninguna IP interna; cierra el DNS rebinding) y circuito por cooperativa y conector. `Conectores:PermitirRedesPrivadas` sólo en pruebas:
    el arranque falla si vale `true` en Production.
  - **Credenciales cifradas en la base** (única excepción, FR-057): `COR_ConnectorCredentials.ProtectedPayload` con DataProtection (propósito
    propio y la cooperativa como subpropósito); sólo `AlmacenDeCredencialesDeConector` las descifra; nunca salen ni van a la auditoría
    (`SetConnectorCredentialsCommand.Fields` lleva `[JsonIgnore]`). El token vive en memoria. Lo vigilan `LasCredencialesDeConectoresNoSalen`,
    `SoloElAlmacenDescifraCredenciales` y `SoloElAdaptadorDeConectoresHablaHttp`.
  - `DestinoConectores` (`CON`): conector deshabilitado o sin credenciales → envío `OnHold` (sale al habilitar o poner credenciales); el tope
    cuenta llamadas reales; un 401 reinicia sesión una vez; tablero `/transporte/envios` con reintentar y cerrar a mano.
  - **El aviso tiene interruptor** (2026-11-18): `Transporte.AvisoAlSistemaExterno` (módulo de parámetros `TRN`), **apagado por defecto**. Lo lee
    sólo `EmisionDeSolicitudDeConector`: apagado, el cargo queda pagado con `ReviewFlag = NoticeOff` y no nace nada, y como sólo se avisa al
    pasar a pagado, encenderlo no avisa lo anterior.
  - **Servicios vendidos en Comercial con la placa en la línea** (2026-11-18, COOFLOPAL vende la radio en el POS y la factura con precio
    digitado): `INV_DocumentLines.ItemReference` es genérico y lo pide el puerto `IReferenciaDeLineaDeVenta` (Comercial no conoce Transporte;
    lo implementa `VentasDeServiciosDeVehiculo`). Se digita placa, lateral (`RadioCode`) o número interno y se guarda la placa; sin ella la
    venta no confirma (`Inventory.Line.ReferenceRequired`). Al confirmar nace un cargo por línea (`ChargeOrigin.Sale`, sin corrida; el
    índice único por vehículo, servicio y período es sólo de `Billing`); el contado se reparte por prioridad y lo demás va a la primera forma
    a crédito, con `RequiresPaidOff` si esa obligación cubre más que el servicio. Migración aditiva `ServiciosDeVehiculoEnVentas`.
  - **Vehículos externos** (2026-11-25, pedido del dueño): lo digitado que no es del parque y es un número de 1 a 10 dígitos
    (`VentasDeServiciosDeVehiculo.LateralExterno`) es el lateral de un vehículo de fuera; el cargo nace con `VehicleId` nulo y
    `VehicleReference`, y avisa con ese lateral en `vehiculo.radioMovil`; la placa viaja vacía y al enviar **va el lateral como placa**
    (`DestinoConectores.Valores`, pedido del dueño: el conector de la radio exige `hcplaca`). Una placa fuera del parque se sigue rechazando.
    Migración aditiva `VentaDeServicioAVehiculoExterno` (`VehicleId` y `OwnerPersonId` nulos). **Desde el 2026-11-26 el externo pide
    también su placa** (pedido del dueño): el puerto `IReferenciaDeLineaDeVenta` admite un complemento genérico (`FaltaComplemento`,
    `RotuloDelComplemento`, separador `ReferenciaDeLinea.Separador` = `/`) y Comercial no confirma una línea que lo pide
    (`Inventory.Line.ReferenceComplementRequired`); la línea guarda `lateral/placa` (desde el 2026-11-30 el lateral admite letras y la placa puede coincidir con una del parque; el lateral del parque con placa aparte es el del parque), el cargo la lleva en
    `ServiceCharge.ExternalPlate` y el aviso la manda en `vehiculo.placa` (el lateral como placa queda sólo para los cargos anteriores).
    Migración aditiva `PlacaDelVehiculoExterno`.
  - **Suscripciones, lista y facturación** (2026-11-25, pedido del dueño, sin migración):
    - **La lista se filtra en un solo sitio**, `FiltroDeVehiculos`. Lo usan la lista paginada y el informe `vehiculos` que la exporta, así
      lo que se ve y lo que se descarga es lo mismo. La vinculación se filtra con `AfiliacionVigente.VigenteEn`, la misma regla que
      `Retirado` hecha expresión; una prueba fija que dicen lo mismo.
    - **«Suscrito»** cuenta toda suscripción viva que no terminó antes de hoy, también la que empieza después.
    - **Terminar** acepta cualquier fecha desde el inicio y pide motivo.
    - **Quitar** (baja lógica, con motivo) y **mover el inicio** se permiten sólo sin cargos `Billing` no anulados en la vigencia
      (`SuscripcionDeServicio.PeriodosFacturadosAsync`): lo facturado se termina. Las ventas sueltas con la placa no cuentan.
    - **La plantilla termina**: el `hasta` de una fila sobre una suscripción existente la termina por `Terminar`.
    - **Antes de facturar se avisa, no se bloquea** (`CheckServiceBillingPeriodQuery`, `GET /billing/check`): período anterior al mes en
      curso o suscripciones por facturar que empezaron después del día 1. La pantalla pide confirmar.
    - **La corrida interrumpida se continúa** con las mismas tandas (`/runs/{id}/next`). `lastActivityAt` hace pedir confirmación si avanzó
      hace menos de dos minutos.
    - **Anular y volver a facturar** (2026-11-25, segundo pedido):
      - `NotaCreditoEmitida` va también a `TRN`, como destino opcional. `ApplyChargeAllocationsCommand` recalcula el valor de cada cargo
        desde la factura y sus notas confirmadas (`FacturasDeServicios.AcreditadoPorLineaAsync`); por eso repetir el mensaje no cambia
        nada.
      - En cero, el cargo se anula con la regla de `DocumentoAnulado`; la nota parcial sólo baja el valor.
      - `PorReferenciaAsync` ya no devuelve una factura acreditada del todo; si la devolviera, refacturar le colgaría cargos sin emitir nada.
      - «Anular la corrida» (`VoidServiceBillingRunCommand`, `POST /billing/runs/{id}/void`, permisos `Billing.Run` y `Inventory.Sales.Void`)
        anula por Comercial, por tandas, lo abierto y sin pagos: nota de anulación total para la factura electrónica, documento contrario
        para el comprobante. Deja los cargos `Voided` en la misma petición.
    - **Exportar para validar**: el informe `facturacion` admite `run`, y trae el estado DIAN y la obligación de Cartera. La vista nueva
      `facturacion-previa` es la vista previa como tabla. `GET /api/inventory/sales/documents/export` exporta la lista de ventas
      filtrada, con `Inventory.Reports.Export` y `ExportPersonalData`.

  Migraciones aditivas: `ModulosYConectoresDePlataforma` (admin) y `Transporte` (cooperativa: 15 `TRN_`, 5 `COR_Connector*`,
  `COR_People.IsDriver`). Rutas `/api/transport/*`, `/api/saas/tenants/{id}/modules`, `/api/saas/connectors`, `/api/core/connectors`,
  `/api/reports/transport/{vista}`. Recetas: `docs/manual/transporte.md`, `docs/manual/conectores-externos.md`,
  `docs/operaciones/transporte-puesta-en-marcha.md`. Pendiente del dueño: definir el conector real con su URL y credenciales (fuera del
  repositorio), recorrer las pantallas y MAUI a mano, y autorizar el despliegue.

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
  - Pantallas `/admin/integraciones-entrada` y `/admin/integraciones-entrada/transacciones`; permisos `Integration.Inbound.View`, `.ManageClients`,
    `.Reprocess`. Migraciones aditivas `IntegracionesDeEntradaAdmin` (admin) e `IntegracionesDeEntrada` (cooperativa). Manual del integrador y de la
    cooperativa: `docs/manual/integraciones-de-entrada.md`; contrato `specs/033-integraciones-de-entrada/contracts/api-integraciones.md`.

- **Emisión electrónica asíncrona (feature 023, rama `claude/dian-asincrona-rabbitmq-798014`, 2026-11-11; sin merge ni despliegue)**:
  el cobro del POS ya no queda atado a la DIAN. Reglas que no se negocian:
  - **La orden de emitir ya era un outbox**: la fila de `COR_ElectronicDocuments` nace en la transacción de la venta. No hay tabla nueva;
    la 023 le suma `TransientFailures`, `DeadAt`, `EnqueuedAt` y el **seguimiento durable** `FollowUpDueAt` (canónico, representación y
    correo, que ya no corren en el intento ni en la petición: `CompleteElectronicDocumentFollowUpCommand`). Migración par aditiva `EmisionAsincrona`.
  - **RabbitMQ sólo despierta y reparte** (`Infrastructure/IngenIA365ERP.Messaging`, único con `RabbitMQ.Client`;
    `SoloElAdaptadorDeMensajeriaConoceAlBroker`): avisos sin datos de negocio (`Application/Common/Mensajeria/Aviso`) en colas quorum
    `erp.fe.emision`, `erp.fe.seguimiento`, `erp.integracion`, confirmación del broker, ack tras guardar. **La verdad es la base**: sin broker la
    API vende, `/health/ready` dice `rabbitmq: Degraded` y el barrido (`ProcesadorDeDocumentosElectronicos`) emite; con broker, el barrido sólo
    republica lo vencido. `Mensajeria:Proveedor = EnProceso` (defecto) usa un canal por réplica.
  - **El cobro no llama al canal** (`ElCobroNoEsperaAlCanal`): `EsperaEnLineaDelPos` lee la fila hasta `Dian.EsperaMaximaPosSegundos` (defecto
    **2 s**, 0 = no esperar) y entrega **siempre** la tirilla: con CUDE/QR si validó, sin ellos y con «pendiente de validación DIAN» si no (D7: el
    CUDE lo genera el canal, no el ERP). La espera vencida ya no alimenta el circuito.
  - **Tope y muertos**: `Dian.TopeDeIntentos` e `Integracion.TopeDeIntentos` (12) cuentan sólo fallas transitorias; agotado → `DeadAt`, alerta
    (`Dian.DocumentoSinEnviar`, `Dian.SeguimientoDetenido`, `Integracion.EntregaDetenida`) y `/admin/mensajes-muertos` con reproceso auditado
    (`/api/platform/dead-letters`, `Platform.DeadLetters.View/Reprocess`). Los rechazos de la DIAN no mueren: se corrigen como siempre. En
    contingencia no muere antes del plazo de transmisión. Nadie intenta solo un muerto.
  - Caja con **`DirectPrint`** (impresión sin vista previa, N copias; en web requiere Chrome `--kiosk-printing`; MAUI silencioso pendiente).
  - Métricas Prometheus en `Metricas:Puerto` 9464 (`erp_trabajos_*`, `erp_cobro_espera_segundos`); componente GitOps `mensajeria` (activado sólo
    en DEV, rama local `erp/023-mensajeria` del repo GitOps) y Secret por `tools/scripts/crear-secreto-rabbitmq.ps1`.
  - Las e2e de la fixture base corren con la cola en proceso **sin consumidor** (las pasadas se conducen a mano); `ApiConMensajeriaFixture` usa
    RabbitMQ de verdad (Testcontainers) y `ApiSinBrokerFixture` un broker inalcanzable.
  Recetas: `docs/manual/emision-asincrona-y-mensajes-muertos.md`, `docs/operaciones/mensajeria-rabbitmq.md`. Pendiente del dueño: aval de la
  contadora a la tirilla sin CUDE, Secret y sincronización en DEV/QA, y la activación en PDN (cuota y scrape).

- **Canal digital del asociado (feature 021, construida el 2026-11-14 y en develop desde el 2026-11-15; el satélite no se despliega
  mientras GitOps no tenga su workload, y sale después del 01/12)**: un **sistema satélite** en `canal/` —servicio Go (`canal/api`, PostgreSQL propio, River,
  sqlc, goose), PWA React (`canal/web`) y app MAUI de tiendas (`canal/app`, la misma PWA en un HybridWebView)— que rige la sección
  «Sistemas satélite» de la constitución v2.1.0. Reglas que no se negocian:
  - **El satélite nunca toca bases de cooperativas**: lee y avisa por la API de servicio del ERP `/api/canal/v1` (JWT ES256 de 60 s,
    `jti` de un solo uso, `sub` = la cooperativa de la ruta); el ERP le habla por `/internal/v1` (`ICanalSatelite`). Una ruta de
    servicio con `/people/{p}/` corre con el actor **asociado** (`Actor.AsociadoPorCanal`, sólo lo construye `ActorDeLaPeticion`); el
    mensaje contable lo origina él (`ActorKind.Member`, sin identidad central).
  - **El pago aprobado se aplica en línea por Recaudo** (`AplicacionDelCanal` → `AplicacionNoInteractiva`), con la llave del recibo
    `GW:{convenio:N}:{referencia}` que comparte con la **conciliación** del archivo de la pasarela: el orden entre aviso y archivo no
    importa y nada se aplica dos veces. **Un pago aprobado nunca se rechaza**: lo que no se aplica queda a favor del asociado y la
    alerta `Canal.PagoEnRevision` llega a quien resuelve saldos a favor. El aviso es idempotente por la referencia.
  - **La referencia** del intento es `{código de 3 letras}{AAMMDD}{secuencia base 36}{Luhn mod 36}` (18), en Go y en C#
    (`ReferenciaDelCanal`). Un intento abierto por concepto (`pending_concepts`); `attempt_events` sólo se anexa.
  - **El secreto de la pasarela vive sólo en el canal**, cifrado con KEK versionada; el ERP sólo lo reenvía y ve el estado. La tarjeta
    no se guarda nunca. Llaves y rotación: `docs/operaciones/canal-digital-llaves.md`.
  - **Reverso** (`Channel.Payments.Reverse`): antes del corte del destino por la pasarela y anulación del recibo con espejo; después,
    devolución por Tesorería (saldo a favor y orden de pago). Lo termina el ERP con la identidad del funcionario; el canal no llama de
    vuelta. El núcleo es `AplicacionDeAnulacion` (el de la anulación de la 015 con el destino del dinero).
  - Otros cobros: las facturas de cuentas por cobrar comerciales son el concepto `INVOICE:{comprobante}`; la aplicación no interactiva
    cobra `CommercialReceivable`. Documentos: `IssueLendingDocumentCommand { PorElCanal = true }` (`[JsonIgnore]`, sin usuario ni
    alcance). Crédito en línea: la solicitud queda en **borrador** con `IntakeChannel = Channel` (migración `SolicitudDesdeElCanal`).
  - Migraciones del canal: `canal/api/migrations/00001…00007` (goose). Del ERP: `CanalDigital` y `SolicitudDesdeElCanal`.
  - Recetas: `docs/manual/canal-digital.md` (índice para la cooperativa), `canal-digital-conciliacion.md`, `canal-digital-reverso.md`;
    `docs/operaciones/canal-digital-despliegue.md`, `-llaves.md`, `-app-tiendas.md`, `-revision-de-seguridad.md`,
    `certificacion-pasarela-avalpay.md`. Lo que sigue (del dueño): certificación con Avalpay (T111),
    prueba de la app en teléfonos, el workload del canal en GitOps y lo de `specs/021-canal-asociados-pagos/tasks.md` marcado como suyo.

## Arquitectura
Clean Architecture en 4 capas:
- `src/Core/` — Domain, Application
- `src/Infrastructure/` — EF Core, repositorios, servicios externos
- `src/Presentation/` — APIs Carter, Blazor Web, Blazor MAUI

## Totales

Instantánea del 2026-11-08 (rama de la 020 sobre develop de esa fecha), remedida. **Son cifras que
envejecen**: las de antes llevaban meses desfasadas —decían 113 endpoints cuando había
~619, y 398 pruebas cuando eran 616— y nadie lo notaba porque nada las contrasta. Si
dudás, medí en vez de creerles; el comando está al lado.

| | | cómo medirlo |
|---|---|---|
| Rutas REST | 2.121 (2026-12-05, rama de la 033 sobre develop `b29c88d0`: +20 de las integraciones de entrada —API del integrador, administración y API de servicio del canal— sobre las 2.101 de develop). Antes: 2.012 (2026-11-28, rama de la 028 recogida sobre develop `4222ad20`: +2 de los productos para recoger y su PDF sobre las 2.010 de develop; la vista `payoffs` sale por el registro de informes). Antes: 1.900 (2026-11-15, develop con la 021: +41 de la API de servicio y la administración del canal sobre las 1.859 de develop). Antes: 1.836 (2026-11-08, rama de la 020: Transporte, módulos por cooperativa, conectores del maestro y de la cooperativa, envíos e informes de Transporte, sobre develop con la 016, la 018 y la 019). Antes: 1.733 (2026-10-29, develop con la 015 —Recaudo y Tesorería— y la 017 —identidad con documento—). Antes: 1.403 (2026-10-19, feature 014: +180 de Captaciones y aportes, −74 del ahorro heredado y otras retiradas). Antes: 1.322 (2026-10-17, feature 013: +466 sobre las 856 de I1 —Cartera K1 a K6b, su integración contable, valores nacionales y regulatorios—). Antes: 856 (2026-09-26, I1 de la feature 012: +84 sobre las 772 del cierre de la 011 —catálogo, bodegas, documentos, compras, conteos, traslados, períodos, puesta en marcha, aprobaciones, parámetros, alertas, alcances, informes de inventario, impuestos—, ya descontadas las del inventario heredado que se retiraron) | `grep -rhE "^\s*[a-zA-Z]+\.Map(Get\|Post\|Put\|Delete\|Patch)\(" --include=*.cs src/Presentation/IngenIA365ERP.API/Endpoints/ \| wc -l` |
| Páginas Blazor | 410 con `@page` (2026-12-05, rama de la 033 sobre develop `b29c88d0`: +2, `/admin/integraciones-entrada` y sus transacciones, sobre las 408 de develop). Antes: 396 con `@page` (2026-11-28, develop `4222ad20` con la 028 recogida, que no suma páginas: sus pantallas son componentes de Solicitud, Desembolsos, Crédito y Caja). Antes: 381 con `@page` (2026-11-15, develop con la 021: +6 de `/canal/*` sobre las 375 de develop). Antes: 371 con `@page` (2026-11-08, rama de la 020: `/transporte/*`, `/saas/modulos`, `/saas/conectores`, `/admin/conectores`). Antes: 352 con `@page` (2026-10-29, develop con la 015 y la 017). Antes: 281 con `@page` (2026-10-19, feature 014: retiró las pantallas heredadas de ahorro y sumó `/cartera/captaciones/*` y `/cartera/fondo-de-liquidez`). Antes: 283 (2026-10-17, feature 013: +82, `/cartera/*` y las de Contabilidad para Cartera). Antes: 201 (2026-09-26; I1 de la 012 retiró las 21 pantallas del inventario heredado y sumó las suyas: `/inventario/*`, `/compras/*`, `/ventas/canales`, `/ventas/vendedores`, `/maestros/impuestos`) | `grep -rl "@page" --include=*.razor src/Presentation/IngenIA365ERP.Shared/Pages/ \| wc -l` |
| Reportes PDF | 22 clases `*Report` (2026-11-28, develop `4222ad20` con la 028 recogida; la nueva es `SimulacionDeRecogidaReport`). Antes: 19 clases `*Report` (2026-11-15, develop con la 021; la nueva es `SalesQuoteReport`, la cotización; el canal no suma ninguna). Antes: 18 clases `*Report` (2026-11-08; los informes de Transporte salen por `TablaExportable`, sin clase propia). Antes: 18 clases `*Report` (2026-10-29, develop con la 015 y la 017). Antes: 16 clases `*Report` (2026-10-19, feature 014: se retiraron `PersonPortfolioReport`, `CdtCertificateReport` y `SavingsStatementReport` y se sumó `DocumentosDeCaptacionesReport`, en la subcarpeta `Reports/Captaciones/`: por eso el comando ahora es recursivo). Antes: 18 (2026-10-17, feature 013: +6, documentos al deudor y de Cartera) | `grep -rhoE "static class [A-Za-z]+Report\b" --include=*.cs src/Presentation/IngenIA365ERP.API/Reports/ \| wc -l` |
| Pruebas sin contenedores | 14.314 el 2026-11-28, rama de la 028 recogida unida a develop `4222ad20` (3.277 Domain, 9.307 Application, 938 Architecture, 792 Shared), todas pasan. Antes: 12.206 el 2026-11-15, develop con la 021 (2.948 Domain, 7.624 Application, 1.015 Architecture, 619 Shared), todas pasan; el canal suma `go test ./...` y Vitest (99). Antes: 11.682 el 2026-11-08, rama de la 020 (2.936 Domain, 7.223 Application, 995 Architecture, 528 Shared), todas pasan (dos guardas de arquitectura fallan sólo bajo carga y pasan solas). Antes: 11.375 el 2026-10-29, cierre de la 017 sobre develop con la 015 (2.842 Domain, 7.092 Application, 921 Architecture, 520 Shared), todas pasan. Antes: 10.078 el 2026-10-19, cierre local de la 014 (2.630 Domain, 6.193 Application, 757 Architecture, 498 Shared), todas pasan. Antes: 9.109 el 2026-10-17, cierre local de la 013 (2.298 Domain, 5.706 Application, 638 Architecture, 467 Shared), todas pasan. Antes: 3.215 el 2026-09-26 (516 Domain, 2.324 Application, 209 Architecture, 164 Shared, 2 Load) | `dotnet test tests/IngenIA365ERP.<X>.Tests` |
| Pruebas de integración | 809 el 2026-11-28 (rama de la 028 recogida, antes de unir develop `4222ad20`): en PostgreSQL el proyecto completo, 763 pasan, 20 omitidas y 26 fallan; en SQL Server las colecciones de Cartera, Recaudo, Contabilidad y Transporte (293), 276 pasan, 10 omitidas y 7 fallan. Todo lo que falla falla igual en la nocturna de develop del mismo día, y al unir develop el K1 del registro de informes de Cartera, que fallaba allí por cinco vistas nuevas, pasa (`ff5fda4c`, PostgreSQL 27 y SQL Server 26): 15 de adjuntos (Testcontainers no casa con `ContainerConfiguration`), 4 de Cartera que adelantan el reloj a 2027-01 sin ejercicio contable, las autorizaciones sin evidencia (#176), el arqueo no estricto, la placa del externo (#236), dos de facturación electrónica, la semilla de 41 tipos de comprobante y la consolidación de migraciones. Antes: 753 el 2026-10-29 en PostgreSQL **y** SQL Server (cierre de la 017 sobre develop con la 015): 718 pasan y 20 omitidas con su motivo en cada motor; las 15 de adjuntos sobre S3 fallan porque `quay.io/minio` responde 401 al bajar la imagen (ambiente, no código). Antes: 601 el 2026-10-17 en PostgreSQL **y** SQL Server: 585 pasan y 16 omitidas con su motivo en cada motor (Lending 108 y 7, las de rendimiento que piden `RUN_PERF_TESTS=1`); filtro por módulo `--filter "FullyQualifiedName~IntegrationTests.Lending"`, motor por `DB_PROVIDER`. Antes: 404 el 2026-09-26 con Docker en PostgreSQL: 398 pasan y 6 omitidas con su motivo (la de hashes, `[Fact(Skip)]`, y cinco de la 012: tres de volumen que sólo corren con `RUN_PERF_TESTS=1`, una que espera los tipos fiscales de I3/I4 y una que por HTTP no puede fechar la foto de un conteo en un mes ya terminado); una cayó por un contenedor de Mongo que no arrancó (código 48) y pasó al repetirla. Las colecciones «Nomina e2e», «Contabilidad e2e» e «Inventario e2e» corren en paralelo sobre contenedores distintos; las de adjuntos suman MinIO de Chainguard (`cgr.dev/chainguard/minio`; quay.io responde 401 desde octubre de 2026) y el host «Adjuntos sobre S3» (`ApiConAlmacenS3Fixture`) | `dotnet test tests/IngenIA365ERP.API.IntegrationTests` |
| Errores de compilación | 0 | `dotnet build IngenIA365ERP.slnx` |

**Las de integración** levantan contenedores (Testcontainers) y exigen Docker Desktop
corriendo, y **nada más**: desde el 2026-09-23 la fixture pone su propio WebAuthn, su maestro
(`MasterAdmin:*` con sus constantes de prueba) y un par de llaves JWT generado por corrida. Hasta esa
fecha dependía de tres cosas que git ignora —`appsettings.Development.json`,
`appsettings.Development.local.json` y `Keys/`— y en un clon limpio o un worktree todas caían en
`ObjectDisposedException`. Las 13 de nómina (`Payroll/`, colección «Nomina e2e», una cooperativa
compartida) recorren por HTTP el ciclo entero contra PostgreSQL, Mongo y Redis reales, y
`PayrollCyclePerformanceTests` sólo mide con `RUN_PERF_TESTS=1`. **Hay una sola fixture**,
`CentralIdentityApiFixture` (contenedor por proveedor según `DB_PROVIDER`, migraciones EF,
maestro con segundo factor, cooperativas por `/api/saas/tenants/with-admin`). **En PostgreSQL cada
cooperativa se copia de una base plantilla ya migrada** (`CREATE DATABASE … TEMPLATE`, una por
fixture, `Infrastructure/AprovisionadorDesdePlantilla`, desde el 2026-11-15): una corrida crea ~300 cooperativas
y, aun con las migraciones consolidadas, migrar cada una era lo que más pesaba (la completa bajó de 1 h 30 a 1 h 05 min). El aprovisionador real sigue
corriendo después de la copia —migración vacía y semilla—; SQL Server sigue migrando cada base. Las clases
que sólo comprueban la puerta comparten host por la colección «Identidad central
compartida». `ApiTestFixture`, la de Fase 0 (SQL Server fijo, cooperativa «demo» sobre
`dbo`), se retiró el 2026-09-06: sus 18 pruebas llevaban desde el 2026-08-24 cayendo en
1 ms porque el store multi-tenant (`ErpTenantInfo`) insertaba `ProvisioningState` en NULL
explícito sobre una columna `NOT NULL DEFAULT 'Pending'`; el default en el mapeo lo cerró
y `DosContextosUnaTablaTests` lo vigila.

La única omitida es `PasswordHashIntegrityTests.AllHashes_must_meet_cost_threshold`,
marcada `[Fact(Skip)]`. Pero **el verde tapa siete métodos más** que hacen `return`
al principio según una variable de entorno y se cuentan como **pasados** sin haber
comprobado nada: `AuditPerformanceTests` (`RUN_PERF_TESTS`), `LoginThroughputFact`
(`RUN_LOAD_TESTS`), cuatro de multi-tenancy (`ERP_TEST_PG`) y
`PrincipioVI_PublicIdOnly`. Es una forma de no correr que no aparece en el resumen.
Eran ocho: `AuditExportPdfSignatureTests` pegaba **anónima**, recibía 401 y lo
afirmaba como el estado esperado, de modo que la verificación HMAC de la
exportación no se había ejecutado nunca. Ya corre de verdad, y con la mitad que le
faltaba —un PDF con un byte cambiado tiene que dar `valid: false`—.
- Sistema de diseño en `src/Presentation/IngenIA365ERP.Shared/wwwroot/css/`:
  - `tokens.css` — única fuente de color, densidad, escala y contraste
  - `componentes.css` — clases de pantalla (`.pagina`, `.page-header`, `.toolbar`, `.info-card`, `.kpi-card`, `.data-grid`…)
  - Ninguna pantalla declara colores literales ni bloques `<style>` propios
  - **Indicador de carga por zona** (desde el 2026-09-13): toda grilla, formulario o panel que
    espera datos va dentro de `<IndicadorDeCarga Cargando="@_carga.Activa">` con una
    `EstadoDeCarga` por zona (`using var carga = _carga.Iniciar();` en el método que carga;
    se apaga sola). **Obligatorio en toda pantalla nueva o modificada** que cargue o guarde
    datos; está en todo Core y Nómina, y la prueba de arquitectura
    `LasPantallasDicenQueEstanCargando` lo exige en los módulos migrados (se amplía la lista
    `ModulosMigrados` al migrar otro). Receta: `docs/manual/indicador-de-carga.md`. El velo
    global (`ILoadingService`) no se usa para esto.

## Cómo Empezar
Ver `README.md` para instrucciones de ejecución y `docs/INDICE-DOCUMENTACION.md` para la documentación completa por fase.

<!-- SPECKIT START -->
For additional context about technologies to be used, project structure,
shell commands, and other important information, read the current plan at
[specs/028-recogida-de-creditos/plan.md](specs/028-recogida-de-creditos/plan.md)
along with its companion artifacts:
- [spec.md](specs/028-recogida-de-creditos/spec.md)
- [research.md](specs/028-recogida-de-creditos/research.md)
- [data-model.md](specs/028-recogida-de-creditos/data-model.md)
- [quickstart.md](specs/028-recogida-de-creditos/quickstart.md)
- [contracts/](specs/028-recogida-de-creditos/contracts/)

The 028 builds on Lending origination and disbursement (013), deposits (014), Receipts (015) and accrual (024/025): a new loan pays off
("recoge") the debtor's other loans and, if parametrized, contributions, savings and commercial receivables in its disbursement, with a
saved projection, recalculation and differences before confirming, and the installment already sent to the paymaster handled everywhere.
<!-- SPECKIT END -->
