---
name: "pantalla-nueva"
description: "Crea o rehace una pantalla del ERP (.razor) con el estándar de interfaz: elegir el molde, partir de su plantilla, usar los componentes del kit (Components/Kit) y pasar la revisión. Úsala antes de escribir una página o un componente de pantalla nuevo en IngenIA365ERP.Shared, y al partir una pantalla que pasa de 400 líneas."
argument-hint: "Qué pantalla es, en qué módulo y qué hace (por ejemplo: «lista de convenios de pagaduría en Cartera, con ficha»)"
user-invocable: true
disable-model-invocation: false
---

# Pantalla nueva

Una pantalla del ERP no se inventa: se arma con uno de los cinco moldes y con los componentes del kit
(`src/Presentation/IngenIA365ERP.Shared/Components/Kit/`). Esta habilidad es el paso a paso. Las reglas completas están en
`src/Presentation/IngenIA365ERP.Shared/CLAUDE.md`, los parámetros de cada componente en `docs/manual/estandar-de-interfaz.md` y
cada componente en sus estados en la página `/dev/kit` (fuera de producción).

## Entrada

```text
$ARGUMENTS
```

Si no dice qué pantalla es, en qué módulo va y qué hace el usuario en ella, pregúntalo antes de escribir.

## 1. Lee lo que rige

1. `src/Presentation/IngenIA365ERP.Shared/CLAUDE.md`: la tabla del estándar, las medidas, los moldes, el teclado y la espera.
2. La guía de la carpeta del módulo, si la tiene (`Pages/Recaudo`, `Pages/Pos`, `Pages/Ventas`, `Pages/Compras`,
   `Pages/Contabilidad`, `Pages/Cartera`).
3. Una pantalla vecina del mismo molde, para seguir sus nombres, su cliente de la API y sus textos; **no su marcado**: las pantallas
   de referencia todavía no están en el kit (pasan en la etapa 4). El marcado sale de la plantilla.

## 2. Elige el molde

| Si la pantalla… | Molde | Mira |
|---|---|---|
| lista registros y abre la ficha de uno para crearlo o editarlo | **Lista con ficha** | Personas, Productos |
| consulta con filtros y muestra el detalle de lo elegido, sin editar | **Consulta con detalle** | Estado de cuenta, Sesiones de caja |
| digita un documento con encabezado, líneas y totales | **Documento con líneas** | Comprobante, Compra, Cotización |
| cobra con público al frente, a pantalla completa y por teclado | **Ventana de cobro** | Caja, Punto de venta, Nueva factura |
| lleva un registro por estados, con acciones según el estado | **Trámite con estados** | Solicitud de crédito |

Di al usuario qué molde elegiste y por qué, en una línea. Si no encaja en ninguno, **pregunta antes de inventar otro**.

## 3. Parte de la plantilla del molde

Cada molde tiene su plantilla completa en `.claude/skills/pantalla-nueva/plantillas/`: `lista-con-ficha.razor`,
`consulta-con-detalle.razor`, `documento-con-lineas.razor`, `ventana-de-cobro.razor` y `tramite-con-estados.razor`. Compilan y pasan
la revisión tal como están. Cópiala a su carpeta con el nombre de la pantalla (`Pages/<Módulo>/<Nombre>.razor`) y cambia la ruta,
los textos, el modelo y el cliente de la API: lo que está bajo «Cambie esto» al final de su `@code` se reemplaza por el cliente real
del módulo (`Services/`) y sus DTO. La forma (zonas, espera, errores, teclado) se queda.

## 4. Arma la pantalla

- **Un componente del kit por necesidad**, según la tabla del estándar: `TablaDeDatos`, `TablaDeDetalle`, `LineasDeDocumento`,
  `ArbolDeDatos`, `Dialogo`, `Pestanas`, `CampoTexto`, `CampoNota`, `CampoDinero`, `CampoCantidad`, `CampoFecha`, `RangoDeFechas`,
  `CampoLista` (dentro de una línea de documento, `CampoListaDeLinea`), `SelectorDeCatalogo`, `CampoCasilla`, `CampoInterruptor`, `SeleccionMultiple`, `Boton`, `BarraDeAcciones`.
  Los parámetros de cada uno, con ejemplo, están en el manual; si dudas, lee el componente en `Components/Kit/`.
- **Nunca** `<table>`, `<input>`, `<select>`, `<textarea>` ni `<button>` directos, ni `<InputText>` y parientes, ni el motor de
  Syncfusion de una fila (`SfGrid`, `SfDialog`, `SfTextBox`…), ni `SfSpinner`, `SfToast` o `SfMultiSelect`: para eso están el kit,
  `IndicadorDeCarga` e `INotificationService`.
- **Dinero y cantidades** con `CampoDinero` y `CampoCantidad`, nunca `type="number"`. **Personas, cuentas y productos** con sus
  buscadores (`PersonSearchPicker`, `BuscadorDeCuenta`, `SelectorDeProducto`).
- **Las medidas las pone el kit**: el diálogo dice `Tamano` (S, M, L, XL o Completo), el botón dice `Variante` (Principal,
  Secundario, Peligro o Plano) y `Pequeno`, la tabla no dice tamaño de página ni anchos. Sin `style="…"`, sin `Height=`, sin
  colores ni bloques `<style>`: lo que falte es una clase de `wwwroot/css/componentes.css`, y si es de un componente, se resuelve
  en el kit.
- **Espera y error por zona**: las tablas, las líneas y el diálogo tienen `Cargando` y `Error`; cada pestaña, `Cargando` y `Aviso`; cada campo, su `Error`. Una zona
  sin componente que espere va dentro de `<IndicadorDeCarga Cargando="@_carga.Activa">` con su `EstadoDeCarga`
  (`using var carga = _carga.Iniciar();`). Un error nunca se calla.
- **Teclado**: los campos del kit ya cumplen el contrato; pon `Ayuda` donde el uso no sea obvio (F1) y `data-principal` en el botón
  principal de cada zona. Un elemento propio con `@onkeydown`, `@onkeyup` o `@onkeypress` lleva `data-enter="propio"` o
  `data-enter="avanza"`.
- **Genéricos**: con `AlElegir` o `AlAbrir` apuntando a un método, escribe `TFila` en `TablaDeDatos`; `CampoFecha` lleva `TFecha` y
  `CampoLista` y `SelectorDeCatalogo`, `TItem` y `TValor`.
- **400 líneas como máximo.** Parte por zonas desde el principio: cada pestaña, diálogo o panel grande es un componente en
  `Components/<Módulo>/`; la lógica que no es de pantalla va a `Services/`.
- **La pantalla no decide reglas de negocio**: muestra lo que responde la API y manda lo que el usuario hizo. Lo obligatorio sí se
  revisa también en la pantalla antes de mandar, y cada falta se dice en el `Error` de su campo (Principio VIII; `EstaCompleta` en
  la plantilla de lista con ficha). Lo que la persona puede ver o hacer según su permiso, con `PermissionGate` y el permiso del
  módulo (las plantillas no traen ninguno: cada módulo tiene los suyos). La sesión la pone el handler, nunca la pantalla.
- **Sin ratón**: lo que se hace con una fila de `TablaDeDatos` va también en una acción de la barra que use la fila elegida
  (`AlElegir`); el doble clic (`AlAbrir`) es un atajo.
- **Una sola manera de buscar**: si la búsqueda va a la API, la tabla lleva `Filtrar="false"`.
- **Casilla o interruptor**: en una ficha que se guarda con «Guardar», todo sí o no es `CampoCasilla`; `CampoInterruptor` sólo para
  lo que rige en cuanto se mueve. **Tamaño del diálogo**: `M` para un formulario corto (la ficha de un catálogo), `S` para una
  confirmación o un motivo, `L` y `XL` para fichas con secciones o tablas.
- **Textos** en español llano, sin códigos técnicos y sin nombrar al sistema anterior.
- Si la página entra al menú, su enlace apunta a un `@page` que existe, con su permiso y su módulo.

## 5. Pasa la revisión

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

## 6. Cierra

Di al usuario, en pocas líneas: el molde, los archivos creados, el resultado de la revisión y de las pruebas, y lo que no pudiste
comprobar (por ejemplo, el recorrido a mano en el navegador). Si necesitaste algo que ningún componente da, no lo resuelvas en la
pantalla: dilo, porque se resuelve en el kit.
