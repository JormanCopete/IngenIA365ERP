# Interfaz

> Historia movida **tal cual** desde `CLAUDE.md` el 2026-12-12 (feature 036, etapa 2): el texto es el que tenía la guía raíz,
> con sus fechas y su estado de entonces. Sólo son nuevos este aviso y los títulos. Índice: [README.md](README.md).

## Sistema de diseño e indicador de carga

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

## Estándar de interfaz, etapa 2: el contexto y las tres reglas (feature 036, 2026-12-12)

> Esta sección es nueva: se escribió aquí, no viene de la guía raíz.

- **La guía raíz se partió.** Pesaba 173 KB y se leía entera en cada sesión; quedó en menos de 15 KB (principios, mapa, comandos,
  cómo se trabaja y dónde está cada cosa). La historia se movió tal cual a esta carpeta, por tema, y
  `tools/scripts/comprobar-historia-de-la-guia.mjs` comprueba que cada línea de la guía anterior sigue en algún lado. Lo que sólo
  importa en una carpeta vive en el `CLAUDE.md` de esa carpeta (`IngenIA365ERP.Shared`, las pantallas de Recaudo, Pos, Ventas,
  Compras, Contabilidad y Cartera, y `tests/`).
- **Una sola tabla del estándar**, `tools/scripts/estandar-de-interfaz.json`: necesidad → componente del kit → motor → existe, con
  los patrones de lo que no va en una pantalla. La leen las pruebas (`Helpers/EstandarDeInterfaz.cs`) y la revisión
  (`tools/scripts/revisar-pantalla.mjs`), que cuentan igual: comentarios fuera, línea por línea. `--todo` dice si las dos mitades
  siguen dando lo mismo.
- **Tres reglas con lista de pendientes que sólo se encoge**: `LasPantallasUsanElKit` (elementos directos y el motor de un
  componente que ya existe), `LasMedidasLasPoneElKit` (anchos, altos, tamaños de página, estilos y clases de componente) y
  `LasPantallasNoPasanDeSuTamano` (400 líneas). La lista guarda la cuenta de cada archivo; falla si sube, si aparece un archivo
  nuevo, y también si la entrada sobra o dice más de lo que hay, para que lo ganado no se pierda. Se baja a propósito con
  `ESTANDAR_ESCRIBIR_PENDIENTES=1` y sólo se reescribe entera (`todo`) en el cambio que marca «existe» un componente del kit.
- **Lo que se midió al congelar**: 613 pantallas; 4.258 elementos directos en 498 archivos (2.038 `<input>`, 1.073 `<select>`,
  734 `<table>`, 278 `<button>`, 71 `<textarea>`, 63 campos de formulario de Blazor y un `SfSpinner` suelto); 1.292 medidas
  propias en 273 archivos; 109 archivos de más de 400 líneas.
- **Las medidas del estándar no cuentan** aunque se escriban a mano: los cinco anchos de diálogo (`560px`, `720px`, `900px`,
  `1100px`, `100%`) y las variantes de botón (`e-primary`, `e-outline`, `e-danger`, `e-flat`, con `e-small`). Sin eso no habría
  manera de escribir bien un diálogo o un botón mientras `Dialogo` y `Boton` no existan.
- **El motor de un componente que todavía no existe se admite.** Cuando la etapa 3 marque «existe» un componente, sus usos
  directos entran a la lista en ese mismo cambio. `InputFile` no cuenta: los adjuntos tienen su propia regla.
- **La revisión al guardar** (`.claude/settings.json`, gancho de Claude Code sobre `Edit` y `Write`) avisa y no bloquea: calla si
  el archivo no cambió nada del estándar, y habla si sube su cuenta, si es nuevo e incumple, si lo recién tocado trae algo que no
  va, o si bajó y hay que bajar la lista.
- Recetas: `docs/manual/estandar-de-interfaz.md`, la habilidad `pantalla-nueva` y las guías de carpeta.

## Estándar de interfaz, etapa 3: el kit (feature 036, 2026-12-12)

- **La cultura es una sola, es-CO, para todos** (`Configuration/CulturaDelProducto`, desde la web, el cliente WebAssembly y la app
  instalable). Antes el idioma del navegador decidía cómo se veían los números y las fechas («1,234,567.50», «12/31/2026» con el
  navegador en inglés) y los textos de Syncfusion salían en inglés; ahora salen en español (`TextosDeSyncfusion.resx`, 211
  textos). Se usa `CultureInfo.GetCultureInfo`, no `new CultureInfo`: en un equipo con Windows en otro formato regional,
  `new CultureInfo("es-CO")` toma los ajustes del equipo y da «1,234,567.50».
  **Desde el 2026-12-21** (decisión del dueño) los valores van con coma de miles y punto decimal, «1,234,567.89», en todo el producto: la pantalla
  (`CulturaDelProducto`) y el servidor —mensajes, PDF, Word, correos— (`Domain/Common/Text/FormatoDelProducto`), que son iguales. Las fechas y los
  meses siguen siendo los de Colombia. No cambian la digitación (el punto ya era siempre el decimal), la lectura de archivos, los que se entregan a
  terceros ni los números de documento, que conservan sus puntos («31.234.567»). `ElFormatoDeLosValoresEsUno` impide armar otra cultura.
- **El cliente WebAssembly carga todos los datos de idioma** (`BlazorWebAssemblyLoadAllGlobalizationData`). Sin eso, Blazor carga
  sólo los del idioma del navegador y aborta el arranque cuando la aplicación fija otra cultura: con el navegador en es-419 o en
  inglés la aplicación no arrancaba. Los recorridos de la etapa 1 no lo vieron porque corren en es-CO; por eso el catálogo del kit
  corre con el navegador en inglés. Cuesta unos 186 KB más en la primera carga (comprimidos); después queda en caché.
- **El kit vive en `Components/Kit/`** y cubre toda la tabla del estándar: desde su cierre todos los componentes «existen» y
  `LasPantallasUsanElKit` cuenta todo el motor de Syncfusion escrito en una pantalla. Cada componente se marcó «existe» en su propio
  cambio, con su prueba de bUnit, y en ese mismo cambio sus usos directos entraron a la lista de pendientes.
- **Los campos heredan de `CampoDelKit`**: etiqueta, obligatorio, ayuda (F1), nota, error, deshabilitado, sólo lectura, ancho, id
  y lo que la pantalla les ponga de más, que pasa al control (así un campo del kit sigue sirviendo a `data-lector` o
  `data-siguiente`).
- **Dinero y cantidad, líneas de documento y tabla de detalle son propios**, como cerró la etapa 0: `CampoDinero` y
  `CampoCantidad` van sobre `CampoDeValor` (que ganó `MotivoChanged` para decir por qué rechazó lo escrito), `LineasDeDocumento`
  lleva al kit el recorrido de teclado de las líneas de compra y `TablaDeDetalle` es una tabla simple con los estilos de la grilla,
  siete veces más rápida de abrir en un diálogo que `SfGrid`.
- **El tamaño de página de una tabla se recuerda en el navegador**, por usuario (`erp-kit-tamano-de-pagina:{usuario}`).
  Guardarlo en el servidor habría pedido una preferencia nueva en la API, y esta feature no cambia la API.
- **El diálogo no enfoca a mano**: `SfDialog` pone el foco al terminar de abrirse en el campo con `autofocus`, si no en el primer
  campo de su contenido y si no en el botón principal. Enfocar desde la pantalla al abrirlo no sirve porque Syncfusion enfoca
  después; una prueba que pulse Esc o Enter tiene que esperar a que el foco esté adentro.
- **El catálogo vivo**, `/dev/kit`, muestra cada componente en cada estado, sólo fuera de producción. El ambiente lo pasa el
  servidor al cliente (`AmbienteDelProducto`): `AppMode.Environment` no sirve, porque el `appsettings.json` del cliente dice
  Production en todos los ambientes. La app instalable no lo registra y cuenta como producción.
- **Las cinco plantillas de molde** están en `.claude/skills/pantalla-nueva/plantillas/`; compilan y pasan la revisión tal como
  están. Una pantalla nueva parte de la suya.
- **Las reglas de antes reconocen el kit**: `LasPantallasDeCobroSonAgiles` exige ayuda F1 también a los campos del kit (los lee de
  la carpeta) y a las columnas que se digitan en las líneas; `LosEventosDeSyncfusionVanEnSuComponente` mira también
  `TablaDeDatos` y `ArbolDeDatos`, y comprueba que el kit lleve sus eventos donde Syncfusion los dispara;
  `LosCamposConTeclasPropiasLoDicen` comprueba que los campos del kit no toman teclas y pasan al control lo que se les pone.
- **Ninguna ventana pasó al kit en esta etapa**: eso es la etapa 4.

## Estándar de interfaz, etapa 4: el interruptor (feature 036, T400, 2026-12-14)

- **Por cooperativa y por usuario, sin migración**: el parámetro `Interfaz.VentanasNuevas` en `COR_SystemSettings` y la preferencia
  `ui.ventanas-nuevas`, por cooperativa, en `ADM_UserSettings`. Cada uno guarda una lista de códigos. Una ventana usa la versión nueva
  si la enciende cualquiera de los dos. Así el dueño la ve en la cooperativa real sin que cambie para los cajeros.
- **El único cambio de API que autorizó el dueño (opción A)**: dos campos nuevos y aditivos. Uno va en la respuesta de preferencias y
  el otro en `/api/sesion/politica-de-la-cooperativa`, que lee cualquier pestaña sin permiso de parámetros.
  `/api/admin/parametros` no servía para esto: exige `Security.Parameters.View`. Un cliente viejo ignora los campos nuevos, y su
  ausencia vale «todo apagado».
- **Lista cerrada** (`Domain.Platform.VentanasNuevas`, copiada en Shared): la preferencia la escribe el propio usuario. Al guardar se
  rechaza un código que no existe, el del usuario y el del parámetro; al leer se ignora.
- **Apagado no cambia nada**: sin fila, sin respuesta o con la política de otra cooperativa, cada ventana abre la versión de hoy.

## Estándar de interfaz, etapa 4: Productos con el kit (feature 036, T416, 2026-12-14)

- **La primera ventana con dos versiones**: `Components/Inventario/ProductosConElKit/` dibuja la lista y la ficha con el kit sobre las
  mismas clases de estado de la versión de hoy (`EstadoDeLaListaDeProductos`, `EstadoDeLaFichaDeProducto`). La página no cambia de
  ruta: envuelve lo de hoy en `VersionDeLaVentana` y le pasa la versión nueva. Apagado, la ventana es exactamente la de hoy.
- **La clase de estado no avisa cuando cambia**: Blazor redibuja el componente que atendió el evento. Partida en piezas, una pestaña
  que guarda recarga el producto, pero el título lo dibuja otra pieza. Por eso cada acción de una pestaña avisa a la página al
  terminar (`PiezaDeLaFicha.HacerAsync`). Lo mismo vale para las ventanas que vienen.
- **Mismo guion de teclado**: el recorrido de la versión nueva (`ProductosConElKitRecorrido`) usa las mismas teclas que el de hoy y
  llega al mismo resultado. Los dos anotan sus tiempos (`Tiempos`, en `TestResults/tiempos/`) para la comparación del 10 %.
- **Dos hallazgos de teclado del kit, que salieron con ese guion**: (1) en la lista corta (`CampoLista`), Enter abría la lista en
  vez de pasar al campo siguiente; ahora avanza con la lista cerrada y elige con la lista abierta (`teclado.js`, prueba en el
  catálogo del kit). (2) En el `Dialogo` del kit, Enter en un campo además pulsaba el botón principal del pie, como en el diálogo de
  persona: el `Dialogo` lleva `data-enter-solo-avanza`, que surte efecto con el arreglo del #504 en `teclado.js`.
- **Escribir en la búsqueda no redibuja la lista**: la medida dio la búsqueda 60 % más lenta con el kit. Cada tecla redibujaba la
  grilla y los seis filtros de Syncfusion, dos veces. Con `SinRedibujar` la lista se redibuja cuando llegan las filas y la búsqueda
  quedó en 90 % del tiempo de hoy. Personas y las demás listas que buscan al escribir van igual.

## Estándar de interfaz, etapa 4: Personas con el kit (feature 036, T411, 2026-12-14)

- **La lista y su diálogo**: `Components/Personas/PersonasConElKit/` dibuja la lista (`ListaDePersonas`) y el diálogo de persona
  (`DialogoDePersona`) con el kit, sobre `EstadoDeLaListaDePersonas` y `EstadoDelDialogoDePersona`. La persona se sigue escribiendo en
  un solo sitio: el diálogo nuevo no llama a la API, lo hace la clase del diálogo compartido.
- **El diálogo con el kit es sólo de esta lista**: las otras quince pantallas que abren `PersonaDialog` (Caja y POS entre ellas) no
  cambian. Por eso no trae la autorización de datos ni «Usar esa persona», que piden ellas.
- **Los campos no se copian**: van los de `PersonaCampos`, una sección por pestaña, que comparten Empleados, Asociados, Vendedores y
  Agencias. Copiarlos con el kit haría dos formularios de persona; pasan al kit cuando pase ese componente.
- **La búsqueda conserva el Enter**: con una o dos letras busca con Enter (pedido del dueño del 2026-11-16). El campo del kit lleva
  `data-enter="propio"` y su manejador de teclas, que no redibuja la lista.
- **Hallazgo**: la clase de estado avisa a la página (`AlCargar`) con la carga todavía encendida. En la versión de hoy el evento de la
  tecla redibuja después; sin ese redibujo la lista se quedaba en «Cargando…». La lista se redibuja una vez al terminar si llegaron filas.

## El punto es siempre decimal (feature 036, decisión del dueño, 2026-12-15)

- **La regla**: en cantidades, peso, volumen, factor, porcentajes y dinero, un solo separador —punto o coma— es el decimal: «1.500» es
  1,5 y «15.680» es 15,68. Los miles se escriben sin separar. Reemplaza el pedido del 2026-12-10 («15.680» = quince mil en Compras) y la
  regla del 2026-12-14 (sólo «0.xxx» era decimal). El dueño la confirmó sabiendo que deshace lo primero.
- **Por qué**: la mayoría de los campos de la aplicación ya leían el punto como decimal (los del navegador, `type="number"`), y los
  propios (`CampoDeValor`) lo leían de miles. La misma tecla daba dos números según la pantalla.
- **Donde no caben los decimales escritos** no se adivina: «50.000» en pesos enteros o con dos decimales no es cincuenta ni cincuenta
  mil; el campo no lo acepta y dice «si son miles, escriba 50000».
- **Ida y vuelta**: un campo que se puede editar muestra el valor sin puntos de miles (`LecturaDeValor.ParaEditar`). Se descartó dar
  formato al salir y quitarlo al entrar: en la app instalable el cambio puede llegar después de la selección, y lo digitado se sumaría a lo
  que había.
- **Varios separadores** se aceptan sólo sin otra lectura posible («1.234,56», «1,234.56», «1.234.567»), para lo que se pega.
- **La coma del campo del navegador**: `type="number"` la pierde según el equipo («1,5» queda en 15). Por eso Compras no vuelve a él.

## Las cantidades de Ventas e Inventario dejan `type="number"` (feature 036, 2026-12-15)

- **Decisión del dueño**: toda cantidad, peso, volumen y factor se digita en `CampoDeValor`, con la regla de arriba.
- **Lo que leían antes, medido en el navegador** (Chromium, Chrome y Edge; Windows con el punto como separador decimal): «1.500» era 1,5,
  «0.125» era 0,125 y «1,5» era **15**, porque el campo se comía la coma. La coma depende de la configuración del equipo; el punto, no.
  Por eso el cambio es la coma: el punto ya se leía decimal y así sigue.
- **Dónde**: la ventana «Cantidad» del punto de venta, `EditorDelCiclo` (cotización, pedido, remisión y nota débito), la nota crédito,
  las promociones, el ajuste, el traslado, el conteo, los mínimos y máximos de la bodega y la ficha del producto de hoy.
- **Lo que no se entiende no se aplica**: la ventana «Cantidad» y el conteo avisan el motivo en vez de seguir con la cantidad anterior.
- **Se pierde** que ↑ y ↓ suban o bajen la cantidad de a uno, que era del campo del navegador.
- **Vigilancia**: `LasCantidadesNoUsanElCampoNumericoDelNavegador` pide que todo `type="number"` de esas carpetas diga qué es.

## Los decimales dejan `SfNumericTextBox` (feature 036, 2026-12-15)

- **Decisión del dueño**: «todas deberían leer el punto como decimal». El campo de Syncfusion se salta el punto en español: «1.5» quedaba en
  15, sin aviso. Eran 83 campos y pasaron todos a `CampoDinero` y `CampoCantidad`: 40 de Nómina, 25 de Recaudo y
  Tesorería y 18 de Contabilidad, Asociados, Maestros, Débito, Canal digital y Ahorros.
- **No se guarda con algo sin entender**: `CampoDeValor` conserva el valor anterior, así que un formulario podía guardar el viejo sin que se
  notara. `ValoresDelFormulario` lo impide, dice el motivo y lleva el cursor allá. También
  antes de cambiar de pestaña: `SfTab` quita el campo al salir y la ficha del empleado se guardaba con el salario anterior.
- **Los topes no se aplican solos**: Syncfusion cambiaba 1500 por 100 sin avisar; ahora no se acepta y el motivo dice el tope.
- **Se pierde**: las flechas para subir y bajar el valor, y el paso de 50.000 en los salarios.
- **Vigilancia**: `LosDecimalesNoUsanElCampoNumericoDeSyncfusion`, ya sin pendientes. Los enteros pueden quedarse.

## Un valor que no se entiende detiene la pantalla (feature 036, 2026-12-15)

- **Qué pasaba, medido**: un campo que no entiende lo escrito conserva el valor que tenía y nada impedía seguir. En la Caja de Recaudo,
  con «50.000» en el valor del producto o en «Valor del abono», salía el cobro por la cuota completa (74.393); con 20.000 y después
  «50.000» en «Valor que entrega», F6 repartía 20.000. El punto de venta y la factura cobraban el total, y el arqueo cerraba con lo
  contado antes. Lo único que se veía era el borde rojo; el motivo estaba en el `title`.
- **La regla**: el motivo se dice debajo del campo y, mientras siga ahí, la pantalla no cobra, no guarda ni reparte, ni con teclas ni con
  el ratón: dice por qué y deja el cursor en el campo.
- **Un solo sitio**: `valores.js` escucha teclas y clics en `window`, en captura, antes que `pos.js` y `teclado.js`. Toda acción de una
  persona llega por ahí, así que cubre los atajos, los botones, Syncfusion y las pantallas que se escriban después. La marca
  (`data-sin-entender`) la pone `CampoDeValor` y ninguna pantalla la puede quitar.
- **Lo escrito se lee antes de actuar**: F10 sin salir del campo usaba el valor anterior aunque lo escrito estuviera bien.
- **Se puede salir siempre**: Esc, Tab, los enlaces, la X, y Cancelar, Cerrar, No, Volver y Quitar. Vacío se entiende.
- **No cubre** lo que la pantalla hace sola (el borrador que se guarda a los segundos): guarda el último valor que sí se entendió.
- **Se descartó** preguntar en cada pantalla (más de cincuenta arreglos, y el siguiente campo nacería sin él) y frenar las peticiones al
  servidor (repartir no hace ninguna, y la sesión también escribe).
- **`ValoresDelFormulario`** (Nómina) queda como segunda red: pregunta lo mismo desde la pantalla, si el guion del navegador no estuviera.
- **Vigilancia**: `UnValorSinEntenderDetieneLaPantalla` y el recorrido `ValorSinEntenderRecorrido`.

## El cursor que las ventanas del punto de venta devolvían al terminar de abrir (feature 036, 2026-12-15)

- **Lo que pasaba, medido en el navegador**: la pantalla pone el cursor en el campo a los ~60 ms de abrir la ventana, y a los ~400 ms,
  al terminar la animación, `SfDialog` enfoca otra vez el primer campo. Quien en ese rato escribía y pulsaba Enter volvía de «Aplicar» al
  campo; en «Descuento», el cursor saltaba de «Porcentaje» a «A la línea elegida».
- **Decisión del dueño**: «Descuento» (F7) abre en «Porcentaje» y el cursor se queda ahí.
- **El arreglo**: el evento `Opened` del diálogo con `PreventFocus`, sólo en las ventanas cuyo campo enfoca la pantalla (`#pos-dialogo`):
  Cantidad, Descuento, Suspender, Suspendidas, Descartar y Cotizaciones. En las demás, quien pone el cursor sigue siendo `SfDialog`.
- **La cantidad de la factura que perdía teclas** («1.500» quedaba en «500»): la ventana del cliente (F4) termina de cerrarse unos 400 ms
  después y devolvía el cursor al producto, aunque la persona ya estuviera escribiendo la cantidad. `teclado.js` lo recuperaba, pero
  tarde: lo escrito ya se había leído y quedaba seleccionado. Ahora el diálogo no lo devuelve si otro campo lo tomó durante el cierre.
- **La selección al entrar a un campo** llega un instante después; si ya se escribió algo, no se hace.
- **`Opened` y `Closed` van en `<DialogEvents>`**: puestos en `<SfDialog>` no dan error y nunca se ejecutan.
- **Regla**: una ventana que pone el cursor por su cuenta usa `PreventFocus`; si no, hay dos que lo mueven y gana el que llega tarde.

## Estándar de interfaz, etapa 4: Estado de cuenta con el kit (feature 036, T421, 2026-12-15)

- **La consulta y sus detalles**: `Components/Cartera/EstadoDeCuentaConElKit/` dibuja la ventana con el kit sobre las clases de estado de
  T420 (`EstadoDeLaVentanaEstadoDeCuenta`, `DetalleDelProductoElegido`, `SimulacionDeCancelacion`). Cada diálogo y cada tabla de detalle va
  en su archivo. Las teclas las sigue registrando la página, así que son las mismas con las dos versiones.
- **La lista de productos es `TablaDeDetalle`, no `TablaDeDatos`**: son pocas filas que se ven todas, las columnas las elige cada usuario en
  «Vista» (son las que se imprimen y exportan) y Ctrl+↑ / Ctrl+↓ mueven la elegida desde cualquier parte. Le faltaba abrir la fila, y eso se
  agregó al kit (`AlAbrir`), no a la pantalla: el doble clic abre las cuotas pendientes, y ahora también Enter en la fila.
- **Los diálogos suben al tamaño siguiente del kit**: los detalles de 860 px pasan a 900 y los de 960 a 1.080 px, a 1.100; F9 sigue ocupando
  casi toda la pantalla. Siguen sin cambiar el crédito, el CDAT y la cuenta que F9 abre por dentro: son de otras pantallas.
- **Lo que se ve distinto a propósito**: en la simulación, la casilla de marcar todas sale del encabezado de la tabla y va arriba, con su
  rótulo («Todas las deudas»); los totales del pie dicen «Total» en la primera columna.
- **Dos que parecen diferencias y no lo son**: el «Total» del pie de la simulación lo suma la tabla y antes venía del servidor, que lo calcula
  con esa misma suma (`SimulatePersonPayoffQueryHandler`). Y una columna del kit deja en blanco un valor nulo, donde la pantalla de hoy pone «—»;
  en la simulación no hay nulos, porque sólo entran los créditos que tienen algo para cancelar.
- **Hallazgo, el diálogo que se volvía a cerrar**: al abrir un diálogo del kit enseguida de cerrarlo con Esc (F3, Esc, F4), el nuevo
  desaparecía. `Dialogo` escuchaba el evento `Closed` de Syncfusion, que llega unos 400 ms después de cerrar y le pone las clases de cerrado
  al que esté abierto. Ahora `AlCerrar` sale de la visibilidad y `Dialogo` no escucha `Closed`. `PersonaDialog` y `DialogoDeMotivo`, de las
  pantallas de hoy, lo siguen escuchando.
- **El cursor al abrir**: con los botones en el pie, un diálogo sin campos dejaba el cursor en la equis. «Imprimir» lleva `autofocus`, así que
  Enter sigue imprimiendo lo que se abrió, como hoy.

## Estándar de interfaz, etapa 4: Sesiones de caja con el kit (feature 036, T426, 2026-12-16)

- **Mi caja y el arqueo**: `Components/Recaudo/SesionesDeCajaConElKit/` dibuja las dos pantallas con el kit sobre las clases de estado de T425
  (`EstadoDeMiCaja` y sus piezas, `EstadoDelCierreDeCaja`). Un solo interruptor, `sesiones-de-caja`, cambia las dos. Las piezas de
  `Components/Comunes/` (`ArqueoDeCaja`, `AperturaDeCaja`, `ConteoDelEfectivo`…) no se tocaron: las usa el punto de venta.
- **Dos paneles partidos**: la lógica de `MisCajasCerradas` y `PuntosDeVentaAbiertos` pasó a `PanelDeMisCajasCerradas` y `PanelDePuntosDeVenta`,
  de las que heredan el dibujo de hoy y el del kit.
- **Quién guarda**: cada ventana avisa a `VentanaMiCaja` y ella llama a la clase de estado, para que se redibuje entera al terminar.
- **El motivo de «Reclasificar un medio»** abre en blanco. `EstadoDeMiCaja.Motivo` sigue siendo uno solo para las dos ventanas; la versión nueva
  lo borra al abrir.
- **El cierre ciego**: con sólo el efectivo oculto, las columnas «Esperado» y «Diferencia» no suman; el total dejaría deducir el efectivo.
- **Lo que ganó el kit**: `CampoNota.AlEscribir`, para que «Guardar la corrección» se encienda al escribir, y `CampoLista.DeshabilitadaDe`, para
  ver la caja de otro cajero sin poder elegirla. El kit no tiene botones de opción: la forma de contar es un `CampoInterruptor`.
- **Un valor sin entender**: cada pieza con campos de dinero los envuelve en `ValoresDelFormulario` y responde `FaltaCorregirAsync`; quien
  registra, abre, recibe o pasa a revisar lo pregunta antes.
- **Indicio sobre la demora de los diálogos**: los que no tienen listas abren como hoy y el de dos listas tarda unos 55 ms más. Apunta a
  `CampoLista`, no a `Dialogo`. No se midió la lista sola.

## Estándar de interfaz, etapa 4: Compras partida (feature 036, T430, 2026-12-16)

- **Dónde está la lógica**: `Components/Compras/`. `EstadoDeLaCompraDirecta` lleva los tres pasos; `EstadoDeLaFacturaDeProveedor`, el documento, el XML
  y guardar, con una pieza por tema: `RecepcionesDeLaFactura`, `ConfirmacionDeLaFactura`, `MotivoDeLaFactura` y `EventosRadianDeLaFactura`.
- **Lo que no cuadra con el XML** estaba escrito dos veces, igual; ahora está una vez, en `ReglasDelXmlDeCompra`.
- **Un defecto de antes, sin tocar**: `ResultadoDeValidacionPrevia` no se vuelve a pintar al terminar la consulta. El indicador «Preguntando a
  Contabilidad…» queda encendido y, si Contabilidad rechaza el documento, el motivo no aparece. Se comprobó con una prueba del componente, que no
  quedó en el repositorio; en el navegador sólo se vio el indicador. Compra directa no hace esa consulta; las demás
  pantallas de Compras que confirman, los ajustes y los traslados, sí.

## Estándar de interfaz, etapa 4: Compras con el kit (feature 036, T431, 2026-12-16)

- **Las dos pantallas**: `Components/Compras/ComprasConElKit/` dibuja la compra directa y la factura de proveedor sobre las clases de estado de
  T430. Un solo interruptor, `compras`, cambia las dos. Las demás pantallas de Compras siguen como estaban.
- **Las líneas**: `IGrillaDeCompra` es lo que la clase de estado le pide a sus líneas; la cumplen `LineasDeCompra`, la de hoy, y `LineasDeLaCompra`,
  la del kit. Agregar, sumar lo repetido, asignar a mano y cambiar la unidad pasaron a `CatalogoDeLineasDeCompra`, una sola vez para las dos.
- **Lo que ganó el kit**: `CampoLista.FueraDelRecorrido`, para la unidad y la recepción de cada línea, que Enter y Tab saltan; y las cantidades se
  muestran con hasta cuatro decimales, los mismos que se digitan (antes, tres).
- **Una tabla encima de otra**: las tablas del kit van dentro de su zona de carga, que tiene un alto mínimo propio. En un cuerpo que desplaza
  (`ventana-desplazable`) se encogía hasta él y lo siguiente quedaba encima. La raíz de una ventana así lleva `ventana-del-kit`. El recorrido
  comprueba que nada quede encimado: el texto se lee igual y no lo habría visto.
- **`PermissionGate` no admite `Context`**: dentro de una columna compila y al abrir la pantalla falla. Adentro se usa el `context` de la columna.
- **La lista desplegable, medida aparte**: con 30 líneas, cada lista le suma a cada Enter cerca de 1,4 ms aunque no cambie. Digitar en una factura
  de 30 líneas pasa de 54 a 108 ms por Enter; sin listas, de 61 a 68. Confirma el indicio de T426. Las cifras están en
  `specs/036-estandar-de-interfaz/aprobacion/compras.md`; qué hacer con la demora lo decide el dueño.
- **Las teclas de una ventana** se registran y se sueltan con `RegistroDeTeclas` (`Services/Teclado`), que reemplaza lo que las dos pantallas
  tenían escrito igual. Otras nueve pantallas aún lo hacen a mano; pasan cuando se toquen.

## El motivo del rechazo de Contabilidad vuelve a verse (2026-12-16)

- **Lo que pasaba**: al confirmar un borrador ya guardado, `ResultadoDeValidacionPrevia` apagaba su indicador y guardaba el motivo sin volver a
  pintarse. La pantalla tampoco lo pintaba, porque su único parámetro, `Documento`, no había cambiado. Quedaba «Preguntando a Contabilidad…».
- **«Mis cajas cerradas de hoy»**, en Mi caja, lo mismo (`PanelDeMisCajasCerradas`, las dos versiones): con «Actualizar» se quedaba en
  «Consultando sus cajas cerradas…».
- **Regla**: un componente que su pantalla llama por referencia (`@ref`) se pinta solo al terminar, por cualquier salida y **después** de apagar
  su `EstadoDeCarga`. La pantalla sólo lo vuelve a pintar si algún parámetro cambió o no es un valor simple.
- **Otras dos piezas tenían lo mismo** y se arreglaron igual: `AttachmentList`, que no mostraba el archivo recién subido hasta volver a abrir la
  pantalla, y `PendientesDelTablero`, que al usar «Actualizar» en el inicio se quedaba en «Cargando…».
- **Al probarlo**: en bUnit, `Render` con parámetros lo pinta siempre y tapa la falla; se llama al método y se mira sin volver a pintar.

## Estándar de interfaz, etapa 4: Comprobante partido (feature 036, T435, 2026-12-16)

- **Dónde está la lógica**: `Components/Contabilidad/`. `EstadoDelComprobante` lleva el documento, la fecha y las teclas, con una pieza por tema:
  `GuardadoDelBorrador` (el borrador que se guarda solo), `AccionesDelComprobante` (contabilizar, anular, descartar, imprimir),
  `MemoriaDelComprobante` (lo que el equipo recuerda) y `LegalizacionDeEgreso`. `EstadoDeLasLineas` lleva la grilla, con `SeleccionDeLineas`,
  `FocoDeLasLineas`, `BusquedaEnLasLineas` (F2 y F4) y `SaldosDeLasLineas` (F7 y F8). `EstadoDeLaListaDeComprobantes`, la lista.
- **`IPantallaDeLineas`** es lo que la lógica de las líneas lee de la pantalla que las dibuja: sus parámetros de ese momento. Así la versión con el
  kit podrá dibujar las mismas líneas sin repetir la lógica.
- **Defectos de antes, vistos al grabar el recorrido y sin tocar** (los dos primeros se arreglaron aparte, en la sección que sigue):
  - Al elegir en las ventanas de F7, F8 y F2, el cursor llega al campo siguiente y medio segundo después se va: con F7 y F8 queda en la página y con
    F2 vuelve al campo desde el que se abrió la ventana.
  - Los botones ⧉, ⚖ y × de una línea que no es la activa no hacen nada: al presionar, la fila de saldos cambia de sitio, el cursor vuelve a la línea
    de antes y el navegador no da el clic. Se comprobó con ×; los otros dos son iguales. Con el cursor en la línea sí sirven.
  - `AttachmentList` no se vuelve a pintar al subir un soporte: no aparece en la lista hasta cerrar y volver a abrir la ventana.

## El cursor y los botones de línea del comprobante (2026-12-16)

- **El cursor que se iba**: al terminar de cerrarse, el diálogo de Syncfusion le quita el cursor a lo que lo tenga y lo devuelve a lo que lo tenía al
  abrirse. `teclado.js` ya lo evitaba, pero miraba la hora: si el campo lo había tomado después de empezar el cierre. Al elegir en una ventana, la
  pantalla lo pone en el campo siguiente unos 14 ms **antes**, y no contaba. Ahora mira el sitio: si el cursor ya está fuera del diálogo que se
  cierra, se queda. Vale para todos los diálogos de la aplicación.
- **El Enter que seguía de largo**: con el cursor en su sitio se vio que elegir en F7 con Enter desplegaba la lista de «Doc. cruce»: el mismo Enter le
  llegaba. Las filas de las ventanas de F7 y F8 lo retienen (`data-prevenir="Enter"`).
- **Los botones que no respondían**: la fila de saldos va bajo la línea activa. Al presionar el mouse en otra línea, moverla sacaba esa línea del
  documento y la volvía a meter, y el navegador no da un clic cuando el botón presionado cambió de sitio. Ahora la línea queda activa al presionar,
  como antes, y la fila de saldos se mueve al terminar el clic (`SeleccionDeLineas.MuestraSaldos` y `AlSoltar`). Sirve también para los ≡.
- **Regla**: nada que cambie de sitio las filas o su alto se dibuja entre presionar y soltar el mouse.
- **La nota de ajuste de cartera** tenía el mismo defecto: los botones de una línea más abajo que la activa no respondían (se vio con ⧉).
  Allí además se mueven los avisos de la validación, que llega con el botón presionado, y el alto del medio renglón. En vez de retener cada cosa, la
  pantalla entera espera a que se suelte el botón para dibujarse: `PresionDelRaton` (`Services/Teclado`), con un tope de dos segundos por si se suelta
  en otra parte. Sólo en las zonas de botones: presionar un campo o una lista se dibuja como siempre. Recorrido: `NotaDeAjusteRecorrido`.
- **Botones que no se veían**: ≡ y el número de la línea activa llevaban letra blanca sobre fondo claro (`--acento-texto` es la letra que va **sobre** el
  acento, no la del color del acento), en la nota y en el comprobante. Y en la nota la × de quitar la línea salía cortada por el borde de la grilla.

## Estándar de interfaz, etapa 4: Comprobante con el kit (feature 036, T436, 2026-12-16)

- **Dónde está**: `Components/Contabilidad/ComprobanteConElKit/`, con el comprobante, sus líneas, la consulta del ya contabilizado, las ventanas de F2,
  F7 y F8 y la lista de comprobantes. Un solo interruptor, `comprobante-contable`. `IGrillaDelComprobante` es lo que el estado le pide a las líneas; la
  cumplen las de hoy y las del kit.
- **Cada línea es un componente** (`LineaDelComprobante`) que compara una huella de lo que se ve y se vuelve a dibujar sólo si cambió. La lista del
  kit cuesta al dibujarla; así, con 90 listas en pantalla, un Enter tarda menos que en la versión de hoy (36 ms contra 76). Crear una línea sí
  cuesta unos 20 ms más. Cifras en `specs/036-estandar-de-interfaz/aprobacion/comprobante.md`.
- **Nada se corre bajo el ratón**: los errores que llegan con el botón presionado esperan a que se suelte, y lo que se dice de todo el comprobante va en
  el pie. La descripción que falta se dice en el renglón de su nota.
- **Lo que ganó el kit**: `LineasDeDocumento.Filas` (la pantalla dibuja las filas), `AlOrdenar` y `Orden` en `Columna` y `ColumnaDeDetalle`, `AlFiltrar` en
  `ColumnaDeDetalle`, y `VersionDeLaVentana.AlPintar`, que dice cuándo poner el cursor.
- **Regla: un campo del kit puede avisar sin que nadie haya digitado**, cuando su motor acomoda el valor que le llegó. Al abrir un borrador de apertura,
  eso lo guardaba solo. El encabezado compara antes de dar el cambio por hecho, y el recorrido comprueba que abrir no guarda.
- **Regla: lo que hace una pieza y se ve en otra lo corre la ventana** (`Hacer`, un `EventCallback` con la acción): por ser suyo, se vuelve a dibujar
  entera al empezar y al terminar. Sin eso, «Soportes», «Anular» y «Buscar» no mostraban nada.
- **Defecto de hoy, visto y sin tocar**: Enter en «Detalle» cuando la línea siguiente ya está llena pasa a su lista y el mismo Enter la despliega; el
  Enter que sigue sólo la cierra. La versión con el kit lo retiene con `data-prevenir="Enter"` en la celda.

## Estándar de interfaz, etapa 4: las líneas de un documento, más livianas (feature 036, 2026-12-16)

- **Qué pasaba**: en una factura de proveedor de 30 líneas con el kit, cada Enter tardaba el doble que en la versión de hoy. Se dibujaban las 30 líneas
  con cada Enter, y cada una llevaba una lista de Syncfusion.
- **Sólo se dibuja la fila que cambió**: `LineasDeDocumento.Huella`, opcional. La pantalla devuelve todo lo que se ve de una línea y que no sale de una
  columna con `Valor`; si no cambió nada, la fila no se dibuja. Sin `Huella`, todo como antes.
- **Regla: si la pantalla cambia la lista por la que devolvió el servidor, cada fila sigue siendo la de su lugar.** `LineasDeDocumento` pasa el seguimiento
  de la línea vieja a la nueva. Sin eso, F9 desde una línea de la factura dejaba el cursor en ninguna parte.
- **La lista de una línea es `CampoListaDeLinea`**, un select del navegador con el marco del kit: en la unidad y la recepción de Compras, y en el cruce, el
  centro y la sucursal del comprobante. Fuera de las líneas sigue `CampoLista`.
- **Cifras** (tres corridas): el Enter pasó de 200 % a 71 % del de hoy; que aparezcan las 30 líneas, de 132 % a 101 %. Sin listas (compra directa), que
  aparezcan sigue en 130 %, unos 40 ms. Detalle en `specs/036-estandar-de-interfaz/aprobacion/compras.md`.
- **Regla: una fila que se queda vieja es peor que una lenta.** Cada dato de la huella lleva una prueba que lo cambia y compara la fila con una
  recién dibujada (`LineasDeLaCompraTests`). Lo que se olvida fácil es lo que cambia por **otra** línea: al tomar una recepción, las opciones de las
  demás del mismo producto son otras.
- **Regla: `teclado.js` no le quita Alt+↓ a un select.** Es la tecla con la que el navegador lo abre.

## Estándar de interfaz, etapa 4: Solicitud de crédito partida (feature 036, T440, 2026-12-17)

- **Qué cambió**: la lógica de la solicitud nueva, de la corrección y de la edición de una radicada está en `EstadoDeLaSolicitudNueva`, y la del
  expediente en `EstadoDelExpedienteDeSolicitud`, las dos en `Components/Cartera/`. Las pantallas sólo dibujan. Nada cambia para quien las usa.
- **El recorrido nuevo**, `VentanasDeLaSolicitudRecorrido`, crea un borrador de verdad y lo muestra en cada estado cambiando lo que lee la pantalla: así se
  prueban devuelta, por decidir, aprobada y terminada sin montar la aprobación de cada una. Las escrituras las contesta la prueba y se revisa lo mandado.
- **`LasPantallasDicenQueEstanCargando`** buscaba `EstadoDeCarga` en la propia pantalla. En una partida lo busca también en la clase de su campo
  `_estado`, que es donde quedó.

## Estándar de interfaz, etapa 4: Solicitud de crédito con el kit (feature 036, T441, 2026-12-17)

- **Dónde está**: `Components/Cartera/SolicitudConElKit/`, con la solicitud nueva, la corrección, la edición de una radicada y el expediente. Un solo
  interruptor, `solicitud-de-credito`.
- **Cuatro piezas más se partieron** sin cambiar nada: el simulador, los productos que recoge, las garantías con el pagaré y los documentos para firma.
  Su lógica está en `Components/Cartera/` (`EstadoDelSimulador`, `EstadoDeLosProductosParaRecoger`, `EstadoDeGarantiasYPagare` y
  `EstadoDeLosDocumentosParaFirma`) y la usan las dos versiones. `/cartera/simulador` sigue con la de hoy.
- **Lo que ganó el kit**: `TablaDeDetalle.BajoLaFila` y `Desplegada`, para lo que una fila abre debajo a todo lo ancho.
- **El recorrido nuevo**, `RecogidasYGarantiasRecorrido`, abre lo que ningún otro abría: marcar lo que se recoge, sus modos y valores, registrar y mover una
  garantía, generar el pagaré, firmarlo y su custodia. Las respuestas las da la prueba y se revisa lo mandado.
- **Regla: un paso que espera al servidor se mide con cada versión en su propia corrida.** La primera simulación que atiende un servidor recién
  arrancado tarda unos 70 ms más, y la versión que corría primero parecía un 60 % más lenta. La prueba espera cuadro por cuadro y no con `Expect`, que
  mira a los 0, 100 y 250 ms.
- **Defecto de hoy, visto y sin tocar**: al generar por primera vez los documentos para firma nace el pagaré, la pantalla vuelve a crear esa parte y se
  pierde el aviso «Salieron con espacio para llenar a mano». La versión con el kit la dibuja en un solo lugar y lo conserva.

## Estándar de interfaz, etapa 4: Nueva factura partida (feature 036, T445, 2026-12-17)

- **Las tres ventanas de cobro se construyen desde el 2026-12-17, apagadas**, por decisión del dueño (D-05). Cuándo se encienden lo decide él.
- **Qué cambió**: la lógica de Nueva factura está en `Components/Ventas/`: `EstadoDeLaFacturaDeVenta` (cabecera, teclas, abrir y terminar) y sus piezas
  `LineasDeLaFactura`, `GuardadoDeLaFactura`, `CobroDeLaFactura` y `DocumentosDeLaFactura`. La pantalla sólo dibuja. Nada cambia para quien la usa.
- **El recorrido nuevo**, `CobroDeLaFacturaRecorrido`, se grabó con la pantalla sin partir. `Escrituras` anota lo que la página manda a la API, con los
  identificadores numerados por orden de aparición: el archivo de antes y el de después se comparan y tienen que ser iguales.
- **Defectos de hoy, vistos y sin tocar**: dos Enter casi juntos sobre el medio de pago registran el pago y confirman la factura; si se pierde la respuesta
  de una factura que sí quedó confirmada, al reintentar dice «ya no es un borrador» y la ventana se queda en el cobro; sin caja abierta, recién entrado,
  el cursor no llega solo al producto; en las cotizaciones de F8, Enter no carga la fila aunque la ayuda lo dice; con el cursor en los medios, F10 no hace
  nada, y con él en «Confirmar», tampoco Esc.

## Estándar de interfaz, etapa 4: Punto de venta partido (feature 036, T450, 2026-12-17)

- **Qué cambió**: la lógica del Punto de venta está en `Components/Pos/`: `EstadoDelPuntoDeVenta` y sus piezas `LecturaDelPuntoDeVenta`,
  `ReferenciasDelPuntoDeVenta`, `DialogosDelPuntoDeVenta`, `SuspendidasDelPuntoDeVenta`, `CobroDelPuntoDeVenta` y `EquipoDelPuntoDeVenta` (teclas,
  impresión, cursor y pestaña a la vista). La pantalla sólo dibuja. Nada cambia para quien la usa.
- **El recorrido nuevo**, `CobroDelPuntoDeVentaRecorrido`, se grabó con la pantalla sin partir y compara lo que se manda a la API.
- **Defectos de hoy, vistos y sin tocar**: dos Enter casi juntos sobre el medio de pago registran el pago y cierran la venta (y una vez, a 15 ms, también
  sobre el valor); nunca cobran dos veces. Con impresión directa, al cerrar la venta el cursor no vuelve al campo de lectura: el lector sí funciona.

## Estándar de interfaz, etapa 4: Caja de Recaudo partida (feature 036, T455, 2026-12-17)

- **Qué cambió**: la lógica de la Caja está en `Components/Recaudo/`: `EstadoDeLaCaja` y sus piezas `PagablesDeLaCaja`, `ItemsDeLaCaja`,
  `ReglasDeLaCajaEnPantalla`, `CuotasDeCuentaEnLaCaja`, `CobroDeLaCaja`, `EntregaDelReciboDeCaja`, `EquipoDeLaCaja` y `ComandosDeLaCaja`. La pantalla
  sólo dibuja. Nada cambia para quien la usa.
- **El recorrido nuevo**, `CobroDeLaCajaRecorrido`, se grabó con la pantalla sin partir y compara lo que se manda a la API.
- **Defectos de hoy, vistos y sin tocar**: dos Enter casi juntos sobre el medio de pago registran el pago y confirman el recibo; nunca cobran dos veces.
  Tras un rechazo del servidor el cursor no queda en ninguna parte y Esc no cierra el cobro. Con avisos, anticipos y saldo a favor a la vez, la
  distribución «Apilada» en 1366 × 768 deja la lista de lo que se paga sin alto: sólo se usa con el teclado.
- **Dos más**: el Enter que elige a quién efectúa el pago ya confirma el recibo, antes de registrar a esa persona; «Registrar y confirmar» la registra y
  confirma otra vez. Y al volver a abrir los medios con los pagos completos, el cursor se queda en la barra de medios y F10 no confirma.
- **Lo que queda de hoy, también**: Esc no hace nada con el cursor en «Confirmar», y la tarjeta «Aprobación de otra persona» queda detrás de los medios
  de pago y no se puede pulsar.

## Estándar de interfaz, etapa 4: Nueva factura con el kit (feature 036, T446, 2026-12-17)

- **Dónde está**: `Components/Ventas/FacturaConElKit/`, interruptor `nueva-factura`, apagado. El cobro, `Components/Pagos/CobroConElKit/`
  (`DialogoDelCobro`, `PanelDeCobroDelKit`, `DatosDelPago` y `EvaluacionDelCredito`), es uno solo para la factura, el Punto de venta y Caja.
- **Cinco piezas más se partieron** sin cambiar nada: el panel de medios (`EstadoDelPanelDeMedios`), la evaluación del crédito, el buscador de
  cotizaciones, las remisiones por facturar y la factura confirmada. Las dos versiones usan la misma lógica.
- **Regla: un Enter pegado al que trajo el cursor no cobra.** `data-sin-rebote` (en `teclado.js`) descarta un Enter sostenido o que llega antes de 200
  milésimas de haber recibido el cursor. Va en los medios, en «Confirmar» y en «Nueva factura». La hora es la de la tecla, no la de cuando se atiende.
- **Regla: con el kit, el cursor lo lleva también la ventana.** Lo que pasa adentro dibuja la ventana y no la página. Como sólo la página llevaba el
  cursor, al agregar un producto llegaba a la cantidad con el guardado automático, más de un segundo después.
  Lo mostró medir los tiempos de las dos versiones.
- **Regla: `Dialogo` avisa que cambió la visibilidad también cuando lo cerró la pantalla.** `DialogoDelCobro` sólo vuelve a la venta si estaba abierto: en
  el Punto de venta, una venta que quedaba esperando aprobación volvía sola a «vendiendo».
- **Lo que ganó el kit**: en `ColumnaDeLinea`, `EditarOVacio`, `SiVacia` y `Bloqueada`; en `LineasDeDocumento`, `SePuedenQuitar`, `AlQuitar`, `Activa`, `Siguiente` y `ConPie`.

## Estándar de interfaz, etapa 4: Punto de venta con el kit (feature 036, T451, 2026-12-17)

- **Dónde está**: `Components/Pos/PuntoDeVentaConElKit/`, interruptor `punto-de-venta`, apagado. El cobro es el mismo de la factura,
  `Components/Pagos/CobroConElKit/`.
- **Cuatro piezas más se partieron** sin cambiar nada, con su lógica en una clase base que usan las dos versiones: la aprobación en la caja
  (`AprobacionEnCajaBase`), la campana de las suspendidas, las ventas que esperan a la DIAN y la reimpresión.
- **`CampoDeLectura`**, nuevo en el kit: el campo donde escribe el lector en una ventana de cobro. Es el campo del navegador con el marco y la ayuda
  del kit, porque el lector escribe un código entero en pocos milisegundos y cada tecla tiene que llegar. Va sólo ahí.
- **Regla: en una ventana, el cursor lo pone la pantalla cuando ella lo dice** (`CursorDeLaPantalla` en `Dialogo`). Sin eso, Syncfusion lo lleva al
  primer campo unos 400 ms después de abrir, aunque quien digita rápido ya vaya en el siguiente. Por eso, al cerrar una ventana, el cursor vuelve a la
  lectura en unos 30 ms y no en 450.
- **Defecto de la versión de hoy, sin arreglar**: Esc con el cursor en «Cerrar la venta» a veces deja el cursor en ninguna parte. `VolverAVender`
  pide el cursor para la lectura antes de que la pantalla se vuelva a pintar, cuando la lectura sigue deshabilitada. Lo hace según el orden de las
  pruebas, también en `develop`.

## Tres fallas del cobro de hoy, arregladas aparte (feature 036, 2026-12-19)

Las midieron los PR que partieron la factura, el Punto de venta y la Caja (T445, T450, T455); el dueño encargó arreglarlas en un PR aparte.

- **Dos Enter casi juntos cobraban.** El primero registraba el medio y llevaba el cursor a «Confirmar»; el segundo confirmaba. El botón de
  confirmar de `DialogoDeCobro`, que usan la factura, el Punto de venta, la Caja y las notas del ciclo comercial, lleva ahora `data-sin-rebote`:
  no cuenta el Enter que llega antes de 200 ms de haber recibido el cursor, ni uno sostenido. El siguiente sí. Es la misma regla de la versión con el kit.
- **La factura se quedaba en el cobro si la respuesta de confirmar se perdía.** El servidor sí la había confirmado, y el reintento volvía a guardar
  el borrador antes de confirmar: el servidor lo rechazaba («ya no es un borrador»). **Regla:** después de una confirmación sin respuesta, si nada
  cambió, el reintento manda la misma confirmación con la misma clave y sin guardar antes (`CobroDeLaFactura`).
- **Esc en el cobro del Punto de venta dejaba el cursor en ninguna parte.** `VolverAVender` pedía el cursor al campo de lectura antes de repintar,
  cuando el campo seguía deshabilitado. Ahora lo pide después del repintado (`EquipoDelPuntoDeVenta.EnfocarLecturaAlPintar`).

## Estándar de interfaz, etapa 4: Caja de Recaudo con el kit (feature 036, T456, 2026-12-18)

- **Dónde está**: `Components/Recaudo/CajaConElKit/`, interruptor `caja-de-recaudo`, apagado. El cobro es el mismo de la factura y del Punto de venta;
  `DialogoDelCobro` ganó `BajoLosMedios`, donde la caja pone el origen de los fondos, quién efectúa el pago y la aprobación de otra persona.
- **Se partió sin cambiar nada** el detalle de la obligación (`DetalleDeObligacionEnCajaBase`), que usan las dos versiones.
- **La caja se prepara cuando ya se sabe qué versión pinta** (`EquipoDeLaCaja.Pintada`, que pone `VersionDeLaVentana`): antes se preparaba en el
  primer dibujo de la página, que ahora todavía no sabe cuál de las dos va.
- **Regla: elegir en una lista no confirma.** Con el kit, el Enter que elige a quién efectúa el pago lleva el cursor a «Registrar y confirmar»; en la
  versión de hoy confirmaba sin haber registrado a la persona (reportado con T455, sin arreglar en esa versión).
- **Las pruebas que miden van solas**: medidas juntas, la primera versión se llevaba el arranque del servidor de pruebas (el primer recibo y la primera
  búsqueda de la persona tardan el doble). Cada una se midió en su corrida.
