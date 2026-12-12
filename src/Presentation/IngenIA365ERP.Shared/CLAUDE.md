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
| Lista o consulta | `TablaDeDatos` | `SfGrid` | no (etapa 3) |
| Desglose corto de sólo lectura | `TablaDeDetalle` | propio: tabla simple con los estilos de la grilla | no (etapa 3) |
| Líneas de un documento | `LineasDeDocumento` | propio: la tabla de líneas de hoy, llevada al kit | no (etapa 3) |
| Árbol | `ArbolDeDatos` | `SfTreeGrid` | no (etapa 3) |
| Diálogo | `Dialogo` (cinco tamaños) | `SfDialog` | no (etapa 3) |
| Pestañas | `Pestanas` | `SfTab` | no (etapa 3) |
| Texto | `CampoTexto`, `CampoNota` | `SfTextBox` | no (etapa 3) |
| Dinero y cantidad | `CampoDinero`, `CampoCantidad` | propio: `CampoDeValor` con `LecturaDeValor` | no (etapa 3) |
| Fecha y rango | `CampoFecha`, `RangoDeFechas` | `SfDatePicker`, `SfDateRangePicker` | no (etapa 3) |
| Lista corta | `CampoLista` | `SfDropDownList` | no (etapa 3) |
| Catálogo grande con búsqueda | `SelectorDeCatalogo` | `SfComboBox` (búsqueda en el servidor) | no (etapa 3) |
| Casilla e interruptor | `CampoCasilla`, `CampoInterruptor` | `SfCheckBox`, `SfSwitch` | no (etapa 3) |
| Selección múltiple | `SeleccionMultiple` (`Components/Comunes`) | `SfMultiSelect` | **sí** |
| Botones y barra de acciones | `Boton`, `BarraDeAcciones` (con `Accion`) | `SfButton`, `SfToolbar` | **sí** |
| Avisos | `INotificationService` (`Services`) | `SfToast` | **sí** |
| Espera | `IndicadorDeCarga` (`Components/Shared`) | `SfSpinner` | **sí** |

Los buscadores de persona (`PersonSearchPicker`), de cuenta contable (`BuscadorDeCuenta`) y de producto (`SelectorDeProducto`) se
quedan como están: no se reemplazan por `SelectorDeCatalogo`.

### Mientras el kit no existe

El kit nace en la etapa 3, en `Components/Kit/`. Hasta entonces, en lo que se escriba o se toque:

- **Nada de `<table>`, `<input>`, `<select>`, `<textarea>` ni `<button>` directos**, ni campos de formulario de Blazor
  (`<InputText>`, `<InputNumber>`…). Va el componente de Syncfusion de la fila que corresponde: `SfGrid`, `SfTextBox`,
  `SfDropDownList`, `SfDatePicker`, `SfCheckBox`, `SfButton`, `SfDialog`, `SfTab`…
- **Dinero y cantidades**: `CampoDeValor` (`Components/Comunes`), que lee «50000», «50.000» y «50 000» igual. Nunca
  `type="number"`: lee «15.680» como 15,68.
- **Líneas de un documento**: los componentes que ya existen (`LineasDeCompra`, `LineasDeComprobante`); no se escribe a mano una
  grilla de líneas nueva.
- **Desglose corto de sólo lectura**: `SfGrid` sin paginar para una sola tabla. Un diálogo con varias se consulta antes: cinco
  `SfGrid` lo abren siete veces más lento que cinco tablas simples, y por eso `TablaDeDetalle` será una tabla simple.
- **Lo que ya existe se usa siempre**: `IndicadorDeCarga` (no `SfSpinner`), `INotificationService` (no `SfToast`) y
  `SeleccionMultiple` (no `SfMultiSelect`).
- Los eventos de `SfGrid` y `SfTreeGrid` van en `<GridEvents>` / `<TreeGridEvents>`: como atributo del grid compilan y nunca se
  disparan (`LosEventosDeSyncfusionVanEnSuComponente`).

Cuando un componente del kit queda listo, se marca `"existe": true` en la tabla y desde ese cambio su motor ya no se escribe directo.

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
[docs/manual/teclado-y-atajos.md](../../../docs/manual/teclado-y-atajos.md). Los componentes del kit lo cumplen solos; mientras
tanto, cada pantalla lo cumple a mano:

- **Enter pasa al campo siguiente** dentro de su zona (`data-zona-teclado`, un diálogo o `.pagina`) y en el último lleva al botón
  principal (`data-principal`). No aplica dentro de una grilla ni de un editor de texto.
- Un elemento con `@onkeydown`, `@onkeyup` o `@onkeypress` **dice qué hace con Enter**: `data-enter="propio"` (lo usa) o
  `data-enter="avanza"` (tiene teclas propias y deja avanzar). Lo exige `LosCamposConTeclasPropiasLoDicen`.
- **F1** muestra la ayuda del campo: `data-ayuda="…"` o el parámetro `Ayuda` del componente.
- Otras marcas: `data-siguiente` (a dónde va Enter), `data-lector="#campo"` (a dónde va lo que lee el lector de códigos),
  `data-linea` (una línea de un documento), `data-prevenir` (teclas que no debe tomar el navegador). Al entrar a un campo su
  contenido queda seleccionado.
- **Esc cierra, nunca cancela una operación.** Las teclas de función de la Caja y del punto de venta están reservadas en
  `wwwroot/js/pos.js`; una pantalla con atajos los muestra con `BarraDeAtajos`.

## Espera

Toda grilla, formulario o panel que espera datos va dentro de `<IndicadorDeCarga Cargando="@_carga.Activa">`, con una
`EstadoDeCarga` por zona: `using var carga = _carga.Iniciar();` en el método que carga o guarda, y se apaga sola. El velo global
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
  `teclado.js`, `pos.js`. En `App.razor` todo CSS y JS va con `@Assets[...]`.
- **Syncfusion va por paquete de componente** en `IngenIA365ERP.Shared.csproj`, todos en la misma versión; el meta-paquete
  `Syncfusion.Blazor` no se referencia. Un componente nuevo trae su paquete.
- **Ningún texto del producto nombra al sistema anterior**: se dice «el sistema anterior» o «cifras de referencia».

La historia de por qué cada regla es así: [docs/historia/interfaz.md](../../../docs/historia/interfaz.md).
