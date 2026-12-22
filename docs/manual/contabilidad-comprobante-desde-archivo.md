# Cargar un comprobante desde un archivo

**Dónde**: Contabilidad › Comprobantes › **Cargar desde archivo**. Permisos: `Accounting.Vouchers.Create` **y** `Accounting.Vouchers.Import`; sin los
dos no se ve el botón. El segundo es nuevo: lo tiene el administrador de la cooperativa y a los demás roles se les asigna. Feature 038.

## Cómo se usa

1. Elija el **tipo**, la **fecha** y escriba la **descripción**. No van en el archivo.
2. **Descargue la plantilla** y llene una fila por línea. La **guía en PDF** explica cada columna. También sirve un `.csv` o un `.txt` con los
   mismos encabezados.
3. Elija el archivo y pulse **Revisar**. No guarda nada: muestra los totales y, debajo de cada línea con error, la columna y qué hacer.
   **Revisión en Excel** baja el mismo archivo con los errores al lado.
4. Corrija el archivo, **vuelva a elegirlo** y revíselo hasta que no tenga errores.
5. **Cargar como borrador** lo guarda y lo abre. **Contabilizar** es un paso aparte, de quien tenga ese permiso.

## Las columnas

| Columna | Cuándo se llena |
|---|---|
| `cuenta` | Siempre: el código completo de una cuenta de movimiento. |
| `debito`, `credito` | Una de las dos, nunca ambas. En positivo, hasta dos decimales, con punto y **sin separador de miles**: `150000.50`. |
| `detalle` | Si se quiere, el texto de la línea. |
| `tercero` | Si la cuenta lo exige: el documento de una persona que ya exista, sin puntos ni dígito de verificación. |
| `tipoDocumento`, `numeroDocumento` | El documento cruce, si la cuenta lo exige. |
| `centroCosto` | Código o nombre, si la cuenta lo maneja. |
| `sucursal` | Código, sigla o nombre. Vacía es la sucursal de quien carga, salvo que la cuenta exija elegirla. |
| `baseImpuesto` | La base gravable, en cuentas de impuesto. |
| `tipoTercero` | Sólo si la revisión dice que hay varias personas con ese número: CC, CE, NIT… |

## Lo que conviene saber

- Un archivo es **un comprobante**, de 2 a 5.000 líneas, y tiene que **cuadrar**. Con un solo error no se carga nada.
- «1.234» se rechaza porque puede ser mil doscientos treinta y cuatro o uno con decimales.
- Si el mismo archivo ya se había cargado, la revisión **avisa** quién y cuándo, y deja seguir: el borrador anterior pudo descartarse.
- Cambiar el tipo, la fecha, la descripción o el archivo borra la revisión: hay que revisar otra vez.
- Cada carga crea un borrador **nuevo**; nunca cambia otro comprobante. Los saldos iniciales van por Contabilidad › Apertura.

## Para quien lo mantiene

Las reglas no se escriben aquí: son las de `AccountingPoster.ValidarAsync`. `ImportVoucherCommand` sólo lee, busca (`ReferenciasDePlano`, común con la
apertura) y lleva cada infracción a su fila y columna. Una columna nueva va en `PlantillaDeComprobante`: de ahí salen el Excel, la guía y la lectura.

<!-- asistente: usuario-final | Contabilidad | cargar comprobante, plantilla, excel, importar comprobante -->
