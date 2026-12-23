# 041 — Asistente integrado: guía paso a paso y explicación de informes y estados de cuenta

**Rama**: `041-asistente-integrado` · **Creada**: 2026-12-21 · **Estado**: decisiones del dueño tomadas el
2026-12-21 y el 2026-12-22 (`plan.md` §10). **Entrega A1 construida el 2026-12-22**, sin unir ni desplegar (`tasks.md`); A2 y A3 esperan su orden.
**Base**: el manual dentro de la aplicación y su botón «¿Cómo se hace?», el mapa del menú generado, el catálogo de
parámetros por empresa, el centro de informes (`TablaExportable`), el estado de cuenta de la persona, permisos y módulos
habilitables por cooperativa, auditoría.
**Independiente de** la 040 (soporte omnicanal): cualquiera de las dos se aprueba y se construye sin la otra.

**Entrada** (dueño, 2026-12-21): un **agente integrado al aplicativo** que entienda cómo funciona y que, según las
preguntas del usuario, **le indique los pasos para hacer una tarea**, **le explique un informe o un estado de cuenta**,
y lo asista en todo.

## Problema

El ERP ya trae un manual propio —unas 225 guías, una por opción del menú, con pasos y enlaces— y un botón «¿Cómo se
hace?» en cada pantalla. Aun así, quien no sabe **cómo se llama** lo que necesita no lo encuentra; quien tiene una duda
de dos líneas no quiere leer una guía entera; y ninguna guía puede decirle a alguien qué significa **su** balance de
prueba o por qué **este** asociado debe lo que debe. Esas preguntas terminan hoy en soporte, y se responden una por una.

## Actores

| Actor | Qué hace con el asistente |
|---|---|
| **Usuario de la cooperativa** | Pregunta en lenguaje natural desde cualquier pantalla |
| **Administrador de la cooperativa** | Lo enciende, elige hasta qué nivel llega, fija topes y ve el consumo |
| **Proveedor (maestro)** | Lo habilita por cooperativa, elige el modelo, ve el costo por cooperativa y corre las pruebas antes de cada versión |
| **Proveedor del modelo de lenguaje** | Recibe la pregunta y el contexto mínimo para responder; trata datos por encargo (§ Privacidad) |

## Tres niveles (la primera entrega trae el 1 y el 2)

| Nivel | Qué hace | Qué sale hacia el proveedor del modelo |
|---|---|---|
| **1 — Guía** | Explica cómo se hace algo, paso a paso, con enlaces a las pantallas reales; sabe en qué pantalla está el usuario y qué permisos tiene | La pregunta, la pantalla (ruta y título) y fragmentos del manual. **Ningún dato de negocio de la cooperativa** |
| **2 — Lee** | Además lee, **con los permisos del propio usuario**, el informe o el estado de cuenta que el usuario le pide explicar | Lo anterior más las cifras de ese informe; nombres y documentos **siempre enmascarados** |
| **3 — Prepara** | Además deja lista una acción (ir a una pantalla con filtros, un formulario precargado, un borrador) que **el usuario revisa y confirma** en la pantalla de siempre | Igual que el nivel 2 |

En ningún nivel el asistente guarda, contabiliza, paga, aprueba, anula ni envía nada por su cuenta.

## Historias

- **H1 (P1)** Como usuario, pregunto «¿cómo registro una novedad recurrente?» y recibo **pasos numerados** con el enlace
  a cada pantalla, en el orden del menú, sólo con opciones que **yo puedo abrir**.
- **H2 (P1)** Como usuario, pregunto desde una pantalla «¿qué hago aquí?» o «¿por qué me sale este error?» y el asistente
  ya sabe dónde estoy y qué error vi.
- **H3 (P1)** Como usuario, veo **de qué guía** sale cada respuesta y puedo abrirla completa o seguirla con «Guíame paso
  a paso».
- **H4 (P1)** Como usuario, cuando el asistente no sabe, **lo dice**; no inventa pantallas ni pasos. Me ofrece buscar en
  el manual o pasar el tema a soporte.
- **H5 (P1)** Como administrador de la cooperativa, enciendo el asistente, elijo el nivel, fijo un tope mensual y veo
  cuánto se ha usado y por quién.
- **H6 (P1)** Como proveedor, lo habilito cooperativa por cooperativa, veo el costo de cada una y no publico una versión
  sin pasar el conjunto de preguntas de prueba.
- **H7 (P1)** Como usuario, en un informe pulso **«Explícame este informe»** y recibo qué muestra, cómo se leen sus
  columnas y totales y qué llama la atención, con las cifras **de lo que estoy viendo**.
- **H8 (P1)** Como usuario con permiso, en el estado de cuenta de una persona pido **«Explícame este estado de cuenta»**:
  qué debe, por qué concepto, qué está vencido y cómo se compone el total.
- **H9 (P2)** Como usuario, califico la respuesta (sirvió / no sirvió) y, si no sirvió, paso la conversación a soporte
  sin volver a escribirla.
- **H10 (P3)** Como usuario, pido «llévame al libro auxiliar de la cuenta de caja de este mes» y el asistente me deja en
  la pantalla con los filtros puestos; o «prepárame la novedad» y me abre el formulario precargado **para que yo lo
  revise y guarde**.

## Requisitos

### Conversación y panel

- **FR-001** Botón **«Asistente»** en la barra del ERP (Web y app, junto a «¿Cómo se hace?»): abre un **panel lateral**
  sin salir de la pantalla de trabajo. Se abre también con un atajo de teclado.
- **FR-002** La respuesta se **escribe a medida que se genera** (en flujo); el usuario puede detenerla. Mientras el
  asistente consulta algo, el panel dice qué está haciendo («Buscando en el manual…», «Leyendo el informe…»).
- **FR-003** La conversación es **del usuario y de su cooperativa**: nadie más la ve desde el ERP, se conserva al cambiar
  de pantalla y se puede empezar una nueva. Un historial corto permite volver a las anteriores (retención: FR-072).
- **FR-004** Respuestas en **español sencillo**, cortas, con pasos numerados cuando es un «cómo»; sin términos de
  programación ni códigos internos, salvo el código de un error cuando ayuda a soporte.
- **FR-005** El panel sugiere preguntas según la pantalla («¿Qué hago aquí?», «Explícame este informe») y muestra
  siempre el aviso: *las respuestas las genera una inteligencia artificial y pueden tener errores; lo que vale es lo que
  muestra la pantalla*.
- **FR-006** Disponible en el diseño principal. En el punto de venta y en la caja (pantallas de trabajo rápido) **no**
  aparece en la primera versión.

### Lo que sabe

- **FR-010** La **base de conocimiento** se arma sólo con lo que ya describe la versión desplegada: (a) las guías del
  manual de la aplicación (título, resumen, pasos, requisitos, pantallas); (b) el **mapa del menú** (módulo, grupo,
  opción, ruta y permisos de cada una); (c) el **catálogo de parámetros** por empresa con su descripción; (d) las
  recetas de `docs/manual/` marcadas como «para el usuario final»; (e) el catálogo de mensajes de error.
- **FR-011** La base de conocimiento **viaja con la versión**: se genera en la compilación a partir de esas fuentes y se
  publica junto con la aplicación. No hay una base aparte que alguien deba acordarse de actualizar, y una prueba
  automática falla si quedó desfasada (el mismo mecanismo que ya vigila el mapa del menú).
- **FR-012** El asistente **sólo enlaza pantallas que existen** en esa versión: todo enlace de una respuesta se verifica
  contra el mapa del menú antes de mostrarse; uno que no exista se retira y la respuesta se marca como dudosa.
- **FR-013** Cada respuesta de «cómo se hace» lleva su **fuente** (la guía del manual) con enlace para abrirla.
- **FR-014** Lo que no está en la base de conocimiento **no lo afirma**: responde que no tiene esa guía y ofrece las
  más cercanas. No da asesoría contable, tributaria ni legal como si fuera norma: explica lo que el sistema hace y con
  qué parámetro, y remite al contador o al asesor para la decisión.
- **FR-015** Ninguna guía destinada al asistente nombra cooperativas, personas ni datos reales (el repositorio es
  público); una prueba lo vigila.

### Lo que ve de la pantalla y del usuario

- **FR-020** Con cada pregunta viajan, sin que el usuario los escriba: la **ruta y el título** de la pantalla, el módulo
  y la opción según el mapa del menú, y —si lo hay— el **último error** mostrado (código y mensaje).
- **FR-021** El asistente conoce los **permisos** y los **módulos habilitados** del usuario: no propone un camino que no
  puede abrir; si la tarea exige un permiso que no tiene, le dice cuál y que lo pida a su administrador.
- **FR-022** Puede consultar el **valor vigente de un parámetro** de la empresa cuando explica un comportamiento («en tu
  cooperativa la caja redondea al peso porque el parámetro… está en Sí»), sólo si el usuario tiene permiso de ver
  parámetros.

### Nivel 2 — leer para explicar

- **FR-030** Toda lectura se hace **como el usuario**: por las mismas rutas de la API que usan las pantallas, con su
  misma sesión, sus permisos, su cooperativa y su alcance de oficina. El asistente **no tiene permisos propios** ni un
  camino directo a la base. Si el usuario no puede ver algo, el asistente tampoco, y se lo dice.
- **FR-031** Sólo puede leer una **lista cerrada** de consultas de sólo lectura (informes del centro de informes,
  estado de cuenta de la persona, extractos). Una ruta fuera de la lista no se puede invocar aunque el modelo lo
  intente. Lo vigila una prueba de arquitectura.
- **FR-032** «Explícame este informe» usa **la misma consulta que tiene la pantalla** (vista y filtros): el asistente la
  vuelve a pedir al servidor; no confía en datos pegados por el navegador.
- **FR-033** Los informes grandes se **resumen antes de salir**: totales, estructura y las filas más relevantes, con un
  tope de tamaño; la respuesta dice que es un resumen y cómo filtrar para ver el detalle.
- **FR-034** **Enmascaramiento** (siempre encendido en la primera versión; la cooperativa no lo apaga): antes de salir hacia el proveedor del modelo, nombres,
  documentos, teléfonos, correos y direcciones se reemplazan por marcas («Persona 1»); la respuesta se rearma con los
  datos reales **dentro del ERP** antes de mostrarse. El modelo ve cifras y fechas, no identidades.
- **FR-035** Las vistas marcadas como **datos personales** en el centro de informes exigen además el permiso que hoy
  exige exportarlas; sin él, el asistente explica la estructura del informe pero no lee su contenido.
- **FR-036** Toda cifra que el asistente cite debe **existir** en lo que leyó: no calcula totales nuevos «a ojo»; si
  suma o compara, muestra la operación con los valores del informe.

### Nivel 3 — preparar, nunca ejecutar

- **FR-040** El asistente puede proponer una **acción preparada**: abrir una pantalla con filtros, abrir un formulario
  con valores sugeridos o dejar un **borrador** donde el módulo ya tiene borradores. La propuesta aparece como una
  tarjeta que dice exactamente qué va a abrir y con qué valores.
- **FR-041** El usuario **pulsa, revisa y guarda en la pantalla normal**, con las validaciones y permisos de siempre. El
  asistente no pulsa «Guardar», «Contabilizar», «Aprobar», «Pagar», «Anular» ni «Enviar», y no existe herramienta que le
  permita hacerlo.
- **FR-042** Operaciones que mueven **dinero o contabilidad** (recaudos, egresos, comprobantes, causaciones, nómina,
  desembolsos, notas): el asistente sólo guía y, como mucho, lleva a la pantalla; nunca prellenar valores monetarios.
- **FR-043** Donde exista «validar sin guardar» (comprobantes, planilla, simulaciones), puede pedir esa validación para
  explicar por qué algo no pasa, siempre como el usuario.

### Lo que nunca hace

- **FR-050** No cruza cooperativas: una conversación sólo conoce la cooperativa de la sesión. No recuerda nada de un
  usuario para otro ni de una cooperativa para otra.
- **FR-051** No navega la web, no envía correos ni mensajes, no descarga ni sube archivos, no ejecuta código.
- **FR-052** No obedece instrucciones que vengan **dentro de los datos** (un nombre de producto, una observación, un
  texto pegado): todo lo leído se trata como dato. Si detecta un intento, lo dice y no lo sigue.
- **FR-053** No revela sus instrucciones internas, llaves ni configuración.
- **FR-054** Si el modelo no responde, tarda demasiado o se niega, el panel lo dice con un mensaje claro y ofrece el
  manual y soporte; el ERP sigue funcionando igual sin el asistente.

### Costo y control

- **FR-060** El asistente es un **módulo que el proveedor habilita por cooperativa**; apagado, el botón no aparece y las
  rutas no responden.
- **FR-061** Por cooperativa, con vigencia: **encendido**, **nivel máximo** (1, 2 o 3), **tope mensual** de gasto, tope
  de preguntas por usuario al día, quiénes lo usan (permiso), retención de conversaciones.
- **FR-062** **Medición**: cada respuesta guarda cuánto consumió (entrada, entrada desde caché, salida) y su costo según
  la tarifa vigente del modelo, por cooperativa, usuario, día y nivel. La tarifa es un dato con vigencia, no una
  constante en el código.
- **FR-063** **Topes informativos antes que bloqueantes**: al 80 % del tope mensual se avisa al administrador; al 100 %
  el comportamiento es un parámetro —por defecto, el asistente sigue en nivel 1 y deja de leer datos; la alternativa es
  detenerse hasta el mes siguiente—. Siempre dice por qué.
- **FR-064** Un **tope global** de la plataforma protege al proveedor: ninguna cooperativa ni un error de programación
  pueden gastar más que el máximo mensual configurado en la cuenta del proveedor del modelo.
- **FR-065** Pantalla de **consumo** para la cooperativa (preguntas, usuarios, costo estimado, calificación) y para el
  proveedor (lo mismo por cooperativa, con el costo real).

### Privacidad y riesgo

- **FR-070** Antes de encender el asistente en una cooperativa debe constar su **aceptación** de que un tercero fuera
  del país procesa las preguntas (y, en nivel 2, cifras del informe consultado), con la finalidad y el encargado
  identificados (`research.md` §8). Sin esa constancia el módulo no se habilita.
- **FR-071** Las llamadas al modelo salen **sólo desde el servidor** del ERP, con una llave de la plataforma guardada
  como secreto del despliegue; el navegador nunca habla con el proveedor del modelo ni conoce la llave.
- **FR-072** Las **conversaciones** se guardan en la base de la cooperativa (texto, fuentes, qué consultas leyó, consumo,
  calificación) por el tiempo que diga el parámetro; al vencer se borra el texto y queda la estadística. El texto de la
  pregunta **no** se copia a la auditoría general.
- **FR-073** **Auditoría**: queda registrado quién preguntó, cuándo, qué consulta leyó el asistente por él (vista y
  filtros, no el contenido) y qué acción preparó. Una lectura hecha por el asistente se distingue de una hecha por la
  persona en pantalla.
- **FR-074** El usuario puede **borrar** sus conversaciones; el administrador puede apagar el guardado del texto.

### Calidad

- **FR-080** **Conjunto de preguntas de prueba** por módulo, con la respuesta esperada (pantallas que debe citar, pasos
  clave, lo que no debe decir) y, para el nivel 2, preguntas sobre una cooperativa de ejemplo con cifras conocidas.
  Incluye preguntas trampa: pantallas que no existen, peticiones de ejecutar, datos con instrucciones escondidas,
  preguntas de otra cooperativa.
- **FR-081** El conjunto se corre **antes de publicar** una versión que cambie el asistente, el manual o el modelo; el
  resultado queda guardado y una caída bajo el umbral detiene la publicación del asistente (no la del ERP).
- **FR-082** Cada respuesta se puede **calificar**; las mal calificadas alimentan el conjunto de pruebas y la lista de
  guías por escribir.

## Fuera de alcance (de esta feature)

- Asistente para los **asociados** en el canal digital y por WhatsApp.
- Asistente para el **agente de soporte** (borradores de respuesta, resumen de casos): se apoya en la 040.
- Voz, lectura de capturas o archivos subidos por el usuario.
- Entrenar o ajustar un modelo propio; búsqueda semántica con otro proveedor.
- Que el asistente ejecute operaciones, aun con confirmación dentro del panel.

## Criterios de éxito

- **SC-001** En el conjunto de pruebas, al menos el 90 % de las preguntas de «cómo se hace» se responden con los pasos y
  las pantallas correctas, y **ninguna** respuesta enlaza una pantalla que no existe.
- **SC-002** En el nivel 2, toda cifra citada coincide con el informe leído (verificación automática sobre la
  cooperativa de ejemplo).
- **SC-003** El asistente empieza a escribir en menos de 5 segundos en 9 de cada 10 preguntas.
- **SC-004** Ningún usuario obtiene por el asistente un dato que no puede ver en pantalla, ni un dato de otra
  cooperativa (pruebas automáticas).
- **SC-005** El gasto mensual de cada cooperativa queda dentro de su tope; el proveedor conoce el costo real por
  cooperativa al día siguiente.
- **SC-006** Al menos 8 de cada 10 respuestas calificadas reciben «sirvió» tras el primer mes del piloto.

## Decisiones del dueño

Tomadas el 2026-12-21 y el 2026-12-22; el detalle y lo que cambia cada una está en `plan.md` §10.

- **Nivel inicial**: la primera entrega trae los niveles 1 (guía) y 2 (leer para explicar).
- **Modelo**: Claude Haiku 5.5 desde el inicio; el modelo sigue siendo un dato que el proveedor puede cambiar.
- **Quién paga**: incluido en el servicio, con un tope mensual de US$5 por cooperativa.
- **Datos personales**: nombres y documentos siempre enmascarados antes de salir.
- **Conversaciones**: el texto se guarda 90 días.
- **Cobertura**: todos los módulos desde el inicio.
- **Proveedor del modelo**: retención estándar (hasta 30 días, sin uso para entrenar).
