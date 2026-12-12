# Estándar de interfaz

Para quien arma o cambia una pantalla del ERP. Dice qué componente va para cada necesidad, con un ejemplo, y cómo se arma cada
uno de los cinco tipos de pantalla.

La regla es una sola: **una necesidad, un componente**. El motor es Syncfusion y la pantalla no lo escribe directo: usa el
componente del **kit**, que ya trae las medidas, el teclado, los textos en español y el indicador de carga. Así dos ventanas del
mismo tipo se ven y se manejan igual, y un arreglo se hace en un solo sitio.

## Qué existe hoy y qué no

El kit **todavía no existe**: nace en la etapa 3 de la feature 036, en
`src/Presentation/IngenIA365ERP.Shared/Components/Kit/`, y entra componente por componente. Hoy sólo existen tres piezas del
estándar. Para todo lo demás se usa, mientras tanto, el componente de Syncfusion que el kit va a envolver.

| Necesidad | Componente del estándar | ¿Existe hoy? | Mientras tanto |
|---|---|---|---|
| Lista o consulta | `TablaDeDatos` | no | `SfGrid` dentro de `IndicadorDeCarga`, con sus eventos en `GridEvents` |
| Desglose corto de sólo lectura | `TablaDeDetalle` | no | `SfGrid` sin paginar (una sola tabla; varias en un diálogo, consultar antes) |
| Líneas de un documento | `LineasDeDocumento` | no | `LineasDeCompra` o `LineasDeComprobante`; no se escribe una grilla de líneas nueva |
| Árbol | `ArbolDeDatos` | no | `SfTreeGrid`, con sus eventos en `TreeGridEvents` |
| Diálogo | `Dialogo` | no | `SfDialog` con uno de los cinco anchos |
| Pestañas | `Pestanas` | no | `SfTab` |
| Texto | `CampoTexto`, `CampoNota` | no | `SfTextBox` (`Multiline` para una nota) |
| Dinero y cantidad | `CampoDinero`, `CampoCantidad` | no | `CampoDeValor` |
| Fecha y rango | `CampoFecha`, `RangoDeFechas` | no | `SfDatePicker`, `SfDateRangePicker` |
| Lista corta | `CampoLista` | no | `SfDropDownList` |
| Catálogo grande con búsqueda | `SelectorDeCatalogo` | no | `SfComboBox` con búsqueda en el servidor |
| Casilla e interruptor | `CampoCasilla`, `CampoInterruptor` | no | `SfCheckBox`, `SfSwitch` |
| Selección múltiple | `SeleccionMultiple` | **sí** | — |
| Botones y barra de acciones | `Boton`, `BarraDeAcciones` | no | `SfButton` en una de las cuatro variantes |
| Avisos | `INotificationService` | **sí** | — |
| Espera | `IndicadorDeCarga` | **sí** | — |

Lo que **no va nunca**, ni hoy ni después: `<table>`, `<input>`, `<select>`, `<textarea>` y `<button>` escritos directo, ni los
campos de formulario de Blazor (`<InputText>`, `<InputNumber>`…). Tampoco `SfSpinner`, `SfToast` ni `SfMultiSelect` directos: para
eso ya está su componente.

Para buscar una persona, una cuenta contable o un producto se usan sus buscadores de siempre (`PersonSearchPicker`,
`BuscadorDeCuenta`, `SelectorDeProducto`).

> Los ejemplos «con el kit» de este manual muestran la forma prevista de cada componente. Sus parámetros definitivos se fijan
> cuando el componente se construye, y este manual se corrige en ese mismo cambio.

## Un ejemplo por componente

### Lista o consulta — `TablaDeDatos`

Hoy:

```razor
<IndicadorDeCarga Cargando="@_carga.Activa">
    <SfGrid TValue="AgenciaItem" DataSource="@_filas" AllowPaging="true" AllowSorting="true" AllowFiltering="true">
        <GridEvents TValue="AgenciaItem" RowSelected="@AbrirAsync" />
        <GridColumns>
            <GridColumn Field="@nameof(AgenciaItem.Codigo)" HeaderText="Código" />
            <GridColumn Field="@nameof(AgenciaItem.Nombre)" HeaderText="Nombre" />
        </GridColumns>
    </SfGrid>
</IndicadorDeCarga>
```

- Los eventos van en `<GridEvents>`. Escritos como atributo del `SfGrid` compilan y nunca se disparan.
- Las columnas no llevan ancho y la tabla no escribe su tamaño de página: los pondrá `TablaDeDatos`.

Con el kit: `<TablaDeDatos Filas="@_filas" Cargando="@_carga.Activa" AlElegir="@AbrirAsync">` con sus columnas adentro; el
indicador de carga, el tamaño de página y el recuerdo de las columnas los trae puestos.

### Desglose corto de sólo lectura — `TablaDeDetalle`

Para pocas filas que sólo se leen: las cuotas de un crédito dentro de un diálogo, el desglose de un total.

Hoy:

```razor
<SfGrid TValue="CuotaItem" DataSource="@_cuotas">
    <GridColumns>
        <GridColumn Field="@nameof(CuotaItem.Numero)" HeaderText="Cuota" />
        <GridColumn Field="@nameof(CuotaItem.Vence)" HeaderText="Vence" Format="dd/MM/yyyy" />
        <GridColumn Field="@nameof(CuotaItem.Valor)" HeaderText="Valor" Format="N0" TextAlign="TextAlign.Right" />
    </GridColumns>
</SfGrid>
```

Con el kit: `<TablaDeDetalle Filas="@_cuotas">`, compacta y sin paginar. Por dentro es una tabla simple con los estilos de la
grilla, no `SfGrid`: un diálogo con cinco `SfGrid` tardó siete veces más en abrir que con cinco tablas simples (etapa 0,
`specs/036-estandar-de-interfaz/research.md` §3).

### Líneas de un documento — `LineasDeDocumento`

Las líneas de una compra, una venta o un comprobante: se digitan con teclado, Enter pasa de celda en celda y al final abre la
línea siguiente.

Hoy se usa el componente de líneas que ya existe para ese documento, por ejemplo en Compras:

```razor
<LineasDeCompra Lineas="@_lineas" Editable="true" Catalogo="@_catalogo" Cambio="@MarcarCambio" ElegirProducto="@ElegirProductoPara" />
```

Una pantalla nueva con líneas **no escribe su propia grilla**: usa `LineasDeCompra` o `LineasDeComprobante` si le sirven y, si no,
espera a `LineasDeDocumento` o se consulta antes. `LineasDeDocumento` será la tabla de líneas de hoy llevada al kit, no la grilla
de Syncfusion: en compras la grilla tardó 62 % más y perdió 28 de 30 lecturas del lector, y en el comprobante perdió lo digitado
al abrir la línea siguiente (etapa 0, `research.md` §2).

### Árbol — `ArbolDeDatos`

Hoy: `SfTreeGrid` con `IdMapping` y `ParentIdMapping`, sus eventos en `<TreeGridEvents>` y dentro de `IndicadorDeCarga`, como la
tabla. Con el kit: `<ArbolDeDatos Filas="@_cuentas" …>`.

### Diálogo — `Dialogo`

Hoy:

```razor
<SfDialog @bind-Visible="_abierto" Header="Nueva agencia" Width="560px" IsModal="true" ShowCloseIcon="true">
    <DialogTemplates>
        <Content>
            <IndicadorDeCarga Cargando="@_guardado.Activa" Texto="Guardando…">
                @* los campos *@
            </IndicadorDeCarga>
        </Content>
        <FooterTemplate>
            <SfButton CssClass="e-flat" OnClick="@(() => _abierto = false)">Cancelar</SfButton>
            <SfButton CssClass="e-primary" data-principal OnClick="@GuardarAsync">Guardar</SfButton>
        </FooterTemplate>
    </DialogTemplates>
</SfDialog>
```

El ancho es uno de los cinco del estándar: `560px` (S), `720px` (M), `900px` (L), `1100px` (XL) o `100%` (Completo). Un diálogo
que hoy mide otra cosa sube al tamaño siguiente; ninguno se encoge.

Con el kit: `<Dialogo @bind-Abierto="_abierto" Titulo="Nueva agencia" Tamano="TamanoDeDialogo.S">`.

### Pestañas — `Pestanas`

Hoy:

```razor
<SfTab>
    <TabItems>
        <TabItem>
            <ChildContent><TabHeader Text="Identificación" /></ChildContent>
            <ContentTemplate>@* contenido *@</ContentTemplate>
        </TabItem>
        <TabItem>
            <ChildContent><TabHeader Text="Afiliación" /></ChildContent>
            <ContentTemplate>@* contenido *@</ContentTemplate>
        </TabItem>
    </TabItems>
</SfTab>
```

No se arman pestañas con botones y un `@if`. Con el kit: `<Pestanas>` con una `<Pestana Titulo="…">` por cada una.

### Texto — `CampoTexto` y `CampoNota`

Hoy:

```razor
<SfTextBox @bind-Value="_modelo.Nombre" Placeholder="Nombre de la agencia" data-ayuda="Como sale en los informes." />
<SfTextBox @bind-Value="_modelo.Motivo" Multiline="true" data-ayuda="Queda en la auditoría." />
```

Con el kit: `<CampoTexto Rotulo="Nombre" @bind-Valor="_modelo.Nombre" Ayuda="…" Obligatorio />` y `<CampoNota …>`, con el rótulo,
la marca de obligatorio y el error en su sitio.

### Dinero y cantidad — `CampoDinero` y `CampoCantidad`

Hoy:

```razor
<CampoDeValor Valor="@_monto" ValorChanged="@(v => _monto = v)" Decimales="2" DecimalesSoloSiHay="true"
              Ayuda="Con o sin puntos de miles." />
```

`CampoDeValor` lee «50000», «50.000» y «50 000» como lo mismo. **Nunca `type="number"`**: el campo numérico del navegador lee
«15.680» como 15,68 y el error no se ve hasta el total.

Con el kit: `<CampoDinero @bind-Valor="_monto" />` y `<CampoCantidad @bind-Valor="_cantidad" Decimales="4" />`. Por dentro siguen
siendo `CampoDeValor` y `LecturaDeValor`, no `SfNumericTextBox`: éste leyó mal 17 de 44 casos («12.5» en un campo de dos
decimales quedó en 125,00) y el campo actual, ninguno (etapa 0, `research.md` §1). Cuando el kit exista, una pantalla no escribe
`CampoDeValor` directo: usa `CampoDinero` o `CampoCantidad`.

### Fecha y rango — `CampoFecha` y `RangoDeFechas`

Hoy:

```razor
<SfDatePicker TValue="DateTime?" @bind-Value="_desde" Format="dd/MM/yyyy" />
<SfDateRangePicker TValue="DateTime?" @bind-StartDate="_desde" @bind-EndDate="_hasta" Format="dd/MM/yyyy" />
```

Con el kit: `<CampoFecha @bind-Valor="_desde" />` y `<RangoDeFechas @bind-Desde="_desde" @bind-Hasta="_hasta" />`.

### Lista corta — `CampoLista`

Pocas opciones que caben en la memoria: estados, tipos, periodicidades.

Hoy:

```razor
<SfDropDownList TValue="string" TItem="OpcionDeCatalogo" @bind-Value="_modelo.Estado" DataSource="@_estados">
    <DropDownListFieldSettings Text="Nombre" Value="Codigo" />
</SfDropDownList>
```

Con el kit: `<CampoLista Rotulo="Estado" @bind-Valor="_modelo.Estado" Opciones="@_estados" />`.

### Catálogo grande con búsqueda — `SelectorDeCatalogo`

Cientos o miles de opciones: no se traen todas, se buscan en el servidor mientras se escribe.

Hoy: `SfComboBox` con `AllowFiltering="true"` y el evento `Filtering` (en `<ComboBoxEvents>`) consultando al servidor desde tres
caracteres. Para personas, cuentas y productos, sus buscadores: `PersonSearchPicker`, `BuscadorDeCuenta`, `SelectorDeProducto`.

Con el kit: `<SelectorDeCatalogo @bind-Valor="_modelo.CiudadId" Buscar="@BuscarCiudadesAsync" />`.

### Casilla e interruptor — `CampoCasilla` y `CampoInterruptor`

Hoy:

```razor
<SfCheckBox TChecked="bool" @bind-Checked="_conInactivos" Label="Incluir inactivos" />
<SfSwitch TChecked="bool" @bind-Checked="_modelo.Activo" />
```

La casilla es para una opción de un formulario o de un filtro; el interruptor, para encender o apagar algo que rige desde ya.
Con el kit: `<CampoCasilla Rotulo="Incluir inactivos" @bind-Valor="_conInactivos" />` y `<CampoInterruptor …>`.

### Selección múltiple — `SeleccionMultiple` (ya existe)

```razor
<SeleccionMultiple Opciones="@_clases" Seleccionados="@_elegidas" SeleccionadosChanged="@(v => _elegidas = v)"
                   TextoSinSeleccion="Todas" />
```

`Opciones` es una lista de pares (valor, texto). Vive en el kit (`Components/Kit`) desde la etapa 3; antes estaba en `Components/Comunes`.

### Botones y barra de acciones — `Boton` y `BarraDeAcciones`

Hoy:

```razor
<div class="toolbar">
    <SfButton CssClass="e-primary" OnClick="@NuevoAsync">Nueva agencia</SfButton>
    <SfButton CssClass="e-outline" OnClick="@ExportarAsync">Exportar</SfButton>
    <SfButton CssClass="e-danger" OnClick="@AnularAsync">Anular</SfButton>
    <SfButton CssClass="e-flat e-small" OnClick="@VerHistoriaAsync">Historia</SfButton>
</div>
```

Cuatro variantes y dos tamaños, nada más:

| Variante | Clase | Para qué |
|---|---|---|
| Principal | `e-primary` | La acción de la zona: Guardar, Confirmar. Una por zona |
| Secundario | `e-outline` | Las demás acciones |
| Peligro | `e-danger` | Lo que no se deshace: anular, eliminar |
| Plano | `e-flat` | Cancelar, cerrar y las acciones dentro de una fila |

El tamaño pequeño es `e-small`, junto a la variante. Con el kit: `<Boton Variante="VarianteDeBoton.Principal" AlPulsar="@NuevoAsync">`
y `<BarraDeAcciones>` para el grupo.

### Avisos — `INotificationService` (ya existe)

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

`SuccessAsync`, `ErrorAsync`, `WarningAsync` e `InfoAsync`. El mensaje dice qué pasó y qué hacer, sin códigos técnicos.

### Espera — `IndicadorDeCarga` (ya existe)

```razor
<IndicadorDeCarga Cargando="@_carga.Activa">
    @* la grilla, el formulario o el panel que espera *@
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

## Un ejemplo por molde

Toda pantalla es uno de estos cinco. Si la suya no encaja en ninguno, pregunte antes de armar un sexto.

### 1. Lista con ficha

Para un catálogo o un maestro: Personas, Productos, Agencias.

```razor
@page "/maestros/agencias"

<div class="pagina">
    <div class="page-header"><h1>Agencias</h1></div>

    <div class="toolbar">
        <SfTextBox @bind-Value="_busqueda" Placeholder="Buscar por código o nombre" />
        <SfButton CssClass="e-primary" OnClick="@NuevaAsync">Nueva agencia</SfButton>
    </div>

    <IndicadorDeCarga Cargando="@_carga.Activa">
        <SfGrid TValue="AgenciaItem" DataSource="@_filas" AllowPaging="true" AllowSorting="true">
            <GridEvents TValue="AgenciaItem" RowSelected="@AbrirFichaAsync" />
            <GridColumns>@* columnas *@</GridColumns>
        </SfGrid>
    </IndicadorDeCarga>
</div>

<SfDialog @bind-Visible="_fichaAbierta" Header="@_tituloDeLaFicha" Width="720px" IsModal="true" ShowCloseIcon="true">
    @* la ficha: campos, Cancelar y Guardar *@
</SfDialog>
```

La ficha es un diálogo (o un componente aparte si pasa de unas pocas secciones). Guardar cierra la ficha y refresca la fila, no
toda la pantalla.

### 2. Consulta con detalle

Para mirar sin editar: Estado de cuenta, Sesiones de caja, un informe.

```razor
<div class="pagina">
    <div class="page-header"><h1>Sesiones de caja</h1></div>

    <div class="toolbar">
        <SfDateRangePicker TValue="DateTime?" @bind-StartDate="_desde" @bind-EndDate="_hasta" Format="dd/MM/yyyy" />
        <SfDropDownList TValue="string" TItem="OpcionDeCatalogo" @bind-Value="_estado" DataSource="@_estados">
            <DropDownListFieldSettings Text="Nombre" Value="Codigo" />
        </SfDropDownList>
        <SfButton CssClass="e-primary" data-principal OnClick="@ConsultarAsync">Consultar</SfButton>
        <SfButton CssClass="e-outline" OnClick="@ExportarAsync">Exportar</SfButton>
    </div>

    <IndicadorDeCarga Cargando="@_carga.Activa">
        @* la tabla del resultado *@
    </IndicadorDeCarga>

    <IndicadorDeCarga Cargando="@_cargaDelDetalle.Activa">
        @* el detalle de la fila elegida: tarjetas (.info-card) y un desglose corto *@
    </IndicadorDeCarga>
</div>
```

Cada zona tiene su propia espera: elegir una fila no vela la tabla. Los filtros se quedan en la dirección de la página, para que
«atrás» y un enlace compartido devuelvan a lo mismo.

### 3. Documento con líneas

Para un documento que se digita: Comprobante, Compra, Cotización.

```razor
<div class="pagina" data-zona-teclado>
    <div class="page-header"><h1>Compra directa</h1></div>

    @* Encabezado: proveedor, fecha, bodega *@
    <IndicadorDeCarga Cargando="@_carga.Activa">
        <LineasDeCompra Lineas="@_lineas" Editable="@_esBorrador" Catalogo="@_catalogo" Cambio="@MarcarCambio" ElegirProducto="@ElegirProductoPara" />
    </IndicadorDeCarga>

    @* Totales: los calcula el servidor; la pantalla los muestra *@

    <div class="toolbar">
        <SfButton CssClass="e-outline" OnClick="@GuardarBorradorAsync">Guardar borrador</SfButton>
        <SfButton CssClass="e-primary" data-principal OnClick="@ConfirmarAsync">Confirmar</SfButton>
    </div>
</div>
```

Se trabaja sin ratón: Enter recorre el encabezado, entra a las líneas y al final lleva a Confirmar. El borrador se guarda aunque
tenga errores; lo confirmado no se edita.

### 4. Ventana de cobro

Para cobrar con público al frente: Caja, Punto de venta, Nueva factura.

- Usa `@layout PosLayout`: pantalla completa, sin menú.
- Todo por teclado. Las teclas de función están reservadas en `wwwroot/js/pos.js` y se muestran con `BarraDeAtajos`.
- Cada campo explica con F1 cómo se usa (`data-ayuda` o el parámetro `Ayuda`).
- Los pagos se arman **sólo** en el panel único de medios; ninguna ventana tiene su propio formulario de medios.
- Nada la bloquea esperando a un sistema de fuera: se cobra y se entrega la tirilla.

Una ventana de cobro nueva se arma a partir de las piezas de las tres que existen (`Components/Pos`, `Components/Recaudo`,
`Components/Comunes`), no desde cero.

### 5. Trámite con estados

Para un registro que avanza por pasos: la Solicitud de crédito.

```razor
<div class="pagina">
    <div class="page-header">
        <h1>Solicitud @_solicitud.Numero</h1>
        <span class="badge">@_solicitud.EstadoTexto</span>
    </div>

    <SfTab>
        <TabItems>@* Solicitante · Condiciones · Codeudores · Documentos · Historia *@</TabItems>
    </SfTab>

    <div class="toolbar">
        @foreach (var accion in _solicitud.Acciones)
        {
            <SfButton CssClass="@accion.Variante" OnClick="@(() => EjecutarAsync(accion))">@accion.Texto</SfButton>
        }
    </div>
</div>
```

Las acciones que se ofrecen salen del estado que da el servidor: la pantalla no decide qué se puede hacer en cada paso. Cada cambio
de estado pide su motivo cuando la regla lo pide y deja su fila en la historia.

> En el ejemplo, `accion.Variante` es una de las cuatro clases de botón. Hoy la revisión cuenta un `CssClass` calculado como un
> estilo propio; con el componente `Boton` deja de ser necesario.

## Medidas

Las pone el estándar, no la pantalla:

- **Diálogos**: 560, 720, 900 o 1.100 px, o completo.
- **Botones**: las cuatro variantes en dos tamaños.
- **Tablas**: un solo tamaño de página por defecto; si el usuario lo cambia, se le recuerda. Las columnas no llevan ancho.
- **Nada de `style="…"`**, altos ni clases de componente propias. Lo que falte es una clase de `wwwroot/css/componentes.css`
  con las medidas de `tokens.css`.
- **Un `.razor` no pasa de 400 líneas.** Lo que no cabe se parte en componentes de la pantalla o baja a un servicio.

## Teclado

Enter pasa al campo siguiente y en el último lleva al botón principal; F1 muestra la ayuda del campo; Esc cierra y nunca cancela
una operación. Lo que ve el usuario está en [teclado-y-atajos.md](teclado-y-atajos.md); las marcas que pone quien desarrolla
(`data-enter`, `data-ayuda`, `data-principal`, `data-zona-teclado`…) están en la guía de la carpeta,
`src/Presentation/IngenIA365ERP.Shared/CLAUDE.md`.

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
los componentes del estándar. Si de paso quita algo, baje su entrada en la lista.

**Necesito algo que ningún componente da.** No lo resuelva en la pantalla. Se resuelve en el kit, para todas: plantee el caso.

**Mi pantalla no cabe en 400 líneas.** Pártala por zonas: cada pestaña, cada diálogo y cada panel puede ser un componente en
`Components/<Módulo>/`. La lógica que no es de pantalla baja a un servicio de `Services/`.

**¿Y cuando exista el componente del kit?** Desde ese cambio su motor ya no se escribe directo en pantallas nuevas; las que lo
usaban entran a la lista de pendientes y se van pasando al kit, primero las diez ventanas más usadas.
