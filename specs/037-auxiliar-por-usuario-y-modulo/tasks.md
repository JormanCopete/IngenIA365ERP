# Tareas — Feature 037

## Fase 1 — Servidor
- [x] T001 `FilaExportable.Nivel` y `.Clase` (`ClaseDeFila`), aditivos.
- [x] T002 Parámetro `Accounting.UserModuleLedger.MaxRangeMonths` (`RangoDelAuxiliar`) y su fila en `SystemParametersSeeder`.
- [x] T003 `FiltrosDelAuxiliar`, catálogos cerrados (agrupamientos, detalle, columnas) y su validador.
- [x] T004 `ArmadorDelAuxiliar` (puro) con las reglas de saldos.
- [x] T005 Pruebas del armador con las cifras de los ejemplos 1 a 6.
- [x] T006 `UserModuleLedgerQuery` y `UserModuleLedgerOptionsQuery`.
- [x] T007 Rutas `user-module-ledger` y `user-module-ledger/options`.

## Fase 2 — Archivos
- [x] T010 PDF, Excel y Word del diseño compuesto con niveles (sangría, sombreado, filas plegables en Excel).
- [x] T011 Pruebas de los exportadores con una tabla con niveles.

## Fase 3 — Vistas guardadas
- [x] T020 Clave `contabilidad.auxiliar-usuario-modulo.vistas`, `VistasDelAuxiliar` (validación) y lectura en preferencias.
- [x] T021 Pruebas del validador de vistas.

## Fase 4 — Pantalla
- [x] T030 `FilaReporteDto.Nivel/Clase` y cliente (`ContabilidadClient`).
- [x] T031 Kit: `TablaDeInforme` (SfTreeGrid), prueba bUnit, catálogo `/dev/kit` y estándar.
- [x] T032 Pantalla `/contabilidad/auxiliar-por-usuario` con filtros, agrupamientos, vistas y exportes.
- [x] T033 Menú de Contabilidad y Centro de Reportes.

## Fase 5 — Cierre
- [x] T040 Compilar la solución y correr Domain, Application, Architecture y Shared.
- [x] T041 Manual `docs/manual/contabilidad-auxiliar-por-usuario-y-modulo.md`, índice e historia de Contabilidad.
- [ ] T042 PR a develop.
- [ ] T043 (del dueño) Prueba a mano en web y MAUI; habilitar las cuentas de caja sólo para Recaudo y Comercial.
