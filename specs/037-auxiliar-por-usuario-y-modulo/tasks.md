# Tareas — Feature 037

## Fase 1 — Servidor
- [ ] T001 `FilaExportable.Nivel` y `.Clase` (`ClaseDeFila`), aditivos.
- [ ] T002 Parámetro `Accounting.UserModuleLedger.MaxRangeMonths` (`RangoDelAuxiliar`) y su fila en `SystemParametersSeeder`.
- [ ] T003 `FiltrosDelAuxiliar`, catálogos cerrados (agrupamientos, detalle, columnas) y su validador.
- [ ] T004 `ArmadorDelAuxiliar` (puro) con las reglas de saldos.
- [ ] T005 Pruebas del armador con las cifras de los ejemplos 1 a 6.
- [ ] T006 `UserModuleLedgerQuery` y `UserModuleLedgerOptionsQuery`.
- [ ] T007 Rutas `user-module-ledger` y `user-module-ledger/options`.

## Fase 2 — Archivos
- [ ] T010 PDF, Excel y Word del diseño compuesto con niveles (sangría, sombreado, filas plegables en Excel).
- [ ] T011 Pruebas de los exportadores con una tabla con niveles.

## Fase 3 — Vistas guardadas
- [ ] T020 Clave `contabilidad.auxiliar-usuario-modulo.vistas`, `VistasDelAuxiliar` (validación) y lectura en preferencias.
- [ ] T021 Pruebas del validador de vistas.

## Fase 4 — Pantalla
- [ ] T030 `FilaReporteDto.Nivel/Clase` y cliente (`ContabilidadClient`).
- [ ] T031 Kit: `TablaDeInforme` (SfTreeGrid), prueba bUnit, catálogo `/dev/kit` y estándar.
- [ ] T032 Pantalla `/contabilidad/auxiliar-por-usuario` con filtros, agrupamientos, vistas y exportes.
- [ ] T033 Menú de Contabilidad y Centro de Reportes.

## Fase 5 — Cierre
- [ ] T040 Compilar la solución y correr Domain, Application, Architecture y Shared.
- [ ] T041 Manual `docs/manual/auxiliar-por-usuario-y-modulo.md` y CLAUDE.md.
- [ ] T042 PR a develop.
- [ ] T043 (del dueño) Prueba a mano en web y MAUI; habilitar las cuentas de caja sólo para Recaudo y Comercial.
