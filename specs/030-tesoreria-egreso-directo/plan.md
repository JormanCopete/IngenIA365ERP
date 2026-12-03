# Plan — 030

## Constitución (verificación)

- **I (spec primero)**: esta especificación antes del PR.
- **IV (multi-tenancy)**: nada cruza cooperativas; el parámetro es por cooperativa.
- **XI (inmutabilidad)**: no se edita nada contabilizado; el egreso causa con un comprobante nuevo y paga con el TP de siempre.
- **Parametrizable**: la relajación de la segregación es un parámetro con vigencia, apagado por defecto.
- **Sin migración**: ni tablas ni columnas nuevas; el parámetro vive en `COR_ParameterVersions`.
- **IndicadorDeCarga**: las dos pantallas nuevas lo usan por zona.

## Diseño

| Pieza | Dónde |
|---|---|
| Parámetro | `Domain/Receipts/Parameters/ParametrosDeRecaudoYTesoreria` (`TesoreriaUnaPersonaHaceTodo`) |
| Excepciones del motor | `Application/Common/Approvals/ExcepcionesDeAutoaprobacion` (lector opcional en `MotorDeAprobaciones` y `VistaDeSolicitudes`) |
| Fuente de Tesorería | `FuenteDeAprobacionDeTesoreria` (lotes y traslados) |
| Segregación | `SegregacionDeTesoreria.UnaPersonaHaceTodoAsync` (descarga, revisión, resultado) y la orden manual |
| CxP sin cruce | `ClaveDeCuentaPorPagar`, `ContabilidadParaTesoreria.CuentasPorPagarAsync`, `ContabilizacionDeModulo.CuentasPorPagarAsync` |
| Pantallas | `Pages/Tesoreria/Egresos.razor`, `Bandeja.razor`, `Components/Tesoreria/TablaDeLotes.razor`, `Lotes.razor`, `Resultados.razor` |

El egreso **no** es un comando nuevo: encadena desde la pantalla las APIs que ya existen. Así cada paso conserva su permiso, su clave de operación, su
segregación y su auditoría, y un fallo a mitad deja el estado visible en las pantallas de siempre.
