---
name: "pantalla-nueva"
description: "Crea o rehace una pantalla del ERP (.razor) con el estándar de interfaz: elegir el molde, usar los componentes del kit (o el de Syncfusion que corresponde mientras el kit no exista) y pasar la revisión. Úsala antes de escribir una página o un componente de pantalla nuevo en IngenIA365ERP.Shared, y al partir una pantalla que pasa de 400 líneas."
argument-hint: "Qué pantalla es, en qué módulo y qué hace (por ejemplo: «lista de convenios de pagaduría en Cartera, con ficha»)"
user-invocable: true
disable-model-invocation: false
---

# Pantalla nueva

Una pantalla del ERP no se inventa: se arma con uno de los cinco moldes y con los componentes del estándar. Esta habilidad es el
paso a paso. Las reglas completas están en `src/Presentation/IngenIA365ERP.Shared/CLAUDE.md` y los ejemplos en
`docs/manual/estandar-de-interfaz.md`.

## Entrada

```text
$ARGUMENTS
```

Si no dice qué pantalla es, en qué módulo va y qué hace el usuario en ella, pregúntalo antes de escribir.

## 1. Lee lo que rige

1. `src/Presentation/IngenIA365ERP.Shared/CLAUDE.md`: la tabla del estándar, las medidas, los moldes, el teclado y la espera.
2. La guía de la carpeta del módulo, si la tiene (`Pages/Recaudo`, `Pages/Pos`, `Pages/Ventas`, `Pages/Compras`,
   `Pages/Contabilidad`, `Pages/Cartera`).
3. Una pantalla vecina del mismo molde, para seguir sus nombres, su cliente de la API y sus textos.

## 2. Elige el molde

| Si la pantalla… | Molde | Mira |
|---|---|---|
| lista registros y abre la ficha de uno para crearlo o editarlo | **Lista con ficha** | Personas, Productos |
| consulta con filtros y muestra el detalle de lo elegido, sin editar | **Consulta con detalle** | Estado de cuenta, Sesiones de caja |
| digita un documento con encabezado, líneas y totales | **Documento con líneas** | Comprobante, Compra, Cotización |
| cobra con público al frente, a pantalla completa y por teclado | **Ventana de cobro** | Caja, Punto de venta, Nueva factura |
| lleva un registro por estados, con acciones según el estado | **Trámite con estados** | Solicitud de crédito |

Di al usuario qué molde elegiste y por qué, en una línea. Si no encaja en ninguno, **pregunta antes de inventar otro**.

## 3. Arma la pantalla

- **Un componente por necesidad**, según la tabla del estándar. Si el componente del kit existe (`"existe": true` en
  `tools/scripts/estandar-de-interfaz.json`), se usa ése. Si todavía no existe, va el de Syncfusion que el kit va a envolver:
  `SfGrid`, `SfDialog`, `SfTab`, `SfTextBox`, `SfDropDownList`, `SfDatePicker`, `SfCheckBox`, `SfButton`.
- **Nunca** `<table>`, `<input>`, `<select>`, `<textarea>` ni `<button>` directos, ni `<InputText>` y parientes. Tampoco
  `SfSpinner`, `SfToast` ni `SfMultiSelect`: para eso están `IndicadorDeCarga`, `INotificationService` y `SeleccionMultiple`.
- **Dinero y cantidades** con `CampoDeValor`, nunca `type="number"`. **Personas, cuentas y productos** con sus buscadores
  (`PersonSearchPicker`, `BuscadorDeCuenta`, `SelectorDeProducto`). **Líneas de un documento** con `LineasDeCompra` o
  `LineasDeComprobante`; no escribas otra grilla de líneas.
- **Medidas del estándar**: diálogos de `560px`, `720px`, `900px`, `1100px` o `100%`; botones `e-primary`, `e-outline`,
  `e-danger` o `e-flat`, con `e-small` para el pequeño. Sin `style="…"`, sin anchos de columna, sin `Height=`, sin `PageSize=`,
  sin colores ni bloques `<style>`: lo que falte es una clase de `wwwroot/css/componentes.css`.
- **Espera por zona**: cada grilla, formulario o panel que carga o guarda va dentro de
  `<IndicadorDeCarga Cargando="@_carga.Activa">` con su `EstadoDeCarga` (`using var carga = _carga.Iniciar();`).
- **Teclado**: Enter recorre los campos y termina en el botón principal (`data-principal`); un elemento con `@onkeydown`,
  `@onkeyup` o `@onkeypress` lleva `data-enter="propio"` o `data-enter="avanza"`; los campos que lo necesiten explican su uso con
  `data-ayuda`. Los eventos de `SfGrid` van en `<GridEvents>`.
- **400 líneas como máximo.** Parte por zonas desde el principio: cada pestaña, diálogo o panel grande es un componente en
  `Components/<Módulo>/`; la lógica que no es de pantalla va a `Services/`.
- **La pantalla no decide reglas de negocio**: muestra lo que responde la API y manda lo que el usuario hizo. Permisos con
  `PermissionGate`; la sesión la pone el handler, nunca la pantalla.
- **Textos** en español llano, sin códigos técnicos y sin nombrar al sistema anterior.
- Si la página entra al menú, su enlace apunta a un `@page` que existe, con su permiso y su módulo.

## 4. Pasa la revisión

```bash
node tools/scripts/revisar-pantalla.mjs <ruta/de/la/pantalla.razor>
```

Una pantalla nueva tiene que salir con «nada» en Kit y en Medidas y «dentro del límite» en Tamaño. Si dice algo, corrige la
pantalla con lo que indica «Qué va en su lugar»; **no** agregues la pantalla a una lista de pendientes. Si tocaste una pantalla
que ya estaba en la lista, no puede subir su cuenta; si la bajaste, baja su entrada (ver `tests/CLAUDE.md`).

Luego, un proceso a la vez:

```bash
dotnet build tests/IngenIA365ERP.Architecture.Tests -m:1
dotnet test tests/IngenIA365ERP.Architecture.Tests --no-build --filter "FullyQualifiedName~LasPantallasUsanElKit|FullyQualifiedName~LasMedidasLasPoneElKit|FullyQualifiedName~LasPantallasNoPasanDeSuTamano|FullyQualifiedName~LasPantallasDicenQueEstanCargando|FullyQualifiedName~LosCamposConTeclasPropiasLoDicen|FullyQualifiedName~TodoEnlaceDelMenuTieneSuPagina"
```

## 5. Cierra

Di al usuario, en pocas líneas: el molde, los archivos creados, el resultado de la revisión y de las pruebas, y lo que no pudiste
comprobar (por ejemplo, el recorrido a mano en el navegador). Si necesitaste algo que ningún componente da, no lo resuelvas en la
pantalla: dilo, porque se resuelve en el kit.
