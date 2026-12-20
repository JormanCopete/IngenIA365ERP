# Guía de `IngenIA365ERP.Shared` — las pantallas

Aquí viven todas las pantallas del ERP (`Pages/`), sus componentes (`Components/`), el menú y los marcos (`Layout/`), los clientes de
la API (`Services/`) y lo que se sirve al navegador (`wwwroot/`). La web y la app MAUI usan esta misma biblioteca.

Antes de crear o cambiar una pantalla: la tabla del estándar (abajo), el molde que le toca y, si la carpeta tiene su propia guía
(`Pages/Recaudo`, `Pages/Pos`, `Pages/Ventas`, `Pages/Compras`, `Pages/Contabilidad`, `Pages/Cartera`), esa guía. Ejemplos de cada
componente y de cada molde: [docs/manual/estandar-de-interfaz.md](../../../docs/manual/estandar-de-interfaz.md). Para una pantalla
nueva, la habilidad `pantalla-nueva` lleva el paso a paso.

## La tabla del estándar

Una necesidad, un componente. El motor es Syncfusion; la pantalla nunca lo escribe directo: usa el componente del kit, que le pone
las medidas, el teclado, los textos y el indicador de carga. Los datos de esta tabla están en
[tools/scripts/estandar-de-interfaz.json](../../../tools/scripts/estandar-de-interfaz.json), que leen las pruebas y la revisión.

| Necesidad | Componente del kit | Motor | ¿Existe? |
|---|---|---|---|
| Lista o consulta | `TablaDeDatos` | `SfGrid` | **sí** |
| Desglose corto de sólo lectura | `TablaDeDetalle` | propio: tabla simple con los estilos de la grilla | **sí** |
| Líneas de un documento | `LineasDeDocumento` | propio: la tabla de líneas de hoy, llevada al kit | **sí** |
| Árbol | `ArbolDeDatos` | `SfTreeGrid` | **sí** |
| Informe agrupado que arma el servidor (grupos que se abren y cierran) | `TablaDeInforme` | `SfTreeGrid` | **sí** |
| Diálogo | `Dialogo` (cinco tamaños) | `SfDialog` | **sí** |
| Pestañas | `Pestanas` (con `Pestana`) | `SfTab` | **sí** |
| Texto | `CampoTexto`, `CampoNota` | `SfTextBox` | **sí** |
| Dinero y cantidad | `CampoDinero`, `CampoCantidad` | propio: `CampoDeValor` con `LecturaDeValor` | **sí** |
| Fecha y rango | `CampoFecha`, `RangoDeFechas` | `SfDatePicker`, `SfDateRangePicker` | **sí** |
| Lista corta | `CampoLista` | `SfDropDownList` | **sí** |
| Lectura de códigos en una ventana de cobro | `CampoDeLectura` | propio: el campo del navegador con el marco del kit | **sí** |
| Lista corta dentro de una línea de documento | `CampoListaDeLinea` | propio: el select del navegador con el marco del kit | **sí** |
| Catálogo grande con búsqueda | `SelectorDeCatalogo` | `SfComboBox` (búsqueda en el servidor) | **sí** |
| Casilla e interruptor | `CampoCasilla`, `CampoInterruptor` | `SfCheckBox`, `SfSwitch` | **sí** |
| Selección múltiple | `SeleccionMultiple` | `SfMultiSelect` | **sí** |
| Botones y barra de acciones | `Boton`, `BarraDeAcciones` (con `Accion`) | `SfButton`, `SfToolbar` | **sí** |
| Avisos | `INotificationService` (`Services`) | `SfToast` | **sí** |
| Espera | `IndicadorDeCarga` (`Components/Shared`) | `SfSpinner` | **sí** |

Los buscadores de persona (`PersonSearchPicker`), de cuenta contable (`BuscadorDeCuenta`) y de producto (`SelectorDeProducto`) se
quedan como están: no se reemplazan por `SelectorDeCatalogo`.

### Cómo se usa el kit

El kit existe completo desde la etapa 3 de la 036 (`Components/Kit/`, con `@using` en `_Imports.razor`). En lo que se escriba o se
toque:

- **Nada de `<table>`, `<input>`, `<select>`, `<textarea>` ni `<button>` directos**, ni campos de formulario de Blazor
  (`<InputText>`, `<InputNumber>`…), ni el motor de una fila (`SfGrid`, `SfTextBox`, `SfDialog`…): va el componente del kit.
- **Se parte de la plantilla del molde** (`.claude/skills/pantalla-nueva/plantillas/`), que compila y pasa la revisión tal como está.
- **Todo campo** tiene `Etiqueta`, `Obligatorio`, `Ayuda` (F1), `Nota`, `Error`, `Deshabilitado`, `SoloLectura`, `Ancho`, `Id` y
  `Placeholder`, y se enlaza con `@bind-Valor`. Lo que se le ponga de más (`data-lector`, `data-siguiente`…) va al control.
- **Tablas, líneas y diálogo** tienen `Cargando` y `Error`: la espera y el error de esa zona se dicen ahí. Cada pestaña tiene
  `Cargando` y `Aviso` (algo adentro pide atención).
- **Genéricos**: con `AlElegir`/`AlAbrir` apuntando a un método, `TablaDeDatos` lleva `TFila` (Razor no lo deduce para el evento);
  `CampoFecha` lleva `TFecha`, y `CampoLista` y `SelectorDeCatalogo`, `TItem` y `TValor`.
- **Las líneas de un documento nuevo** van con `LineasDeDocumento`; las pantallas que ya tienen `LineasDeCompra` o
  `LineasDeComprobante` los conservan hasta su turno en la etapa 4.
- **Una excepción al estándar se resuelve en el kit**, nunca en la pantalla. Un componente nuevo del kit lleva su prueba de bUnit
  (`tests/IngenIA365ERP.Shared.Tests/Kit/`), su muestra en el catálogo vivo (`/dev/kit`, `Components/CatalogoDelKit/`) y su captura
  de referencia (`Navegador.Tests.Kit`).

El catálogo vivo muestra cada componente en cada estado: `/dev/kit`, sólo fuera de producción (`AmbienteDelProducto`). En local:
`$env:ASPNETCORE_ENVIRONMENT = 'Development'; dotnet run --project src/Presentation/IngenIA365ERP.Web` y abrir `/dev/kit`.

## Medidas fijas

Las pone el estándar, no la pantalla.

- **Diálogos**: cinco tamaños — S 560 px, M 720 px, L 900 px, XL 1.100 px y Completo (`100%`). Un ancho de hoy sube al tamaño
  siguiente; ninguno se encoge.
- **Botones**: cuatro variantes — principal (`e-primary`), secundario (`e-outline`), peligro (`e-danger`) y plano (`e-flat`) — en
  dos tamaños (normal y `e-small`). Un botón principal por zona.
- **Tablas**: un solo tamaño de página por defecto; si el usuario lo cambia, se le recuerda. Las columnas no llevan ancho escrito.
- **Sin `style="…"`, `Height=`, `PageSize=` ni clases de componente propias**: lo que falte es una clase de
  `wwwroot/css/componentes.css` con las medidas de `tokens.css`. Ninguna pantalla declara colores literales ni bloques `<style>`.

## Los cinco moldes

Toda pantalla es uno de estos. Si no encaja en ninguno, se pregunta antes de inventar el sexto.

| Molde | Qué es | Referencias |
|---|---|---|
| **Lista con ficha** | Filtros, tabla y la ficha del registro en un diálogo o al lado | Personas, Productos |
| **Consulta con detalle** | Filtros, resultado y el detalle de lo elegido, sin editar | Estado de cuenta, Sesiones de caja |
| **Documento con líneas** | Encabezado, líneas que se digitan con teclado, totales y acciones | Comprobante, Compra, Cotización |
| **Ventana de cobro** | Pantalla completa, todo por teclado, panel único de medios de pago | Caja, Punto de venta, Nueva factura |
| **Trámite con estados** | Un registro que avanza por estados, con pasos y acciones según el estado | Solicitud de crédito |

## Tamaño

Un `.razor` no pasa de **400 líneas**. Lo que no cabe se parte en componentes de la pantalla (`Components/<Módulo>/`) o baja a un
servicio; no se parte en archivos `partial` para esconder las líneas. Las 109 que hoy pasan no pueden crecer.

## Teclado

El contrato está en `wwwroot/js/teclado.js` (`window.ingeniaTeclado`) y, para el usuario, en
[docs/manual/teclado-y-atajos.md](../../../docs/manual/teclado-y-atajos.md). Los componentes del kit lo cumplen solos (el diálogo
pone el foco en su primer campo, o en el que lleve `autofocus`, al terminar de abrirse; las líneas traen el recorrido de Enter, el lector y Ctrl+Supr); lo que una pantalla
escriba fuera del kit lo cumple a mano:

- **Enter pasa al campo siguiente** dentro de su zona (`data-zona-teclado`, un diálogo o `.pagina`) y en el último lleva al botón
  principal (`data-principal`). No aplica dentro de una grilla ni de un editor de texto.
- Un elemento con `@onkeydown`, `@onkeyup` o `@onkeypress` **dice qué hace con Enter**: `data-enter="propio"` (lo usa) o
  `data-enter="avanza"` (tiene teclas propias y deja avanzar). Lo exige `LosCamposConTeclasPropiasLoDicen`.
- **F1** muestra la ayuda del campo: `data-ayuda="…"` o el parámetro `Ayuda` del componente.
- Otras marcas: `data-siguiente` (a dónde va Enter), `data-lector="#campo"` (a dónde va lo que lee el lector de códigos),
  `data-linea` (una línea de un documento), `data-prevenir` (teclas que no debe tomar el navegador), `data-sin-rebote` (no cuenta el Enter pegado al que trajo el cursor). Al entrar a un campo su
  contenido queda seleccionado.
- **Esc cierra, nunca cancela una operación.** Las teclas de función de la Caja y del punto de venta están reservadas en
  `wwwroot/js/pos.js`; una pantalla con atajos los muestra con `BarraDeAtajos`.
- Un valor que no se entiende detiene toda tecla y todo botón de la pantalla (`wwwroot/js/valores.js`, que carga antes que los otros dos).
- **Nada se corre bajo el ratón**: lo que cambie de sitio las filas o su alto espera a que se suelte el botón, o el clic se pierde. En una grilla con
  botones por línea, `PresionDelRaton` (`Services/Teclado`).

## Espera

Toda grilla, formulario o panel que espera datos lo dice. Las tablas, las líneas, el diálogo y las pestañas del kit lo traen
(`Cargando`); otra zona va dentro de `<IndicadorDeCarga Cargando="@_carga.Activa">`. En los dos casos, una `EstadoDeCarga` por zona:
`using var carga = _carga.Iniciar();` en el método que carga o guarda, y se apaga sola. El velo global
(`ILoadingService`) no se usa para esto. Lo exige `LasPantallasDicenQueEstanCargando`; al migrar un módulo se agrega a su lista
`ModulosMigrados`. Receta: [docs/manual/indicador-de-carga.md](../../../docs/manual/indicador-de-carga.md).

## Lo que lo vigila

| Qué | Dónde |
|---|---|
| Nada de elementos directos ni del motor de un componente que ya existe | `LasPantallasUsanElKit` |
| Ningún ancho, alto, tamaño de página ni estilo propio | `LasMedidasLasPoneElKit` |
| Ningún `.razor` de más de 400 líneas | `LasPantallasNoPasanDeSuTamano` |

Las tres están en `tests/IngenIA365ERP.Architecture.Tests/Principles/` y cada una tiene su lista de pendientes en
`Principles/Pendientes/`, con la cuenta de cada archivo. **La lista sólo se encoge**: falla si un archivo sube su cuenta o si aparece
uno nuevo que incumple, y también si una entrada sobra o dice más de lo que hay. Al tocar una pantalla de la lista no hace falta
limpiarla entera: basta con no sumarle; si se le quita, se baja su entrada (ver [tests/CLAUDE.md](../../../tests/CLAUDE.md)).

La revisión dice, línea por línea, qué va en vez de lo encontrado:

```powershell
node tools/scripts/revisar-pantalla.mjs src/Presentation/IngenIA365ERP.Shared/Pages/Recaudo/Caja.razor
```

Con Claude Code corre sola al guardar un `.razor` (`.claude/settings.json`) y avisa sin bloquear el guardado. Una excepción al
estándar se resuelve en el kit, nunca en la pantalla.

## Otras reglas de esta carpeta

- **Menú**: todo `NavLink` y todo `NavigateTo` del Centro de Reportes apunta a una página con `@page`
  (`TodoEnlaceDelMenuTieneSuPagina`). El menú oculta lo que el usuario no puede ver: `PermissionGate` y `ModuloHabilitado` viven aquí.
- **La cabecera `Authorization` la pone sólo el handler**: ningún cliente ni pantalla la pone a mano
  (`ElTokenDeSesionLoPoneElHandler`). Una consulta que la pantalla hace sola va como `RenovadorDeSesion.DeFondo`.
- **La persona se escribe en un solo sitio**, `Components/Personas/PersonaDialog`; las fichas de los roles la editan por ahí.
- **Adjuntos**: el archivo sube directo al almacén con `wwwroot/js/adjuntos.js`; nada de `InputFile` hacia el servidor.
- **El navegador se toca desde su archivo**: `webauthn.js` (llaves), `ventanas.js` (ventanas independientes), `adjuntos.js`,
  `valores.js`, `teclado.js`, `pos.js`. En `App.razor` todo CSS y JS va con `@Assets[...]`.
- **Syncfusion va por paquete de componente** en `IngenIA365ERP.Shared.csproj`, todos en la misma versión; el meta-paquete
  `Syncfusion.Blazor` no se referencia. Un componente nuevo trae su paquete.
- **Ningún texto del producto nombra al sistema anterior**: se dice «el sistema anterior» o «cifras de referencia».

La historia de por qué cada regla es así: [docs/historia/interfaz.md](../../../docs/historia/interfaz.md).
