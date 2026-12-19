# Tareas — 036, Estándar de interfaz

**Entrada**: [spec.md](spec.md), [plan.md](plan.md), [research.md](research.md) (lo cierra la etapa 0), [contracts/](contracts/).

Decisiones cerradas por el dueño el 2026-12-12 (D-01 a D-05 de `spec.md`): las 10 ventanas y su orden; Syncfusion por defecto y, en dinero y líneas,
sólo si iguala a lo actual; las ventanas conservan su distribución; conviven detrás de un interruptor por cooperativa y por usuario; Caja, Punto de venta
y Nueva factura se construyen ya, apagadas, y encenderlas es decisión suya (D-05, cambiada por el dueño el 2026-12-17).

**Numeración**: por etapa. `T00x` apertura, `T01x`–`T02x` etapa 0, `T1xx` etapa 1, `T2xx` etapa 2, `T3xx` etapa 3, `T4xx` etapa 4. `[P]` = se puede hacer
en paralelo con sus vecinas (archivos distintos, sin dependencia). `[US#]` = la historia de `spec.md` (US1 = etapa 0 … US5 = etapa 4).

**Cómo se trabaja** (restricción del equipo del dueño): máximo dos procesos compilando, una suite a la vez y `-m:1`. Mientras se trabaja sólo se compila
por proyecto; las suites sin contenedores se corren al cerrar cada etapa y lo que usa contenedores, una sola vez al final de la etapa.

**Entrega**: un PR por etapa hacia `develop`. Ninguno se integra sin autorización del dueño. Nada se despliega.

Las rutas `Pages/…` y `Components/…` son relativas a `src/Presentation/IngenIA365ERP.Shared/`.

---

## Apertura

- [x] T001 Alinear la rama con `origin/develop` (`56152070c`) y leer el plan aprobado, `CLAUDE.md`, `.specify/memory/constitution.md`,
      `docs/manual/teclado-y-atajos.md` y `docs/manual/indicador-de-carga.md`.
- [x] T002 `specs/036-estandar-de-interfaz/spec.md` con las cinco decisiones como cerradas y `checklists/requirements.md`.
- [x] T003 `specs/036-estandar-de-interfaz/plan.md` con las etapas, la tabla del estándar, las medidas fijas, los cinco moldes y las 10 ventanas con sus rutas.
- [x] T004 `specs/036-estandar-de-interfaz/tasks.md` (este archivo) y el bloque de spec-kit de `CLAUDE.md` apuntando a la 036.
- [x] T005 [P] `specs/036-estandar-de-interfaz/contracts/recorridos.md`: qué comprueba el recorrido de cada ventana (flujo, guion de teclado, capturas).
- [x] T006 [P] `specs/036-estandar-de-interfaz/contracts/estandar.md`: la tabla del estándar y las medidas fijas, cerradas con lo que dé la etapa 0.

---

## Etapa 0 — Prueba medida (US1, P1)

**Meta**: cerrar con números las tres dudas del estándar y el diseño del hospedaje de las pruebas de navegador.

**Regla de decisión** (D-02): Syncfusion gana si iguala a lo actual: tolerancia del 10 % en tiempo, cero teclas perdidas, los mismos casos. Si no, se queda
el componente propio dentro del kit, con el mismo aspecto. Si una medición contradice el plan, se aplica la regla, se escribe y se sigue.

**Hecho cuando**: `research.md` tiene la tabla con los resultados y el estándar de la sección 3 del plan queda cerrado.

El código de la prueba vive en una rama aparte (`claude/036-etapa0-prueba-medida`) y **no se integra**; sólo sus resultados.

- [x] T010 [US1] Banco de pruebas: una aplicación WebAssembly mínima fuera de la solución (`tools/experimentos/036-etapa0/`) que carga
      `IngenIA365ERP.Shared` con sus estilos, `teclado.js` y `pos.js`, Syncfusion 33.2.8 con cultura `es-CO`, y un conductor de Playwright que mide en el
      mismo equipo las dos variantes de cada caso (publicación `Release`, como en producción).
      **Hecho de otra forma**: en vez de una aplicación mínima aparte, las dos variantes se montaron como páginas de prueba dentro de la aplicación real
      (`Pages/Experimento`, `Components/Experimento`) y se midieron con el producto completo de la etapa 1: así corren con la capa de teclado, los
      estilos y las consultas al servidor de verdad. Ese código vive sólo en la rama de la prueba.
- [x] T011 [US1] Campo de dinero: `SfNumericTextBox` (`es-CO`) frente a `Components/Comunes/CampoDeValor.razor` con los casos de
      `tests/IngenIA365ERP.Shared.Tests/Pagos/LecturaDeValorTests.cs` («50000», «50.000», «50 000», pegar un valor, ráfaga del lector que cae en el campo):
      valor leído, texto mostrado, tiempo por tecla, contrato de teclado (Enter avanza, F1, selección al entrar).
- [x] T012 [US1] Líneas de documento, compras: la grilla editable de `SfGrid` frente a `Components/Compras/LineasDeCompra.razor`: 30 líneas con teclado y 30
      con lector; tiempo por tecla (p50, p95, máximo), tiempo total y teclas perdidas.
- [x] T013 [US1] Líneas de documento, comprobante: la grilla editable de `SfGrid` frente a `Components/Contabilidad/LineasDeComprobante.razor`: 30 líneas con
      teclado; las mismas medidas.
- [x] T014 [US1] Tablas pequeñas: abrir un diálogo con cinco `SfGrid` frente a cinco tablas simples con la forma de los de
      `Pages/Cartera/EstadoDeCuentaDeLaPersona.razor`; tiempo hasta pintado, repetido.
- [x] T015 [US1] Hospedaje: comprobar en la documentación y en el paquete si `WebApplicationFactory` de .NET 10 admite Kestrel (puerto real), cómo se sirve
      `src/Presentation/IngenIA365ERP.Web` al navegador con la API en el mismo origen, y levantar el producto completo una vez con una cooperativa sembrada.
- [x] T016 [US1] Capturas: comprobar en la documentación de Playwright para .NET si trae comparación de capturas; si no, definir el ayudante propio
      (tamaño fijo, animaciones apagadas, tolerancia).
- [x] T017 [US1] `specs/036-estandar-de-interfaz/research.md`: la tabla con los números, la decisión de cada duda según D-02, el estándar cerrado y el
      diseño del hospedaje y de las capturas. Copiar el estándar cerrado a `plan.md` y `contracts/estandar.md` (T006).
- [x] T018 [US1] PR de la etapa 0 hacia `develop` con los artefactos de la feature; nota de estado en la carpeta compartida (`036-estado.md`).

---

## Etapa 1 — Red de seguridad (US2, P1)

**Meta**: un recorrido automático por cada ventana del piloto, grabado contra la versión actual sin tocarla.

**Hecho cuando**: los 10 recorridos pasan tres veces seguidas sobre la versión actual.

**Riesgo para producción**: ninguno; no se toca código de la aplicación.

### Cimientos

- [x] T100 [US2] Proyecto `tests/IngenIA365ERP.Navegador.Tests/IngenIA365ERP.Navegador.Tests.csproj` (xUnit, `Microsoft.Playwright`, referencia a
      `tests/IngenIA365ERP.API.IntegrationTests` para la fixture y la siembra); agregarlo a `IngenIA365ERP.slnx` y **no** a `IngenIA365ERP.CI.slnf`.
- [x] T101 [US2] `Infraestructura/ProductoCompleto.cs`: levanta la API con Kestrel sobre los contenedores de `CentralIdentityApiFixture`, el sitio
      `IngenIA365ERP.Web` y el mismo origen para el navegador, según el diseño de `research.md`; un solo host por corrida (colección de xUnit).
- [x] T102 [US2] `Infraestructura/Sesion.cs`: ingreso por la pantalla con usuario, contraseña y segundo factor (TOTP), elección de cooperativa, y la sesión
      guardada para no repetir el ingreso en cada recorrido. *(Hecho sin guardar la sesión: cada recorrido entra con su propio usuario, unos
      cinco segundos, y así no depende de otro.)*
- [x] T103 [US2] `Infraestructura/Capturas.cs`: captura en tamaño fijo (1366×768), animaciones apagadas, cursor oculto, zonas cambiantes enmascaradas;
      comparación con tolerancia definida; referencias en `Capturas/`; regenerar sólo con `NAVEGADOR_ESCRIBIR_CAPTURAS=1`.
- [x] T104 [US2] `Infraestructura/Teclado.cs`: Enter, teclas F y la ráfaga del lector (caracteres con menos de 30 ms entre uno y otro, terminada en Enter).
- [x] T105 [US2] `Siembra/CooperativasDelPiloto.cs` (cuatro cooperativas: comercial, caja, sesiones y contable, cada una sembrada una vez por corrida): una cooperativa con todo lo que piden las 10 ventanas —usuario con segundo factor, personas, productos
      con existencias, plan de cuentas y período abierto, líneas y un crédito desembolsado, caja de recaudo, punto de venta y resolución de facturación—,
      armada con los ayudantes de `API.IntegrationTests`.

### Los 10 recorridos (cada uno: flujo completo, guion de teclado, capturas)

- [x] T110 [P] [US2] `Recorridos/PersonasRecorrido.cs` — `/maestros/personas`: buscar, crear una persona en el diálogo, editarla y verla en la lista.
- [x] T111 [P] [US2] `Recorridos/ProductosRecorrido.cs` — `/inventario/productos` y `/inventario/productos/{id}`: buscar, abrir la ficha, cambiar un dato y guardar.
- [x] T112 [P] [US2] `Recorridos/EstadoDeCuentaRecorrido.cs` — `/cartera/estado-de-cuenta`: buscar la persona, ver sus productos y abrir los detalles.
- [x] T113 [P] [US2] `Recorridos/SesionesDeCajaRecorrido.cs` — `/recaudo/sesiones` y `/recaudo/sesiones/{id}/cierre`: abrir caja, ver la sesión y cerrarla con arqueo.
- [x] T114 [P] [US2] `Recorridos/ComprasRecorrido.cs` — `/compras/compra-directa` y `/compras/facturas-proveedor/nueva`: proveedor, líneas con teclado y con
      lector, guardar y confirmar.
- [x] T115 [P] [US2] `Recorridos/ComprobanteRecorrido.cs` — `/contabilidad/comprobantes` y `/contabilidad/comprobantes/nuevo`: digitar un comprobante
      cuadrado con las teclas (F3, F6, F9, F10) y verlo en la lista.
- [x] T116 [P] [US2] `Recorridos/SolicitudDeCreditoRecorrido.cs` — `/cartera/solicitudes/nueva` y `/cartera/solicitudes/{id}`: radicar una solicitud y abrir su detalle.
- [x] T117 [P] [US2] `Recorridos/NuevaFacturaRecorrido.cs` — `/ventas/facturas/nueva`: cliente (F4), líneas con teclado y lector, medios de pago (F10) y confirmar.
- [x] T118 [P] [US2] `Recorridos/PuntoDeVentaRecorrido.cs` — `/pos`: abrir caja, leer productos con el lector, F3 cantidad, F10 cobrar y Enter para la venta siguiente.
- [x] T119 [P] [US2] `Recorridos/CajaDeRecaudoRecorrido.cs` — `/recaudo/caja`: F2 buscar la persona, agregar lo exigible (F4), medios (F10), confirmar y recibo.

### Pruebas de componente y CI

- [x] T120 [P] [US2] bUnit en `tests/IngenIA365ERP.Shared.Tests/IngenIA365ERP.Shared.Tests.csproj` y `Componentes/CampoDeValorTests.cs`: una prueba que
      pinta un componente real y deja el molde para las del kit.
- [x] T121 [US2] `.github/workflows/navegador-nightly.yml`: cada noche y a mano (`workflow_dispatch`), con `load-nightly.yml` como precedente; instala
      Chromium, corre los recorridos, publica capturas y trazas como artefactos. No se toca `ci.yml`.
- [x] T122 [US2] `specs/036-estandar-de-interfaz/quickstart.md`: cómo correr los recorridos en local, regenerar capturas y leer un fallo.
- [x] T123 [US2] Cierre: los 10 recorridos tres veces seguidas en verde; suites sin contenedores; PR de la etapa 1 hacia `develop`; nota de estado.
- [ ] T124 [US2] **Pendiente del dueño** (fuera del repositorio): la regla de caché de Cloudflare para `/_framework` y `/_content`.

---

## Etapa 2 — Contexto para los agentes (US3, P2)

**Meta**: que quien construya una pantalla encuentre la regla, reciba el aviso al guardar y no pueda volver al camino viejo.

**Hecho cuando** (plan): un agente sin contexto previo crea una pantalla de prueba y las pruebas la aceptan sin corrección manual.

**Hecho cuando** (esta sesión, antes de que exista el kit): las suites sin contenedores pasan y `CLAUDE.md` raíz pesa menos de 15 KB sin perder contenido
(todo lo retirado está en `docs/` y enlazado). La comprobación con un agente sin contexto se repite al cerrar la etapa 3 (T325).

**Riesgo para producción**: ninguno.

### Guías

- [x] T200 [US3] `docs/historia/`: mover ahí, por feature y sin cambiar el texto, la historia que hoy vive en `CLAUDE.md` (stack, cada feature, totales);
      índice en `docs/historia/README.md` y enlace desde `docs/INDICE-DOCUMENTACION.md`. Comprobar con un guion que no se perdió ninguna línea.
- [x] T201 [US3] `CLAUDE.md` raíz a menos de 15 KB: principios, mapa de carpetas, comandos y enlaces a `docs/historia/`; conserva el bloque de spec-kit.
- [x] T202 [US3] `src/Presentation/IngenIA365ERP.Shared/CLAUDE.md`: la tabla del estándar cerrada por la etapa 0, las medidas fijas, los moldes, el contrato
      de teclado y el indicador de carga.
- [x] T203 [P] [US3] `CLAUDE.md` por módulo donde aporte (pantallas de Recaudo, Pos y Ventas, Contabilidad, Cartera, Compras; `tests/`): las reglas que hoy
      están enterradas en la guía raíz y que sólo importan al trabajar ahí.
- [x] T204 [P] [US3] `docs/manual/estandar-de-interfaz.md`: un ejemplo por componente y por molde de pantalla; enlazado desde el índice.
- [x] T205 [P] [US3] `.claude/skills/pantalla-nueva/SKILL.md`: elegir el molde, usar el kit, correr la revisión.

### Revisión al guardar

- [x] T210 [US3] `tools/scripts/revisar-pantalla.mjs` (Node, sin dependencias; el plan decía `.py` o `.ps1`): lee un `.razor` y dice, línea por línea, qué componente del kit va en vez de lo
      encontrado (tabla, campo, lista o botón directo; Syncfusion sin kit; ancho, tamaño de página o estilo escrito; más de 400 líneas). Lee la misma tabla
      «necesidad → componente → existe» que las pruebas.
- [x] T211 [US3] `.claude/settings.json` (configuración compartida): gancho `PostToolUse` sobre `Edit|Write` de archivos `.razor` que corre T210 y devuelve
      el resultado al agente.

### Pruebas de arquitectura (con lista de pendientes que sólo encoge)

Cada una guarda su lista en `tests/IngenIA365ERP.Architecture.Tests/Principles/Pendientes/` con la **cuenta de hoy por archivo**. Falla si un archivo
**sube** su cuenta, si aparece un archivo nuevo que incumple, o si la lista trae una entrada que ya no hace falta (para que encoja de verdad).

- [x] T220 [US3] `tests/IngenIA365ERP.Architecture.Tests/Helpers/EstandarDeInterfaz.cs`: la tabla «necesidad → componente del kit → motor → existe» y el
      contador de incumplimientos por archivo, compartidos por las tres pruebas y por T210.
- [x] T221 [US3] `Principles/LasPantallasUsanElKit.cs` + `Pendientes/LasPantallasUsanElKit.txt`: `<table>`, `<input>`, `<select>`, `<textarea>`,
      `<button>` directos y `Sf*` sin pasar por el kit.
- [x] T222 [P] [US3] `Principles/LasPantallasNoPasanDeSuTamano.cs` + `Pendientes/LasPantallasNoPasanDeSuTamano.txt`: 400 líneas por `.razor`; las que hoy
      pasan quedan con su tamaño de hoy como techo.
- [x] T223 [P] [US3] `Principles/LasMedidasLasPoneElKit.cs` + `Pendientes/LasMedidasLasPoneElKit.txt`: `Width=`, `Height=`, `PageSize=`, `style=` y
      clases de botón escritas en la pantalla.
- [x] T224 [US3] Comprobar que `LosCamposConTeclasPropiasLoDicen`, `LasPantallasDeCobroSonAgiles`, `LosEventosDeSyncfusionVanEnSuComponente` y
      `LasComprasNoUsanElCampoNumericoDelNavegador` siguen iguales y en verde.
- [x] T225 [US3] Cierre: suites sin contenedores (Domain, Application, Architecture, Shared), peso de `CLAUDE.md`, PR de la etapa 2 hacia `develop` y
      nota de estado. *(PR #483, integrado el 2026-12-13 con su CI en verde: Architecture 998, Domain 3.432, Application 10.054 y Shared 880; `CLAUDE.md`,
      13.068 bytes de 15.360. La nota de estado es su descripción, con lo que queda para el dueño.)*

### Cuándo entran en vigor (el kit nace en la etapa 3)

| Momento | Qué exige cada prueba |
|---|---|
| **Etapa 2**, al integrarse | **Congela**: ningún archivo sube su cuenta, ninguna pantalla nueva nace con un elemento directo, con más de 400 líneas ni con medidas propias, y la lista no crece. Mientras el componente del kit no exista, una pantalla nueva puede usar el de Syncfusion que ese componente va a envolver (por ejemplo `SfGrid` hasta que exista `TablaDeDatos`). |
| **Etapa 3**, por componente (T310–T321) | Al crear cada componente del kit se marca «existe» en `EstandarDeInterfaz`. Desde ese cambio la prueba **exige el componente del kit** y deja de admitir el de Syncfusion directo en pantallas nuevas; las que ya lo usaban entran a la lista en ese mismo cambio, con su cuenta. |
| **Etapa 4**, por ventana (T41x–T45x) | Cada ventana migrada **sale de las tres listas**. Volver a incumplir rompe la prueba. |
| **Etapa 5** | Las listas se vacían por módulo. Una lista vacía se borra y la prueba queda sin excepción. |

---

## Etapa 3 — El kit sobre Syncfusion (US4, P2)

**Meta**: los componentes del estándar con las medidas ya puestas, y el catálogo vivo que el dueño aprueba.

**Hecho cuando**: el dueño aprueba el catálogo vivo y las pruebas del kit pasan.

**Riesgo para producción**: bajo. Lo único visible es el cambio de cultura, que se valida primero en QA.

- [x] T300 [US4] Cultura `es-CO` y textos de Syncfusion en español, una sola vez para la web y la app instalable
      (`src/Presentation/IngenIA365ERP.Web.Client/Program.cs`, `IngenIA365ERP.Web/Program.cs`, `IngenIA365ERP.App/MauiProgram.cs`), **en un PR aparte**,
      validado en QA con las capturas de la etapa 1. *(Por encargo fue en el PR de la etapa 3, en commits aislados; con el navegador en
      es-419 o en inglés la aplicación no arrancaba hasta cargar todos los datos de idioma. No obligó a regenerar capturas.)*
- [x] T301 [US4] `Components/Kit/` y sus estilos en `wwwroot/css/componentes.css` (medidas de `tokens.css`); `tests/IngenIA365ERP.Shared.Tests/Kit/`.
- [x] T310 [P] [US4] `Kit/TablaDeDatos.razor` sobre `SfGrid`: paginar, ordenar, filtrar, elegir columnas; tamaño de página único y recordado por usuario;
      indicador de carga puesto.
- [x] T311 [P] [US4] `Kit/TablaDeDetalle.razor`: el motor que cerró la etapa 0 (`research.md` §3): tabla propia con los estilos de la grilla.
- [x] T312 [P] [US4] `Kit/LineasDeDocumento.razor`: el motor que cerró la etapa 0 (`research.md` §2): la tabla de líneas propia de hoy; mismo recorrido de Enter y Tab y lector.
- [x] T313 [P] [US4] `Kit/ArbolDeDatos.razor` sobre `SfTreeGrid`.
- [x] T314 [P] [US4] `Kit/Dialogo.razor` sobre `SfDialog`, tamaños S 560, M 720, L 900, XL 1.100 y Completo.
- [x] T315 [P] [US4] `Kit/Pestanas.razor` sobre `SfTab`.
- [x] T316 [P] [US4] `Kit/CampoTexto.razor` y `Kit/CampoNota.razor` sobre `SfTextBox`.
- [x] T317 [P] [US4] `Kit/CampoDinero.razor` y `Kit/CampoCantidad.razor`: el motor que cerró la etapa 0 (`research.md` §1): `CampoDeValor` con `LecturaDeValor`.
- [x] T318 [P] [US4] `Kit/CampoFecha.razor` y `Kit/RangoDeFechas.razor` sobre `SfDatePicker` y `SfDateRangePicker`.
- [x] T319 [P] [US4] `Kit/CampoLista.razor` (`SfDropDownList`) y `Kit/SelectorDeCatalogo.razor` (`SfComboBox` con búsqueda en el servidor).
- [x] T320 [P] [US4] `Kit/CampoCasilla.razor`, `Kit/CampoInterruptor.razor` (`SfCheckBox`, `SfSwitch`); `SeleccionMultiple` pasa al kit.
- [x] T321 [P] [US4] `Kit/Boton.razor` y `Kit/BarraDeAcciones.razor` (`SfButton`, `SfToolbar`): cuatro variantes, dos tamaños.
- [x] T322 [US4] Cada componente: contrato de teclado (F1, Enter avanza, selección al entrar), estado de espera y de error, prueba de bUnit, y su marca
      «existe» en `EstandarDeInterfaz` (entra en vigor la exigencia de la etapa 2 para ese componente).
- [x] T323 [US4] Catálogo vivo `Pages/Dev/Kit.razor` (`/dev/kit`, sólo fuera de producción): cada componente en cada estado; capturas de referencia.
- [x] T324 [US4] Las cinco plantillas de molde en `docs/manual/estandar-de-interfaz.md` y en la habilidad «pantalla nueva».
- [x] T325 [US4] Ajustar `LosCamposConTeclasPropiasLoDicen`, `LasPantallasDeCobroSonAgiles` y `LosEventosDeSyncfusionVanEnSuComponente` para que reconozcan
      el kit; repetir la comprobación de la etapa 2 con un agente sin contexto previo.
- [ ] T326 [US4] Cierre: aprobación del catálogo por el dueño; PR de la etapa 3. *(PR abierto; falta la aprobación del dueño.)*

---

## Etapa 4 — Las 10 ventanas (US5, P3) — no en esta sesión

**Meta**: cada ventana del piloto pasa al kit, partida en piezas, detrás del interruptor.

**Hecho cuando**, por ventana: el recorrido y el guion de teclado pasan igual que antes; digitar no es más lento (tolerancia del 10 %); no queda ninguna
tabla, campo, lista ni botón directo; ningún archivo pasa de 400 líneas; el dueño firma la lista de aprobación.

Cada ventana sigue los mismos cinco pasos: (1) grabar la base —el recorrido de la etapa 1 en verde—; (2) partir sin cambiar nada —la lógica a una clase de
estado, el dibujo en piezas de menos de 400 líneas, capturas idénticas; se despliega solo—; (3) versión nueva con el kit sobre la misma lógica y detrás del
interruptor; (4) validación: QA → PRUEBAS COOFLOPAL en producción → el usuario del dueño en la cooperativa real → todos; (5) retiro de la versión anterior
a los 10 días hábiles sin regresos.

- [x] T400 [US5] El interruptor por cooperativa y por usuario sobre los parámetros y las preferencias que ya existen (`Services/`), sin migración; si la
      necesitara, se detiene y se pregunta. Componente que elige la versión de la ventana. *(PR #503, integrado el 2026-12-14 con su CI en verde, sin
      migración. Lo prueba `VentanasNuevasTests` contra PostgreSQL, por cooperativa y por usuario. El componente es `VersionDeLaVentana`.)*
- [x] T401 [US5] Lista de aprobación por ventana (`specs/036-estandar-de-interfaz/aprobacion/`). *(Una por ventana y un README con cómo se llena.)*

**Ola 1 (18/01 – 29/01)**

- [x] T410 [US5] Personas — partir `Pages/Maestros/Personas.razor` y `Components/Personas/PersonaDialog.razor` (pasos 1 y 2). *(La lógica pasó a
      `EstadoDeLaListaDePersonas` y `EstadoDelDialogoDePersona`; el dibujo se queda en su archivo, porque moverlo a uno nuevo lo haría `NUEVO` en
      las listas de pendientes. Capturas idénticas.)*
- [x] T411 [US5] Personas — versión con el kit detrás del interruptor (paso 3); sale de las listas de pendientes. *(`Components/Personas/
      PersonasConElKit/` sobre las mismas clases de estado; recorrido propio, `PersonasConElKitRecorrido`, con las mismas teclas; digitar,
      68 % del tiempo de hoy por tecla y a lo más 105 % por paso. `Personas.razor` sale de las listas con el retiro de la versión de hoy
      (T412), como Productos. Ver `aprobacion/personas.md`.)*
- [ ] T412 [US5] Personas — validación y retiro de la anterior (pasos 4 y 5).
- [x] T415 [US5] Productos — partir `Pages/Inventario/Productos.razor` y `ProductoDetalle.razor`. *(#493: la lógica pasó a
      `EstadoDeLaListaDeProductos` y `EstadoDeLaFichaDeProducto`. Capturas idénticas.)*
- [x] T416 [US5] Productos — versión con el kit detrás del interruptor. *(`Components/Inventario/ProductosConElKit/` sobre las mismas
      clases de estado; la página elige con `VersionDeLaVentana`. Recorrido propio, `ProductosConElKitRecorrido`, con las mismas teclas;
      digitar, 96 % del tiempo de hoy por tecla y a lo más 104 % por paso, mediana de 3 corridas. Ver `aprobacion/productos.md`.)*
- [ ] T417 [US5] Productos — validación y retiro.

**Ola 2 (25/01 – 05/02)**

- [x] T420 [US5] Estado de cuenta — partir `Pages/Cartera/EstadoDeCuentaDeLaPersona.razor` (13 tablas, 5 diálogos). *(La lógica pasó a
      `Components/Cartera/`: `EstadoDeLaVentanaEstadoDeCuenta`, `DetalleDelProductoElegido`, `SimulacionDeCancelacion` e
      `ImpresosDelEstadoDeCuenta`. El dibujo se queda en su archivo, como en Personas y Productos. Capturas idénticas.)*
- [x] T421 [US5] Estado de cuenta — versión con el kit detrás del interruptor. *(`Components/Cartera/EstadoDeCuentaConElKit/` sobre las mismas
      clases de estado; recorrido propio, `EstadoDeCuentaConElKitRecorrido`, con las mismas teclas. Digitar, 101 % del tiempo de hoy por tecla;
      F8 y Ctrl+Alt+S abren unos 25 ms más tarde y pasan de 110 %: lo decide el dueño en T422. Ver `aprobacion/estado-de-cuenta.md`.)*
- [ ] T422 [US5] Estado de cuenta — validación y retiro.
- [x] T425 [US5] Sesiones de caja y cierre — partir `Pages/Recaudo/Sesiones.razor` y `CierreDeCaja.razor`. *(La lógica pasó a
      `Components/Recaudo/`: `EstadoDeMiCaja` con sus piezas `MovimientoDeMiCaja`, `RecepcionDeEntrega` y `ReclasificacionDeMedio`, y
      `EstadoDelCierreDeCaja`. Las dos pantallas quedan por debajo de 400 líneas. Recorrido nuevo, `VentanasDeMiCajaRecorrido`, grabado antes
      de partir: las ventanas y los modos del arqueo que el recorrido de la etapa 1 no abre. Capturas idénticas.)*
- [x] T426 [US5] Sesiones de caja y cierre — versión con el kit detrás del interruptor. *(`Components/Recaudo/SesionesDeCajaConElKit/` sobre las
      mismas clases de estado. Dos recorridos propios: uno cierra y abre la caja en el servidor, el otro comprueba lo que se manda con respuestas
      simuladas. Digitar, 96 % por tecla; cuatro pasos pasan de 110 %, y el mayor es «Reclasificar un medio», que abre unos 55 ms más tarde: lo decide el dueño en T427. Ver
      `aprobacion/sesiones-de-caja.md`.)*
- [ ] T427 [US5] Sesiones de caja y cierre — validación y retiro.

**Ola 3 (01/02 – 12/02)**

- [x] T430 [US5] Compras — partir `Pages/Compras/CompraDirecta.razor` y `FacturaProveedor.razor`. *(La lógica pasó a `Components/Compras/`:
      `EstadoDeLaCompraDirecta`, y `EstadoDeLaFacturaDeProveedor` con sus piezas `RecepcionesDeLaFactura`, `ConfirmacionDeLaFactura`,
      `MotivoDeLaFactura` y `EventosRadianDeLaFactura`. Recorrido nuevo, `VentanasDeComprasRecorrido`, grabado antes de partir. La factura queda
      en 455 líneas, sólo con el dibujo de hoy, como el Estado de cuenta. Capturas idénticas.)*
- [x] T431 [US5] Compras — versión con el kit detrás del interruptor. *(`Components/Compras/ComprasConElKit/` sobre las mismas clases de estado; un
      interruptor, `compras`, para las dos pantallas. Los recorridos de Compras pasan con las dos versiones. Digitar, 101 % por tecla. El Enter en
      una factura de 30 líneas tardaba el doble; con las líneas livianas (2026-12-16, otro PR) quedó en 71 % del de hoy. Algunos pasos cortos siguen
      por encima de 110 %: lo decide el dueño en T432. Ver `aprobacion/compras.md`.)*
- [ ] T432 [US5] Compras — validación y retiro.
- [x] T435 [US5] Comprobante — partir `Pages/Contabilidad/Comprobantes.razor`, `Comprobante.razor` y `Components/Contabilidad/LineasDeComprobante.razor`.
      *(La lógica pasó a `Components/Contabilidad/`: `EstadoDelComprobante` con `GuardadoDelBorrador`, `AccionesDelComprobante`, `MemoriaDelComprobante` y
      `LegalizacionDeEgreso`; `EstadoDeLasLineas` con `SeleccionDeLineas`, `FocoDeLasLineas`, `BusquedaEnLasLineas` y `SaldosDeLasLineas`; y
      `EstadoDeLaListaDeComprobantes`. Las tres quedan por debajo de 400 líneas. Recorrido nuevo, `VentanasDelComprobanteRecorrido`, grabado antes de
      partir. Capturas idénticas.)*
- [x] T436 [US5] Comprobante — versión con el kit detrás del interruptor. *(`Components/Contabilidad/ComprobanteConElKit/` sobre las mismas clases de
      estado; un interruptor, `comprobante-contable`, para el comprobante y la lista. Los recorridos corren con las dos versiones. Con 30 líneas, un
      Enter tarda cerca de la mitad; con tres, igual en total, con dos pasos por encima de 110 %, 10 y 17 ms más (con `CampoListaDeLinea`, 2026-12-17): lo decide el dueño en T437. Ver
      `aprobacion/comprobante.md`.)*
- [ ] T437 [US5] Comprobante — validación y retiro.
- [x] T440 [US5] Solicitud de crédito — partir `Pages/Cartera/SolicitudNueva.razor` y `SolicitudDetalle.razor`. *(La lógica pasó a
      `Components/Cartera/`: `EstadoDeLaSolicitudNueva` y `EstadoDelExpedienteDeSolicitud`. Las dos quedan por debajo de 400 líneas. Recorrido nuevo,
      `VentanasDeLaSolicitudRecorrido`, grabado antes de partir. Capturas idénticas.)*
- [x] T441 [US5] Solicitud de crédito — versión con el kit detrás del interruptor. *(`Components/Cartera/SolicitudConElKit/` sobre las mismas clases de
      estado; un interruptor, `solicitud-de-credito`, para la solicitud, la corrección y el expediente. Antes se partieron el simulador, las recogidas, las
      garantías y los documentos para firma. Los recorridos corren con las dos versiones, y hay uno nuevo, `RecogidasYGarantiasRecorrido`. Tiempos y lo que
      cambia a propósito, en `aprobacion/solicitud-de-credito.md`.)*
- [ ] T442 [US5] Solicitud de crédito — validación y retiro.

**Ola 4 (se construye desde el 2026-12-17, apagada; encenderla es decisión del dueño, D-05)**

- [x] T445 [US5] Nueva factura — partir `Pages/Ventas/NuevaFactura.razor`. *(De 1.060 a 352 líneas. La lógica pasó a `Components/Ventas/`:
      `EstadoDeLaFacturaDeVenta` y sus cuatro piezas. Recorrido nuevo, `CobroDeLaFacturaRecorrido`, grabado antes de partir. Capturas y peticiones
      idénticas.)*
- [x] T446 [US5] Nueva factura — versión con el kit detrás del interruptor. *(`Components/Ventas/FacturaConElKit/`, apagada. El cobro con el kit,
      `Components/Pagos/CobroConElKit/`, es de las tres ventanas. Dos Enter casi juntos no confirman. Tiempos en la lista.)*
- [ ] T447 [US5] Nueva factura — validación y retiro.
- [x] T450 [US5] Punto de venta — partir `Pages/Pos/PuntoDeVenta.razor`. *(De 1.563 a 386 líneas. La lógica pasó a `Components/Pos/`:
      `EstadoDelPuntoDeVenta` y sus seis piezas. Recorrido nuevo, `CobroDelPuntoDeVentaRecorrido`, grabado antes de partir. Capturas y peticiones
      idénticas.)*
- [x] T451 [US5] Punto de venta — versión con el kit detrás del interruptor. *(`Components/Pos/PuntoDeVentaConElKit/`, apagada, con el cobro de la
      factura. Antes se partieron la aprobación, la campana, las pendientes y la reimpresión. `CampoDeLectura` nuevo en el kit. Tiempos en la lista.)*
- [ ] T452 [US5] Punto de venta — validación y retiro.
- [x] T455 [US5] Caja de Recaudo — partir `Pages/Recaudo/Caja.razor`. *(De 1.780 a 394 líneas. La lógica pasó a `Components/Recaudo/`:
      `EstadoDeLaCaja` y sus ocho piezas. Recorrido nuevo, `CobroDeLaCajaRecorrido`, grabado antes de partir. Capturas y peticiones idénticas.)*
- [x] T456 [US5] Caja de Recaudo — versión con el kit detrás del interruptor. *(`Components/Recaudo/CajaConElKit/`, apagada, con el cobro de la
      factura. El Enter que elige a quién efectúa el pago ya no confirma y la aprobación sale dentro del cobro. Tiempos en la lista.)*
- [ ] T457 [US5] Caja de Recaudo — validación y retiro.
- [ ] T460 [US5] Cierre del piloto: medición de arreglos que tocan pantallas frente a los 107 desde el 1/11; costo por pantalla para fechar la etapa 5.

---

## Dependencias

- La **etapa 0** va primero: cierra el estándar (T202, T311, T312, T317 dependen de `research.md`) y el diseño del hospedaje (T101, T103).
- La **etapa 1** y la **etapa 2** no dependen entre sí y pueden ir en paralelo después de la etapa 0; tocan archivos distintos.
- La **etapa 3** depende de la 2 (T220 es la tabla que el kit va marcando) y usa bUnit de la 1 (T120).
- La **etapa 4** depende de la 1 (cada ventana empieza con su recorrido en verde) y de la 3 (el kit). Dentro de la etapa 4 las olas van en orden; dentro de
  una ola, las ventanas son independientes.
- En cada ventana: partir → versión nueva → validación y retiro, en ese orden.

## Paralelo

- Etapa 1: T110 a T119 (un archivo por recorrido) después de T100–T105; T120 en cualquier momento.
- Etapa 2: T203, T204 y T205 entre sí; T222 y T223 después de T220.
- Etapa 3: T310 a T321 (un componente por archivo) después de T301.

Con el equipo del dueño, «en paralelo» quiere decir como máximo dos procesos compilando a la vez.

## Estrategia

1. **Lo mínimo que ya vale**: etapas 0 y 1. Con ellas hay estándar decidido y red de seguridad, aunque el kit no exista.
2. La etapa 2 evita que el problema crezca mientras se construye el kit.
3. Las etapas 3 y 4 entregan por componente y por ventana; cada entrega se puede detener sin dejar nada a medias, porque la versión anterior de cada
   ventana sigue ahí hasta su retiro.
