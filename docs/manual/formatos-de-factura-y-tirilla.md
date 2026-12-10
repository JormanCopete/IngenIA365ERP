# Formatos de factura y tirilla: qué llevan y cómo poner el logotipo

Desde el 2026-12-03 la factura en carta y las tirillas (la del punto de venta en HTML y la representación gráfica en PDF) llevan lo que un
comprador espera leer en una factura. Las reimpresiones salen con el formato nuevo, porque la carta se vuelve a pintar cada vez.

## Qué sale

- **Encabezado.** Trae el logotipo si la cooperativa lo subió, el nombre, el NIT, la condición tributaria, la dirección, el municipio y el
  departamento, el teléfono y el correo.
- **Numeración.** La autorización de la DIAN con su número, prefijo, rango y vigencia.
- **Adquirente.** Nombre, tipo y número de identificación, dirección, ciudad, teléfono y correo. Cuando los hay, también la caja, el cajero y
  el vendedor.
- **Fechas y pago.** Las fechas de generación, expedición y vencimiento, la forma de pago (contado o crédito), el medio de pago y la fecha y
  hora en que la DIAN validó el documento.
- **Líneas.** Ítem, código, descripción, unidad, cantidad, valor unitario, porcentaje de descuento, porcentaje de IVA y subtotal.
- **Totales.**
  - En la carta y en el PDF de la tirilla: subtotal, descuento, base gravable, cada impuesto con su tarifa y el total.
  - En la tirilla del punto de venta, además: venta gravada, venta excluida, retenciones y cambio.
- **Cierre.**
  - «SON:» con el valor en letras.
  - El total de ítems.
  - La información tributaria: tarifa, base y valor de cada impuesto.
  - Los medios de pago.
  - El CUFE o CUDE con el QR.
- **Pie.** Quién fabricó el software y, en la carta, el número de página.

## Dónde se cambia cada dato

| Dato | Dónde |
|---|---|
| Logotipo | Administración → Facturación electrónica → «Logotipo de los impresos» (JPEG o PNG, hasta 1 MB). Permiso `ElectronicInvoicing.Settings.Manage`. |
| Teléfono | La empresa (Maestros → Empresa). |
| Municipio y correo | La configuración vigente de emisión electrónica (municipio DANE y correo del emisor). Si no la hay, la ciudad y el departamento de la empresa. |
| Condición tributaria | Los parámetros tributarios (`TAX`): responsable de IVA, gran contribuyente, autorretenedor y agente de retención de IVA. En el documento electrónico se toma lo que quedó sellado en su emisor. |
| Software y fabricante | Parámetros de facturación electrónica (`EINV`): `Impresos.NombreDelSoftware`, `Impresos.FabricanteDelSoftware` e `Impresos.NitDelFabricante`. Vacíos de fábrica: sin ellos no sale la línea. |

## El logotipo

- **Cuál se usa.** Sale el último que se subió. Para cambiarlo se sube otro; para quitarlo se borra.
- **Dónde sale.** En la factura (carta y tirilla), en la tirilla HTML del POS y, desde el 2026-12-10, en el recibo de caja de Recaudo: en la
  tirilla de 80 mm de la caja, en el recibo en carta, en el PDF que se envía por correo al pagador y en el que baja el asociado por el canal.
  Va arriba del nombre de la empresa.
- **Si falla.** Un logotipo que no se puede leer no impide imprimir: el documento sale sin él.
- **Cuándo se nota.** El cambio sale en la siguiente impresión. Cada réplica guarda en memoria los bytes de cada logotipo por su
  identificador, pero en cada impresión vuelve a preguntar cuál es el vigente.
- **Dónde se guarda.** Es un adjunto de la empresa del tipo `PrintLogo`.
