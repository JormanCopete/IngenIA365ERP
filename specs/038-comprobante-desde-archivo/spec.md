# Feature 038 — Comprobante contable desde un archivo

**Estado**: aprobada por el dueño el 2026-12-21 («construyelo con tu plan inicial»). **Módulo**: Contabilidad → Comprobantes.
**Rama**: `feat/comprobante-desde-archivo`.

## Problema

Un comprobante manual de muchas líneas (una nómina externa, una distribución de gastos) se digita línea por línea, aunque ya esté en una
hoja de cálculo. La apertura y las notas de ajuste ya se cargan desde un archivo; el comprobante manual no.

## Lo que se construye

En **Comprobantes**, junto a «Nuevo comprobante», el botón **«Cargar desde archivo»** abre una ventana donde se eligen el tipo, la fecha y la
descripción, se descargan la plantilla de Excel y la guía en PDF, y se sube el archivo (`.xlsx`, `.csv` o `.txt`).

1. **Revisar** no guarda nada: muestra líneas, débitos, créditos y diferencia, y cada línea con su estado y, debajo, qué está mal y en qué columna.
2. **Cargar como borrador** sólo se puede con la revisión sin errores. Deja un borrador nuevo y lo abre.
3. **Contabilizar** sigue siendo otro paso, con su permiso.

Columnas: `cuenta`, `debito`, `credito`, `detalle`, `tercero`, `tipoDocumento`, `numeroDocumento`, `centroCosto`, `sucursal`, `baseImpuesto` y,
opcional, `tipoTercero`: sólo hace falta si la revisión dice que hay varias personas con el mismo número de documento.

## Reglas

- **Un archivo es un comprobante**, de 2 a 5.000 líneas, y todo o nada: un solo error impide cargar.
- **Las reglas son las de digitar y contabilizar**, por la misma validación (`AccountingPoster.ValidarAsync`): tipo manual y activo; período
  abierto; cuenta que existe, de movimiento, activa y habilitada; lo que la cuenta exige (tercero, cruce, centro, sucursal, base);
  sucursales de quien carga. Además, el archivo **cuadra**: un borrador digitado puede quedar descuadrado, uno cargado no.
- **Un valor ambiguo no se adivina**: «1.234» se rechaza y se pide escribirlo sin separador de miles.
- **Todos los errores de una línea se ven de una vez**, sin repetir en otra forma el que ya se dijo.
- **Los avisos no impiden cargar**: el impuesto que difiere dentro de la tolerancia; el mismo archivo ya cargado (por su SHA-256), con quién y cuándo.
- **Permiso propio** `Accounting.Vouchers.Import`, además de `Accounting.Vouchers.Create`. Ningún rol de fábrica lo recibe salvo el
  administrador de la cooperativa.
- **Nunca toca otro comprobante**: siempre crea un borrador nuevo. Queda auditado quién, cuándo, qué archivo y qué borrador.

## Fuera de alcance

Varios comprobantes en un archivo, reemplazar las líneas de un borrador existente, contabilizar al cargar y crear terceros o cuentas desde el archivo.
