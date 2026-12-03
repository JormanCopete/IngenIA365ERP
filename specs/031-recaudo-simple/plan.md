# Plan — 031

## Constitución (verificación)

- **I (spec primero)**: esta especificación antes del código.
- **IV (multi-tenancy)**: el parámetro y los avisos son por cooperativa; nada cruza bases.
- **XI (inmutabilidad)**: el saldo a favor usado en la caja deja un movimiento nuevo (`AppliedByReceipt`); la anulación lo devuelve con otro.
- **Puertos**: Recaudo sigue sin tocar tablas de Cartera ni de Tesorería (contratos de obligaciones y cuentas, `IOrdenesDePagoDeTesoreria`).
- **Parametrizable**: la relajación de la segregación es un parámetro con vigencia, apagado por defecto.
- **IndicadorDeCarga**: los avisos del tablero y de «Mi caja» y el medio nuevo de la caja lo usan por zona.

## Diseño

| Pieza | Dónde | Fase |
|---|---|---|
| Parámetro | `Domain/Receipts/Parameters/ParametrosDeRecaudoYTesoreria` (`CajaUnaPersonaHaceTodo`, módulo RCD) | A |
| Excepción del motor | `ExcepcionesDeAutoaprobacion` (030) gana `Recaudo` y `PermisosDeRecaudo` | A |
| Fuente de Recaudo | `FuenteDeAprobacionDeRecaudo.AlAprobarElNivelAsync`: la comparación de personas cede cuando la excepción aplica | A |
| Arqueo y convenios | `ErroresDeRecaudo.AutoaprobacionDeArqueo` y `ConveniosDeRecaudo.AutoAprobacion` consultan el mismo parámetro | A |
| Auditoría | `withoutSecondPerson` en los eventos de aprobación de Recaudo | A |
| Pendientes | consulta `PendientesDeRecaudoQuery` (conteos por bandeja, con permiso y alcance) en el tablero y en `Sesiones.razor` | A |
| Recaudo para terceros | aviso de cuenta destino (puerto de Tesorería o de Core) y enlace a `/tesoreria/bandeja` | A |
| Medio «Saldo a favor» | clase nueva `PaymentMeansClass.CreditBalance` (sin arqueo), semilla del medio, `ConfirmacionDeRecibo` baja el saldo, `AnulacionDeRecibo` lo devuelve; matriz: rol del medio al pasivo del saldo | B |
| Saldo de un crédito | contrato de obligaciones: devolución interna del saldo a favor dentro de la transacción del recibo | B |
| Cruce automático | `ObligacionCreada` v1 también desde el desembolso y el cargo masivo; `CruceAutomaticoDeAnticipos` sin cambios de regla | B |
| Pagar ahora | `RecaudoParaTerceros.razor` y `SaldosAFavor.razor` enlazan al egreso directo de la 030 con la orden ya creada | C |

## Orden y dependencias

1. La 030 en develop (comparte `ParametrosDeRecaudoYTesoreria`, `MotorDeAprobaciones` y `ExcepcionesDeAutoaprobacion`): la fase A se construye encima.
2. Fase A y fase B en PR separados; la C cuando la 030 esté en producción.
3. Migraciones: la fase A no tiene; la B, a lo sumo la semilla del medio y, si hace falta, una columna del saldo usado por recibo (migración aditiva nueva).
