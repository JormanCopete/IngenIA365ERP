# Libro auxiliar

Pantalla `/contabilidad/libro-auxiliar`. Permiso `Accounting.Reports.View`; exportar a Excel, PDF o Word pide `Accounting.Reports.Export`.

## La pantalla (2026-12-21)

- **Filtros**: al pulsar «Consultar» el panel se pliega y quedan a la vista los filtros aplicados. «Filtros» lo vuelve a abrir.
- **Saldos**: arriba van el saldo inicial, los débitos, los créditos y el saldo final de lo que se está viendo. Donde se juntan cuentas de
  distinta naturaleza (las clases, una lista de auxiliares) sólo van débitos y créditos, porque sus saldos no se suman.
- **Exportar**: un solo botón; al pulsarlo ofrece Excel, PDF y Word.
- **La tabla se desplaza por dentro**: su encabezado y sus totales siguen a la vista, y el camino se queda arriba.

## Tres formas de verlo

- **Árbol del plan** (por defecto). Se baja con un clic, nivel por nivel: clase › grupo › cuenta › subcuenta › auxiliar › tercero ›
  documento cruce › comprobante › línea. Cada fila muestra saldo inicial, débitos, créditos y saldo final.
- **Sólo cuentas de movimiento** (casilla en los filtros, 2026-11-15). Lista sólo las auxiliares, sin clases ni grupos. Un clic en una
  abre sus **movimientos**:
  - primero la fila «Saldo inicial», el saldo con que la cuenta llega a la fecha inicial;
  - luego cada línea en orden de fecha y comprobante, con su saldo corrido;
  - al final, la fila «Saldo final».

  La casilla queda guardada para el usuario: la próxima vez el libro abre como lo dejó.
- **Mostrar movimientos de cada cuenta** (casilla en los filtros, 2026-12-20). Con una cuenta, un rango de cuentas o una rama, la
  primera pantalla trae **todas** las cuentas de movimiento del filtro, cada una en un grupo que se abre y se cierra: su código y
  nombre, «Saldo inicial», cada movimiento con su saldo corrido y las columnas elegidas, y «Saldo final». Al pie, los débitos y
  créditos de todas (los saldos de cuentas distintas no se suman). Sin filtro de cuenta, la consulta lo pide. En pantalla se ven
  hasta 20.000 movimientos: con más, el aviso pide acotar las fechas o las cuentas, y Excel, PDF y Word sí lo traen completo.
  También queda guardada para el usuario.

## Líneas por página

Las tablas del libro se ven por páginas: abajo se elige cuántas líneas trae cada una (10, 20, 50 o 100; de entrada, 20). El tamaño
que se elija queda recordado para el usuario en ese navegador, el mismo de las otras tablas del ERP. Los totales del pie son siempre
los de todo el libro, no los de la página. Excel, PDF y Word traen todo, sin páginas.

## Por dónde se va

Cada miga dice qué es: «Clase 1 Activo › Cuenta 1105 Caja › Tercero … › Doc. cruce … › Comprobante …». «‹ Subir a …» lleva a la
cuenta superior, y cada miga lleva a su nivel, también en los movimientos de una cuenta de «Sólo cuentas de movimiento»
(2026-12-21). La primera miga vuelve a la lista. Debajo se lee qué se está viendo, el período y a qué hora se consultó. La posición queda en la dirección de la
página: **Atrás** del navegador vuelve a donde estaba, y recargar o compartir el enlace abre en el mismo sitio con los mismos filtros.

Al subir o ir Atrás, lo que ya se había visto aparece **al instante**, en la misma página y con la fila por la que se entró resaltada
(2026-12-21). Son los datos de la hora que dice la pantalla: si después se contabilizó algo, **Consultar** los trae de nuevo.

## El filtro de cuenta

Una cuenta sola en «Cuenta desde», sin «hasta», es **esa cuenta y lo que cuelga de ella**: «1105» trae 110505, 11050501…, y nada
de pasivo ni de patrimonio. Hasta el 2026-11-15 traía todo lo que venía después de 1105. Con «desde» y «hasta» es un rango, como
siempre. La regla aplica a todos los informes contables.

## Columnas de los movimientos

El botón **Columnas y letra** deja elegir qué se ve en los movimientos:

- fecha
- tercero
- documento del tercero
- centro de costo
- documento cruce
- descripción
- sucursal

Comprobante, débito, crédito y saldo van siempre. La elección queda en las preferencias del usuario, en cualquier equipo, y es la
misma que sale al exportar. Sin elegir nada: fecha, tercero, centro de costo, documento cruce y descripción.

## Decimales

Todos los valores llevan dos decimales, con coma de miles y punto decimal: `1,234,567.89` (2026-12-21). Así salen en la pantalla, en la
ventana del comprobante, en el PDF y en el Word. En Excel son números con dos decimales y los separadores los pone la configuración
regional de cada equipo. Por ahora sólo este informe los muestra así; los demás siguen con el formato de siempre.

## Tamaño de letra

**A−** y **A+**, sobre la tabla o en «Columnas y letra», cambian la letra de las tablas y de la ventana del comprobante: pequeña, normal,
grande y muy grande. Se guarda al elegirlo, para el usuario y en cualquier equipo. Los archivos no cambian.

## Ver un comprobante

Un clic en un movimiento abre el comprobante en una ventana, con todas sus líneas, sin salir del libro. «Abrir en su pantalla» lleva a
`/contabilidad/comprobantes/{id}`.

## Técnico

- La pantalla pagina con `TablaDeReporte Paginar` (sobre `PaginadorDeFilas` del kit) y `TablaDeInforme Paginar` (cuenta líneas,
  `PageSizeMode.All`); el tamaño lo guarda `TamanoDePaginaRecordado`. Las dos tablas sólo se repintan si cambia la tabla, y el
  comprobante va en `VentanaDeComprobante`, que abre y cierra sin repintar el libro.
- Lo ya visto lo guarda `MemoriaDelLibro` mientras la pantalla está abierta (20 consultas o 40.000 filas, lo menos usado sale primero);
  salir de la pantalla o cambiar de cooperativa lo borra. La fila por la que se entró va en `FilaMarcada` de las dos tablas.
- Los saldos de arriba son `resumen` en la respuesta, los mismos de la fila de totales; los archivos no lo pintan.
- El nodo `entries:<código>` de `GET /api/reports/accounting/ledger` devuelve los movimientos.
- `onlyMovement=true` cambia la raíz por la lista plana de auxiliares.
- `showEntries=true` (con `accountFrom`/`accountTo`, `accountPublicId` o `niifItem`) cambia la raíz por los movimientos de cada
  cuenta, filas con `Nivel`/`Clase` y columnas ocultas `_id`/`_padre`. Sin cuenta: `Accounting.Report.DetailNeedsAccount`; más de
  20.000 líneas en json: `Accounting.Report.DetailTooLarge`. La exportación queda auditada con `node: "detail"`.
- Toda respuesta trae `camino`: los pasos hasta el nodo con su nivel, su texto y su nodo, de donde salen las migas.
- La dirección de la pantalla lleva los filtros, `node` y, bajo un comprobante, `parent` (de dónde se abrió).
- `columns=` recibe los códigos de `Domain/Accounting/ColumnasDelLibroAuxiliar`, separados por coma.
- Las preferencias del usuario son `contabilidad.libro-auxiliar.columnas` y `contabilidad.libro-auxiliar.solo-movimiento` y
  `contabilidad.libro-auxiliar.movimientos-por-cuenta`, más `contabilidad.libro-auxiliar.tamano-de-letra`
  (`LetraDelLibroAuxiliar`, una clase alrededor de las tablas).
- Los valores son `TipoDeColumna.MontoContable`; el ancho de sus columnas en el PDF lo dice `ColumnaExportable.Ancho`.
- La pantalla repite el catálogo de columnas. Lo vigila `LasColumnasDelLibroAuxiliarSonLasMismas`.
