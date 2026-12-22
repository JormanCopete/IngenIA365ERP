# Plan — 040 Soporte omnicanal

**Spec**: `spec.md` | **Investigación**: `research.md` | **Estado**: decisiones del dueño tomadas (§9, 2026-12-21 y
2026-12-22). **No se construye hasta su orden.**

Camino decidido (D-01): el caso, el hilo, el horario y la consola **dentro del ERP**; los proveedores externos, sólo
como transporte.

## 1. Resumen técnico

| Pieza | Dónde | Qué hace |
|---|---|---|
| Panel «Soporte» y «Mis casos» | `Shared` (molde nuevo del kit, `PanelLateral`) | Abrir y seguir casos desde cualquier pantalla, con el contexto puesto. Web, WebAssembly y MAUI |
| Consola de soporte | `Shared`, zona de plataforma (`/saas/soporte/*`) | Bandeja única, hilo, notas internas, planes por cliente, contactos, tablero |
| Núcleo de casos | `Domain/Support` y `Application/Support` | Caso, hilo, eventos, estados, vencimientos |
| Horario de atención | `Domain/Support` (motor puro) | Cuenta horas de atención con festivos y excepciones |
| Entrada y salida de canales | `Application/Support/Canales` + adaptadores en `Infrastructure/ExternalChannels` | Guardar antes de responder, identificar al remitente, llevar al hilo; despachar respuestas |
| **Base de soporte** (D-02) | Base central nueva, `IngenIA365ERP_Soporte`, tablas `SOP_*` | Todo lo del módulo; no pertenece a ninguna cooperativa |
| Tareas de plataforma | `Application/Platform` + `Infrastructure` | El equivalente del programador de tareas para lo que no es de una cooperativa |

Nada de esto es un satélite: es un módulo del ERP, en el mismo proceso, con sus mismas reglas.

## 2. Estado actual leído (develop `b4c56cd0d`)

El inventario completo está en `research.md` §1. Lo que condiciona el diseño:

- **Hay dos clases de base**: la de cada cooperativa y la administrativa central (`AdminDbContext`). El guion de
  migraciones, la comprobación de paridad y el migrador conocen esos dos contextos; una base nueva suma un tercero.
- **El personal del proveedor no existe como concepto**: sólo `CentralUser.IsGlobalMasterAdmin`. Hay tablas de roles
  centrales (`ADM_Roles`, `ADM_RoleClaims`). No hay «entrar como»: hasta el maestro necesita membresía.
- **Todo el andamiaje de fondo es por cooperativa**: `ITareaProgramada`/`ProgramadorDeTareas` recorre sólo cooperativas
  activas; `IEjecutorEnCooperativa` lanza si hay una petición HTTP en curso; notificaciones, alertas, adjuntos,
  parámetros y permisos viven dentro de una cooperativa.
- **Correo**: `EmailMessage` no tiene dirección de respuesta ni cabeceras propias; el modo de prueba retiene los
  correos por cooperativa.
- **Mensajería**: `ICanalDeMensajeria` (enviar, consultar entrega, probar) con canal WhatsApp definido y sólo un
  simulador detrás.
- **033**: el patrón de entrada (guardar, encolar, procesar, eventos, reproceso, muertos) está probado en producción.
- **Calendario**: `CalendarioHabil` cuenta días hábiles; no hay cálculo de horas.
- **Interfaz**: sin panel lateral en el kit, sin campana de notificaciones, sin empuje al navegador (las pantallas
  consultan); la app no abre `tel:` ni `mailto:`.

## 3. Arquitectura

### 3.1 Dos zonas, una aplicación

| Zona | Quién | Rutas de la API | Qué exige |
|---|---|---|---|
| **Cooperativa** | Solicitante y administrador | `/api/soporte/casos/*`, `/api/soporte/contactos/*` | Sesión con cooperativa, módulo `SOP` encendido, permiso `Support.*`. **Toda consulta lleva la cooperativa de la sesión**; no hay parámetro para pedir otra |
| **Plataforma** | Agente y supervisor | `/api/saas/soporte/*` | Papel de plataforma (`Platform.Support.Agent` / `.Supervisor`). No abre la base de ninguna cooperativa |
| **Entrada de canales** | Proveedores externos | `/api/soporte/entrada/{canal}` | Sin sesión; firma del proveedor verificada, límite de peticiones, guardar antes de responder |

Pruebas de arquitectura nuevas: (a) ninguna consulta de la zona de cooperativa sobre `SOP_*` omite el filtro de
cooperativa (un único punto de acceso, `CasosDeLaCooperativa`); (b) las rutas de plataforma exigen papel de
plataforma; (c) el módulo de soporte no referencia entidades de negocio de ninguna cooperativa; (d) nada fuera del
módulo abre la base de soporte.

### 3.2 La base de soporte (D-02)

- **Una sola base central**, `IngenIA365ERP_Soporte`, con su contexto (`SoporteDbContext`), su par de migraciones
  (PostgreSQL y SQL Server) y su cadena de conexión en la configuración del despliegue, como la administrativa.
- **Sin llaves ni uniones hacia otras bases**: la cooperativa y el usuario se guardan por su `PublicId`. El nombre de
  la cooperativa y el del usuario se resuelven por los servicios que ya existen (directorio de cooperativas, identidad
  central), no por consulta cruzada.
- **Lo que se queda en la base administrativa**: sólo lo que es identidad —los papeles de agente y supervisor sobre
  las tablas de roles centrales—. Los festivos se leen de donde ya están.
- **Lo que suma a la operación**: una cadena de conexión, un contexto más en `add-migration.ps1`,
  `check-migration-parity.ps1` y el migrador, su respaldo y su comprobación de salud. A cambio, la base administrativa
  sigue siendo sólo identidad y catálogo, y el soporte se respalda, se retiene y se mueve por separado.
- **Exige enmienda de la constitución** (§6): nombrar la base de soporte junto a la administrativa en el Principio IV
  y agregar el prefijo `SOP_` a la lista de prefijos.

### 3.3 Recorrido de un mensaje que entra por un canal externo

1. El proveedor llama a `/api/soporte/entrada/{canal}`. Se verifica la firma, se guarda el cuerpo crudo en
   `SOP_InboundRaw` (único por canal e identificador externo: un reenvío no duplica) y se responde de inmediato.
2. Una tarea de plataforma lo procesa: interpreta el mensaje, copia los archivos al almacén, **identifica al
   remitente** (contacto → cooperativa; si no, «Sin identificar»; si pertenece a varias, sin cooperativa hasta que
   alguien elija) y **encuentra el caso** (correo: código de la dirección de respuesta, luego cabeceras; WhatsApp: el
   caso abierto más reciente del contacto; llamada: el número de quien llama) o abre uno.
3. Anexa la entrada al hilo, recalcula vencimientos, deja los eventos y encola los avisos.
4. Lo que falla se reintenta con espera creciente; al agotarse queda en una bandeja de revisión con «Reprocesar»,
   como en la 033.

### 3.4 Salida y avisos

Toda respuesta se guarda **primero** en el hilo y luego se despacha desde una bandeja de salida (`SOP_Outbox`) con
reintentos y estado de entrega:

- **Correo**: `IEmailSender`, con dirección de respuesta y cabeceras de hilo (ampliación aditiva de `EmailMessage`),
  respetando el modo de prueba de la cooperativa.
- **WhatsApp**: adaptador real detrás de `ICanalDeMensajeria`; conoce la ventana de 24 horas y exige plantilla fuera
  de ella.
- **Dentro del ERP**: la tarea de plataforma escribe la notificación en la cooperativa del destinatario con
  `IEjecutorEnCooperativa` (es trabajo de fondo que abre la conexión de esa cooperativa, como manda el Principio IV).
  El contador del botón «Soporte» se consulta cada cierto tiempo.

### 3.5 Horario de atención y reloj

- `HorarioDeAtencion` (Domain, puro, sin base ni reloj del sistema): dado un plan —franjas por día, zona horaria,
  festivos nacionales, excepciones por fecha— responde «¿hay atención en este instante?», «¿cuándo abre?», «¿qué
  instante resulta de sumar N horas de atención?» y «¿cuántos minutos de atención hay entre dos instantes?».
  Pruebas por tabla: fines de semana, festivos trasladados, franjas partidas, cambio de plan a mitad de un caso.
- Los vencimientos se **recalculan desde los eventos** del caso (apertura, cambios de prioridad, entradas y salidas de
  «Esperando al cliente»); lo guardado en el caso es una copia para ordenar la bandeja, no la verdad.
- Una tarea de plataforma marca «por vencer» y «vencido», avisa (FR-034) y cierra los resueltos sin respuesta.
  **Nada de esto bloquea**: es informativo.
- Cada caso recuerda **con qué plan se midió**: cambiar el plan de una cooperativa no reescribe la historia.
- La central usa el mismo horario para decidir qué oye quien llama fuera de horario.

### 3.6 Canales, uno por uno

| Canal | Entrega | Cómo |
|---|---|---|
| **ERP** | S1 | Panel «Soporte», «Mis casos», «Reportar a soporte» desde un error |
| **Correo saliente** | S1 | Remitente actual del ERP |
| **Teléfono con central virtual** (D-04, D-08) | S1 | Zadarma: número colombiano; sus avisos de inicio, fin y grabación entran por la ruta de entrada y dejan la llamada en el caso **sin que el agente la digite**; «llamar» desde el caso usa su llamada por interfaz; la consola muestra de quién es el número. Firma de los avisos verificada. Grabación **apagada por defecto**. El registro manual queda como respaldo |
| **Sesión remota, registro manual** | S1 | Catálogo de herramientas con su forma de abrirse (`anydesk:<identificador>`, enlace web); autorización expresa; inicio y fin marcados por el agente; copia a la auditoría de la cooperativa |
| **Correo entrante** | S2 | Recepción de Amazon SES sobre un subdominio de soporte → el correo crudo queda en el almacén → aviso firmado a la ruta de entrada (`research.md` §6) |
| **WhatsApp** (D-03) | S3 | Plataforma de Meta **directa**, número nuevo dedicado; aviso firmado (`X-Hub-Signature-256`); archivos copiados al almacén al recibirlos; plantillas de utilidad para escribir fuera de la ventana; «vincular mi WhatsApp» con código de un solo uso |
| **Sesión remota por interfaz** (D-05) | S4 | Zoho Assist: crear la sesión y traer inicio, fin y duración. La herramienta actual se sigue lanzando desde el caso |
| **Otras aplicaciones** | S5 | Una ruta autenticada con los clientes de integración de la 033 (permiso nuevo `soporte.mensajes`) |

Excepción que se deja escrita: la regla «el archivo no pasa por el servidor» vale para lo que sube el usuario desde el
ERP. Lo que llega por un canal externo lo trae **una tarea de fondo** (nunca la petición de un usuario) y lo deja en el
mismo almacén, con las mismas reglas de tipo y tamaño.

**Antes de contratar la central** (pendientes de `research.md` §11): confirmar el costo del plan de centralita y de la
grabación, dónde guarda el proveedor las grabaciones, su contrato de tratamiento de datos y los documentos que pide
para el número.

### 3.7 Interfaz

- **Kit**: molde nuevo `PanelLateral` (sobre `SfSidebar`, ya referenciado), con ficha en `/dev/kit`. Lo necesita
  también la 041: lo crea la que se construya primero. Lo mismo vale para el servicio `ContextoDePantalla` (ruta,
  título, módulo, último error).
- **Cooperativa**: panel «Soporte» en `MainLayout`, junto a «¿Cómo se hace?»; `/soporte/casos` y
  `/soporte/casos/{id}`; `/admin/soporte` (contactos, canales, plan vigente y cumplimiento).
- **Plataforma**: `/saas/soporte` (bandeja), `/saas/soporte/casos/{id}`, `/saas/soporte/planes`,
  `/saas/soporte/sin-identificar`, `/saas/soporte/configuracion` (categorías, respuestas guardadas, herramientas
  remotas, canales), `/saas/soporte/tablero`.
- Todas con moldes del kit, menos de 400 líneas, enlaces del menú a páginas reales y `MapaDelMenu` regenerado.
- **Enlaces externos** (`tel:`, `mailto:`, `anydesk:`): un servicio de `Shared` con dos implementaciones (navegador y
  app), y el guion de ventanas deja de ignorarlos.

## 4. Datos

Base de soporte (`IngenIA365ERP_Soporte`), migración **en par**, prefijo `SOP_`.

| Tabla | Contenido |
|---|---|
| `SOP_Cases` | `PublicId`, número (`S-000123`, consecutivo de plataforma), cooperativa por `PublicId` (nula mientras esté sin identificar), solicitante (usuario central por `PublicId`, o contacto), asunto, estado, prioridad, categoría, módulo, ruta y título de pantalla, versión, cliente, canal de origen, responsable, plan aplicado, vencimientos (copia), fechas de primera respuesta, solución y cierre, baja lógica y auditoría |
| `SOP_CaseMessages` | **Sólo anexar.** Caso, secuencia, sentido (entrante, saliente, nota interna), canal, autor, texto saneado, identificador externo (único por canal), estado de entrega |
| `SOP_CaseEvents` | **Sólo anexar.** Cambios de estado, prioridad, categoría y responsable; uniones y particiones; por vencer y vencido; autorización de sesión remota |
| `SOP_Attachments` | Metadatos; el archivo vive en el almacén **bajo el prefijo de la cooperativa** del caso |
| `SOP_Plans` | Nombre, franjas por día, zona horaria, festivos nacionales sí/no, tiempos por prioridad, canales incluidos, urgencias fuera de horario, retención (D-06) |
| `SOP_TenantPlans` | Cooperativa, plan, **vigencia** (desde/hasta), ajustes propios |
| `SOP_CalendarExceptions` | Por plan o cooperativa: fecha, sin atención u horario especial |
| `SOP_Contacts` | Cooperativa, nombre, cargo, correos, teléfonos, usuario central ligado, autorización para WhatsApp (cuándo y cómo), si puede autorizar sesiones remotas |
| `SOP_AgentProfiles` | Usuario central, nombre visible, firma, extensión en la central, activo |
| `SOP_RemoteSessions` | Caso, herramienta, quién autorizó y cuándo, agente, inicio, fin, duración, identificador externo, notas, origen (manual o interfaz) |
| `SOP_Calls` | Caso, sentido, números, inicio, duración, resultado, grabación, origen (central o manual), identificador externo |
| `SOP_Categories`, `SOP_CannedResponses`, `SOP_RemoteTools`, `SOP_ChannelAccounts` | Catálogos de configuración (sin secretos) |
| `SOP_Settings` | Parámetros de plataforma con vigencia (FR-090) |
| `SOP_InboundRaw` | Lo recibido tal cual, con huella e identificador externo; se depura a los 30 días (D-06) |
| `SOP_Outbox` | Envíos pendientes, intentos, próximo intento, resultado |
| `SOP_TaskLeases` | Arrendamiento de las tareas de plataforma |

**En la base administrativa**: sólo los papeles `Platform.Support.Agent` y `Platform.Support.Supervisor` sobre las
tablas de roles centrales, con un filtro de ruta nuevo. El maestro los tiene todos.

**En la base de cada cooperativa** no hay tablas nuevas: sólo permisos (`Support.Cases.Create`, `.ViewOwn`,
`.ViewAll`, `.ManageContacts`), el módulo `SOP` en `ModulosHabilitables` y las notificaciones que ya existen.

## 5. Seguridad, privacidad y auditoría

- **Aislamiento** (FR-072): identificadores públicos opacos; un único punto de acceso con el filtro de cooperativa;
  prueba de arquitectura y prueba de extremo a extremo con dos cooperativas. Mientras un mensaje esté «Sin
  identificar» no se responde con información de ninguna cooperativa.
- **El agente no ve datos de la cooperativa.** Ve el caso y lo que el solicitante escribió o adjuntó. No hay «entrar
  como» (§8).
- **Texto saneado**: el contenido de correos y mensajes se guarda y se muestra como texto; el HTML entrante se limpia;
  los adjuntos se sirven con enlace firmado de vida corta.
- **Remitentes**: un correo sólo escribe en un caso si el código de la dirección corresponde y el remitente es un
  contacto del caso o de su cooperativa; lo demás va a revisión. Se usan los veredictos de autenticación del correo.
- **Secretos** (FR-076): en el almacén de secretos del despliegue. Los avisos entrantes se verifican por firma.
- **Auditoría**: los actos del agente van a la auditoría de plataforma; los del usuario de la cooperativa, a la de su
  cooperativa por el camino normal. La **sesión remota** se copia a la auditoría encadenada de la cooperativa (FR-047).
  El texto de los mensajes no se copia a la auditoría.
- **Datos personales** (`research.md` §7): el proveedor es responsable de la base de soporte; política y aviso de
  privacidad del servicio; contrato de transmisión con cada tercero (Meta, la central, el almacén, la herramienta
  remota); autorización del contacto para WhatsApp.
- **Grabación de llamadas** (FR-074): apagada por defecto. Sólo se enciende con el aviso previo configurado en la
  central (finalidad y opción de no ser grabado) y la política que la nombre.
- **Retención** (D-06): casos y su hilo, 5 años desde el cierre; grabaciones, 6 meses; lo recibido en crudo, 30 días.
  Al vencer, el caso entra a una **lista de depuración que el supervisor confirma**; se anonimiza el texto y se
  conserva la estadística. Los archivos siguen la regla de la 011: nada se borra solo.

## 6. Constitución

| Principio | Cómo se cumple |
|---|---|
| I. Spec-first | Esta carpeta; nada se construye sin la orden del dueño |
| II. Clean Architecture | Motor de horario y reglas del caso en Domain; proveedores externos detrás de puertos de Application |
| III. CQRS + MediatR | Todo acto es un comando; bandejas, hilos e informes son consultas |
| **IV. Una base por cooperativa** | Los casos son de dos partes y viven en una base central propia, fuera de toda base de cooperativa. Ninguna consulta cruza bases; la zona de cooperativa filtra por la sesión; el trabajo de fondo que escribe en una cooperativa abre su conexión. **Requiere enmienda**: el principio habla de **una** base central (la administrativa) y hay que nombrar la de soporte |
| V. La persona es la tabla maestra | El solicitante es un usuario central o un contacto de soporte; no se crean personas del maestro de ninguna cooperativa |
| VI. `PublicId` | Casos, mensajes, contactos y adjuntos se exponen por `PublicId`; cooperativa y usuario se guardan por `PublicId`; el número `S-…` es sólo legible |
| VII. Baja lógica y auditoría | Hilo y eventos sólo anexar; catálogos con baja lógica; depuración supervisada |
| VIII. Validación doble | Formularios del panel y de la consola validados en cliente y servidor; lo externo se valida al procesar |
| IX. Errores visibles | Un envío fallido queda en el hilo con su estado; lo que no se pudo procesar va a una bandeja de revisión, nunca se descarta en silencio |
| X. Trazabilidad regulatoria | No toca registros regulatorios; la sesión remota deja rastro en la auditoría de la cooperativa |
| XI. Contabilidad inmutable | No aplica: el módulo no toca contabilidad |
| XII. Migraciones | Par aditivo y reversible para un contexto nuevo; el guion de migraciones, la paridad y el migrador aprenden el tercer contexto |
| Estándares: prefijos de tabla | **Requiere enmienda**: agregar `SOP_` (soporte) a la lista |
| UI (036) | Moldes del kit; `PanelLateral` nuevo con su ficha; indicador de carga |
| Satélite | No aplica: es un módulo del ERP |

**La enmienda** se redacta como primer paso de S1 en `specs/040-soporte-omnicanal/enmienda-constitucion.md` (el mismo
procedimiento de la 021) y dice dos cosas: que la base de soporte es central, única, vive fuera de toda base de
cooperativa y sólo referencia cooperativas y usuarios por `PublicId`; y que sus tablas llevan el prefijo `SOP_`. Como
toca el texto de un principio, la versión y los revisores los fija la sección de gobierno de la constitución.

## 7. Entregas

Cada una se despliega y sirve sola. El módulo nace apagado y se enciende por cooperativa.

| Entrega | Qué incluye | Depende de terceros | Tamaño |
|---|---|---|---|
| **S1 — Núcleo y central** (D-07) | **S1a** enmienda, base de soporte y su contexto de migraciones; papeles de agente y supervisor; tareas de plataforma; caso, hilo y eventos; panel «Soporte», «Mis casos» y «Reportar a soporte»; consola (bandeja, detalle, notas internas, asignación, estados); avisos por correo saliente y dentro del ERP; contactos; registro manual de sesiones remotas con autorización; auditoría. **S1b** planes de soporte con horario y tiempos por cliente, vencimientos y semáforo; informe básico. **S1c** central virtual: registro automático de llamadas, llamar desde el caso, ficha de quien llama | S1a y S1b, no. S1c, sí: la central y su número. **El núcleo sale primero y la central se enciende apenas esté contratada** | Grande |
| **S2 — Correo de ida y vuelta** | Dirección de respuesta con código; recepción; hilo; «Sin identificar»; respuestas automáticas y bucles; revisión de correo no deseado; respuestas guardadas y firma | Receptor de correo y registros del dominio | Mediana |
| **S3 — WhatsApp** | Número nuevo y cuenta en la plataforma de Meta; entrada firmada; archivos; ventana de 24 horas y plantillas; estados de entrega; «vincular mi WhatsApp». El adaptador queda disponible para Cobranza | Cuenta, número y (recomendado) verificación del negocio ante Meta | Mediana a grande |
| **S4 — Sesiones remotas por interfaz** | Zoho Assist: crear la sesión y traer su registro | Licencia de Zoho Assist | Pequeña |
| **S5 — Tablero y cierre** | Tablero de cumplimiento por cliente, módulo, canal y agente; encuesta al resolver; unir y partir casos; puerta para otras aplicaciones; grabación de llamadas con aviso, si se decide encenderla; enlace con el asistente (041) si existe | No | Mediana |

Orden: S1a → S1b → S1c (en cuanto haya contrato) → un mes de uso real → S2 → S3. S4 y S5 se ordenan según lo que el
uso muestre.

**Costo mensual de terceros con las decisiones tomadas** (3 agentes; `research.md` §2, §4 y §5): al salir S1, unos
**US$28** (la central, para 1.000 minutos); con S2 y S3, unos **US$35 a US$45**; con S4, hasta **US$70** si los tres
técnicos usan Zoho Assist.

**Relación con la 041**: ninguna dependencia. Si la 041 existe, su «Pasar a soporte» abre un caso con la conversación
adjunta; aquí sólo se expone el comando para crearlo.

### 7.1 Riesgos

| Riesgo | Qué se hace |
|---|---|
| Una mesa de ayuda es un producto entero: el alcance crece sin fin | Entregas cerradas; «fuera de alcance» explícito en la spec; después de S1 se decide con uso real qué sigue |
| Fuga entre cooperativas en tablas compartidas | Un único punto de acceso con filtro, prueba de arquitectura, prueba de extremo a extremo con dos cooperativas, identificadores opacos |
| Una tercera clase de base de datos: migraciones, respaldo y despliegue que nadie conoce todavía | Se construye primero (S1a) y sola; el guion de migraciones y la paridad la cubren desde el primer día; su respaldo se agrega al despliegue antes de encender el módulo |
| La central depende de un proveedor con datos sin confirmar (costo del plan y de la grabación, dónde guarda) | Se confirma antes de contratar; va detrás de un puerto; S1a y S1b no la esperan; el registro manual sigue disponible |
| Meta demora la verificación, rechaza el nombre o cambia tarifas (ya anunció alza para enero de 2027) | WhatsApp es la tercera entrega; la tarifa es un dato; el canal se puede apagar por cooperativa |
| Correo no deseado, suplantación y bucles por el correo entrante | Veredictos de autenticación, remitente contra contactos, bandeja de revisión, marcas de respuesta automática |
| Datos de asociados pegados en un chat externo o dichos en una llamada grabada | Advertencia en la consola y en el panel; adjuntar por el ERP; grabación apagada por defecto; retención y depuración supervisada |
| Más trabajo de fondo en la API (memoria) | Tareas de plataforma livianas y con arrendamiento; el procesamiento de archivos por flujo, con tope de tamaño |
| La consola del proveedor vive en la misma aplicación que usan los clientes | Rutas de plataforma con su propio filtro y prueba; ningún enlace del menú de cooperativa lleva a ellas |
| Disco y memoria del equipo de desarrollo | Compilar por proyecto; pruebas de integración una sola vez al final |

## 8. Acceso de soporte a los datos de la cooperativa (propuesta aparte, fuera de alcance)

Hoy un agente **no puede** ver lo que ve el cliente, y esta feature no lo cambia. Cuando haga falta, la forma segura es
una feature propia: desde el caso, el administrador de la cooperativa concede a un agente **acceso de sólo lectura,
por tiempo limitado** («permitir a soporte ver mi empresa por 2 horas»); el acceso es una membresía temporal con un
papel de lectura, vence sola, deja rastro en la auditoría de la cooperativa y en la de plataforma, y se puede revocar
en cualquier momento. Nunca un «entrar como» silencioso.

## 9. Decisiones del dueño

Tomadas por formulario el 2026-12-21 (D-01, D-02) y el 2026-12-22 (las demás). La columna «Recomendación» dice qué
proponía la investigación cuando el dueño eligió otra cosa.

| # | Decisión | Elegido por el dueño | Recomendación | Consecuencia en el plan |
|---|---|---|---|---|
| **D-01** | Camino | **Híbrido: núcleo dentro del ERP, proveedores sólo como transporte** | La misma | Todo este plan |
| **D-02** | Dónde viven los casos | **Una base de soporte aparte** | Base administrativa central | Base `IngenIA365ERP_Soporte`, prefijo `SOP_`, contexto y migraciones propios (§3.2, §4); enmienda del Principio IV y de la lista de prefijos (§6) |
| **D-03** | WhatsApp | **Plataforma de Meta directa, con un número nuevo dedicado a soporte** | La misma | S3; sin intermediario; el número actual del celular no se toca |
| **D-04** | Telefonía | **Central virtual desde el inicio** | Registro manual primero y central después | La central entra en S1 como parte S1c (§3.6, §7); la primera entrega ya depende de un proveedor |
| **D-05** | Soporte remoto | **Herramienta actual lanzada desde el caso, y Zoho Assist por interfaz después** | La misma | Registro manual en S1; Zoho Assist en S4 |
| **D-06** | Retención | **Casos 5 años desde el cierre; grabaciones 6 meses; crudo 30 días** | La misma | Parámetros del plan de soporte; depuración confirmada por el supervisor (§5) |
| **D-07** | Primera entrega | **Núcleo y central: el núcleo sale primero y la central se enciende apenas esté contratada** | La misma, dada D-04 | S1 en tres partes (§7) |
| **D-08** | Proveedor de la central (nace de D-04) | **Zadarma** | La misma | Unos US$28 al mes por 1.000 minutos; confirmar antes de contratar el costo del plan de centralita y de la grabación, y dónde guarda las grabaciones (§3.6) |

**Lo que sigue esperando al dueño**: la orden de construir (y de unir este PR), la revisión de la enmienda de la
constitución cuando se redacte, y el contrato con la central.

Opciones que se descartaron, para la memoria: comprar Zoho Desk Enterprise (≈ US$105–140 al mes, el caso fuera del
ERP); autoalojar Chatwoot (sin tiempos pactados en la edición gratuita, satélite nuevo); conservar el número actual de
WhatsApp por coexistencia (≈ 49 euros al mes, sin llamadas); Twilio como central (≈ US$96 al mes); una herramienta
remota autoalojada; retenciones más cortas o sin plazo; entregar todo junto con el correo entrante.
