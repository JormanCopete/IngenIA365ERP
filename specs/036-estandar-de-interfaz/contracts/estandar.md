# Contrato del estándar de interfaz — 036

Qué se usa para cada cosa. Syncfusion es el motor por defecto; el kit son los moldes con las medidas ya puestas. Una pantalla no elige anchos, tamaños
de página ni estilos de botón: usa el componente del kit. **Una excepción vive en el kit, nunca en una pantalla.**

Cerrado el 2026-12-12 con las medidas de la etapa 0 ([research.md](../research.md)).

## La tabla

| Necesidad | Componente del kit | Motor | Qué reemplaza |
|---|---|---|---|
| Lista o consulta | `TablaDeDatos` | `SfGrid` (paginar, ordenar, filtrar, elegir columnas) | tablas a mano |
| Desglose corto de sólo lectura | `TablaDeDetalle` | **Propio**: tabla simple con los estilos de la grilla | tablas compactas dentro de diálogos |
| Líneas de un documento | `LineasDeDocumento` | **Propio**: la tabla de líneas de hoy, llevada al kit | las grillas de líneas de compras, ventas y comprobantes |
| Árbol | `ArbolDeDatos` | `SfTreeGrid` | — |
| Diálogo | `Dialogo`, en cinco tamaños | `SfDialog` | los anchos sueltos |
| Pestañas | `Pestanas` | `SfTab` | los juegos hechos a mano |
| Texto | `CampoTexto`, `CampoNota` | `SfTextBox` | `<input>` directos |
| Dinero y cantidad | `CampoDinero`, `CampoCantidad` | **Propio**: `CampoDeValor` con `LecturaDeValor` | campo de valor suelto y campos numéricos del navegador |
| Fecha y rango | `CampoFecha`, `RangoDeFechas` | `SfDatePicker`, `SfDateRangePicker` | campos de fecha del navegador |
| Lista corta | `CampoLista` | `SfDropDownList` | `<select>` |
| Catálogo grande con búsqueda | `SelectorDeCatalogo` | `SfComboBox` con búsqueda en el servidor | listas con cientos de opciones |
| Casilla e interruptor | `CampoCasilla`, `CampoInterruptor` | `SfCheckBox`, `SfSwitch` | casillas del navegador |
| Selección múltiple | `SeleccionMultiple` (ya existe) | `SfMultiSelect` | — |
| Botones y barra de acciones | `Boton`, `BarraDeAcciones` | `SfButton`, `SfToolbar` | las combinaciones de estilo sueltas |
| Avisos | servicio de notificaciones (ya existe) | `SfToast` | — |
| Espera | `IndicadorDeCarga` (ya existe) | `SfSpinner` | — |

## Las tres excepciones y por qué

Regla D-02: Syncfusion gana si iguala a lo actual (10 % de tolerancia en tiempo, cero teclas perdidas, los mismos casos). No igualó en estas tres:

| Componente | Lo que se midió | Dónde está el detalle |
|---|---|---|
| `CampoDinero`, `CampoCantidad` | `SfNumericTextBox` lee mal 17 de 44 casos («12.5» en un campo de dos decimales queda en 125,00). El campo actual, ninguno. | research.md §1 |
| `LineasDeDocumento` | En compras la grilla de Syncfusion tarda 62 % más y pierde 28 de 30 lecturas del lector; en el comprobante pierde lo digitado al abrir la línea siguiente. | research.md §2 |
| `TablaDeDetalle` | Un diálogo con cinco `SfGrid` tarda 7 veces más en abrir que con cinco tablas simples. | research.md §3 |

Los tres se ven igual que el resto del kit: mismos colores, alturas y tipografía (los de `tokens.css` y `componentes.css`).

Para volver a intentar alguna con Syncfusion (una versión nueva, por ejemplo) se repite la medición de la etapa 0 —el código está en la rama
`claude/036-etapa0-prueba-medida`— y se cambia **sólo el componente del kit**: ninguna pantalla se entera.

## Las medidas fijas

- **Columnas de una tabla**: repartidas por igual; con muchas, corta 110, media 150, larga 220 o amplia 320, por su nombre (`AnchoDeColumna`).
- **Diálogos**: S 560, M 720, L 900, XL 1.100 y Completo. Cada ancho actual sube al tamaño siguiente; ninguno se encoge.
- **Botones**: cuatro variantes (principal, secundario, peligro y plano) en dos tamaños.
- **Grillas**: un solo tamaño de página por defecto, con el cambio recordado por usuario.
- **Buscadores de persona, cuenta y producto**: se quedan como están en el piloto.

## Los cinco moldes

| Molde | Ejemplos |
|---|---|
| Lista con ficha | Personas, Productos |
| Consulta con detalle | Estado de cuenta, Sesiones de caja |
| Documento con líneas | Comprobante, Compra, Cotización |
| Ventana de cobro | Caja, Punto de venta, Nueva factura |
| Trámite con estados | Solicitud de crédito |

## Lo que una pantalla no hace

- No usa `<input>`, `<select>`, `<table>`, `<button>` ni un componente `Sf*` directo si el kit tiene el suyo.
- No fija anchos de diálogo, tamaños de página, anchos de columna ni clases de botón.
- No declara colores ni bloques `<style>` (regla que ya existía).
- No resuelve una excepción por su cuenta: si el kit no alcanza, se cambia el kit.

Lo vigilan las pruebas de arquitectura de la etapa 2 (`LasPantallasUsanElKit`, `LasMedidasLasPoneElKit`, `LasPantallasNoPasanDeSuTamano`), con una
lista de pendientes que sólo puede encoger.
