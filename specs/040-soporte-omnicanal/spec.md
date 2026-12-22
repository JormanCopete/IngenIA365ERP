# 040 — Soporte omnicanal: casos, canales y horario por cliente

**Rama**: `040-soporte-omnicanal` (por crear) · **Creada**: 2026-12-21 · **Estado**: especificada; decisiones del
dueño tomadas el 2026-12-21 y el 2026-12-22 (`plan.md` §9). **No se construye nada hasta su orden.**
**Base**: identidad central y consola SaaS (002, 017), adjuntos directos a S3 (011), correo y su modo de prueba,
auditoría de plataforma, festivos nacionales, puerto de mensajería de Cobranza (013), integraciones de entrada (033).
**Independiente de** la 041 (asistente integrado): cualquiera de las dos se aprueba y se construye sin la otra.

**Entrada** (dueño, 2026-12-21): una plataforma de omnicanalidad para la **recepción de soporte** y la **trazabilidad de
los temas con el cliente**, con comunicación por **correo, WhatsApp, teléfono y aplicaciones varias**, y soporte
**remoto** por AnyDesk y otras como Zoho Assist. Debe quedar **pegada principalmente a la misma plataforma de la
aplicación** y tener **horario por cliente**.

## Problema

Hoy el soporte a las cooperativas se da por donde llegue —un correo, un mensaje de WhatsApp al celular de alguien, una
llamada, una sesión remota— y **no queda en ningún sitio**: no hay número de caso, ni quién lo tiene, ni qué se
respondió, ni cuánto tardó. El mismo tema se explica dos veces, lo que se prometió por teléfono no lo ve quien contesta
el correo, y no hay forma de saber qué módulo o qué cliente pide más ayuda. En el ERP no existe nada parecido a un caso:
ni tiquetes, ni hilo, ni personal del proveedor distinto del administrador maestro, ni horario de atención
(`research.md` §1).

## Actores

| Actor | Quién es | Dónde trabaja |
|---|---|---|
| **Solicitante** | Usuario de una cooperativa cliente | Dentro del ERP (Web y app), y por fuera: correo, WhatsApp, llamada |
| **Administrador de la cooperativa** | Quien responde por la cooperativa ante el proveedor | ERP: ve **todos** los casos de su cooperativa |
| **Agente de soporte** | Personal del proveedor | Consola de soporte (dentro de la misma aplicación, zona de plataforma) |
| **Supervisor de soporte** | Personal del proveedor que reparte, escala y mide | Consola de soporte + planes de soporte por cliente |
| **Contacto externo** | Alguien de la cooperativa sin usuario en el ERP (un gerente, un contador) | Sólo por fuera; queda ligado a su cooperativa |

Un caso es **entre dos partes** —una cooperativa y el proveedor— y nunca entre dos cooperativas: ninguna cooperativa ve
casos, contactos ni datos de otra.

## Historias

- **H1 (P1)** Como solicitante, abro un caso **desde la pantalla donde estoy** sin explicar quién soy ni dónde estoy: el
  caso ya lleva mi cooperativa, mi usuario, el módulo, la pantalla y la versión. Puedo adjuntar una captura.
- **H2 (P1)** Como solicitante, veo **mis casos** con su estado, leo y respondo el hilo, y sé **cuándo me van a
  responder** según el horario de mi cooperativa.
- **H3 (P1)** Como agente, trabajo **una sola bandeja** con los casos de todas las cooperativas, ordenados por lo que
  vence primero; tomo un caso, respondo, dejo notas internas, cambio estado y prioridad, y lo paso a otro agente.
- **H4 (P1)** Como supervisor, defino por cada cooperativa su **plan de soporte**: días y horas de atención, festivos,
  tiempo de primera respuesta y de solución por prioridad, y qué pasa fuera de horario.
- **H5 (P1)** Como solicitante, recibo por **correo** el acuse y cada respuesta de mi caso.
- **H6 (P2)** Como solicitante, **respondo por correo** y mi respuesta cae en el mismo hilo; si escribo un correo nuevo
  al buzón de soporte, se abre un caso.
- **H7 (P2)** Como solicitante, escribo por **WhatsApp** al número de soporte y eso es un caso (o sigue el que tengo
  abierto); el agente me responde desde la consola.
- **H8 (P1)** Como agente, cada **llamada** queda sola en el caso (quién, cuánto duró), veo de quién es el número que
  entra, llamo desde el caso y anoto lo que se acordó.
- **H9 (P2)** Como agente, inicio una **sesión remota** desde el caso; el solicitante la autoriza y queda registrado
  quién entró, con qué herramienta, cuándo y cuánto duró.
- **H10 (P2)** Como administrador de la cooperativa, veo todos los casos de mi cooperativa y el cumplimiento de los
  tiempos pactados.
- **H11 (P3)** Como supervisor, veo el tablero: casos por cliente, módulo, canal y agente; tiempos de respuesta y
  solución contra lo pactado; lo vencido.
- **H12 (P3)** Como agente, cuando me llaman o me escriben de un número conocido, la consola me muestra de quién es y sus
  casos abiertos.
- **H13 (P3)** Como solicitante, al cerrar el caso digo si quedó resuelto y qué tan bien me atendieron.

## Requisitos

### Caso e hilo

- **FR-001** Un **caso** es un tema con un número legible y consecutivo de la plataforma (`S-000123`), un asunto y **un
  solo hilo** que reúne todo lo que pasa con ese tema por cualquier canal: mensajes del solicitante, respuestas del
  agente, notas internas, llamadas, sesiones remotas y cambios de estado.
- **FR-002** Datos del caso: cooperativa, solicitante (usuario o contacto externo), asunto, **estado**, **prioridad**
  (Baja, Normal, Alta, Urgente), **categoría** (catálogo editable: duda de uso, error, solicitud de cambio, datos,
  acceso…), **módulo y pantalla** de origen (ruta y título), versión de la aplicación, cliente (Web o app, navegador y
  sistema), **canal de origen**, **responsable** (agente) y los vencimientos calculados (FR-032).
- **FR-003** Estados: `Nuevo` → `En atención` ⇄ `Esperando al cliente` → `Resuelto` → `Cerrado`. Una respuesta del
  solicitante a un caso `Resuelto` lo **reabre**; pasados N días sin respuesta (parámetro, 5 por defecto) se cierra
  solo. Un caso `Cerrado` no se reabre: se abre otro que lo referencia.
- **FR-004** Cada entrada del hilo dice **quién** (solicitante, agente, sistema), **por dónde** (ERP, correo, WhatsApp,
  teléfono, sesión remota), **cuándo** y, si es saliente, **su entrega** (enviado, entregado, leído, fallido) cuando el
  canal la informa. Las **notas internas** las ve sólo el equipo de soporte.
- **FR-005** Nada del hilo se edita ni se borra: una corrección es una entrada nueva. Los cambios de estado, prioridad,
  categoría y responsable quedan como eventos con quién y cuándo.
- **FR-006** **Adjuntos** en cualquier entrada (imágenes, PDF, hojas de cálculo; tamaño y tipos por parámetro), con la
  subida directa al almacén de la 011: el archivo no pasa por el servidor. Lo que llega por correo o WhatsApp lo trae
  una tarea de fondo y queda en el mismo almacén, con las mismas reglas de tipo y tamaño.
- **FR-007** Se pueden **unir** dos casos del mismo tema (queda uno, con el hilo de los dos y el evento) y **partir** uno
  que trae dos temas. Sólo agentes.
- **FR-008** Un caso se puede **enlazar** a otro («relacionado con», «duplicado de») y a una referencia externa (el
  número de una tarea de desarrollo), sin que el ERP conozca ese sistema: es un texto con enlace.

### Abrir y seguir un caso desde el ERP

- **FR-010** Botón **«Soporte»** en la barra del ERP (Web y app, junto a «¿Cómo se hace?»): abre un panel con **Mis
  casos** y **Nuevo caso**. No navega: la pantalla de trabajo sigue debajo.
- **FR-011** «Nuevo caso» pide asunto, descripción y, opcional, prioridad y adjuntos. El caso lleva **solo** lo que el
  ERP ya sabe: cooperativa, usuario, ruta y título de la pantalla (los mismos que guarda el registro de accesos), módulo
  según el mapa del menú, versión desplegada, y navegador y sistema. Nunca lleva el contenido de la pantalla ni datos de
  terceros que el usuario no haya escrito o adjuntado.
- **FR-012** Cuando el ERP muestra un **error**, el aviso ofrece **«Reportar a soporte»**: abre «Nuevo caso» con el
  código del error, el mensaje y el identificador de correlación ya puestos, para que el agente encuentre la traza.
- **FR-013** «Mis casos» lista los del usuario (y, con permiso, todos los de la cooperativa), con estado, último
  movimiento y **cuándo se espera respuesta**. El detalle muestra el hilo sin notas internas y permite responder,
  adjuntar, marcar como resuelto y reabrir.
- **FR-014** El panel dice siempre el **horario de atención de la cooperativa** y si en este momento hay atención
  («Atendemos de lunes a viernes de 7:00 a 18:00. Ahora estamos fuera de horario; te respondemos mañana desde las
  7:00»).
- **FR-015** Un contador en el botón avisa de respuestas sin leer. Se actualiza por consulta periódica (no hay canal de
  empuje al navegador hoy; `research.md` §1).

### Consola del equipo de soporte

- **FR-020** **Bandeja única** con los casos de todas las cooperativas: filtros por estado, cooperativa, responsable,
  prioridad, categoría, módulo y canal; vistas guardadas («Mis casos», «Sin asignar», «Vencen hoy», «Esperando al
  cliente»); orden por defecto: lo que vence primero.
- **FR-021** Detalle del caso: hilo completo con notas internas, ficha del solicitante y de su cooperativa (plan de
  soporte, horario, contactos, casos anteriores), contexto de origen (módulo, pantalla, versión, error) y acciones:
  responder por el canal del caso o por otro, nota interna, cambiar estado/prioridad/categoría, asignar, unir, partir,
  registrar llamada, iniciar sesión remota.
- **FR-022** **Responder** elige el canal: por defecto, el mismo por el que escribió el solicitante; el agente puede
  cambiarlo (FR-044 limita WhatsApp). Toda respuesta queda en el hilo aunque el canal falle, con su estado de entrega.
- **FR-023** **Asignación**: manual en la primera entrega. Un caso sin responsable aparece en «Sin asignar»; tomarlo es
  un clic. (Reparto automático por carga o por módulo: fuera de esta versión.)
- **FR-024** **Respuestas guardadas** (plantillas del equipo con variables: nombre, número de caso, horario) y
  **firma** por agente.
- **FR-025** La consola es una zona de la misma aplicación, visible sólo para el personal del proveedor (FR-070). No es
  un producto aparte ni otro inicio de sesión.

### Plan de soporte: horario y tiempos por cliente

- **FR-030** Cada cooperativa tiene un **plan de soporte con vigencia** (desde/hasta): cambiarlo no reescribe los casos
  anteriores. Si no tiene uno propio, usa el **plan por defecto** de la plataforma.
- **FR-031** El plan define: **horario de atención** por día de la semana (una o varias franjas), zona horaria
  (America/Bogota por defecto), si **sigue los festivos nacionales** (los mismos que ya tiene el ERP) y **excepciones**
  por fecha (un día sin atención, un sábado con horario especial); **tiempos pactados** por prioridad —primera respuesta
  y solución— medidos en **horas de atención**; **canales** incluidos (ERP, correo, WhatsApp, teléfono, remoto); y si
  hay **atención de urgencias fuera de horario**.
- **FR-032** Al abrir el caso el ERP calcula y guarda **cuándo vence la primera respuesta** y **cuándo vence la
  solución**, contando sólo horas de atención del plan vigente. El reloj de solución **se detiene** mientras el caso
  está «Esperando al cliente». Si cambia la prioridad, se recalcula y queda el evento.
- **FR-033** **Fuera de horario** el caso **siempre se recibe** (nunca se rechaza ni se pierde): el solicitante recibe
  el acuse con la hora en que se reanuda la atención, y el reloj empieza en la siguiente apertura. Si el plan incluye
  urgencias, un caso `Urgente` avisa de inmediato al agente de turno por el medio configurado.
- **FR-034** Los tiempos pactados son **informativos, no bloqueantes**: un caso por vencer (parámetro: al 75 % del
  tiempo) o vencido se marca con semáforo, avisa al responsable y al supervisor, y queda en el tablero. Nada impide
  responder o cerrar un caso vencido.
- **FR-035** El horario se muestra al solicitante (FR-014), va en los acuses y lo usa el cálculo de «cuándo me
  responden».

### Canales

- **FR-040 Correo saliente** (primera entrega): acuse de recibo, cada respuesta pública y el aviso de resuelto salen por
  el remitente de correo del ERP, con el número de caso en el asunto y respetando el **modo de prueba del correo** de
  cada cooperativa. El solicitante puede silenciar los avisos por correo.
- **FR-041 Correo entrante**: un correo al buzón de soporte **abre un caso**; una respuesta a un correo de un caso **cae
  en su hilo** (por las cabeceras de hilo y por una dirección de respuesta con un código del caso, que no se puede
  adivinar). Se guarda el correo original tal como llegó. Remitente desconocido: FR-052. Se descartan respuestas
  automáticas y bucles de correo; lo que parece correo no deseado va a una bandeja de revisión, no se borra.
- **FR-042 WhatsApp**: un número de soporte del proveedor en la plataforma de WhatsApp para empresas. Un mensaje de un
  número conocido abre un caso o sigue el caso abierto más reciente de ese contacto; texto, imágenes, documentos y notas
  de voz quedan en el hilo (la nota de voz, como adjunto).
- **FR-043** El agente responde WhatsApp **desde la consola**; ningún agente usa su celular personal. Estados de entrega
  y lectura en el hilo.
- **FR-044** Las reglas del canal se respetan y se le explican al agente: fuera de la ventana de 24 horas desde el
  último mensaje del cliente sólo se puede escribir con una **plantilla aprobada** (aviso de respuesta, de resuelto).
  Dentro de la ventana se responde con texto libre. Desde octubre de 2026 el proveedor del canal cobra cada mensaje,
  con una franja mensual gratuita por número (`research.md` §4): la consola muestra el consumo del mes.
- **FR-045 Teléfono**: una **central virtual desde la primera entrega** (D-04): cada llamada entrante o saliente queda
  sola en el caso (quién, cuándo, cuánto duró, cómo terminó), la consola muestra de quién es el número y el agente
  **llama desde el caso**. El agente agrega el resumen de lo acordado. Si la central no está disponible, puede
  **registrar la llamada a mano**. La grabación es opcional y va apagada (FR-074).
- **FR-046 Sesión remota**: desde el caso, «Iniciar sesión remota» elige la herramienta (catálogo editable: AnyDesk,
  Zoho Assist u otra, cada una con su forma de abrirse) y deja en el hilo: herramienta, identificador o enlace de la
  sesión, agente, **autorización del solicitante**, inicio, fin, duración y notas de lo que se hizo.
- **FR-047** Ninguna sesión remota empieza sin que el solicitante la **autorice de forma expresa** en el caso (un botón
  en el ERP, o su «sí» por el canal del caso, que el agente marca y queda como evidencia). El evento se copia a la
  **auditoría de la cooperativa**: es su equipo el que fue visto.
- **FR-048** Si la herramienta ofrece interfaz de programación (Zoho Assist; AnyDesk según licencia), el ERP crea la
  sesión y trae solo el registro de inicio, fin y duración; si no, el agente abre la herramienta desde el caso y marca
  inicio y fin.
- **FR-049 Otras aplicaciones**: una puerta de entrada genérica y autenticada para que otro sistema (un formulario web,
  el canal del asociado, un bot) entregue un mensaje a un caso con el mismo contrato. Entrega posterior.

### Saber quién escribe

- **FR-050** Dentro del ERP el solicitante es el usuario con sesión. Por fuera se le reconoce por el **correo** de su
  usuario o por un **teléfono verificado**.
- **FR-051** **Contactos de soporte** por cooperativa: personas autorizadas a pedir soporte, con correo y teléfonos;
  nacen de los usuarios de la cooperativa y se pueden agregar externos. Un usuario **vincula su WhatsApp** desde el
  panel de soporte (un enlace que abre el chat con un código de un solo uso).
- **FR-052** Mensaje de **remitente desconocido**: queda en la bandeja «Sin identificar» con un acuse neutro que no
  revela nada; un agente lo asocia a una cooperativa y a un contacto, o lo descarta con motivo. Mientras no esté
  identificado **no se le responde con información de ninguna cooperativa**.
- **FR-053** Un correo o teléfono que pertenece a usuarios de **varias cooperativas** no se adivina: el caso queda sin
  cooperativa hasta que el agente o el propio solicitante la elija.

### Avisos

- **FR-060** Al solicitante: acuse, respuesta nueva, caso resuelto, caso cerrado — en el panel del ERP y por correo
  (FR-040); por WhatsApp sólo si el caso vive en ese canal.
- **FR-061** Al agente: caso nuevo sin asignar, caso asignado, respuesta del cliente, caso por vencer y vencido —en la
  consola y por correo; el aviso de urgencias fuera de horario, por el medio de turno configurado.
- **FR-062** Al supervisor: vencidos y resumen diario.

### Seguridad, permisos y datos personales

- **FR-070** **Personal del proveedor**: dos papeles nuevos de plataforma, **Agente de soporte** y **Supervisor de
  soporte**, distintos del administrador maestro (hoy la plataforma sólo conoce «maestro o nada»). Un agente ve casos,
  contactos y planes; **no** obtiene con eso acceso a los datos de ninguna cooperativa.
- **FR-071** Permisos del lado de la cooperativa: `Support.Cases.Create` (todo usuario, por defecto), `.ViewOwn`,
  `.ViewAll` (administrador), `.ManageContacts`. El botón «Soporte» y sus opciones respetan los permisos.
- **FR-072** Aislamiento: toda consulta del lado de la cooperativa se filtra por la cooperativa de la sesión; una prueba
  de arquitectura y una e2e verifican que un usuario de una cooperativa no puede leer ni adivinar un caso de otra (los
  identificadores públicos son opacos).
- **FR-073** **Datos personales (Ley 1581 de 2012)**: el caso guarda lo mínimo —nombre, correo y teléfono del
  solicitante, y lo que él mismo escriba o adjunte—. La consola recuerda al agente no pedir por WhatsApp ni por correo
  datos financieros o documentos de asociados; los adjuntos se ven con enlace firmado de vida corta; cada plan fija la
  **retención** de casos cerrados y de grabaciones (parámetro; D-06), y al vencer el caso entra a una lista de
  depuración que el supervisor confirma: se anonimiza el contenido y se conserva la estadística. Los archivos siguen la
  regla de los adjuntos: nada se borra solo.
- **FR-074** **Grabación de llamadas** (cuando exista la central): sólo con aviso previo al que llama y finalidad
  declarada; apagada por defecto.
- **FR-075** El uso de WhatsApp y de la herramienta remota implica que un tercero trata datos fuera del país: debe
  constar en el aviso de privacidad del servicio de soporte y en el contrato con cada cooperativa (`research.md` §7).
- **FR-076** Secretos de proveedores (WhatsApp, buzón, central, herramienta remota) viven en el almacén de secretos del
  despliegue, nunca en la base ni en el repositorio, y ninguna pantalla los devuelve completos.

### Auditoría e informes

- **FR-080** Auditoría de plataforma: caso creado, asignado, cambio de estado/prioridad, respuesta enviada (sin el
  texto), adjunto visto o descargado, caso unido/partido, plan de soporte creado o cambiado, contacto asociado, sesión
  remota autorizada/iniciada/terminada, llamada registrada. La sesión remota además va a la auditoría encadenada de la
  cooperativa (FR-047).
- **FR-081** Lo que llega de afuera (correo, WhatsApp, llamadas) se guarda **antes de responder** al proveedor, con su
  huella e identificador externo: un reenvío no duplica el mensaje.
- **FR-082** Informes con el formato común del centro de informes (pantalla, Excel, PDF): casos por cooperativa, módulo,
  categoría, canal y agente; tiempos de primera respuesta y de solución contra lo pactado; vencidos; sesiones remotas y
  llamadas por cooperativa. La cooperativa ve los suyos.
- **FR-083** Encuesta corta al resolver (resuelto sí/no, calificación de 1 a 5, comentario). Entrega posterior.

### Parámetros

- **FR-090** De plataforma, con vigencia: plan por defecto, días para cierre automático, umbral de «por vencer»,
  tamaño y tipos de adjuntos, retención, herramientas remotas (nombre y forma de abrirlas), categorías, medio de aviso
  de urgencias.
- **FR-091** Por cooperativa: su plan (FR-030), sus contactos, canales habilitados, si sus usuarios pueden marcar
  «Urgente», y si el botón «Soporte» está visible. **Todo comportamiento por defecto se puede cambiar por empresa.**

## Fuera de alcance (de esta feature)

- Que una cooperativa use esta misma mesa para atender a **sus asociados** (peticiones, quejas y reclamos). El modelo
  lo permitiría como módulo por cooperativa; es otra feature.
- **Acceso del agente a los datos de la cooperativa** («entrar como»). Hoy no existe y aquí no se crea: se propone como
  feature aparte, con autorización del cliente, vigencia y auditoría (`plan.md` §8).
- Respuestas automáticas con inteligencia artificial y borradores para el agente: es terreno de la 041.
- Facturación del soporte por horas o por caso; contratos y cobro del plan.
- Redes sociales, chat en el sitio web público y campañas salientes.

## Criterios de éxito

- **SC-001** Un usuario abre un caso desde cualquier pantalla en menos de 1 minuto, sin escribir su cooperativa, su
  nombre ni dónde está.
- **SC-002** El 100 % de los casos tiene responsable, estado, canal de origen y línea de tiempo completa; ningún mensaje
  entrante se pierde aunque el proveedor del canal reenvíe o el servicio se reinicie.
- **SC-003** Para cualquier caso se puede responder «cuándo vencía y cuándo se atendió» con el horario del cliente
  vigente ese día, incluidos festivos.
- **SC-004** Un correo o un WhatsApp de respuesta cae en el hilo correcto en más del 95 % de los casos; el resto queda
  en revisión, nunca en el hilo de otro cliente.
- **SC-005** Ningún usuario de una cooperativa puede ver un caso, un contacto o un adjunto de otra (prueba automática).
- **SC-006** Toda sesión remota tiene autorización, agente, inicio y fin registrados y es visible para la cooperativa en
  su auditoría.
- **SC-007** Tras un mes de uso, el supervisor puede decir qué tres módulos y qué tres clientes concentran más casos y
  cuál fue el tiempo real de primera respuesta.

## Decisiones del dueño

Tomadas el 2026-12-21 y el 2026-12-22; el detalle y lo que cambia cada una está en `plan.md` §9.

- **Camino**: híbrido, con el núcleo dentro del ERP y los proveedores sólo como transporte.
- **Dónde viven los casos**: en una base de soporte aparte, central y fuera de toda cooperativa.
- **WhatsApp**: plataforma del proveedor directa, con un número nuevo dedicado a soporte.
- **Telefonía**: central virtual desde el inicio, con Zadarma.
- **Soporte remoto**: la herramienta actual lanzada desde el caso, y Zoho Assist por interfaz después.
- **Retención**: casos 5 años desde el cierre; grabaciones 6 meses; lo recibido en crudo 30 días.
- **Primera entrega**: núcleo y central; el núcleo sale primero y la central se enciende apenas esté contratada.
