# 036 — Estándar de interfaz

**Rama**: `claude/036-estandar-de-interfaz-8ee641` · **Creada**: 2026-12-12 · **Estado**: aprobada por el dueño el 2026-12-12 («de acuerdo con todo, abre la
feature 036 y arranca»); etapas 0, 1 y 2 en curso, 3 y 4 por encargo posterior.
**Base**: `origin/develop` `56152070c` (2026-12-11). La capa de teclado (022), el indicador de carga por zona (007), las ventanas transaccionales de
Comercial y Contabilidad (2026-11-16 y 2026-11-23) y la siembra de las pruebas de integración.

**Entrada** (dueño, 2026-12-12): que la biblioteca de componentes que el producto ya paga y ya trae instalada sea **el estándar de la interfaz**, que las
ventanas dejen de hacerse cada una distinta, y que las 10 ventanas más usadas pasen a ese estándar sin perder la agilidad de teclado que costó semanas
afinar. El plan completo, con las medidas tomadas sobre `develop`, se aprobó ese día y es la fuente de este documento.

## Problema

Medido sobre `develop` (`56152070c`):

| Dato | Medida |
|---|---|
| Pantallas | unas 420 |
| Pantallas que usan la grilla de la biblioteca | 61 |
| Pantallas que escriben la tabla a mano | 281 |
| Anchos distintos de diálogo | 30 |
| Campos de texto directos / listas directas | 2.038 / 1.074 |
| Biblioteca en español y con formato colombiano | no está configurada |
| Pruebas de navegador / de componente | ninguna / ninguna |
| Contexto para los agentes | un solo `CLAUDE.md` de 173 KB; ninguna regla ni prueba dice qué componente usar |

1. **Cada ventana es distinta.** No hay una regla ni una prueba que diga qué componente va para cada necesidad, y escribir la tabla a mano es el camino más
   corto para quien construye la pantalla. La hoja de estilos dice en un comentario que «catorce pantallas escriben la tabla a mano»; hoy son 281.
2. **Las ventanas más usadas son las que menos usan la biblioteca.** Caja (1.780 líneas), Punto de venta (1.563) y Nueva factura (1.082) están hechas con
   HTML directo, amarrado a la capa de teclado y al campo de valor propio. Cambiarlas es lo de mayor riesgo.
3. **No hay red de seguridad.** El teclado, el lector y el aspecto se prueban a mano; ningún cambio de pantalla tiene cómo demostrar que no dañó nada.
4. **Las pantallas son muy grandes.** Ocho pasan de 1.000 líneas; la lógica y el dibujo viven en el mismo archivo.
5. **Desde el 1/11 se midieron 107 arreglos que tocan pantallas.** Es la cifra contra la que se compara el resultado.

## Decisiones cerradas (dueño, 2026-12-12)

No se vuelven a preguntar.

- **D-01 — Las 10 ventanas del piloto**, en este orden, de menor a mayor riesgo: (1) Personas, lista y diálogo; (2) Productos, lista y ficha; (3) Estado de
  cuenta de la persona; (4) Sesiones de caja y cierre; (5) Compra directa y factura de proveedor; (6) Comprobante contable, lista y digitación;
  (7) Solicitud de crédito, nueva y detalle; (8) Nueva factura; (9) Punto de venta; (10) Caja de Recaudo.
- **D-02 — La regla del estándar.** La biblioteca por defecto. El campo de dinero y las líneas de documento la usan **sólo si igualan a lo actual**:
  tolerancia del 10 % en tiempo, cero teclas perdidas y los mismos casos. Si no, se queda el componente propio **dentro del kit**, con el mismo aspecto.
  Una excepción vive en el kit, nunca en una pantalla.
- **D-03 — Aspecto.** Las ventanas conservan su distribución actual; sólo se unifican. Nada se rediseña de paso.
- **D-04 — Convivencia.** La versión nueva de cada ventana convive con la anterior detrás de un interruptor por cooperativa y por usuario; se valida primero
  en la cooperativa de pruebas de producción. Volver atrás es apagar el interruptor, sin desplegar.
- **D-05 — Fechas.** Caja, Punto de venta y Nueva factura se construyen ya, apagadas (decisión del dueño del 2026-12-17, que reemplaza la del
  2026-12-12: se cambiaban en febrero de 2027, después del cierre de año). Cuándo se encienden lo decide el dueño; no hay fecha.

## Escenarios de usuario y pruebas

### Historia 1 — El estándar se decide con medidas, no con opiniones (P1, etapa 0)

El dueño quiere saber, antes de fijar el estándar, si el campo de dinero y las líneas de documento de la biblioteca igualan a los propios, y cuánto pesa
la grilla de la biblioteca en un diálogo con varias tablas.

**Por qué esta prioridad**: de aquí sale la tabla del estándar; sin ella las etapas 2 y 3 fijarían reglas sin sustento.

**Prueba independiente**: se corre la prueba medida en el mismo equipo para las dos variantes y se lee la tabla de resultados.

**Escenarios de aceptación**:

1. **Dado** el campo de dinero de la biblioteca con formato colombiano, **cuando** se le escribe «50000», «50.000» y «50 000», se le pega un valor y le cae
   una ráfaga del lector, **entonces** queda escrito cuál de esos casos lee igual que el campo propio y cuál no.
2. **Dado** un documento con 30 líneas, **cuando** se digitan con teclado y con lector en la grilla actual y en la grilla editable de la biblioteca,
   **entonces** queda el tiempo por tecla de cada una y si alguna perdió una tecla.
3. **Dado** un diálogo con cinco tablas, **cuando** se abre con tablas simples y con grillas de la biblioteca, **entonces** queda cuánto tarda cada uno.
4. **Dado** un resultado que contradice el plan, **cuando** se aplica la regla D-02, **entonces** el estándar queda cerrado y escrito sin esperar respuesta.

### Historia 2 — Antes de tocar una ventana queda grabado cómo funciona hoy (P1, etapa 1)

Quien vaya a cambiar una ventana del piloto tiene un recorrido automático que dice, en minutos, si el flujo, el teclado y el aspecto siguen como estaban.

**Por qué esta prioridad**: es la única defensa de las ventanas de cobro; sin ella la etapa 4 no empieza.

**Prueba independiente**: los 10 recorridos pasan tres veces seguidas sobre la versión actual, sin tocar el código de la aplicación.

**Escenarios de aceptación**:

1. **Dado** el producto levantado con una cooperativa de prueba, **cuando** corre el recorrido de una ventana, **entonces** completa la operación de esa
   ventana de principio a fin como lo haría una persona.
2. **Dado** el mismo recorrido, **cuando** llega al guion de teclado, **entonces** comprueba Enter, las teclas F de la ventana y una ráfaga del lector
   donde la ventana tiene lector.
3. **Dado** el mismo recorrido, **cuando** toma las capturas, **entonces** las compara con las de referencia en tamaño fijo, con animaciones apagadas y
   una tolerancia definida, y dice dónde cambió.
4. **Dado** un cambio que daña una tecla o mueve un elemento, **cuando** corren los recorridos, **entonces** el de esa ventana falla y dice qué paso falló.
5. **Dado** el flujo principal de integración continua, **cuando** se sube un cambio, **entonces** los recorridos **no** corren ahí: corren cada noche y a
   mano, en un flujo aparte.

### Historia 3 — Un agente sin contexto previo hace una pantalla que cumple (P2, etapa 2)

Quien construye una pantalla —una persona o un agente— encuentra en un solo sitio qué componente va para cada necesidad, tiene un guion que se lo dice al
guardar y pruebas que no dejan volver al camino viejo.

**Por qué esta prioridad**: sin esto, lo que el piloto unifique se vuelve a dispersar con la siguiente pantalla.

**Prueba independiente**: un agente sin contexto previo crea una pantalla de prueba y las pruebas la aceptan sin corrección manual (cuando el kit exista);
antes de eso, las suites sin contenedores pasan y la guía raíz pesa menos de 15 KB sin haber perdido contenido.

**Escenarios de aceptación**:

1. **Dado** el repositorio, **cuando** un agente abre la guía raíz, **entonces** lee principios, mapa de carpetas y comandos en menos de 15 KB, y la
   historia de cada feature está en la documentación, enlazada.
2. **Dado** un agente que trabaja en la carpeta de pantallas, **cuando** entra a ella, **entonces** recibe la tabla del estándar ya cerrada con las medidas.
3. **Dado** un archivo de pantalla recién editado, **cuando** se guarda, **entonces** un guion dice en segundos qué componente del kit va en vez de lo
   encontrado.
4. **Dado** una pantalla que hoy no cumple, **cuando** corren las pruebas de arquitectura, **entonces** pasa porque está en la lista de pendientes; **y
   cuando** alguien agrega una pantalla nueva que no cumple o un pendiente nuevo, **entonces** la prueba falla.
5. **Dado** una pantalla que salió de la lista de pendientes, **cuando** alguien la vuelve a incumplir, **entonces** la prueba falla: la lista sólo encoge.

### Historia 4 — Un kit con las medidas ya puestas (P2, etapa 3)

Una pantalla no elige anchos, tamaños de página ni estilos de botón: usa el molde. El dueño aprueba el aspecto en un catálogo vivo.

**Prueba independiente**: el catálogo interno muestra cada componente en cada estado y las pruebas de componente pasan.

**Escenarios de aceptación**:

1. **Dado** el kit, **cuando** una pantalla necesita una lista, un diálogo, un campo o un botón, **entonces** hay un componente con medidas y estilos fijos.
2. **Dado** un componente del kit, **cuando** recibe el foco y las teclas, **entonces** cumple el contrato de teclado: ayuda con F1, Enter que avanza y
   selección al entrar.
3. **Dado** quien tiene el navegador en otro idioma, **cuando** abre el producto, **entonces** ve los números y los textos de la biblioteca en español de
   Colombia, igual en la web y en la app instalable.

### Historia 5 — Las 10 ventanas pasan al kit sin que la operación lo sufra (P3, etapa 4)

Cada ventana se parte sin cambiar nada, se rehace con el kit detrás del interruptor, se valida por pasos y la anterior se retira con fecha.

**Prueba independiente**: por ventana, el recorrido y el guion de teclado pasan igual que antes, digitar no es más lento (tolerancia del 10 %) y el dueño
firma la lista de aprobación.

**Escenarios de aceptación**:

1. **Dado** una ventana partida en piezas, **cuando** corre su recorrido, **entonces** pasa y las capturas son idénticas.
2. **Dado** el interruptor apagado, **cuando** un cajero abre la ventana, **entonces** ve la de siempre; **dado** encendido para un usuario, **entonces**
   sólo ese usuario ve la nueva.
3. **Dado** un problema con la versión nueva, **cuando** se apaga el interruptor, **entonces** todos vuelven a la anterior sin desplegar y sin tocar datos.
4. **Dado** un arreglo de regla de negocio, **cuando** se hace una vez, **entonces** vale para las dos versiones, porque comparten la lógica.

### Casos límite

- La prueba medida contradice el plan (la biblioteca no iguala en dinero o en líneas): se aplica D-02, se escribe y se sigue.
- Una captura falla por una diferencia mínima de pintado: la tolerancia la absorbe; si no, la captura se regenera a propósito, nunca en silencio.
- El recorrido falla por lentitud del equipo y no por la pantalla: los tiempos de espera son condiciones («hasta que aparezca»), no pausas fijas.
- Una pantalla excede el tamaño máximo pero ya existía: entra a la lista de pendientes con su tamaño de hoy y no puede crecer.
- Dos versiones de una ventana durante la validación: comparten la lógica; la anterior se retira a los 10 días hábiles sin regresos.
- El cambio de cultura altera cómo se ven los números a quien tiene el navegador en inglés: va en un cambio aparte, validado en QA con las capturas.
- El interruptor llegara a necesitar un cambio de base de datos: se detiene y se pregunta antes.

## Requisitos

### Etapa 0 — Prueba medida

- **FR-001** Se mide, en el mismo equipo para las dos variantes, el campo de dinero de la biblioteca con cultura colombiana frente al campo propio, con los
  casos «50000», «50.000», «50 000», pegar un valor y una ráfaga del lector que cae en el campo.
- **FR-002** Se mide la grilla editable de la biblioteca frente a las líneas actuales de compras y del comprobante: 30 líneas con teclado y con lector,
  tiempo por tecla y teclas perdidas.
- **FR-003** Se mide cuánto tarda en abrir un diálogo con cinco grillas de la biblioteca frente a cinco tablas simples.
- **FR-004** Se comprueba cómo levantar el producto completo para un navegador de pruebas y si la herramienta de navegador trae comparación de capturas.
- **FR-005** La regla de decisión es D-02. El resultado queda en una tabla con los números y con el estándar cerrado; el código de la prueba no se integra.

### Etapa 1 — Red de seguridad

- **FR-010** Existe un proyecto de pruebas de navegador que levanta el producto completo (API, sitio web, bases) y reúsa la siembra de las pruebas de
  integración: cooperativa, usuario con segundo factor, productos, créditos.
- **FR-011** Hay un recorrido por cada una de las 10 ventanas de D-01, grabado contra la versión actual **sin tocarla**, con tres partes: el flujo completo
  de la operación; el guion de teclado (Enter, teclas F y una ráfaga del lector); y capturas de referencia.
- **FR-012** Las capturas se toman en tamaño fijo, con animaciones apagadas, y se comparan con una tolerancia definida y escrita. Regenerarlas es un acto
  deliberado.
- **FR-013** El proyecto de pruebas del cliente queda listo para pruebas de componente, con al menos una que pinte un componente real.
- **FR-014** Los recorridos corren cada noche y a mano en un flujo de integración continua aparte; no entran al flujo principal.
- **FR-015** La regla de caché del proveedor de red para los archivos de la aplicación es de infraestructura, fuera del repositorio: queda anotada como
  pendiente del dueño.

### Etapa 2 — Contexto para los agentes

- **FR-020** La guía raíz para agentes baja de 173 KB a menos de 15 KB: principios, mapa de carpetas y comandos. La historia de cada feature se mueve a la
  documentación y queda enlazada; nada se borra. Conserva el bloque final que apunta al plan vigente.
- **FR-021** Hay una guía por carpeta que se lee sólo al trabajar ahí: la de pantallas, con la tabla del estándar cerrada por la etapa 0, y una por módulo
  donde aporte.
- **FR-022** Hay un manual del estándar con un ejemplo por componente y por molde de pantalla.
- **FR-023** Hay una habilidad para agentes, «pantalla nueva»: elegir el molde, usar el kit, correr la revisión.
- **FR-024** Un guion revisa un archivo de pantalla y dice qué componente del kit va en vez de lo encontrado; se engancha a la edición de esos archivos en
  la configuración compartida del repositorio.
- **FR-025** Tres pruebas de arquitectura nuevas, cada una con una lista de pendientes que sólo puede encogerse: las pantallas usan el kit (nada de tablas,
  campos, listas o botones directos, ni de la biblioteca sin pasar por el kit); las pantallas no pasan de su tamaño (400 líneas por archivo; la lógica va en
  su clase); y las medidas las pone el kit (sin anchos, tamaños de página ni estilos escritos en la pantalla).
- **FR-026** Las pruebas de arquitectura que ya vigilan pantallas se conservan sin debilitarse.
- **FR-027** Mientras el kit no exista (nace en la etapa 3), las pruebas nuevas congelan el estado de hoy: no dejan empeorar ninguna pantalla ni agregar
  pendientes. La exigencia de «usa el kit» entra en vigor por componente, cuando ese componente del kit exista.

### Etapa 3 — El kit

- **FR-030** Cultura colombiana y textos de la biblioteca en español, fijados una sola vez para la web y para la app instalable, en un cambio aparte.
- **FR-031** Los componentes de la tabla del estándar, cada uno con medidas y estilos fijos tomados de lo que ya existe, contrato de teclado, estado de
  espera y de error, y pruebas de componente.
- **FR-032** Medidas fijas: diálogos S 560, M 720, L 900, XL 1.100 y Completo (cada ancho actual sube al siguiente; ninguno se encoge); botones en cuatro
  variantes y dos tamaños; un solo tamaño de página por defecto en las grillas, con el cambio recordado por usuario.
- **FR-033** Un catálogo vivo interno, sólo fuera de producción, muestra cada componente en cada estado; es lo que el dueño aprueba y lo que comparan las
  capturas.
- **FR-034** Cinco plantillas de molde: lista con ficha, consulta con detalle, documento con líneas, ventana de cobro y trámite con estados.
- **FR-035** Los buscadores de persona, cuenta y producto se quedan como están durante el piloto.

### Etapa 4 — Las 10 ventanas

- **FR-040** Cada ventana sigue cinco pasos: grabar la base; partir sin cambiar nada (lógica a una clase de estado, dibujo en piezas de menos de 400
  líneas, capturas idénticas); versión nueva con el kit sobre la misma lógica y detrás del interruptor; validación (QA, cooperativa de pruebas de
  producción, el usuario del dueño en la cooperativa real, todos); retiro de la versión anterior a los 10 días hábiles sin regresos.
- **FR-041** El interruptor es por cooperativa y por usuario (D-04); apagarlo devuelve la versión anterior sin desplegar.
- **FR-042** Por ventana, queda hecha cuando: el recorrido y el guion de teclado pasan igual que antes; digitar no es más lento (tolerancia del 10 %); no
  queda ninguna tabla, campo, lista ni botón directo; ningún archivo pasa de 400 líneas; y el dueño firma la lista de aprobación.
- **FR-043** Las versiones nuevas de Caja, Punto de venta y Nueva factura llegan apagadas; encenderlas, para quien sea, es decisión del dueño (D-05).

### Conceptos

- **Kit**: los componentes del producto que envuelven a la biblioteca con las medidas ya puestas. Es lo único que una pantalla usa.
- **Molde**: una de las cinco formas de pantalla, con su plantilla.
- **Recorrido**: la prueba de navegador de una ventana: flujo, guion de teclado y capturas.
- **Lista de pendientes**: las pantallas que hoy no cumplen una regla; sólo puede encogerse.
- **Interruptor**: lo que decide, por cooperativa y por usuario, qué versión de una ventana se ve.

## Fuera de alcance

- Base de datos, API y reglas de negocio: no cambian. No hay migraciones.
- Rediseñar la distribución de una ventana (D-03).
- La réplica al resto de pantallas (etapa 5 del plan): se fecha con el costo real que dé el piloto.
- Unificar los buscadores de persona, cuenta y producto sobre la biblioteca: se decide con el piloto aprobado.
- La regla de caché del proveedor de red: es del dueño.
- Desplegar a cualquier ambiente: el dueño promueve a mano.

## Criterios de éxito

- **SC-001** La tabla del estándar queda cerrada con números medidos para las tres dudas (dinero, líneas, tablas pequeñas), cada una con su decisión.
- **SC-002** Los 10 recorridos pasan tres veces seguidas sobre la versión actual.
- **SC-003** Un cambio que rompe una tecla o mueve un elemento de una ventana del piloto se detecta en la corrida siguiente, antes de llegar a un usuario.
- **SC-004** La guía raíz para agentes pesa menos de 15 KB y todo lo retirado está en la documentación y enlazado.
- **SC-005** Ninguna pantalla nueva puede entrar con una tabla, un campo, una lista o un botón directo, ni con más de 400 líneas, ni con medidas propias.
- **SC-006** Un agente sin contexto previo crea una pantalla de prueba y las pruebas la aceptan sin corrección manual.
- **SC-007** En cada ventana del piloto, digitar no es más lento que antes (tolerancia del 10 %) y no se pierde ninguna tecla.
- **SC-008** Volver a la versión anterior de una ventana toma menos de un minuto y no requiere desplegar.
- **SC-009** Al cerrar el piloto, cinco de las ocho páginas de más de 1.000 líneas quedan partidas en piezas de menos de 400.
- **SC-010** Los arreglos mensuales que tocan pantallas bajan frente a los 107 medidos desde el 1/11.

## Supuestos

- La biblioteca de componentes es la que el producto ya tiene instalada, en su versión actual; todos los componentes que pide el estándar ya están
  instalados, así que no se agrega peso de descarga.
- La capa de teclado ya reconoce las listas y los campos numéricos de la biblioteca y sólo excluye, a propósito, su grilla editable.
- El equipo del dueño se queda sin memoria con varias compilaciones o suites a la vez: máximo dos procesos compilando y una suite a la vez; las suites se
  corren al cerrar cada etapa y lo que usa contenedores, una sola vez al final de la etapa.
- El repositorio es público: ni las pruebas ni las capturas llevan datos de cooperativas reales; todo lo sembrado es inventado.
- Ningún texto del producto ni de los documentos nuevos nombra al sistema anterior.
- Las fechas del plan son estimadas; lo que más pesa es la validación del dueño en cada ola, no la construcción.
