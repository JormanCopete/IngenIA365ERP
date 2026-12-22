# Plan — Feature 038, Comprobante contable desde un archivo

## Constitution check

| Principio | Cómo se cumple |
|---|---|
| I Spec-first | spec.md, plan.md y tasks.md en la misma entrega. |
| II Clean Architecture | Plantilla y comando en Application; rutas en la API; ventana en Shared. |
| III CQRS | `ImportVoucherCommand` por MediatR, con su validador. |
| IV Una base por cooperativa | Sólo la base de la cooperativa activa. |
| V Persona | El tercero es una persona que ya existe; no se crea desde el archivo. |
| VI PublicId | El borrador sale por `PublicId`. |
| VII Auditoría | `Import.Reviewed`, `Import.Applied` y `Accounting.Vouchers.Imported`. |
| VIII Validación dual | La ventana no deja revisar sin datos; el servidor valida todo al revisar y otra vez al cargar. |
| IX Errores visibles | Fila, columna y qué hacer; si no se puede saber si el archivo es repetido, se dice. |
| X Trazabilidad | El evento lleva archivo, SHA-256, totales y borrador. |
| XI Inmutabilidad | Sólo crea borradores. |
| XII Migraciones | Sin migración. El permiso lo siembra el catálogo. |

## Diseño

- `PlantillaDeComprobante`: la definición, de donde salen el Excel, la guía y la lectura. Corre en `EjecutorDeImportacion`, como las demás.
- `ReferenciasDePlano`: buscar tercero, centro y sucursal. Se sacó de la importación de la apertura y la usan las dos, con los mismos mensajes.
- `EscrituraDeBorrador`: escribir el borrador. Se sacó de `SaveDraftDocumentCommandHandler` y lo usan digitar y cargar.
- `ImportVoucherCommand`: arma las líneas como las digitaría la pantalla, las pasa por `LineasDeBorrador` y `AccountingPoster.ValidarAsync`, y lleva
  cada infracción a su fila y columna.
- Rutas en `/api/accounting/documents/plano`: `guide`, `guide.pdf`, `template.xlsx`, `import?mode=review|apply`. El tipo, la fecha y la
  descripción van como campos del formulario.
- `CargarComprobanteDesdeArchivo`: una sola ventana, con el kit, en las dos versiones de la lista.
