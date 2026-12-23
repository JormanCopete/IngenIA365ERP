# Plan — 041 Asistente integrado

**Spec**: `spec.md` | **Investigación**: `research.md` | **Estado**: decisiones del dueño tomadas (§10, 2026-12-21 y
2026-12-22). **A1 construida el 2026-12-22**; lo que cambió frente a este plan está al final de `tasks.md`.

## 1. Resumen técnico

Un **módulo del ERP** (no un satélite ni un servicio aparte) con cuatro piezas:

| Pieza | Dónde | Qué hace |
|---|---|---|
| Panel del asistente | `Shared` (`Components/Asistente/` sobre un molde nuevo del kit, `PanelLateral`) | Conversación en flujo, contexto de pantalla, tarjetas de fuente y de acción. Sirve a Web, WebAssembly y MAUI |
| Orquestador | `Application/Assistant` | Arma la petición, corre el bucle de herramientas, aplica topes, enmascara, verifica enlaces, guarda y audita |
| Puerto al modelo | `Application` (interfaz) + proyecto nuevo `Infrastructure/IngenIA365ERP.LanguageModels` | Único sitio que conoce el SDK del proveedor del modelo. Trae un modelo simulado para desarrollo y pruebas |
| Base de conocimiento | Archivo generado en la compilación, incrustado en la API | Manual de la aplicación + mapa del menú + recetas curadas. Viaja con la versión |

El modelo se consume por la **API de mensajes de Claude con herramientas**, y **el bucle lo aloja el ERP**
(`research.md` §3): las herramientas corren dentro del ERP, con los permisos del usuario, y ninguna escribe.

Lo que **no cambia**: ninguna pantalla, ruta ni regla de negocio existente. El asistente lee por las mismas rutas que
ya usan las pantallas; no hay camino nuevo a los datos.

## 2. Estado actual leído (develop `b4c56cd0d`)

- **Manual dentro de la aplicación**: `Shared/Services/Manual/ManualCatalogo.cs` (unas 225 guías: título, módulo, ruta,
  resumen, pasos con su ruta, requisitos, relacionados), `ManualBuscador`, páginas `/manual` y `/manual/{slug}`
  («Guíame paso a paso») y el botón `BotonAyuda` del `MainLayout`, que resuelve la guía de la pantalla con
  `ManualCatalogo.ParaRuta`. Vive compilado en `Shared`; **la API no lo conoce** (`Shared` no referencia a nadie y la
  API no referencia a `Shared`).
- **Mapa del menú**: `Shared/Services/Security/MapaDelMenu.g.cs`, 344 opciones con módulo, subgrupo, nombre, ruta y
  permisos; lo genera `tools/scripts/generar-mapa-del-menu.py` y lo vigila `ElMapaDelMenuEstaAlDia`.
- **Informes**: toda vista entrega una `TablaExportable` (`Application/Common/Reports`) con título, columnas, filas,
  totales, notas y resumen; registros por módulo con clave, nombre, filtros, marca de datos personales y permiso.
  Estado de cuenta de la persona: `GET /api/lending/person-statement`.
- **Permisos**: se exigen **en la ruta** (`.RequirePermission`), no en MediatR; el alcance por oficina depende del
  contexto HTTP. Llamar a MediatR directamente **se salta** los permisos (`research.md` §5).
- **Parámetros por empresa**: `CatalogoDeParametros` con vigencia (`COR_ParameterVersions`), pantalla
  `/admin/parametros`. **Módulos habilitables**: `ModulosHabilitables` + `ADM_TenantModules` +
  `FiltroDeModuloHabilitado` + `IProvisionadorDeModulo`.
- **Topes compartidos entre réplicas**: el molde es `RedisTopeDeSolicitudesDeRecuperacion` (contador con vencimiento).
- **Auditoría**: `AuditBehavior` guarda el comando completo de todo `*Command`; las consultas no se auditan salvo
  emisores explícitos; el actor no tiene «en nombre de», sólo metadatos (`Channel`, `Origin`).
- **Interfaz**: el kit no tiene panel lateral; `SfSidebar` viene en `Syncfusion.Blazor.Navigations`, ya referenciado.
  No hay respuestas en flujo en ningún cliente ni ruta.
- **No existe** nada de modelos de lenguaje en el repositorio, ni una finalidad de Habeas Data que cubra a un
  proveedor de inteligencia artificial.

## 3. Arquitectura

### 3.1 Recorrido de una pregunta

1. El panel envía la pregunta con el **contexto de pantalla** (ruta, título, último error, y la consulta publicada por
   la pantalla si es un informe) y una `Idempotency-Key`.
2. La ruta `POST /api/assistant/conversations/{id}/messages` exige el módulo `AST` encendido y el permiso
   `Assistant.Use`; lee los parámetros de la cooperativa (encendido, nivel, topes) y los contadores de consumo.
3. El orquestador arma la petición: **prefijo fijo** (instrucciones + índice del manual + mapa del menú + herramientas,
   igual para todas las cooperativas, con marca de caché) → contexto del usuario (módulos y permisos, una vez por
   conversación) → historial → pregunta.
4. **Bucle** (máximo 6 vueltas): el modelo responde en flujo; si pide una herramienta, el orquestador valida la
   entrada contra su esquema, la ejecuta, **sanea** el resultado (tope de tamaño, enmascarado, codificado como dato) y
   se lo devuelve. Mientras tanto el panel muestra qué está haciendo.
5. **Antes de cerrar la respuesta**: se reponen las identidades enmascaradas, se verifica cada enlace contra el mapa
   del menú y los permisos del usuario, y se adjuntan las fuentes.
6. Se guarda el mensaje con su consumo y su costo, se suman los contadores y se emite el evento de auditoría.

La respuesta viaja como `text/event-stream` con eventos `estado`, `texto`, `fuente`, `accion`, `uso`, `fin` y `error`.
Lo ya generado queda guardado en el servidor: si el flujo se corta, el panel vuelve a pedir el mensaje.

### 3.2 Puerto al modelo

- `IModeloDeLenguaje` (Application): recibe una petición neutra (prefijo, mensajes, herramientas, esfuerzo, tope de
  salida) y devuelve un flujo de eventos (texto, uso de herramienta, consumo, motivo de parada).
- `ModeloClaude` (Infrastructure, paquete oficial `Anthropic` de NuGet): flujo con `Messages.CreateStreaming`, caché
  de instrucciones, manejo de `stop_reason` (`refusal`, `max_tokens`), reintentos del SDK y cancelación.
- `ModeloSimulado`: respuestas fijas para desarrollo, QA sin llave y pruebas; **la suite de pruebas nunca llama al
  proveedor**.
- Prueba de arquitectura nueva: sólo `IngenIA365ERP.LanguageModels` referencia el paquete del proveedor (el mismo
  patrón con que hoy se aísla la biblioteca de llaves de acceso).
- **Modelo** (D-02): `claude-haiku-5-5` desde el inicio. Sigue siendo un dato por cooperativa que fija el proveedor:
  cambiarlo no toca código. Una negativa del modelo no tiene respaldo automático en este modelo: se muestra el aviso
  de FR-054. Las peticiones se mantienen por debajo de 100.000 tokens, que es donde vale su precio.
- La llave es **de la plataforma**: un secreto del despliegue (como el del correo), en un espacio de trabajo propio
  del proveedor con tope de gasto mensual. No hay llave por cooperativa.

### 3.3 Base de conocimiento

- **Generación**: un guion de `tools/scripts/` lee el manual (`ManualCatalogo`), el mapa del menú y las recetas de
  `docs/manual/` que lleven la marca «para el usuario final», y escribe `conocimiento.g.json` como recurso incrustado
  de la API. Una prueba (`ElConocimientoDelAsistenteEstaAlDia`) falla si el manual o el menú cambiaron y el archivo no.
- **Curaduría de `docs/manual/`** (97 archivos, público mezclado): sólo entra lo marcado; el resto queda fuera hasta
  que alguien lo revise. Una prueba rechaza en lo marcado nombres de cooperativas o personas y referencias internas.
- **En tiempo de ejecución** se suman, sin copiarlos, el `CatalogoDeParametros` (clave, nombre, descripción) y el
  catálogo de errores.
- **Búsqueda**: léxica, en memoria (unas 225 guías: no hace falta base vectorial ni otro proveedor). El **índice**
  (título, módulo y una línea por guía) va en el prefijo en caché, así el modelo suele acertar la guía en una sola
  consulta. Los fragmentos se entregan como resultados de búsqueda citables, y la fuente llega al panel.

### 3.4 Herramientas

| Herramienta | Nivel | Cómo se ejecuta |
|---|---|---|
| `buscar_guias`, `abrir_guia` | 1 | En memoria, sobre la base de conocimiento |
| `parametro_vigente` | 1 | Como el usuario, por la ruta de parámetros (exige su permiso) |
| `leer_pantalla_actual` | 2 | Vuelve a pedir, como el usuario, la consulta que la pantalla publicó (vista y filtros) |
| `leer_informe`, `leer_estado_de_cuenta` | 2 | Como el usuario, sólo vistas de la lista cerrada |
| `validar_sin_guardar` | 3 | Como el usuario, sólo rutas de validación o simulación de la lista |
| `proponer_navegacion`, `proponer_formulario` | 3 | No ejecutan nada: devuelven una tarjeta que el usuario pulsa |
| `pasar_a_soporte` | 1 (entrega A2) | Prepara el caso (040) o el correo; el usuario confirma |

- **«Como el usuario»** (`IEjecutorDeLecturasDelUsuario`): una llamada HTTP **a la propia API** con la sesión de la
  petición en curso. Hereda autenticación, cooperativa, módulo habilitado, permiso de la ruta, alcance de oficina y
  límites. Es el único componente del servidor que reenvía la cabecera de sesión, y lo vigila una prueba.
- **Lista cerrada** (`CatalogoDeLecturasDelAsistente`): clave, plantilla de ruta, parámetros admitidos, marca de datos
  personales y resumidor. Prueba de arquitectura: toda entrada es `GET` (o una validación declarada), existe y exige
  permiso; el ejecutor no acepta rutas fuera de la lista.
- **No existe herramienta que escriba.** Subir de nivel no agrega escrituras: agrega lecturas y tarjetas.
- Las lecturas llevan la marca de origen «Asistente», que pasa a la auditoría (§6).

### 3.5 Contexto de pantalla

- `ContextoDePantalla` (servicio de `Shared`, por sesión): ruta sin consulta, título, módulo y opción según
  `MapaDelMenu`, último error mostrado.
- El molde `TablaDeInforme` del kit **publica su consulta vigente** (vista y filtros). Con eso, «Explícame este
  informe» funciona en cualquier pantalla de informes sin tocarlas una por una. El estado de cuenta publica la persona
  por su `PublicId`.
- El navegador manda **qué** está viendo, no los datos: el servidor vuelve a leerlos con los permisos del usuario.

### 3.6 Enmascaramiento (nivel 2)

`EnmascaradorDeIdentidades` (Domain, puro): antes de salir, reemplaza por marcas estables dentro de la conversación
(«Persona 1», «Documento 1») las columnas que la vista declara como nombre, documento, teléfono, correo o dirección, y
los patrones reconocibles en texto libre. La tabla de equivalencias vive sólo en el servidor, por conversación, y se
usa para rearmar la respuesta. **Siempre encendido** en la primera versión (D-04): no hay parámetro para apagarlo.

### 3.7 Panel e interfaz

- Molde nuevo del kit: **`PanelLateral`** (sobre `SfSidebar`, ya disponible), con su ficha en `/dev/kit`. La 040 lo
  necesita también: lo crea la que se construya primero.
- `AsistentePanel`: lista de mensajes, entrada, sugerencias por pantalla, tarjetas de fuente y de acción, calificación,
  «Detener» y «Pasar a soporte». Se evaluará en A1 el componente de conversación de Syncfusion frente a uno propio
  (pesa en la descarga de WebAssembly).
- Cliente tipado `AsistenteClient` con lectura en flujo; en WebAssembly de .NET 10 el flujo de respuesta ya viene
  activo, y en servidor y MAUI es nativo (`research.md` §6).
- Cumple el estándar 036: sin Syncfusion directo en pantallas, medidas del kit, indicador de carga propio del panel.

## 4. Datos

Migración **en par** (PostgreSQL y SQL Server), aditiva, sin tocar tablas existentes.

**Base de la cooperativa** (prefijo `COR_`, ya en la lista de la constitución):

- **`COR_AssistantConversations`**: `PublicId`, usuario, título, inicio, último mensaje, nivel usado, baja lógica y
  auditoría, `TextPurgedAt`.
- **`COR_AssistantMessages`** (sólo anexar): conversación, secuencia, papel, texto (se vacía al vencer la retención),
  pantalla de origen, fuentes citadas, lecturas hechas (vista y huella de filtros, **nunca el contenido**), acciones
  propuestas, modelo, motivo de parada, marca de «dudosa», tokens (entrada, leídos de caché, escritos a caché, salida),
  costo en dólares, duración y tiempo al primer texto.
- **`COR_AssistantFeedback`**: mensaje, calificación, comentario, si pasó a soporte.

No hay tabla de saldos de consumo: el total del mes **se suma** de los mensajes; el contador vivo está en Redis y se
reconstruye desde la tabla si se pierde.

**Base administrativa** (prefijo `ADM_`):

- **`ADM_AssistantModelRates`**: modelo, vigencia, precio por millón de tokens (entrada, escritura y lectura de caché,
  salida). La tarifa es un dato con vigencia.
- **`ADM_AssistantTenantSettings`**: por cooperativa, lo que decide el proveedor: modelo, tope duro mensual, nivel
  máximo permitido.
- **`ADM_AssistantAcceptances`**: cooperativa, versión del texto aceptado, quién y cuándo (FR-070).
- **`ADM_AssistantUsage`**: cooperativa, día, modelo, nivel, preguntas, tokens y costo. Sólo cifras, sin texto; se
  actualiza con cada respuesta y una tarea nocturna por cooperativa la concilia contra los mensajes.

**Módulo y permisos**: `AST` en `ModulosHabilitables` (prefijo `Assistant.`); `Assistant.Use`, `Assistant.ReadData`
(nivel 2), `Assistant.PrepareActions` (nivel 3) y `Assistant.Admin` (configurar y ver consumo), sembrados por su
catálogo. El recorte de permisos por módulo apagado ya existe.

**Parámetros por cooperativa** (en `CatalogoDeParametros`, con vigencia; valores iniciales entre paréntesis):
`Asistente.Encendido` (No) · `Asistente.NivelMaximo` (2; la cooperativa puede bajarlo a 1) ·
`Asistente.TopeMensualUsd` (5, D-03) · `Asistente.PreguntasPorUsuarioAlDia` (30) · `Asistente.AlLlegarAlTope`
(`SeguirEnNivel1` | `Detener`) · `Asistente.GuardarTexto` (Sí) · `Asistente.RetencionEnDias` (90, D-05). Ninguno puede
superar lo que el proveedor fijó para esa cooperativa.

## 5. Costo y control

- **Medición**: el consumo de cada respuesta viene del propio proveedor (`usage`); el costo se calcula con la tarifa
  vigente. La estimación previa (`research.md` §7) se reemplaza por lo medido en el piloto.
- **Caché de instrucciones**: el prefijo es **idéntico para todas las cooperativas** (no lleva nombre, fecha ni
  usuario), así que todas comparten la misma caché. Una prueba vigila que nada variable entre al prefijo.
- **Topes** (FR-063/064), de adentro hacia afuera: preguntas por usuario al día → tope mensual de la cooperativa
  (aviso al 80 %; al 100 %, lo que diga el parámetro) → tope duro del proveedor por cooperativa → tope de gasto del
  espacio de trabajo en la consola del proveedor del modelo. Además: máximo de vueltas del bucle, tope de salida por
  respuesta y tope de tamaño por lectura.
- **Pantallas**: `/admin/asistente` (cooperativa: parámetros, consumo, calificación) y `/saas/asistente` (proveedor:
  habilitar, aceptación, modelo, tarifa, consumo y costo por cooperativa, resultado de las pruebas).

## 6. Seguridad, privacidad y auditoría

- **Aislamiento**: la conversación vive en la base de la cooperativa y sólo la lee su dueño. El asistente no tiene
  identidad propia: sin la sesión de un usuario no puede leer nada. No hay memoria entre usuarios ni entre cooperativas.
- **Instrucciones escondidas** (`research.md` §9), en capas: nada que el modelo produzca puede escribir; lista cerrada
  de lecturas; ejecución como el usuario (lo peor que puede lograr un texto malicioso es mostrarle al usuario algo que
  ya podía ver); lo leído entra como dato rotulado; la respuesta se muestra como texto con **sólo enlaces internos
  verificados** (sin imágenes ni enlaces externos, que serían la vía para sacar datos); tope de vueltas; preguntas
  trampa en el conjunto de pruebas.
- **Auditoría**: un evento por pregunta (quién, cuándo, pantalla, nivel, modelo, consumo) y uno por lectura hecha por
  el asistente (vista y filtros). El texto de la pregunta **no** va a la auditoría general: el comando que la recibe
  lleva el cuerpo fuera de lo que copia `AuditBehavior`. Las lecturas de vistas que ya emiten auditoría propia la
  siguen emitiendo, con origen «Asistente».
- **Qué sale al proveedor del modelo**: nivel 1, la pregunta, la pantalla y fragmentos del manual; nivel 2, además las
  cifras del informe consultado, con identidades enmascaradas. Retención en el proveedor y marco legal:
  `research.md` §8. La aceptación de la cooperativa es requisito para habilitar el módulo.
- **Secretos**: la llave vive en el secreto del despliegue; nunca en la base, el repositorio ni el navegador.

## 7. Calidad

- **Conjunto de preguntas de prueba** en el repositorio (`tests/asistente/preguntas/`, por módulo): pregunta, pantalla
  desde la que se hace, guías y rutas esperadas, pasos clave, lo que no debe decir. Sin datos reales.
- **Comprobaciones automáticas**: toda ruta citada existe; aparece la ruta esperada; en nivel 2, toda cifra citada está
  en el informe de la cooperativa de ejemplo; las trampas se rechazan. Un juez automático califica claridad y fidelidad
  de lo demás.
- **Cuándo corre**: a pedido y antes de publicar un cambio del asistente, del manual o del modelo; **no** en la suite
  normal (cuesta dinero y no es determinista). Una corrida completa de unas 250 preguntas cuesta menos de US$1 con
  el modelo elegido y del orden de US$17 con el más capaz (`research.md` §7). El resultado queda en `/saas/asistente`.
- Las pruebas normales (sin proveedor) cubren: topes, enmascaramiento, verificación de enlaces, lista cerrada,
  permisos, aislamiento y el bucle con el modelo simulado.

## 8. Constitución

| Principio | Cómo se cumple |
|---|---|
| I. Spec-first | Esta carpeta; nada se construye sin la aprobación del dueño |
| II. Clean Architecture | El SDK del proveedor sólo en `Infrastructure/LanguageModels`, detrás de un puerto de Application; prueba de arquitectura |
| III. CQRS + MediatR | Preguntar, calificar, borrar y configurar son comandos; historial y consumo, consultas. Las lecturas de negocio **no** van por MediatR sino por las rutas, para heredar permisos |
| IV. Una base por cooperativa | Conversaciones en la base de la cooperativa; en la administrativa sólo cifras de consumo y configuración del proveedor. Sin cruces: el asistente sólo actúa dentro de una petición con cooperativa resuelta |
| V. La persona es la tabla maestra | No crea ni edita personas; el usuario es el de la sesión |
| VI. `PublicId` | Conversaciones y mensajes se exponen por `PublicId`; la persona de un estado de cuenta viaja por `PublicId` |
| VII. Baja lógica y auditoría | Conversación con baja lógica; mensajes sólo anexar; el texto se depura por retención dejando la estadística |
| VIII. Validación doble | Entrada del panel validada en cliente y servidor; entradas de herramientas validadas contra su esquema |
| IX. Errores visibles | Fallo, demora, tope o negativa del modelo se dicen en el panel con su causa (FR-054) |
| X. Trazabilidad regulatoria | Cada lectura hecha por el asistente queda auditada y distinguida; no cambia ningún registro regulatorio |
| XI. Contabilidad inmutable | El asistente no escribe: ni comprobantes ni nada. Nivel 3 sólo prepara |
| XII. Migraciones | Par aditivo, reversible, sin datos destructivos |
| UI (036) | Molde `PanelLateral` en el kit; sin Syncfusion directo en pantallas; indicador de carga |
| Satélite | No aplica: es un módulo del ERP |

## 9. Entregas

Cada una se despliega y sirve sola. El módulo nace apagado en todas las cooperativas.

| Entrega | Qué incluye | Tamaño | Sirve sola porque |
|---|---|---|---|
| **A0 — Preparación** (sin código de producto) | Cuenta y espacio de trabajo con tope de gasto; **texto de aceptación y tratamiento de datos del nivel 2 revisados por el asesor jurídico**; marcar las recetas «para el usuario final» de **todos los módulos** y corregir las que nombran datos reales; preguntas de prueba de todos los módulos (unas 250), con cifras conocidas de una cooperativa de ejemplo para el nivel 2 | Mediana | Deja lista la decisión y el material; nada se despliega |
| **A1 — Niveles 1 y 2: guía y explicar** (D-01, D-06) | Puerto al modelo y modelo simulado; base de conocimiento generada y su prueba; panel en flujo; contexto de pantalla; enlaces verificados y fuentes; ejecutor «como el usuario» y lista cerrada de lecturas; publicación de la consulta en `TablaDeInforme`; «Explícame este informe» y «Explícame este estado de cuenta»; resumen de informes grandes; **enmascaramiento siempre encendido**; calificación; medición, topes y parámetros; módulo `AST`, permisos, aceptación; pantallas de consumo; auditoría | Grande (se parte en A1a guía y A1b explicar, que salen seguidas) | Responde «cómo se hace» en cualquier pantalla y explica informes y estados de cuenta con los permisos del usuario |
| **A2 — Errores y soporte** | Explicación de errores con el catálogo; `pasar_a_soporte` (caso de la 040 si existe; si no, correo por el remitente actual); lista de guías que faltan a partir de las malas calificaciones | Mediana | Cierra el circuito: lo que el asistente no resuelve llega a una persona con el contexto |
| **A3 — Nivel 3: preparar** | Tarjetas de navegación con filtros; formularios precargados y borradores donde el módulo ya los tiene; `validar_sin_guardar` | Mediana | Ahorra pasos sin que el asistente ejecute nada |

Orden: A0 → A1a → A1b → un mes de uso en una cooperativa, con medición → A2 → A3. Al cierre de ese mes se revisa, con
el consumo y las calificaciones reales, si el modelo elegido alcanza o conviene subir a uno más capaz en alguna
cooperativa.

**Requisitos previos de A1** que no son código: la revisión jurídica de A0 (el nivel 2 envía cifras de informes desde
el primer día) y el conjunto de pruebas de todos los módulos por encima del umbral.

**Relación con la 040**: ninguna dependencia. Si la 040 existe, «Pasar a soporte» abre un caso con la conversación
adjunta; si no, envía un correo. El molde `PanelLateral` lo crea la primera que llegue.

### 9.1 Riesgos

| Riesgo | Qué se hace |
|---|---|
| Respuestas equivocadas que el usuario toma por ciertas | Fuente siempre visible, enlaces verificados, aviso permanente, conjunto de pruebas con umbral, calificación |
| **El modelo económico responde flojo** en preguntas que cruzan varias pantallas o en la lectura de informes | El umbral del conjunto de pruebas decide si se publica; toda cifra citada se verifica contra lo leído; el modelo es un dato: se sube a uno más capaz por cooperativa sin tocar código (unos US$22 o US$43 al mes en uso medio) |
| **Todos los módulos y dos niveles en la primera entrega**: más superficie que probar antes de salir | A0 crece (unas 250 preguntas de prueba); A1 se parte en dos; el módulo se enciende cooperativa por cooperativa |
| El costo se dispara (uso, un error de programación, un bucle) | Cuatro topes en cascada (§5), tope de vueltas y de tamaño, medición diaria por cooperativa |
| Datos personales hacia el proveedor | Nivel 2 enmascara **siempre**; aceptación previa de la cooperativa; retención estándar del proveedor (hasta 30 días, sin entrenar); revisión jurídica antes de A1 |
| El manual queda corto o desactualizado | La base viaja con la versión y la prueba falla si se desfasa; las malas calificaciones alimentan la lista de guías por escribir |
| El flujo de respuesta se corta en algún intermediario (proxy, túnel) | Se prueba en QA por la misma ruta de red de producción; la respuesta queda guardada y el panel la recupera |
| Las llamadas «como el usuario» chocan con el límite por dirección de red | Se verifican los limitadores para el tráfico interno; marca de origen firmada por el propio proceso |
| El proveedor cambia precios, límites o retira un modelo | Modelo y tarifa son datos con vigencia; el puerto aísla el SDK; el conjunto de pruebas se corre antes de cambiar de modelo |
| El proveedor no responde | El ERP no depende del asistente: el panel avisa y ofrece manual y soporte |
| Peso de la descarga de WebAssembly | El panel se carga al abrirlo; se mide antes de sumar un paquete de componentes |
| Disco y memoria del equipo de desarrollo | La construcción sigue la regla vigente: compilar por proyecto, pruebas de integración una vez al final |

## 10. Decisiones del dueño

Tomadas por formulario el 2026-12-21 (D-01, D-02) y el 2026-12-22 (las demás). La columna «Recomendación» dice qué
proponía la investigación cuando el dueño eligió otra cosa. Cifras de `research.md` §7, con holgura de ±50 % hasta
medir.

| # | Decisión | Elegido por el dueño | Recomendación | Consecuencia en el plan |
|---|---|---|---|---|
| **D-01** | Nivel inicial | **Niveles 1 y 2 juntos** | Empezar sólo con el nivel 1 | A1 trae guía y explicar (§9); la revisión jurídica y el enmascaramiento pasan a ser requisito de la primera entrega |
| **D-02** | Modelo | **Claude Haiku 5.5 desde el inicio** | Piloto con Opus 5.6 y elegir con las pruebas | Cerca de US$1,2 al mes por cooperativa de uso medio; el riesgo es de calidad, no de costo (§9.1); el modelo sigue siendo un dato |
| **D-03** | Quién paga | **Incluido en el servicio, con tope mensual de US$5 por cooperativa** | La misma | `Asistente.TopeMensualUsd` = 5 (unas 2.700 preguntas); el precio definitivo se decide con lo medido |
| **D-04** | Datos personales en el nivel 2 | **Enmascarar siempre** | La misma | Sin parámetro para apagarlo en la primera versión (§3.6) |
| **D-05** | Conversaciones | **El texto se guarda 90 días** | La misma | `Asistente.RetencionEnDias` = 90; después queda la estadística |
| **D-06** | Cobertura del piloto | **Todos los módulos** | Contabilidad, Cartera y Recaudo primero | A0 marca recetas y escribe preguntas de prueba de todos los módulos; se retira la entrega de «cobertura» |
| **D-07** | Acuerdo con el proveedor del modelo | **Retención estándar**: hasta 30 días, sin uso para entrenar | La misma | Se puede empezar sin gestión comercial; el texto de aceptación lo revisa el asesor jurídico |

**Lo que sigue esperando al dueño**: la orden de construir (y de unir este PR), la revisión jurídica del texto de
aceptación, y decir en qué cooperativa se enciende primero.

Opciones que se descartaron, para la memoria: empezar sólo con el nivel 1; Opus 5.6 (≈ US$43 al mes por cooperativa de
uso medio) o Sonnet 5.6 (≈ US$22); cobrar el asistente como módulo aparte o trasladar el consumo; dejar que cada
cooperativa apague el enmascaramiento; guardar el texto 30 días o no guardarlo; empezar por tres módulos; pedir la
modalidad sin retención al proveedor del modelo.
