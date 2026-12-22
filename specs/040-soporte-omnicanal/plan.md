# Plan — 040 Soporte omnicanal

**Spec**: `spec.md` | **Investigación**: `research.md` | **Estado**: espera las decisiones del dueño (§9). No se
construye nada hasta su aprobación.

Este plan desarrolla el **camino recomendado** (`research.md` §10): el caso, el hilo, el horario y la consola **dentro
del ERP**; los proveedores externos, sólo como transporte. Si el dueño elige otro camino en D-01, el plan se rehace.

## 1. Resumen técnico

| Pieza | Dónde | Qué hace |
|---|---|---|
| Panel «Soporte» y «Mis casos» | `Shared` (molde nuevo del kit, `PanelLateral`) | Abrir y seguir casos desde cualquier pantalla, con el contexto puesto. Web, WebAssembly y MAUI |
| Consola de soporte | `Shared`, zona de plataforma (`/saas/soporte/*`) | Bandeja única, hilo, notas internas, planes por cliente, contactos, tablero |
| Núcleo de casos | `Domain/Support` y `Application/Support` | Caso, hilo, eventos, estados, vencimientos |
| Horario de atención | `Domain/Support` (motor puro) | Cuenta horas de atención con festivos y excepciones |
| Entrada y salida de canales | `Application/Support/Canales` + adaptadores en `Infrastructure/ExternalChannels` | Guardar antes de responder, identificar al remitente, llevar al hilo; despachar respuestas |
| Tareas de plataforma | `Application/Platform` + `Infrastructure` | El equivalente del programador de tareas para lo que no es de una cooperativa |

Nada de esto es un satélite: es un módulo del ERP, en el mismo proceso, con sus mismas reglas.

## 2. Estado actual leído (develop `b4c56cd0d`)

El inventario completo está en `research.md` §1. Lo que condiciona el diseño:

- **La base administrativa ya aloja datos con cooperativa asociada** (`ADM_IntegrationClients`, `ADM_TenantModules`,
  `ADM_IdentityCases`) y hay pantallas de cooperativa que los administran.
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

Pruebas de arquitectura nuevas: (a) ninguna consulta de la zona de cooperativa sobre `ADM_Support*` omite el filtro
de cooperativa (un único punto de acceso, `CasosDeLaCooperativa`); (b) las rutas de plataforma exigen papel de
plataforma; (c) el módulo de soporte no referencia entidades de negocio de ninguna cooperativa.

### 3.2 Recorrido de un mensaje que entra por un canal externo

1. El proveedor llama a `/api/soporte/entrada/{canal}`. Se verifica la firma, se guarda el cuerpo crudo en
   `ADM_SupportInboundRaw` (único por canal e identificador externo: un reenvío no duplica) y se responde de inmediato.
2. Una tarea de plataforma lo procesa: interpreta el mensaje, copia los archivos al almacén, **identifica al
   remitente** (contacto → cooperativa; si no, «Sin identificar»; si pertenece a varias, sin cooperativa hasta que
   alguien elija) y **encuentra el caso** (correo: código de la dirección de respuesta, luego cabeceras; WhatsApp: el
   caso abierto más reciente del contacto) o abre uno.
3. Anexa la entrada al hilo, recalcula vencimientos, deja los eventos y encola los avisos.
4. Lo que falla se reintenta con espera creciente; al agotarse queda en una bandeja de revisión con «Reprocesar»,
   como en la 033.

### 3.3 Salida y avisos

Toda respuesta se guarda **primero** en el hilo y luego se despacha desde una bandeja de salida
(`ADM_SupportOutbox`) con reintentos y estado de entrega:

- **Correo**: `IEmailSender`, con dirección de respuesta y cabeceras de hilo (ampliación aditiva de `EmailMessage`),
  respetando el modo de prueba de la cooperativa.
- **WhatsApp**: adaptador real detrás de `ICanalDeMensajeria`; conoce la ventana de 24 horas y exige plantilla fuera
  de ella.
- **Dentro del ERP**: la tarea de plataforma escribe la notificación en la cooperativa del destinatario con
  `IEjecutorEnCooperativa` (es trabajo de fondo que abre la conexión de esa cooperativa, como manda el Principio IV).
  El contador del botón «Soporte» se consulta cada cierto tiempo.

### 3.4 Horario de atención y reloj

- `HorarioDeAtencion` (Domain, puro, sin base ni reloj del sistema): dado un plan —franjas por día, zona horaria,
  festivos nacionales, excepciones por fecha— responde «¿hay atención en este instante?», «¿cuándo abre?», «¿qué
  instante resulta de sumar N horas de atención?» y «¿cuántos minutos de atención hay entre dos instantes?».
  Pruebas por tabla: fines de semana, festivos trasladados, franjas partidas, cambio de plan a mitad de un caso.
- Los festivos salen de `ADM_NationalValues`, lo mismo que ya usa el ERP.
- Los vencimientos se **recalculan desde los eventos** del caso (apertura, cambios de prioridad, entradas y salidas de
  «Esperando al cliente»); lo guardado en el caso es una copia para ordenar la bandeja, no la verdad.
- Una tarea de plataforma marca «por vencer» y «vencido», avisa (FR-034) y cierra los resueltos sin respuesta.
  **Nada de esto bloquea**: es informativo.
- Cada caso recuerda **con qué plan se midió**: cambiar el plan de una cooperativa no reescribe la historia.

### 3.5 Canales, uno por uno

| Canal | Entrega | Cómo |
|---|---|---|
| **ERP** | S1 | Panel «Soporte», «Mis casos», «Reportar a soporte» desde un error |
| **Correo saliente** | S1 | Remitente actual del ERP |
| **Teléfono, registro manual** | S1 | Formulario de llamada en el caso; teléfonos como enlaces para llamar |
| **Sesión remota, registro manual** | S1 | Catálogo de herramientas con su forma de abrirse (`anydesk:<identificador>`, enlace web); autorización expresa; inicio y fin marcados por el agente; copia a la auditoría de la cooperativa |
| **Correo entrante** | S2 | Recomendado: recepción de Amazon SES sobre un subdominio de soporte → el correo crudo queda en el almacén → aviso firmado a la ruta de entrada (`research.md` §6). Alternativa si el buzón ya existe en otro proveedor: su aviso de cambios |
| **WhatsApp** | S3 | Plataforma de Meta **directa**, número dedicado; aviso firmado (`X-Hub-Signature-256`); archivos copiados al almacén al recibirlos; plantillas de utilidad para escribir fuera de la ventana; «vincular mi WhatsApp» con código de un solo uso |
| **Sesión remota por interfaz** | S4 | Zoho Assist: crear la sesión y traer inicio, fin y duración. AnyDesk: traer el historial si la licencia lo permite |
| **Teléfono con central virtual** | S5 | Avisos de la central (inicio, fin, grabación) → registro automático; llamar por interfaz; ficha de quien llama. Grabación apagada por defecto |
| **Otras aplicaciones** | S6 | Una ruta autenticada con los clientes de integración de la 033 (permiso nuevo `soporte.mensajes`) |

Excepción que se deja escrita: la regla «el archivo no pasa por el servidor» vale para lo que sube el usuario desde el
ERP. Lo que llega por un canal externo lo trae **una tarea de fondo** (nunca la petición de un usuario) y lo deja en el
mismo almacén, con las mismas reglas de tipo y tamaño.

### 3.6 Interfaz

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

Migración **en par**, aditiva, en la **base administrativa** (`research.md` §9). Prefijo `ADM_`.

| Tabla | Contenido |
|---|---|
| `ADM_SupportCases` | `PublicId`, número (`S-000123`, consecutivo de plataforma), cooperativa (nula mientras esté sin identificar), solicitante (usuario central o contacto), asunto, estado, prioridad, categoría, módulo, ruta y título de pantalla, versión, cliente, canal de origen, responsable, plan aplicado, vencimientos (copia), fechas de primera respuesta, solución y cierre, baja lógica y auditoría |
| `ADM_SupportCaseMessages` | **Sólo anexar.** Caso, secuencia, sentido (entrante, saliente, nota interna), canal, autor, texto saneado, identificador externo (único por canal), estado de entrega |
| `ADM_SupportCaseEvents` | **Sólo anexar.** Cambios de estado, prioridad, categoría y responsable; uniones y particiones; por vencer y vencido; autorización de sesión remota |
| `ADM_SupportAttachments` | Metadatos; el archivo vive en el almacén **bajo el prefijo de la cooperativa** del caso |
| `ADM_SupportPlans` | Nombre, franjas por día, zona horaria, festivos nacionales sí/no, tiempos por prioridad, canales incluidos, urgencias fuera de horario |
| `ADM_TenantSupportPlans` | Cooperativa, plan, **vigencia** (desde/hasta), ajustes propios |
| `ADM_SupportCalendarExceptions` | Por plan o cooperativa: fecha, sin atención u horario especial |
| `ADM_SupportContacts` | Cooperativa, nombre, cargo, correos, teléfonos, usuario central ligado, autorización para WhatsApp (cuándo y cómo), si puede autorizar sesiones remotas |
| `ADM_SupportAgentProfiles` | Usuario central, nombre visible, firma, activo |
| `ADM_SupportRemoteSessions` | Caso, herramienta, quién autorizó y cuándo, agente, inicio, fin, duración, identificador externo, notas, origen (manual o interfaz) |
| `ADM_SupportCalls` | Caso, sentido, números, inicio, duración, resultado, grabación, origen (manual o central) |
| `ADM_SupportCategories`, `ADM_SupportCannedResponses`, `ADM_SupportRemoteTools`, `ADM_SupportChannelAccounts` | Catálogos de configuración (sin secretos) |
| `ADM_SupportSettings` | Parámetros de plataforma con vigencia (FR-090) |
| `ADM_SupportInboundRaw` | Lo recibido tal cual, con huella e identificador externo; se depura a los 30 días |
| `ADM_SupportOutbox` | Envíos pendientes, intentos, próximo intento, resultado |
| `ADM_BackgroundLeases` | Arrendamiento de las tareas de plataforma |

**En la base de cada cooperativa** no hay tablas nuevas: sólo permisos (`Support.Cases.Create`, `.ViewOwn`,
`.ViewAll`, `.ManageContacts`), el módulo `SOP` en `ModulosHabilitables` y las notificaciones que ya existen.

**Papeles de plataforma**: `Platform.Support.Agent` y `Platform.Support.Supervisor` sobre las tablas de roles
centrales, con un filtro de ruta nuevo. El maestro los tiene todos.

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
  privacidad del servicio; contrato de transmisión con cada tercero; autorización del contacto para WhatsApp; grabación
  apagada por defecto y sólo con aviso.
- **Retención** (D-06): al vencer el plazo, el caso entra a una **lista de depuración que el supervisor confirma**; se
  anonimiza el texto y se conserva la estadística. Los archivos siguen la regla de la 011: nada se borra solo.

## 6. Constitución

| Principio | Cómo se cumple |
|---|---|
| I. Spec-first | Esta carpeta; nada se construye sin la aprobación del dueño |
| II. Clean Architecture | Motor de horario y reglas del caso en Domain; proveedores externos detrás de puertos de Application |
| III. CQRS + MediatR | Todo acto es un comando; bandejas, hilos e informes son consultas |
| **IV. Una base por cooperativa** | Los casos son de dos partes y viven en la base administrativa, «fuera de toda base de cooperativa». Ninguna consulta cruza bases de cooperativas; la zona de cooperativa filtra por la sesión; el trabajo de fondo que escribe en una cooperativa abre su conexión. **Requiere enmienda**: el texto del principio enumera lo que aloja la base administrativa y los casos de soporte no están en esa lista (D-02) |
| V. La persona es la tabla maestra | El solicitante es un usuario central o un contacto de soporte; no se crean personas del maestro de ninguna cooperativa |
| VI. `PublicId` | Casos, mensajes, contactos y adjuntos se exponen por `PublicId`; el número `S-…` es sólo legible |
| VII. Baja lógica y auditoría | Hilo y eventos sólo anexar; catálogos con baja lógica; depuración supervisada |
| VIII. Validación doble | Formularios del panel y de la consola validados en cliente y servidor; lo externo se valida al procesar |
| IX. Errores visibles | Un envío fallido queda en el hilo con su estado; lo que no se pudo procesar va a una bandeja de revisión, nunca se descarta en silencio |
| X. Trazabilidad regulatoria | No toca registros regulatorios; la sesión remota deja rastro en la auditoría de la cooperativa |
| XI. Contabilidad inmutable | No aplica: el módulo no toca contabilidad |
| XII. Migraciones | Par aditivo y reversible, sólo en la base administrativa |
| UI (036) | Moldes del kit; `PanelLateral` nuevo con su ficha; indicador de carga |
| Satélite | No aplica en el camino recomendado. Un producto autoalojado (camino C) sí sería un satélite nuevo y exigiría su propia enmienda |

## 7. Entregas

Cada una se despliega y sirve sola. El módulo nace apagado y se enciende por cooperativa.

| Entrega | Qué incluye | Depende de terceros | Tamaño |
|---|---|---|---|
| **S1 — Casos desde el ERP** | Cimientos de plataforma (papeles de agente y supervisor, tareas de plataforma, adjuntos de soporte); caso, hilo y eventos; panel «Soporte», «Mis casos» y «Reportar a soporte»; consola (bandeja, detalle, notas internas, asignación, estados); **planes de soporte con horario y tiempos por cliente**, vencimientos y semáforo; avisos por correo saliente y dentro del ERP; contactos; registro manual de llamadas y de sesiones remotas con autorización; auditoría; informe básico | No | Grande (se puede partir en S1a núcleo y consola, S1b planes, horario y registros manuales) |
| **S2 — Correo de ida y vuelta** | Dirección de respuesta con código; recepción; hilo; «Sin identificar»; respuestas automáticas y bucles; revisión de correo no deseado; respuestas guardadas y firma | Receptor de correo y registros del dominio | Mediana |
| **S3 — WhatsApp** | Número y cuenta en la plataforma de Meta; entrada firmada; archivos; ventana de 24 horas y plantillas; estados de entrega; «vincular mi WhatsApp». El adaptador queda disponible para Cobranza | Cuenta, número y (recomendado) verificación del negocio ante Meta | Mediana a grande |
| **S4 — Sesiones remotas por interfaz** | Crear la sesión y traer su registro (Zoho Assist); historial de AnyDesk si la licencia lo permite | Licencia de la herramienta | Pequeña |
| **S5 — Telefonía con central** | Registro automático de llamadas, llamar por interfaz, ficha de quien llama, grabación opcional con aviso | Central virtual y número | Mediana |
| **S6 — Tablero y cierre** | Tablero de cumplimiento por cliente, módulo, canal y agente; encuesta al resolver; unir y partir casos; puerta para otras aplicaciones; enlace con el asistente (041) si existe | No | Mediana |

Orden recomendado: S1 → un mes de uso real → S2 → S3. S4, S5 y S6 se ordenan según lo que el uso muestre.

**Relación con la 041**: ninguna dependencia. Si la 041 existe, su «Pasar a soporte» abre un caso con la conversación
adjunta; aquí sólo se expone el comando para crearlo.

### 7.1 Riesgos

| Riesgo | Qué se hace |
|---|---|
| Una mesa de ayuda es un producto entero: el alcance crece sin fin | Entregas cerradas; «fuera de alcance» explícito en la spec; después de S1 se decide con uso real qué sigue |
| Fuga entre cooperativas en tablas compartidas | Un único punto de acceso con filtro, prueba de arquitectura, prueba de extremo a extremo con dos cooperativas, identificadores opacos |
| Meta demora la verificación, rechaza el nombre o cambia tarifas (ya anunció alza para enero de 2027) | WhatsApp es la tercera entrega, no la primera; la tarifa es un dato; el canal se puede apagar por cooperativa |
| Correo no deseado, suplantación y bucles por el correo entrante | Veredictos de autenticación, remitente contra contactos, bandeja de revisión, marcas de respuesta automática |
| Datos de asociados pegados en un chat externo | Advertencia en la consola y en el panel; adjuntar por el ERP; retención y depuración supervisada |
| Más trabajo de fondo en la API (memoria) | Tareas de plataforma livianas y con arrendamiento; el procesamiento de archivos por flujo, con tope de tamaño |
| La consola del proveedor vive en la misma aplicación que usan los clientes | Rutas de plataforma con su propio filtro y prueba; ningún enlace del menú de cooperativa lleva a ellas |
| Dependencia de un proveedor de transporte | Cada canal detrás de un puerto; cambiar de proveedor no toca el caso ni el hilo |
| Disco y memoria del equipo de desarrollo | Compilar por proyecto; pruebas de integración una sola vez al final |

## 8. Acceso de soporte a los datos de la cooperativa (propuesta aparte, fuera de alcance)

Hoy un agente **no puede** ver lo que ve el cliente, y esta feature no lo cambia. Cuando haga falta, la forma segura es
una feature propia: desde el caso, el administrador de la cooperativa concede a un agente **acceso de sólo lectura,
por tiempo limitado** («permitir a soporte ver mi empresa por 2 horas»); el acceso es una membresía temporal con un
papel de lectura, vence sola, deja rastro en la auditoría de la cooperativa y en la de plataforma, y se puede revocar
en cualquier momento. Nunca un «entrar como» silencioso.

## 9. Decisiones del dueño

Cada una trae la opción recomendada primero. Cifras de `research.md`, para 3 agentes.

**D-01 — ¿Qué camino?**
- **(Recomendada) Híbrido: construir el núcleo dentro del ERP y usar proveedores sólo como transporte.** Costo mensual
  de terceros: unos US$7 a US$40 sin telefonía. Cumple «pegado a la misma plataforma»; es el que más trabajo de
  construcción pide (seis entregas).
- Comprar Zoho Desk Enterprise e incrustarlo: unos US$105 a US$140 al mes; WhatsApp y teléfono en semanas; el caso vive
  fuera del ERP y en centros de datos del proveedor.
- Autoalojar Chatwoot: licencia cero, pero sin tiempos pactados (o US$297 al mes con ellos), un sistema más que operar
  y una enmienda de constitución por satélite nuevo.

**D-02 — ¿Dónde viven los casos?**
- **(Recomendada) En la base administrativa central (`ADM_Support*`), con una enmienda de la constitución que lo
  nombre.** Los archivos, en el almacén bajo el prefijo de cada cooperativa.
- En una base de soporte aparte: mismo efecto, más operación.

**D-03 — WhatsApp (entrega S3)**
- **(Recomendada) Plataforma de Meta directa con un número nuevo dedicado a soporte.** Sin intermediario: unos US$6 al
  mes hoy y unos US$15 desde enero de 2027 para 8.000 mensajes.
- Conservar el número actual por «coexistencia» con un socio: unos 49 euros al mes adicionales y sin llamadas por la
  plataforma.
- No abrir WhatsApp todavía: se decide después de S2.

**D-04 — Telefonía**
- **(Recomendada) Empezar con registro manual y llamada con un clic (S1); central virtual en S5, cotizando entonces.**
  Referencia de hoy para 1.000 minutos: unos US$28 (Zadarma) a US$96 (Twilio) al mes.
- Contratar la central desde el principio.
- Usar las llamadas de WhatsApp como teléfono de soporte (gratis si llama el cliente), cuando exista S3.

**D-05 — Herramienta de soporte remoto**
- **(Recomendada) Seguir con la herramienta actual, lanzada y registrada desde el caso (S1), y sumar Zoho Assist por
  interfaz en S4** (desde US$8 por técnico al mes; registro automático de inicio, fin y duración).
- Sólo la herramienta actual, con registro manual.
- Una herramienta autoalojada (RustDesk), con su servidor propio.

**D-06 — Retención**
- **(Recomendada) Casos y su hilo: 5 años desde el cierre. Grabaciones de llamadas: 6 meses. Lo recibido en crudo: 30
  días.** Parámetros por plan; la depuración la confirma el supervisor.
- Casos 2 años y grabaciones 3 meses.
- Sin plazo: conservar todo mientras la cooperativa sea cliente.

**D-07 — Primera entrega**
- **(Recomendada) S1: casos desde el ERP, consola, horario y tiempos por cliente y avisos por correo.** No depende de
  ningún tercero.
- S1 y S2 juntas (con correo de ida y vuelta): más útil el primer día, sale más tarde.
