# Guía de `Pages/Pos` — el punto de venta

Primero la guía de la biblioteca: [../../CLAUDE.md](../../CLAUDE.md). Aquí sólo lo propio del punto de venta.

- **`PuntoDeVenta.razor` es una ventana de cobro**: usa `PosLayout` (pantalla completa), todo por teclado, teclas reservadas en
  `wwwroot/js/pos.js`, ayuda con F1 en cada campo y los pagos **sólo en el panel único de medios**
  (`LasPantallasDeCobroSonAgiles`). La pantalla sólo dibuja: su lógica está en `Components/Pos/EstadoDelPuntoDeVenta` y sus piezas
  (lectura, referencias, diálogos, suspendidas, cobro y equipo).
- **El cobro no espera a la DIAN.** La pantalla no llama al canal de facturación: confirma la venta y entrega **siempre** la
  tirilla, con CUDE y QR si el documento ya validó y con «pendiente de validación DIAN» si no. Nada en esta carpeta bloquea al
  cajero esperando una respuesta de fuera.
- **Impresión directa**: una caja con `DirectPrint` imprime sin vista previa y con sus copias; la pantalla no abre el diálogo.
- **La caja es común con Recaudo.** «Mi caja» (`/pos/sesiones`), «Cajas del día» (`/pos/cajas`), el arqueo en dos pasos y el
  movimiento de efectivo usan las piezas de `Components/Comunes`. El movimiento de efectivo ofrece **las opciones que le da el
  servidor** para esa oficina y se registra en un paso; la pantalla no decide a dónde puede ir el dinero.
- **La referencia de la línea (la placa)** la pide el servidor con su rótulo; la pantalla la muestra y la manda. Comercial no
  conoce Transporte: aquí no se escribe ninguna regla de vehículos.
- **Medios de pago**: el número de la tarjeta no se guarda ni se muestra; sólo los últimos cuatro.
- **Toda escritura lleva `Idempotency-Key`**: un doble Enter no cobra dos veces.

Historia y porqués: [docs/historia/inventario-y-comercial.md](../../../../../docs/historia/inventario-y-comercial.md),
[recaudo-y-cajas.md](../../../../../docs/historia/recaudo-y-cajas.md) y
[facturacion-electronica.md](../../../../../docs/historia/facturacion-electronica.md). Recetas:
`docs/manual/comercial-ventas-y-pos.md`, `mi-caja-y-arqueo.md`, `caja-unica.md` y `emision-asincrona-y-mensajes-muertos.md`.

## Dos versiones (feature 036)

El punto de venta tiene dos versiones sobre la misma lógica (`Components/Pos/EstadoDelPuntoDeVenta` y sus piezas): la de hoy, en esta página, y la
del kit, en `Components/Pos/PuntoDeVentaConElKit/`, detrás del interruptor `punto-de-venta` (apagado). Un cambio de comportamiento va en la lógica,
no en una de las dos: si va en una sola, las dos dejan de hacer lo mismo. El cobro con el kit es el de la factura (`Components/Pagos/CobroConElKit/`).
