# Estándar de interfaz

Para quien arma o cambia una pantalla del ERP. Dice qué componente va para cada necesidad, con un ejemplo, y cómo se arma cada
uno de los cinco tipos de pantalla.

La regla es una sola: **una necesidad, un componente**. El motor es Syncfusion y la pantalla no lo escribe directo: usa el
componente del **kit** (`src/Presentation/IngenIA365ERP.Shared/Components/Kit/`), que ya trae las medidas, el teclado, los textos
en español, el indicador de carga y la forma de decir un error. Así dos ventanas del mismo tipo se ven y se manejan igual, y un
arreglo se hace en un solo sitio.

## El kit

Existe completo desde la etapa 3 de la feature 036. Desde entonces el motor de cada fila ya no se escribe directo en una
pantalla: las que lo usaban están en la lista de pendientes y se van pasando al kit, primero las diez ventanas más usadas.

| Necesidad | Componente | Motor | Lo esencial |
|---|---|---|---|
| Lista o consulta | `TablaDeDatos` con `Columna` | `SfGrid` | Ordena, filtra, elige columnas y pagina de a 20; el tamaño que cada persona elija se le recuerda |
| Desglose corto de sólo lectura | `TablaDeDetalle` con `ColumnaDeDetalle` | propio | Pocas filas, total en el pie, fila elegible con Enter |
| Líneas de un documento | `LineasDeDocumento` con `ColumnaDeLinea` | propio | Enter recorre la línea y vuelve a la entrada; lector; Ctrl+Supr |
| Árbol | `ArbolDeDatos` con `ColumnaDeArbol` | `SfTreeGrid` | Filas planas que dicen su padre |
| Diálogo | `Dialogo` | `SfDialog` | Cinco tamaños; siempre modal; Esc cierra; el foco entra solo |
| Pestañas | `Pestanas` con `Pestana` | `SfTab` | Cada pestaña se pinta al abrirla y conserva lo escrito |
| Texto | `CampoTexto`, `CampoNota` | `SfTextBox` | Una línea o varias |
| Dinero y cantidad | `CampoDinero`, `CampoCantidad` | propio (`CampoDeValor`) | El punto es siempre decimal; los miles no se separan («50000») |
| Fecha y rango | `CampoFecha`, `RangoDeFechas` | `SfDatePicker`, `SfDateRangePicker` | Siempre día/mes/año |
| Lista corta | `CampoLista` | `SfDropDownList` | Pocas opciones en memoria |
| Lista corta de una línea | `CampoListaDeLinea` | propio: un select | La unidad o el centro de cada línea de un documento; sólo ahí |
| Lectura de códigos | `CampoDeLectura` | propio: un campo del navegador | Donde escribe el lector en una ventana de cobro; sólo ahí |
| Catálogo grande con búsqueda | `SelectorDeCatalogo` | `SfComboBox` | Busca en el servidor desde la segunda letra |
| Casilla e interruptor | `CampoCasilla`, `CampoInterruptor` | `SfCheckBox`, `SfSwitch` | El rótulo al lado |
| Selección múltiple | `SeleccionMultiple` | `SfMultiSelect` | Resume lo elegido |
| Botones y barra de acciones | `Boton`, `BarraDeAcciones` con `Accion` | `SfButton`, `SfToolbar` | Cuatro variantes, dos tamaños; se ocupa solo mientras su acción corre |
| Avisos | `INotificationService` (`Services`) | `SfToast` | Éxito, error, advertencia, información |
| Espera | `IndicadorDeCarga` (`Components/Shared`) | `SfSpinner` | Una espera por zona |

Lo que **no va nunca**: `<table>`, `<input>`, `<select>`, `<textarea>` y `<button>` escritos directo, ni los campos de formulario
de Blazor (`<InputText>`, `<InputNumber>`…), ni el motor de una fila de la tabla (`SfGrid`, `SfDialog`, `SfTextBox`…). Tampoco
`type="number"` para un valor: el campo numérico del navegador, según el equipo, lee «1,5» como 15 y el error no se ve hasta el total.

Para buscar una persona, una cuenta contable o un producto se usan sus buscadores de siempre (`PersonSearchPicker`,
`BuscadorDeCuenta`, `SelectorDeProducto`), no `SelectorDeCatalogo`.

### El catálogo vivo

Cada componente en cada estado (normal, con error, esperando, deshabilitado, los cinco tamaños de diálogo, las tablas y las líneas)
está en la página **`/dev/kit`**, con datos inventados. Sólo existe fuera de producción: en producción dice que la página no existe.
Para verlo en local, sin base de datos ni API:

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'; dotnet run --project src/Presentation/IngenIA365ERP.Web
```

y abrir `http://localhost:5000/dev/kit` (si la consola dice otro puerto, ése). Sin la variable el sitio corre como producción y la
página no aparece. Las capturas de referencia de cada componente están en
`tests/IngenIA365ERP.Navegador.Tests/Capturas/windows/kit/`; la prueba `Navegador.Tests.Kit.CatalogoDelKitTests` las compara con un
navegador en inglés, para vigilar que el formato sea el colombiano sea cual sea el idioma del navegador.

## Lo que todo campo trae

Todos los campos (`CampoTexto`, `CampoNota`, `CampoDinero`, `CampoCantidad`, `CampoFecha`, `RangoDeFechas`, `CampoLista`, `CampoListaDeLinea`,
`SelectorDeCatalogo`, `CampoCasilla`, `CampoInterruptor`) tienen los mismos parámetros y se enlazan con `@bind-Valor`:

| Parámetro | Qué hace |
|---|---|
| `Etiqueta` | El rótulo encima del campo (al lado en una casilla o un interruptor), unido al campo para el lector de pantalla |
| `Obligatorio` | El asterisco y `aria-required` |
| `Ayuda` | Lo que muestra F1 sobre el campo |
| `Nota` | Una línea de apoyo debajo |
| `Error` | El campo en rojo y el motivo debajo, en lugar de la nota. Vacío: sin error |
| `Deshabilitado`, `SoloLectura` | Lo obvio |
| `Ancho` | Ocupa toda la fila de la rejilla. Sin decirlo, una nota ocupa la fila y los demás una columna |
| `Id`, `Placeholder` | El id del control (sin él el kit pone uno) y el texto de muestra |

Lo que la pantalla le ponga de más (`data-lector`, `data-siguiente`, `data-sin-seleccion`…) va al control mismo. Los campos van
dentro de una `<div class="rejilla-campos">`, que los acomoda en columnas.

Un campo descubre solo algunos errores: lo escrito en `CampoDinero` que no es un valor, una fecha que no es fecha, una búsqueda que
falló. Los dice igual que los que manda la pantalla.

## Un ejemplo por componente

### Lista o consulta — `TablaDeDatos`

```razor
<TablaDeDatos TFila="AgenciaItem" Filas="@_filas" Cargando="@_carga.Activa" Error="@_error" AlAbrir="@Abrir">
    <Columna Campo="@nameof(AgenciaItem.Codigo)" Titulo="Código" EsClave="true" />
    <Columna Campo="@nameof(AgenciaItem.Nombre)" Titulo="Nombre" />
    <Columna Campo="@nameof(AgenciaItem.Cupo)" Titulo="Cupo" Formato="FormatoDeColumna.Dinero" />
    <Columna Campo="@nameof(AgenciaItem.Activa)" Titulo="Estado">@(context.Activa ? "Activa" : "Inactiva")</Columna>
</TablaDeDatos>
```

- `AlElegir` corre al elegir una fila (con clic o con las flechas); `AlAbrir`, con doble clic o con Enter sobre la fila (036: la
  tabla lleva `data-abrir` y `teclado.js` convierte ese Enter en el doble clic). Sin `AlAbrir`, Enter es de la grilla. Con un método
  (no una expresión), escriba `TFila`: Razor no lo deduce para el evento.
- `Formato`: `Texto`, `Entero`, `Dinero`, `Cantidad`, `Fecha` o `FechaHora`. Los números se alinean a la derecha solos.
- `Paginar`, `Filtrar` y `ElegirColumnas` vienen encendidos; `SinFilas` cambia el texto de la tabla vacía. Las columnas no llevan
  ancho ni la tabla tamaño de página: los pone el kit. Sin decir nada, las columnas se reparten el ancho por igual. Con muchas (más de seis o
  siete) los títulos se cortan: entonces cada una lleva `Ancho`, que es `Corta`, `Media`, `Larga` o `Amplia` (`AnchoDeColumna`), y la tabla se desplaza.
- El contenido de una `Columna` es una plantilla de la celda (`context` es la fila).
- Si la lista viene por páginas del servidor, el orden lo hace él: la `Columna` lleva `AlOrdenar`, que pide las filas ordenadas, y `Orden`, que dice
  cómo quedaron. Ordenar sólo la página que se ve engañaría (T436, la lista de comprobantes).

### Desglose corto de sólo lectura — `TablaDeDetalle`

Para pocas filas que sólo se leen: las cuotas de un crédito dentro de un diálogo, el desglose de un total.

```razor
<TablaDeDetalle Filas="@_cuotas" Titulo="Cuotas pendientes" SinFilas="No tiene cuotas pendientes." EnAlerta="@(c => c.EnMora)">
    <ColumnaDeDetalle Titulo="Cuota" Valor="@(c => c.Numero)" Formato="FormatoDeColumna.Entero" />
    <ColumnaDeDetalle Titulo="Vence" Valor="@(c => c.Vence)" Formato="FormatoDeColumna.Fecha" />
    <ColumnaDeDetalle Titulo="Valor" Valor="@(c => c.Valor)" Formato="FormatoDeColumna.Dinero" Total="true" />
</TablaDeDetalle>
```

`Total` suma la columna en el pie. Con `AlElegir` las filas se eligen con clic o Enter, y `Elegida` marca la elegida. Con `AlAbrir`, el
doble clic abre la fila, y Enter la elige y la abre, como en `TablaDeDatos` (036, T421). También tiene `Cargando` y `Error`. Por dentro es una tabla simple con los estilos de la grilla, no `SfGrid`: un diálogo con cinco `SfGrid` tardó
siete veces más en abrir que con cinco tablas simples (etapa 0, `specs/036-estandar-de-interfaz/research.md` §3).

Cuando hay que ordenar o filtrar lo que se consulta, la columna lleva `AlOrdenar` con `Orden` y `AlFiltrar` con `Filtro`: la tabla pone el título que
se pulsa y el campo bajo él, y la pantalla ordena y filtra sus filas (T436, las líneas de un comprobante contabilizado).

Si una fila despliega algo debajo, a todo lo ancho —el detalle de un producto, un cuadro para adjuntar—, va en `<BajoLaFila Context="f">` y `Desplegada`
dice cuáles lo muestran; las columnas pasan a ir dentro de `<ChildContent>`. Quien usa la tabla lo abre y lo cierra con un botón en una columna (T441,
«Productos que recoge» de la solicitud de crédito).

### Líneas de un documento — `LineasDeDocumento`

Las líneas de una compra, una venta o un comprobante, digitadas con teclado.

```razor
<LineasDeDocumento @ref="_tabla" Lineas="@_lineas" Editable="@_esBorrador" Entrada="compra-producto" Cambio="@MarcarCambio">
    <ColumnaDeLinea Titulo="Producto" Valor="@(l => l.Producto)" />
    <ColumnaDeLinea Titulo="Cantidad" Valor="@(l => l.Cantidad)" Formato="FormatoDeColumna.Cantidad"
                    Editar="@((l, v) => l.Cantidad = v)" Lector="true" Total="true" Ayuda="La cantidad recibida." />
    <ColumnaDeLinea Titulo="Costo" Valor="@(l => l.Costo)" Formato="FormatoDeColumna.Dinero" Editar="@((l, v) => l.Costo = v)" />
    <ColumnaDeLinea Titulo="Subtotal" Valor="@(l => l.Subtotal)" Formato="FormatoDeColumna.Dinero" Total="true" />
</LineasDeDocumento>
```

- `Entrada` es el id (sin `#`) del campo donde entra cada línea, casi siempre el buscador de producto: Enter en el último campo de
  una línea vuelve allí, y `Lector` manda allí lo que lee el lector de códigos.
- Una columna con `Editar` se digita con `CampoDeValor` (dinero o cantidad). Ctrl+Supr quita la línea donde está el foco y la
  papelera de cada fila también.
- `Huella` hace que cada fila se vuelva a dibujar sólo si cambió algo de ella: con 30 líneas, un Enter deja de redibujarlas todas. Es una función que
  devuelve, de una línea, **todo** lo que se ve y que no sale de una columna con `Valor`: las opciones de su lista, sus avisos, lo que cambia por otra
  línea. Una fila que se queda vieja es peor que una lenta: cada dato de la huella lleva su prueba (`LineasDeLaCompraTests`). Sin `Huella`,
  la tabla entera se dibuja con cada cambio.
- Si a una línea no le basta una celda por columna (el comprobante: varias seleccionadas, botones propios, saldos bajo la activa), la pantalla dibuja
  las filas en `Filas` y las columnas ponen sólo los títulos. Cada fila va en **su componente**, con un `ShouldRender` que compara lo que se ve de
  ella: así digitar en una no vuelve a dibujar las listas de las otras. `LineaDelComprobante` es el ejemplo.
- Después de agregar una línea, `_tabla.EnfocarCelda(indice, "cantidad")` deja el foco en su cantidad (la clave es el título en
  minúsculas, o `Clave`).
- `Resumen` y el pie dicen cuántas líneas hay y los totales de las columnas con `Total`; los totales del documento los calcula el
  servidor.
- `EditarOVacio`, en vez de `Editar`, cuando dejar la celda vacía quiere decir algo (sin precio, el de la lista): llega nulo, y `SiVacia` dice qué se lee
  en ella. `Bloqueada` es la celda que en algunas líneas se ve y no se digita.
- `SePuedenQuitar="false"` deja las líneas sin papelera, `AlQuitar` deja que las quite la pantalla, `Siguiente` cambia a dónde va Enter al terminar una
  línea, y `ConPie="false"` quita el pie donde la ventana ya pone los totales en el suyo.
- `Cargando` cubre las líneas con el indicador mientras la pantalla las trae o las guarda, y `Error` dice arriba lo que no se pudo
  hacer. Las líneas siguen a la vista debajo.

Es la tabla de líneas de compras llevada al kit, no la grilla de Syncfusion: en compras la grilla tardó 62 % más y perdió 28 de 30
lecturas del lector, y en el comprobante perdió lo digitado al abrir la línea siguiente (etapa 0, `research.md` §2). Las pantallas
que ya tienen su componente de líneas (`LineasDeCompra`, `LineasDeComprobante`) lo conservan hasta que les toque la etapa 4.

### Árbol — `ArbolDeDatos`

```razor
<ArbolDeDatos Filas="@_centros" Id="@nameof(Centro.Id)" Padre="@nameof(Centro.PadreId)" Cargando="@_carga.Activa">
    <ColumnaDeArbol Campo="@nameof(Centro.Nombre)" Titulo="Centro de costo" />
    <ColumnaDeArbol Campo="@nameof(Centro.Presupuesto)" Titulo="Presupuesto" Formato="FormatoDeColumna.Dinero" />
</ArbolDeDatos>
```

Las filas son planas y cada una dice su padre; la primera columna abre y cierra. `Recogido` lo muestra cerrado; `AlElegir` y
`AlAbrir` como en la tabla. No pagina.

### Diálogo — `Dialogo`

```razor
<Dialogo @bind-Visible="_abierto" Titulo="Nueva agencia" Tamano="TamanoDeDialogo.M" Cargando="@_guardado.Activa" Error="@_error">
    <ChildContent>
        <div class="rejilla-campos">@* los campos *@</div>
    </ChildContent>
    <Pie>
        <Boton Texto="Cancelar" Variante="VarianteDeBoton.Plano" AlPulsar="@(() => _abierto = false)" />
        <Boton Texto="Guardar" Variante="VarianteDeBoton.Principal" AlPulsar="@GuardarAsync" data-principal />
    </Pie>
</Dialogo>
```

- `Tamano`: `S` (560 px) para una confirmación o un motivo; `M` (720 px, el de siempre) para un formulario corto, como la ficha de
  un catálogo; `L` (900 px) para una ficha con secciones; `XL` (1.100 px) para una ficha con tablas; `Completo` para lo que ocupa
  la pantalla. Un diálogo que hoy mide otra cosa sube al tamaño siguiente; ninguno se encoge.
- `CursorDeLaPantalla` (036, T451): el cursor lo pone la pantalla, por ejemplo porque el primer campo no es donde se escribe. Sin él, unos
  400 ms después de abrir Syncfusion lleva el cursor al primer campo, aunque quien digita rápido ya vaya en el siguiente.
- Siempre modal, con equis y Esc para cerrar. `Cerrable="false"` sólo mientras algo no admite que se cierre (una firma en curso).
- Al terminar de abrirse pone el foco en su primer campo (o en el botón principal, si no tiene campos). Para empezar en otro, ese
  campo lleva `autofocus`; no se enfoca en `AlAbrir`, porque el diálogo enfoca después. El contenido se pinta sólo mientras está
  abierto.
- `Error` se ve arriba del contenido; `Cargando` vela el contenido, no el pie.

### Pestañas — `Pestanas`

```razor
<Pestanas @bind-Elegida="_pestana">
    <Pestana Titulo="Identificación">@* contenido *@</Pestana>
    <Pestana Titulo="Afiliación" Aviso="@_afiliacionConErrores">@* contenido *@</Pestana>
    <Pestana Titulo="Historia" Cargando="@_cargaDeLaHistoria.Activa">@* contenido *@</Pestana>
</Pestanas>
```

Cada pestaña se pinta la primera vez que se abre y conserva lo escrito al cambiar de pestaña. `Aviso` pone el punto rojo en la que
tiene algo por corregir; también hay `Deshabilitada` y `Visible`. No se arman pestañas con botones y un `@if`.

### Texto — `CampoTexto` y `CampoNota`

```razor
<CampoTexto Etiqueta="Nombre" Obligatorio="true" Maximo="120" @bind-Valor="_modelo.Nombre" Ayuda="Como sale en los informes." />
<CampoNota Etiqueta="Motivo" Maximo="500" @bind-Valor="_modelo.Motivo" Nota="Queda en la auditoría." />
```

`CampoTexto` tiene además `Limpiable`, `Tipo` (correo, teléfono…) y `AlEscribir` (cada letra, para buscar mientras se escribe);
`CampoNota`, `Renglones` y también `AlEscribir` (036, T426): sirve para un botón que espera la nota, que así se enciende al escribir.

### Dinero y cantidad — `CampoDinero` y `CampoCantidad`

```razor
<CampoDinero Etiqueta="Valor" @bind-Valor="_monto" Ayuda="Sin puntos de miles." />
<CampoDinero Etiqueta="Cuota" SinCentavos="true" @bind-Valor="_cuota" />
<CampoCantidad Etiqueta="Cantidad" Decimales="4" @bind-Valor="_cantidad" />
```

El valor es `decimal?`. `PermiteNegativos` admite negativos. Por dentro siguen siendo `CampoDeValor` y `LecturaDeValor`, no
`SfNumericTextBox`: éste leyó mal 17 de 44 casos («12.5» en un campo de dos decimales quedó en 125,00) y el campo actual, ninguno
(etapa 0, `research.md` §1). Una pantalla no escribe `CampoDeValor` directo.

**El punto es siempre decimal**, en cantidades y en dinero, igual que la coma (decisión del dueño del 2026-12-15; reemplaza las reglas
del 10 y del 14 de diciembre):

| Se escribe | Se lee |
|---|---|
| «1.500», «1,5» | 1,5 |
| «15.680» | 15.68 |
| «0.125» | 0.125 |
| «50000», «50 000» | cincuenta mil |
| «50.000» donde no van decimales o caben dos | no se acepta: «El punto es el decimal… si son miles, escriba 50000.» |
| «1.234,56», «1,234.56» (pegado de un informe) | 1234.56: el último separador es el decimal |
| «1.234.567» (pegado) | 1234567: no tiene otra lectura |
| «12.34.5», «0.125.000», «1.234,567,8» | no se entiende y lo dice |

Mientras el campo se puede editar muestra el valor **sin separar los miles** («50000», «1234.50»): corregir un dígito sobre «50,000»
dejaría una coma que ya no es de miles. Deshabilitado o de sólo lectura, y en el resto de la pantalla, los miles sí se separan. Un
`CampoDeValor` de las pantallas de hoy que sea una cantidad lleva `EsCantidad="true"`, que cambia cómo se dice el motivo.

Mientras un campo tenga escrito algo que no se entiende, `valores.js` detiene toda tecla y todo botón de la pantalla, dice el motivo y deja
el cursor en el campo. La pantalla no tiene que preguntar nada. Se puede salir con Esc, Tab, los enlaces y los botones que digan sólo
Cancelar, Cerrar, No, Volver o Quitar: un botón de salida con otro texto queda detenido como los demás.

Las cantidades de Ventas, el punto de venta e Inventario van igual desde el 2026-12-15; antes usaban `type="number"`, que según el
equipo leía «1,5» como 15. Lo vigila `LasCantidadesNoUsanElCampoNumericoDelNavegador`.

**Un valor con decimales no va en `SfNumericTextBox`**: en español se salta el punto y «1.5» queda en 15, sin aviso. Los enteros sí
pueden. Lo vigila `LosDecimalesNoUsanElCampoNumericoDeSyncfusion`, sin excepciones.

El campo conserva el valor anterior cuando no acepta lo escrito. Por eso, en una pantalla de hoy, el formulario va dentro de
`ValoresDelFormulario` y al guardar pregunta primero:

```razor
<ValoresDelFormulario @ref="_valores">
    <CampoCantidad Etiqueta="Tarifa (%)" Decimales="2" Maximo="100" @bind-Valor="_tarifa" />
</ValoresDelFormulario>
```

```csharp
if (await _valores.FaltaCorregirAsync()) return;   // avisa el motivo y lleva el cursor al campo
```

Si el formulario tiene `SfTab`, pregunta lo mismo en `TabEvents.Selecting` y cancela: al cambiar de pestaña Syncfusion quita el campo, y con
él lo que faltaba corregir (ver `Empleados.razor`).

`Minimo` y `Maximo` no acercan el valor al tope, como hacía Syncfusion: no lo aceptan y el motivo dice cuál es el tope.

### Fecha y rango — `CampoFecha` y `RangoDeFechas`

```razor
<CampoFecha TFecha="DateOnly?" Etiqueta="Fecha de corte" @bind-Valor="_corte" />
<RangoDeFechas Etiqueta="Período" @bind-Desde="_desde" @bind-Hasta="_hasta" />
```

`CampoFecha` sirve para `DateTime`, `DateTime?`, `DateOnly` y `DateOnly?` (`TFecha`), con `Minima` y `Maxima`. Lo que no es una
fecha queda escrito y en rojo. El rango (`DateTime?`) trae a un clic hoy, este mes, el mes anterior y este año.

### Lista corta — `CampoLista`

Pocas opciones que caben en la memoria: estados, tipos, periodicidades.

```razor
<CampoLista TItem="OpcionDeLista<string>" TValor="string" Etiqueta="Estado" Opciones="@_estados" @bind-Valor="_modelo.Estado" />
```

`OpcionDeLista<T>(Valor, Texto)` es la opción de siempre; con otro tipo, `TextoDe` y `ValorDe` dicen qué propiedades usar.
`Filtrable` deja escribir para buscar en la lista; `Cargando` dice que las opciones vienen en camino.
`DeshabilitadaDe` nombra la propiedad que dice si una opción se ve y no se puede elegir (036, T426); con `OpcionDeLista`,
`nameof(OpcionDeLista<string>.Deshabilitada)`. Sirve para lo que existe y hoy no toca, como la caja de otro cajero: diga en el texto por qué.
Con la lista cerrada, Enter pasa al campo siguiente, como en un select (036, T416); la lista se abre con Alt+↓ o escribiendo, y
abierta, Enter elige.
`FueraDelRecorrido` hace que Enter y Tab la pasen de largo: se elige con el ratón (036, T431). Es para la lista que casi nunca se cambia y que
estorbaría al digitar, como la unidad de una línea.

### Lista corta dentro de una línea — `CampoListaDeLinea`

La unidad, la recepción o el centro de **cada línea** de un documento. Va sólo ahí; en encabezados, filtros y diálogos va `CampoLista`.

```razor
<CampoListaDeLinea TValor="Guid" Opciones="@_unidades" Valor="@l.Unidad" ValorChanged="@(v => CambiarUnidadAsync(l, v))" Obligatorio="true" />
```

Es el select del navegador con el marco, el error y las medidas del kit. `CampoLista` cuesta unos 5 ms al nacer: una no se nota, treinta a la vez
sí (036, 2026-12-16). Las opciones son siempre `OpcionDeLista<T>`. Tiene `Cargando`, `SoloLectura`, `Deshabilitado` y `FueraDelRecorrido`, y el
mismo teclado: Enter avanza, Alt+↓ la abre, las flechas o escribir eligen. Muestra siempre lo que dice `Valor`: si la pantalla no acepta lo elegido,
vuelve a lo anterior. No busca dentro de la lista: si son tantas opciones que hay que buscar, no es una lista corta.

### Lectura de códigos — `CampoDeLectura`

El campo donde escribe el lector de códigos en una ventana de cobro (el punto de venta). Va sólo ahí; lo demás es `CampoTexto`.

```razor
<CampoDeLectura Id="pos-lectura" Etiqueta="Lectura" @bind-Valor="_texto" AlEscribir="@BuscarAsync"
                @onkeydown="@AlPulsarAsync" data-enter="propio" />
```

Es el campo del navegador con el marco, la ayuda de F1 y las medidas del kit (036, T451): el lector escribe un código entero en pocos milisegundos.
Cada tecla llega a `Valor` y avisa por `AlEscribir`. Como todo campo del kit, no atiende teclas: la pantalla le pone `@onkeydown` con
`data-enter="propio"`, que van al campo mismo, porque ahí Enter lee lo escrito y no pasa al campo siguiente.

### Catálogo grande con búsqueda — `SelectorDeCatalogo`

Cientos o miles de opciones: no se traen todas, se buscan en el servidor mientras se escribe.

```razor
<SelectorDeCatalogo TItem="OpcionDeLista<Guid>" TValor="Guid?" Etiqueta="Municipio" Buscar="@BuscarMunicipiosAsync"
                    @bind-Valor="_modelo.MunicipioId" Elegido="@_municipio" AlElegir="@(m => _municipio = m)" />

@code {
    private Task<IEnumerable<OpcionDeLista<Guid>>> BuscarMunicipiosAsync(string texto, CancellationToken ct) => …;
}
```

Busca desde `MinimoDeLetras` (2), cancela la búsqueda anterior y dice debajo si la búsqueda falló. `Elegido` es la opción que ya
estaba elegida al abrir la pantalla (para mostrar su texto); `AlElegir` entrega la opción entera.

### Casilla e interruptor — `CampoCasilla` y `CampoInterruptor`

```razor
<CampoCasilla Etiqueta="Activa" @bind-Valor="_modelo.Activa" />
<CampoInterruptor Etiqueta="Módulo encendido" Valor="@_encendido" ValorChanged="@CambiarModuloAsync" />
```

La casilla es para un sí o no de un formulario o de un filtro: en una ficha que se guarda con «Guardar», todo sí o no es casilla. El
interruptor es para encender o apagar algo que rige en cuanto se mueve, sin otro botón. La barra espaciadora los marca y Enter pasa
al campo siguiente.

### Selección múltiple — `SeleccionMultiple`

```razor
<SeleccionMultiple Opciones="@_clases" Seleccionados="@_elegidas" SeleccionadosChanged="@(v => _elegidas = v)"
                   TextoSinSeleccion="Todas" />
```

`Opciones` es una lista de pares (valor, texto). Sin nada elegido dice «Todos» (o `TextoSinSeleccion`).

### Botones y barra de acciones — `Boton` y `BarraDeAcciones`

```razor
<BarraDeAcciones Titulo="Acciones de la agencia" Deshabilitada="@_carga.Activa">
    <Accion Texto="Nueva agencia" Icono="e-icons e-plus" Variante="VarianteDeBoton.Principal" AlPulsar="@NuevaAsync" />
    <Accion Texto="Exportar" AlPulsar="@ExportarAsync" />
    <Accion Texto="Anular" Variante="VarianteDeBoton.Peligro" Derecha="true" AlPulsar="@AnularAsync" />
</BarraDeAcciones>

<Boton Texto="Guardar" TextoOcupado="Guardando…" Variante="VarianteDeBoton.Principal" AlPulsar="@GuardarAsync" data-principal />
```

Cuatro variantes y dos tamaños, nada más:

| `Variante` | Para qué |
|---|---|
| `Principal` | La acción de la zona: Guardar, Confirmar. Una por zona; con `data-principal`, Enter llega a ella al terminar los campos |
| `Secundario` (el de siempre) | Las demás acciones |
| `Peligro` | Lo que no se deshace: anular, eliminar |
| `Plano` | Cancelar, cerrar y las acciones dentro de una fila |

`Pequeno` es el tamaño pequeño. Mientras la acción de `AlPulsar` corre, el botón se deshabilita y muestra que espera (`TextoOcupado`):
no hay doble clic. `Ocupado` lo pone ocupado desde afuera y `Enviar` lo vuelve el botón que envía un formulario. En una pantalla
angosta, lo que no cabe en la barra pasa al menú «…»; la acción principal nunca.

### Avisos — `INotificationService`

```razor
@inject INotificationService Notification

@code {
    private async Task GuardarAsync()
    {
        var r = await Cliente.GuardarAsync(_modelo);
        if (!r.IsSuccess) { await Notification.ErrorAsync(r.ErrorMessage ?? "No se pudo guardar la agencia."); return; }
        await Notification.SuccessAsync("Agencia guardada.");
    }
}
```

`SuccessAsync`, `ErrorAsync`, `WarningAsync` e `InfoAsync`. El mensaje dice qué pasó y qué hacer, sin códigos técnicos. Un error
que pertenece a un diálogo o a una tabla va en su `Error`, a la vista, no en un aviso que se va.

### Espera — `IndicadorDeCarga`

Las tablas, las líneas, el diálogo y las pestañas del kit traen su espera (`Cargando`). Para otra zona:

```razor
<IndicadorDeCarga Cargando="@_carga.Activa">
    @* el formulario o el panel que espera *@
</IndicadorDeCarga>

@code {
    private readonly EstadoDeCarga _carga = new();

    private async Task CargarAsync()
    {
        using var carga = _carga.Iniciar();
        _filas = await Cliente.ListarAsync();
    }
}
```

Una `EstadoDeCarga` por zona; se apaga sola al salir del método. Receta completa: [indicador-de-carga.md](indicador-de-carga.md).

## Los cinco moldes

Toda pantalla es uno de estos cinco. Si la suya no encaja en ninguno, pregunte antes de armar un sexto. La plantilla completa de cada
uno, con su `@code`, compila y pasa la revisión tal como está: `.claude/skills/pantalla-nueva/plantillas/`. Se copia, se cambian la
ruta, los textos, el modelo y el cliente de la API (al final de su `@code`), y la forma se queda.

### 1. Lista con ficha — `lista-con-ficha.razor`

Para un catálogo o un maestro: Personas, Productos, Agencias.

```razor
<div class="pagina">
    <div class="page-header"><h1>Agencias</h1></div>

    <div class="rejilla-campos">
        <CampoTexto Etiqueta="Buscar" Placeholder="Código o nombre" @bind-Valor="_busqueda" Limpiable="true" />
        <CampoCasilla Etiqueta="Incluir inactivas" @bind-Valor="_conInactivas" />
    </div>
    <BarraDeAcciones>
        <Accion Texto="Consultar" Variante="VarianteDeBoton.Principal" AlPulsar="@CargarAsync" data-principal />
        <Accion Texto="Nueva agencia" Icono="e-icons e-plus" AlPulsar="@Nueva" />
        <Accion Texto="Abrir" Icono="e-icons e-edit" Deshabilitado="@(_elegida is null)" AlPulsar="@(() => Abrir(_elegida!))" />
    </BarraDeAcciones>

    <TablaDeDatos TFila="Fila" Filas="@_filas" Cargando="@_carga.Activa" Error="@_error" Filtrar="false"
                  AlElegir="@(f => _elegida = f)" AlAbrir="@Abrir">
        @* columnas *@
    </TablaDeDatos>
</div>

<Dialogo @bind-Visible="_fichaAbierta" Titulo="@_tituloDeLaFicha" Tamano="TamanoDeDialogo.M" Cargando="@_guardado.Activa" Error="@_errorDeLaFicha">
    <ChildContent><div class="rejilla-campos">@* los campos de la ficha *@</div></ChildContent>
    <Pie>
        <Boton Texto="Cancelar" Variante="VarianteDeBoton.Plano" AlPulsar="@(() => _fichaAbierta = false)" />
        <Boton Texto="Guardar" TextoOcupado="Guardando…" Variante="VarianteDeBoton.Principal" AlPulsar="@GuardarAsync" data-principal />
    </Pie>
</Dialogo>
```

La ficha es un diálogo (o un componente aparte si pasa de unas pocas secciones). Guardar cierra la ficha y vuelve a traer la lista,
no recarga la pantalla. La búsqueda va a la API, así que la tabla no trae su fila de filtros: una sola manera de buscar. Lo
obligatorio se revisa en la pantalla antes de mandar y se dice en el `Error` de cada campo (`EstaCompleta` en la plantilla); la API
lo revisa otra vez y lo que responda se dice arriba de la ficha.

### 2. Consulta con detalle — `consulta-con-detalle.razor`

Para mirar sin editar: Estado de cuenta, Sesiones de caja, un informe.

```razor
<div class="pagina">
    <div class="page-header"><h1>Sesiones de caja</h1></div>

    <div class="rejilla-campos">
        <RangoDeFechas Etiqueta="Período" @bind-Desde="_desde" @bind-Hasta="_hasta" />
        <CampoLista TItem="OpcionDeLista<string>" TValor="string" Etiqueta="Estado" Opciones="@Estados" @bind-Valor="_estado" />
    </div>
    <BarraDeAcciones>
        <Accion Texto="Consultar" Variante="VarianteDeBoton.Principal" AlPulsar="@ConsultarAsync" data-principal />
        <Accion Texto="Exportar" Icono="e-icons e-export" AlPulsar="@ExportarAsync" />
    </BarraDeAcciones>

    <TablaDeDatos TFila="Sesion" Filas="@_filas" Cargando="@_carga.Activa" Error="@_error" AlElegir="@ElegirAsync">
        @* columnas *@
    </TablaDeDatos>

    @if (_elegida is { } sesion)
    {
        <h2>Sesión @sesion.Numero</h2>
        <TablaDeDetalle Filas="@_movimientos" Titulo="Movimientos" Cargando="@_cargaDelDetalle.Activa" Error="@_errorDelDetalle">
            @* columnas, con Total en las de valor *@
        </TablaDeDetalle>
    }
</div>
```

Cada zona tiene su propia espera: elegir una fila no vela la tabla. Si los filtros deben quedar en la dirección, para que «atrás» y
un enlace compartido devuelvan a lo mismo, se usa `FiltrosEnLaDireccion` (`Components/Comunes`).

### 3. Documento con líneas — `documento-con-lineas.razor`

Para un documento que se digita: Comprobante, Compra, Cotización.

```razor
<div class="pagina" data-zona-teclado>
    <div class="page-header"><h1>Compra directa</h1></div>

    <IndicadorDeCarga Cargando="@_carga.Activa">
        <div class="rejilla-campos">
            @* encabezado: proveedor, fecha… *@
            <SelectorDeCatalogo TItem="OpcionDeLista<string>" TValor="string" Id="documento-producto" Etiqueta="Producto"
                                Buscar="@BuscarProductosAsync" @bind-Valor="_producto" AlElegir="@Agregar" />
        </div>
        <LineasDeDocumento @ref="_tabla" Lineas="@_lineas" Editable="@_esBorrador" Entrada="documento-producto" Cambio="@MarcarCambio">
            @* columnas: las que se digitan con Editar; Total en cantidad y subtotal *@
        </LineasDeDocumento>
    </IndicadorDeCarga>

    <BarraDeAcciones Deshabilitada="@(!_esBorrador)">
        <Accion Texto="Guardar borrador" TextoOcupado="Guardando…" AlPulsar="@GuardarBorradorAsync" />
        <Accion Texto="Confirmar" TextoOcupado="Confirmando…" Variante="VarianteDeBoton.Principal" AlPulsar="@ConfirmarAsync" data-principal />
    </BarraDeAcciones>
</div>
```

Se trabaja sin ratón: Enter recorre el encabezado y llega al producto; elegirlo agrega la línea con el foco en su cantidad
(`_tabla.EnfocarCelda`); Enter recorre la línea y vuelve al producto. Los totales del documento los calcula el servidor. El
borrador se guarda aunque tenga errores; lo confirmado no se edita. En una pantalla real el producto, la persona y la cuenta van con
sus buscadores (`SelectorDeProducto`, `PersonSearchPicker`, `BuscadorDeCuenta`).

### 4. Ventana de cobro — `ventana-de-cobro.razor`

Para cobrar con público al frente: Caja, Punto de venta, Nueva factura.

```razor
@layout PosLayout

<div class="pagina" data-zona-teclado>
    <BarraDeAtajos Comandos="@_comandos" Ejecutar="@Tecla" />
    <div class="rejilla-campos">@* el producto o la persona *@</div>
    <LineasDeDocumento … Entrada="cobro-producto" />
</div>

<DialogoDeCobro Visible="@_cobrando" Titulo="@($"Medios de pago · {Total:N0}")" IdConfirmar="cobro-confirmar"
                PuedeConfirmar="@(_cobro.Problema() is null)" Ocupado="@_trabajo.Activa" Confirmar="@CobrarAsync" Volver="@Volver">
    <PanelDeMediosDePago Cobro="@_cobro" Medios="@_medios" Cambio="@StateHasChanged" IdConfirmar="cobro-confirmar" />
</DialogoDeCobro>
```

- Pantalla completa (`PosLayout`), todo por teclado y nada que espere a un sistema de fuera: se cobra y se entrega la tirilla.
- Las teclas de función van en **una** `TablaDeComandos`: la misma tabla atiende la tecla (registrada en `teclado.js` con
  `ingeniaTeclado.registrar`) y el botón de `BarraDeAtajos`, así un botón y su tecla no pueden hacer cosas distintas. Las del punto
  de venta y la Caja están reservadas en `wwwroot/js/pos.js`.
- Los pagos se arman **sólo** en el panel único de medios (`PanelDeMediosDePago` dentro de `DialogoDeCobro`); ninguna ventana tiene
  su propio formulario de medios. Con el kit son `DialogoDelCobro`, que ya trae el panel, y `PanelDeCobroDelKit` (`Components/Pagos/CobroConElKit`).
- Un botón o una barra a donde llega el cursor con Enter y que hace algo definitivo lleva `data-sin-rebote`: un Enter sostenido, o el que llega antes de
  200 milésimas de haber recibido el cursor, no cuenta. Así dos Enter casi juntos no cobran sin querer.
- Una ventana de cobro nueva se arma con las piezas de las que existen (`Components/Pos`, `Components/Recaudo`, `Components/Pagos`).

### 5. Trámite con estados — `tramite-con-estados.razor`

Para un registro que avanza por pasos: la Solicitud de crédito.

```razor
<div class="pagina">
    <div class="page-header">
        <h1>Solicitud @solicitud.Numero</h1>
        <span class="badge">@solicitud.Estado</span>
    </div>

    <BarraDeAcciones Titulo="Acciones de la solicitud">
        @foreach (var accion in solicitud.Acciones)
        {
            <Accion Texto="@accion.Texto" Variante="@(accion.Peligrosa ? VarianteDeBoton.Peligro : VarianteDeBoton.Secundario)"
                    AlPulsar="@(() => Elegir(accion))" />
        }
    </BarraDeAcciones>

    <Pestanas @bind-Elegida="_pestana">
        <Pestana Titulo="Solicitante">…</Pestana>
        <Pestana Titulo="Condiciones" Aviso="@(solicitud.Observacion is not null)">…</Pestana>
        <Pestana Titulo="Historia"><TablaDeDetalle Filas="@solicitud.Historia">…</TablaDeDetalle></Pestana>
    </Pestanas>
</div>

<Dialogo @bind-Visible="_pidiendoMotivo" Titulo="@(_accion?.Texto ?? "")" Tamano="TamanoDeDialogo.S" Error="@_errorDelCambio">
    <ChildContent><CampoNota Etiqueta="Motivo" Obligatorio="@(_accion?.PideMotivo ?? false)" @bind-Valor="_motivo" /></ChildContent>
    <Pie>…Cancelar y Confirmar…</Pie>
</Dialogo>
```

Las acciones que se ofrecen salen del estado que da el servidor: la pantalla no decide qué se puede hacer en cada paso. Cada cambio
de estado pide su motivo cuando la regla lo pide y deja su fila en la historia. Cada pestaña grande va en su propio componente.

## Medidas

Las pone el kit, no la pantalla:

- **Diálogos**: S 560, M 720, L 900, XL 1.100 px o completo (`Tamano`).
- **Botones**: las cuatro variantes en dos tamaños (`Variante`, `Pequeno`).
- **Tablas**: un solo tamaño de página (20); si la persona lo cambia, se le recuerda en ese equipo. Las columnas no llevan ancho.
- **Formatos**: montos «1,234,567.50» (coma de miles y punto decimal, desde el 2026-12-21), fechas «31/12/2026», siempre, sea cual sea el idioma del navegador o del equipo.
- **Nada de `style="…"`**, altos, `PageSize=` ni clases de componente propias. Lo que falte es una clase de
  `wwwroot/css/componentes.css` con las medidas de `tokens.css`, y si es de un componente, se resuelve en el kit.
- **Un `.razor` no pasa de 400 líneas.** Lo que no cabe se parte en componentes de la pantalla o baja a un servicio.

## Teclado

Enter pasa al campo siguiente y en el último lleva al botón principal; F1 muestra la ayuda del campo; Esc cierra y nunca cancela
una operación; al entrar a un campo su contenido queda seleccionado. Los componentes del kit lo cumplen solos:

- Los campos ponen su `Ayuda` donde la busca F1 y no toman Enter.
- El diálogo es una zona de teclado y al terminar de abrirse pone el foco en su primer campo (o en el que lleve `autofocus`), así
  Enter y Esc llegan a él.
- Las líneas llevan el recorrido de Enter, el lector y Ctrl+Supr; la tabla de detalle elige su fila con Enter.
- Dentro de `TablaDeDatos` con `AlAbrir`, Enter abre la fila; sin él, y en `ArbolDeDatos`, Enter es de la grilla.

Lo que ve el usuario está en [teclado-y-atajos.md](teclado-y-atajos.md); las marcas que pone quien desarrolla (`data-enter`,
`data-ayuda`, `data-principal`, `data-zona-teclado`…) están en la guía de la carpeta, `src/Presentation/IngenIA365ERP.Shared/CLAUDE.md`.

## Las ventanas nuevas: el interruptor

En la etapa 4, cada ventana del piloto (feature 036) tiene dos versiones: la de hoy y la hecha con el kit. Las dos escriben lo mismo
por la misma API. Cuál se abre lo decide un interruptor, y apagado nadie nota nada.

**Por cooperativa**: Administración → Parámetros del sistema → `Interfaz.VentanasNuevas`. Lleva los códigos separados por coma, por
ejemplo `personas, productos`; vacío deja todas con la versión de hoy. Un código que no existe se rechaza y el aviso dice cuáles
valen. Los códigos son:

`personas` · `productos` · `estado-de-cuenta` · `sesiones-de-caja` · `compras` · `comprobante-contable` · `solicitud-de-credito` ·
`nueva-factura` · `punto-de-venta` · `caja-de-recaudo` · `presupuesto`

**Por usuario**: Mi perfil → Preferencias → «Ventanas nuevas». Cada persona marca las que quiere ver con la versión nueva en la
cooperativa activa, sin cambiarlas para nadie más. Las que enciende la cooperativa salen marcadas y no se pueden desmarcar. La
sección aparece cuando la primera ventana tiene su versión nueva.

Una ventana se abre con la versión nueva si la enciende la cooperativa **o** el usuario. Regresar es apagar: sin despliegue y sin
tocar datos. El cambio vale la próxima vez que se abre la ventana.

En el código, la página envuelve la versión de hoy en `VersionDeLaVentana` (`Components/Shared`) y le da la nueva. Mientras no se
sabe cuál va, muestra el indicador de carga; la página no cambia de ruta ni de clase de estado:

```razor
<VersionDeLaVentana Ventana="productos" Nueva="@Nueva">
    <div class="pagina">… la versión de hoy, tal cual …</div>
</VersionDeLaVentana>

@code {
    private EstadoDeLaListaDeProductos _estado = default!;
    private RenderFragment Nueva => @<ListaDeProductos Estado="@_estado" />;
}
```

Las dos versiones dibujan sobre la **misma clase de estado**, que la página crea. Esa clase no avisa cuando cambia: Blazor redibuja
el componente que atendió el evento. En la versión de hoy es la página entera; en la nueva, partida en piezas, es sólo la pieza. Si
una acción cambia algo que dibuja otra pieza (guardar recarga el título; un botón abre un diálogo que pone la página), la pieza avisa
al terminar con un `EventCallback` que le pasa la página (`AlCambiar="@StateHasChanged"`). En Productos lo hace la base de las
pestañas, `PiezaDeLaFicha`.

Al revés, lo que se avisa con cada tecla no debe redibujar una lista con grilla y filtros: cuestan más que la tabla de hoy y digitar
se vuelve lento. La búsqueda va con `SinRedibujar.Con(...)` (`Components/Shared/`) y la lista se redibuja cuando llegan las filas
(ver `ListaDeProductos`). Así se mide igual o más rápida que la de hoy.

El PR que trae la versión con el kit de una ventana suma su código a `VentanasNuevas.ConVersionNueva`
(`Services/Interfaz/VentanasNuevas.cs`); desde ahí Preferencias la ofrece. Los dos catálogos de códigos, el de la pantalla y el del
dominio (`Domain.Platform.VentanasNuevas`), los vigila `LasVentanasNuevasSonLasMismas`.

## Cómo se revisa

Una revisión dice, línea por línea, qué va en vez de lo que encontró:

```powershell
node tools/scripts/revisar-pantalla.mjs src/Presentation/IngenIA365ERP.Shared/Pages/Maestros/Agencias.razor
```

```text
src/Presentation/IngenIA365ERP.Shared/Pages/Maestros/Agencias.razor
  Kit:     1 elemento(s) directo(s); está en la lista de pendientes con 1: no puede subir.
  Medidas: 9 medida(s) propia(s); está en la lista de pendientes con 9: no puede subir.
  Tamaño:  dentro del límite.

  Línea por línea
    L   28  medida  un tamaño de página escrito en la pantalla (PageSize=)
    L   30  medida  un ancho fuera del estándar (Width=)
    …
    L  125  kit     un botón directo (<button>)

  Qué va en su lugar
    • un tamaño de página escrito en la pantalla (PageSize=) → el tamaño de página único de TablaDeDatos, que cada usuario cambia y se le recuerda
    …
```

Con `--todo` revisa todas las pantallas. Quien trabaja con Claude Code la recibe sola al guardar un `.razor`; avisa y no impide
guardar.

Tres pruebas de arquitectura lo exigen en cada cambio: `LasPantallasUsanElKit`, `LasMedidasLasPoneElKit` y
`LasPantallasNoPasanDeSuTamano`. Como hay cientos de pantallas anteriores al estándar, cada prueba tiene una **lista de
pendientes** con la cuenta de cada archivo, y esa lista sólo se encoge:

- una pantalla **nueva** nace cumpliendo;
- una pantalla de la lista **no puede sumar** incumplimientos;
- cuando se le quitan, se baja su entrada en la lista, y de ahí no vuelve a subir.

Cómo se baja la lista: `tests/CLAUDE.md`.

## Preguntas frecuentes

**Voy a corregir algo pequeño en una pantalla vieja. ¿Tengo que migrarla entera?** No. Basta con no sumarle: lo que agregue va con
el kit. Si de paso quita algo, baje su entrada en la lista.

**Necesito algo que ningún componente da.** No lo resuelva en la pantalla. Se resuelve en el kit, para todas: plantee el caso.

**Mi pantalla no cabe en 400 líneas.** Pártala por zonas: cada pestaña, cada diálogo y cada panel puede ser un componente en
`Components/<Módulo>/`. La lógica que no es de pantalla baja a un servicio de `Services/`.

**¿Por qué el kit no usa `SfGrid` para las líneas ni `SfNumericTextBox` para el dinero?** Porque la etapa 0 los midió y perdían
datos o tiempo frente a lo que ya había (`specs/036-estandar-de-interfaz/research.md`). Donde el motor de Syncfusion ganó, el kit lo
envuelve; donde perdió, el kit acoge el componente propio.
