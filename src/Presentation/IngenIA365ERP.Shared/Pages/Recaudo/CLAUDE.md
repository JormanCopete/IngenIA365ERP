# Guía de `Pages/Recaudo` — la Caja y lo del supervisor

Primero la guía de la biblioteca: [../../CLAUDE.md](../../CLAUDE.md) (tabla del estándar, moldes, teclado, espera). Aquí sólo lo
que es propio de Recaudo.

- **`Caja.razor` es una ventana de cobro**: pantalla completa y todo por teclado. Las teclas de función están reservadas en
  `wwwroot/js/pos.js`; cada campo explica con F1 cómo se usa (`data-ayuda` o `Ayuda`) y los pagos se arman **sólo en el panel único
  de medios**. Lo vigila `LasPantallasDeCobroSonAgiles`. Una tecla nueva se escribe también en
  [docs/manual/teclado-y-atajos.md](../../../../../docs/manual/teclado-y-atajos.md).
- **`Caja.razor` sólo dibuja.** Su lógica está en `Components/Recaudo/EstadoDeLaCaja` y sus piezas: pagables, ítems, reglas en pantalla,
  cuotas de la cuenta, cobro, entrega del recibo, equipo y tabla de comandos.
- **La caja es común con el punto de venta.** «Mi caja» (`/recaudo/sesiones`), «Cajas del día» (`/recaudo/cajas`), el arqueo en dos
  pasos y el movimiento de efectivo usan las piezas de `Components/Comunes` (`AperturaDeCaja`, `ArqueoDeCaja`,
  `ConteoDelEfectivo`, `VentanaDeMovimientoDeEfectivo`, `TablaDeCajas`…). Un cambio de la caja se hace en la pieza común y se
  prueba en los dos lados.
- **La pantalla no decide reglas.** Qué se puede pagar, qué está vencido, el descuento por pago anticipado, el descuento de un
  concepto vario, el redondeo al peso y a dónde puede ir el efectivo los responde el servidor: la pantalla muestra lo simulado y
  confirma. Si algo cambió entre simular y confirmar, el servidor lo dice y la pantalla vuelve a mostrar; no recalcula por su cuenta.
- **Todo defecto es un parámetro de la cooperativa** (`Caja.ArqueoEstricto`, `Caja.FormaDeConteoDelEfectivo`,
  `Caja.SoloCajerosAsignados`, `Caja.SesionUnica`…): la pantalla lo lee, no lo supone. Los parámetros `RCD` se cambian en
  Configuración › Parámetros con el componente `ParametrosDelModulo`.
- **Textos**: ningún código técnico (`Receipts.Session.NotOpen`) como texto y ningún texto nombra al sistema anterior
  (`TextosDeRecaudoYTesoreriaTests`, que también recorre `Pages/Tesoreria` y los manuales `recaudo-*` y `tesoreria-*`).
- **Soportes** (la foto de la factura de un egreso, el acta de una remesa): suben directo al almacén con `SubirSoporte`; si se
  pueden borrar lo dice el servidor.

Historia y porqués: [docs/historia/recaudo-y-cajas.md](../../../../../docs/historia/recaudo-y-cajas.md). Recetas:
`docs/manual/mi-caja-y-arqueo.md`, `recaudo-manual-del-cajero.md`, `recaudo-manual-del-supervisor.md`, `caja-unica.md`,
`egresos-de-caja-simples.md` y `parametros-de-recaudo-y-tesoreria.md`.

## Dos versiones (feature 036)

La Caja tiene dos versiones sobre la misma lógica (`Components/Recaudo/EstadoDeLaCaja` y sus piezas): la de hoy, en esta página, y la del kit, en
`Components/Recaudo/CajaConElKit/`, detrás del interruptor `caja-de-recaudo` (apagado). Un cambio de comportamiento va en la lógica, no en una de las
dos. El cobro con el kit es el de la factura (`Components/Pagos/CobroConElKit/`). `Caja.razor` está en 399 líneas: lo nuevo va en un componente.
