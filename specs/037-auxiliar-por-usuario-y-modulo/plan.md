# Plan — Feature 037, Auxiliar por usuario y módulo

## Constitution check

| Principio | Cómo se cumple |
|---|---|
| I Spec-first | spec.md, plan.md y tasks.md antes del código. |
| II Clean Architecture | Consulta y armador en Application; la ruta en la API; la pantalla en Shared. |
| III CQRS | `UserModuleLedgerQuery` y `UserModuleLedgerOptionsQuery` por MediatR. |
| IV Multi-tenancy | Lee sólo la base de la cooperativa; el parámetro vive en su `COR_SystemSettings`. |
| V Person | El tercero es la persona del asiento. |
| VI PublicId | Comprobantes y terceros salen por `PublicId`; ningún Id interno viaja. |
| VII Auditoría | Cada exportación emite `Accounting.Report.Exported`. |
| VIII Validación dual | Validador de la consulta (agrupamientos, columnas, detalle, módulos) y la pantalla con listas cerradas. |
| IX Errores visibles | Errores con el sobre de siempre; la pantalla los muestra en la zona del informe. |
| X Trazabilidad | Sólo lectura de lo contabilizado. |
| XI Inmutabilidad | No escribe movimientos. |
| XII Migraciones | Sin migración: el parámetro lo siembra el sembrador paramétrico. |

## Diseño

### Servidor (`Application/Accounting/Reports/AuxiliarPorUsuario/`)

- `FiltrosDelAuxiliar`: los filtros propios (cuentas sueltas, usuarios, módulos con modo, agrupamientos, detalle, columnas, resúmenes)
  más un `FiltrosDeInforme` para lo común (fechas, cuenta desde/hasta, oficina, tercero, tipo de comprobante).
- `ArmadorDelAuxiliar` (puro, sin base): recibe los movimientos ya leídos y los saldos de la cuenta, y devuelve la `TablaExportable`
  con cada fila marcada con su nivel y su clase (grupo, subtotal, detalle). Toda regla de saldos vive aquí y se prueba con las cifras
  de los ejemplos.
- `UserModuleLedgerQuery`: prepara el contexto por `MovimientosContables`, lee el saldo inicial de cada cuenta **sin** los filtros de
  usuario/módulo/tipo/tercero, los movimientos del rango con esos filtros y, si los hay, el movimiento total de la cuenta para la
  referencia. Formatea el usuario con `UsuarioEnImpresos`.
- `UserModuleLedgerOptionsQuery`: módulos (los de `ModuloContable`), usuarios con comprobantes en el rango y el tope del rango.
- `RangoDelAuxiliar`: lee `Accounting.UserModuleLedger.MaxRangeMonths` (12 de fábrica, 1..60).

### Formato común de los informes

- `FilaExportable` gana `Nivel` (0 = arriba) y `Clase` (`Detalle`, `Grupo`, `Subtotal`), propiedades `init` con valor por defecto:
  ningún informe existente cambia.
- Los exportadores del diseño compuesto (PDF, Excel, Word) sangran la primera columna por nivel, sombrean grupos y subtotales y, en
  Excel, dejan las filas plegables por nivel (resumen arriba).

### API

- `GET /api/reports/accounting/user-module-ledger` (json|xlsx|pdf|docx) y `GET …/user-module-ledger/options`, con los permisos de los
  informes contables.

### Pantalla (`/contabilidad/auxiliar-por-usuario`)

- Molde «Consulta con detalle» con los campos del kit; filtros en la dirección (`FiltrosEnLaDireccion`).
- Pieza nueva del kit, `TablaDeInforme`, sobre `SfTreeGrid`: pinta una tabla de informe con niveles (abre y cierra grupos), con el diseño
  del informe compuesto; prueba bUnit, muestra en `/dev/kit` y fila en `tools/scripts/estandar-de-interfaz.json`.
- El encabezado y los bloques los pinta `TablaDeReporte` como hoy.
- Vistas rápidas fijas y vistas guardadas (preferencia `contabilidad.auxiliar-usuario-modulo.vistas`, hasta 10).
- Enlace en el menú de Contabilidad y tarjeta en el Centro de Reportes.

## Fuera de alcance

- El aviso en el cierre de caja de movimientos de otros módulos (toca pantallas de otra sesión).
- Restringir las cuentas de caja a Recaudo y Comercial: es configuración de cada cooperativa (casillas de módulos de la cuenta).
