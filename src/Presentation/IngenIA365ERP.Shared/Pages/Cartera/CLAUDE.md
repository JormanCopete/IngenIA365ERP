# Guía de `Pages/Cartera` — créditos, captaciones y aportes

Primero la guía de la biblioteca: [../../CLAUDE.md](../../CLAUDE.md). Aquí sólo lo propio de Cartera (y de `Captaciones/`).

- **Textos en un solo sitio**: `Services/Cartera/TextosDeCartera.cs` y sus vecinos. Ningún texto visible muestra un código técnico
  ni nombra al sistema anterior; lo vigila `TextosDeCarteraTests`, que también recorre los manuales `docs/manual/cartera*.md`.
- **Cartera no aplica pagos por pantalla.** Los pagos entran por Recaudo (el contrato de obligaciones) y los movimientos de las
  cuentas por el contrato de cuentas. Aquí no se escribe una pantalla que aplique, reverse o reparta un pago.
- **No hay saldos guardados**: lo que la pantalla muestra de un crédito o una cuenta lo calcula el servidor a la fecha pedida. La
  pantalla no suma cuotas ni recalcula intereses.
- **La solicitud de crédito es un trámite con estados**: los pasos y las acciones salen del estado que da el servidor; qué grupos
  se pueden corregir lo dice un parámetro, no la pantalla. Tiene dos versiones tras el interruptor `solicitud-de-credito`: la de hoy y la del kit
  (`Components/Cartera/SolicitudConElKit/`), sobre las mismas clases de estado. Un cambio de comportamiento va en la clase; uno de dibujo, en las dos.
- **Las corridas masivas** (cargos, cuotas y apertura de aportes, facturación) siguen un mismo recorrido: borrador, vista previa
  con huella, confirmar con motivo y avance por tandas que conduce la pantalla. Si la vista previa cambió, el servidor lo dice y
  se vuelve a mostrar.
- **Plazos y periodicidades regulatorias son informativos**: la pantalla avisa y no bloquea. Un layout sin cotejar se muestra como
  advertencia, nunca se esconde.
- **Notas de ajuste** (`/cartera/ajustes`): la grilla del comprobante usa los componentes de saldos de Contabilidad con su propia
  fuente; sus teclas (F7 terceros, F8 cruces, F9 guardar, F10 revisar) se muestran con `BarraDeAtajos`.
- **Datos personales**: el tablero y los informes agregados no muestran datos de personas; exportarlos pide su permiso.
- Varias pantallas de esta carpeta pasan de 400 líneas y no pueden crecer: lo nuevo va en `Components/Cartera/`.

Historia y porqués: [docs/historia/cartera.md](../../../../../docs/historia/cartera.md) y
[captaciones.md](../../../../../docs/historia/captaciones.md). Recetas: el índice `docs/manual/cartera.md` y
`docs/manual/cartera-captaciones.md`.
