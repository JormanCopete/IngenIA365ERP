# Guía de `Pages/Contabilidad` — comprobantes, informes y matrices

Primero la guía de la biblioteca: [../../CLAUDE.md](../../CLAUDE.md). Aquí sólo lo propio de Contabilidad.

- **`Comprobante.razor` es un documento con líneas** y se digita con teclado. Las líneas van en `LineasDeComprobante`
  (`Components/Contabilidad`); la cuenta se busca con `BuscadorDeCuenta`. El borrador **se guarda con errores** y cada campo se
  valida al salir (el servidor responde con `lineNumber` y `field`): la pantalla marca el campo, no impide guardar. Contabilizar es
  otro permiso.
- **Con el interruptor `comprobante-contable`** (036, T436) el comprobante y la lista de comprobantes se dibujan con el kit,
  `Components/Contabilidad/ComprobanteConElKit/`, sobre las mismas clases de estado (`EstadoDelComprobante`, `EstadoDeLasLineas`,
  `EstadoDeLaListaDeComprobantes`). Un cambio de comportamiento va en ellas; uno de dibujo, en las dos versiones. Los recorridos corren con las dos.
- **Nada que mueva las filas se dibuja entre presionar y soltar el ratón**: el navegador no daría el clic (`SeleccionDeLineas`). Lo que se dice
  de todo el comprobante va, en la versión con el kit, en el pie.
- **Ningún aviso va dentro de una celda** (2026-12-21): ensanchaba la grilla. La celda se marca y el texto va en `FranjaDeAvisos`, de alto fijo. Las
  columnas van en porcentaje y las que se ven las decide `VistaDeDigitacion`; lo que hace falta corregir nunca queda oculto.
- **Los saldos de la línea activa** (tercero, documento cruce, centro, sucursal) los leen `FilaDeSaldosDeLinea`,
  `VentanaDeTercerosConSaldo` y `VentanaDeDocumentosCruce` de una `IFuenteDeSaldosContables`. Las notas de ajuste de Cartera usan
  estos mismos componentes con su propia fuente: un cambio aquí se prueba allá.
- **Lo contabilizado no se edita ni se borra: se reversa.** La pantalla no ofrece editar; lo que nació en otro módulo no se reversa
  desde Comprobantes, y el servidor lo dice. Si un soporte se puede borrar lo decide `canDelete` del servidor, no la pantalla.
- **No hay saldos guardados**: todo informe es una suma que hace el servidor. La pantalla no suma, no cambia signos (van por la
  naturaleza de la cuenta y el encabezado lo dice) y **omite las columnas ocultas** (clave que empieza con `_`), que sirven para
  navegar del informe al libro.
- **Los filtros de los informes** (`FiltrosDeInforme`) dicen el alcance de sucursal del usuario y, si queda vacío, por qué el
  informe sale vacío.
- **«Cargar desde archivo»** (038) es una sola ventana, `CargarComprobanteDesdeArchivo`, para las dos versiones de la lista: deja un borrador
  nuevo, y cualquier cambio después de revisar borra la revisión.
- **Cómo se lee un informe** (pesos, miles o millones; acumulado; comparado) va en `PresentacionDelInforme`, igual en Estados financieros e Informes;
  lo resuelve el servidor (`PresentedReportQuery`) y qué ofrece cada informe lo dice `FiltrosPorVista`. Al libro auxiliar se va en pesos.
- **El presupuesto** (042) tiene la ventana nueva en `Components/Contabilidad/Presupuesto/`, tras el interruptor `presupuesto`, sobre `EstadoDelPresupuesto`,
  `EstadoDeLosEscenarios` y `EstadoDeLosInformes`. Qué informes y columnas hay lo dice el servidor; qué opciones ofrece cada uno, `OpcionesDeInforme`.
- **Las cargas por plantilla** (auxiliares, apertura, formularios, exógena) son todo o nada: la pantalla muestra cada error con su
  fila y su columna.
- **Las subcarpetas `Cartera/`, `Inventario/`, `Recaudo/` y `Tesoreria/`** son las matrices y la completitud de cada módulo: ese
  módulo no conoce cuentas, las pone Contabilidad aquí.
- Todo enlace desde el Centro de Reportes apunta a una página que existe (`TodoEnlaceDelMenuTieneSuPagina`).

Historia y porqués: [docs/historia/contabilidad.md](../../../../../docs/historia/contabilidad.md). Recetas:
`docs/manual/contabilidad-contrato-de-contabilizacion.md` y `contabilidad-satelites.md`.
