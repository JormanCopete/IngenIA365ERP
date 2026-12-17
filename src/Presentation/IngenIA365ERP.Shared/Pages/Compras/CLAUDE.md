# Guía de `Pages/Compras` — compra directa, recepciones y facturas del proveedor

Primero la guía de la biblioteca: [../../CLAUDE.md](../../CLAUDE.md). Aquí sólo lo propio de Compras.

- **Cantidades y precios con `CampoDeValor`, nunca `type="number"`.** El campo numérico del navegador pierde la coma
  según el equipo («1,5» queda en 15) y el error no se ve hasta el total. Lo vigila `LasComprasNoUsanElCampoNumericoDelNavegador`.
  El punto es siempre decimal, en cantidades y en precios (decisión del dueño del 2026-12-15, que reemplaza su pedido del 2026-12-10). En la
  cantidad, «15.680» es 15,68. En el precio sólo caben dos decimales: el campo no acepta «15.680» y pide escribir «15680» si son miles. En la cantidad, el campo lleva `EsCantidad="true"`.
- **Con el interruptor `compras`** (036, T431) la compra directa y la factura se dibujan con el kit, `Components/Compras/ComprasConElKit/`,
  sobre las mismas clases de estado. Lo que cambie en una versión se cambia en las dos; lo común va en la clase de estado, en
  `CatalogoDeLineasDeCompra` o en `ReglasDeLineasDeCompra`.
- **Las líneas se digitan con `LineasDeCompra`** (`Components/Compras`), el mismo componente en la compra directa, la recepción y
  la factura. Una pantalla de Compras es un **documento con líneas**; no se escribe otra grilla de líneas a mano.
- **El proveedor es una persona**: se elige con `SelectorDeProveedor` (`Components/Compras`), que busca con el buscador de
  personas y, si no existe, la crea con `PersonaDialog` y `RolSimpleInicial`, que la deja marcada como proveedor. Elegir una
  persona existente no la marca. F4 (`VentanaDeTercero`) busca igual, entre todas las personas, sin `FiltroRol` (decisión del dueño,
  2026-12-14), y con `AlCerrar` deja el cursor en el campo del producto.
- **Lo confirmado no se edita**: se anula con un documento nuevo. La pantalla muestra lo que el servidor calculó (impuestos,
  retenciones, neto por pagar) y no lo recalcula.
- **Toda escritura lleva `Idempotency-Key`.**

Historia y porqués: [docs/historia/inventario-y-comercial.md](../../../../../docs/historia/inventario-y-comercial.md). Recetas:
`docs/manual/inventario-documentos-y-kardex.md` y `alta-de-persona-desde-modulos.md`.
