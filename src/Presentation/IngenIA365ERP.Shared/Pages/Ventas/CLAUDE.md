# Guía de `Pages/Ventas` — facturas, cotizaciones y listas de precios

Primero la guía de la biblioteca: [../../CLAUDE.md](../../CLAUDE.md). Aquí sólo lo propio de Ventas.

- **`NuevaFactura.razor` es una ventana de cobro** (la factura de oficina): ayuda con F1 en cada campo y los pagos sólo en el panel
  único de medios (`LasPantallasDeCobroSonAgiles`). Su versión con el kit está en `Components/Ventas/FacturaConElKit/`, detrás del interruptor
  `nueva-factura`; las dos dibujan sobre `EstadoDeLaFacturaDeVenta`. Cotización, pedido, remisión y notas son **documentos con líneas**.
- **Lo confirmado no se edita.** La pantalla no ofrece corregir un documento confirmado: se anula con un documento nuevo (nota de
  anulación para lo electrónico). Un borrador sí se edita entero.
- **El precio acompaña a la unidad.** La lista de precios se cambia en la ventana del producto, con el buscador único (desde tres
  caracteres); la pantalla no guarda precios por su lado. La unidad que no sirve para la operación la rechaza el servidor.
- **Las cantidades van en `CampoDeValor` con `EsCantidad="true"`, nunca en `type="number"`**: el punto, como la coma, es el
  decimal, y los miles no se separan; el campo del navegador pierde la coma según el equipo (`LasCantidadesNoUsanElCampoNumericoDelNavegador`, también para Inventario y el POS).
- **Campos adicionales de venta** (la placa): los define la cooperativa, se sellan en el documento y son obligatorios al confirmar;
  la pantalla pinta los que le llegan, no una lista fija.
- **El cliente es una persona**: se busca con `PersonSearchPicker` y se crea con `PersonaDialog`. La cotización se confirma sin
  cliente salvo que la cooperativa diga lo contrario. Vendedores registra persona y rol en un paso.
- **Informes de ventas** (`/ventas/informes`): la tabla llega armada (`TablaExportable` con encabezado y bloques) y se pinta con
  `TablaDeReporte`; lo que no cuadra sale como renglón «Diferencia con…», la pantalla no lo esconde ni lo recalcula. La caja de una
  venta es donde se cobró.
- **Toda escritura lleva `Idempotency-Key`.**

Historia y porqués: [docs/historia/inventario-y-comercial.md](../../../../../docs/historia/inventario-y-comercial.md) y
[facturacion-electronica.md](../../../../../docs/historia/facturacion-electronica.md). Recetas:
`docs/manual/comercial-ventas-y-pos.md` y `unidades-precios-y-campos-de-venta.md`.
