# Plan — 031

**Revisado el 2026-12-03**: la 030 está en develop (PR #365) y la rama se rebasó sobre develop `fc1f2cfa`. Lo que la 030 dejó y la 031 usa:

- `ExcepcionesDeAutoaprobacion(SaldoInicial, Tesoreria)`, leída una vez por petición en `MotorDeAprobaciones` (decidir y «pendientes para mí») y en
  `VistaDeSolicitudes`; `EvaluadorDePolitica.ValidarDecision(…, admiteAlCreador, admiteParticipantes)`.
- `SegregacionDeTesoreria.UnaPersonaHaceTodoAsync`: el patrón para las comprobaciones fuera del motor.
- `/tesoreria/egresos` (egreso directo): una pantalla que encadena las APIs de siempre con pasos `Borrador → Causado → Orden → Lote → Aprobado → Enviado →
  Pagado` y «Continuar»; **no tiene entrada con una orden ya creada**.
- `/tesoreria/bandeja`: Por pagar, En aprobación, Enviado y Pagado, con el enlace a donde sigue cada pago.

Y el PR #369 (cierre ciego con el arqueo sencillo; la anulación del recibo en un solo `AR` con `Accounting.CashReceiptSingleVoucher`) toca
`ArqueosDeSesion`, `CierreCommands` y la anulación: la fase A y la B se construyen encima.

## Constitución (verificación)

- **I (spec primero)**: esta especificación antes del código.
- **IV (multi-tenancy)**: el parámetro y los avisos son por cooperativa; nada cruza bases.
- **XI (inmutabilidad)**: el saldo a favor usado en la caja deja un movimiento nuevo; la anulación lo devuelve con otro.
- **Puertos**: Recaudo sigue sin tocar tablas de Cartera ni de Tesorería (contratos de obligaciones y cuentas, `IOrdenesDePagoDeTesoreria`).
- **Parametrizable**: la relajación de la segregación es un parámetro con vigencia, apagado por defecto.
- **IndicadorDeCarga**: los avisos del tablero y de «Mi caja» y el medio nuevo de la caja lo usan por zona.

## Diseño

| Pieza | Dónde | Fase |
|---|---|---|
| Parámetro | `ParametrosDeRecaudoYTesoreria.CajaUnaPersonaHaceTodo` (`ModuloRecaudo`, Sí/No, No), en la pantalla de Parámetros de Recaudo | A |
| Excepción del motor | `ExcepcionesDeAutoaprobacion` pasa a `(SaldoInicial, Tesoreria, Recaudo)`; `RecaudoAplica(solicitud)` = encendido y `SourceType == ReceiptsOperation`; `Validar` admite creador y participantes cuando aplica | A |
| Fuente de Recaudo | `FuenteDeAprobacionDeRecaudo.AlAprobarElNivelAsync`: la comparación de personas cede si `RecaudoAplica`; la atribución por monto queda | A |
| Comprobaciones sueltas | `SegregacionDeRecaudo.UnaPersonaHaceTodoAsync` y `OtraPersonaAsync(…, admiteUnaPersona)`. Pasan por ahí: `CierreCommands` (arqueo), `FaltantesYSobrantesCommands`, `VoidingCommands` (hoy llama `personas` directo), `EntregasEntreCajas`, `EntregasDelPuntoDeVenta`, `DestinosDelEfectivo`, `VaultMovementCommands`/`VaultCommands` (doble custodia), `CajaUnica`, `ConveniosDeRecaudo`. Sin excepción: `ComplianceCommands`, `LiberacionDeListaVinculante`, `TalonariosSuplenciasYModalidadesCommands` | A |
| Guarda de arquitectura | `LaSegregacionDeRecaudoPasaPorSuPuerta`: en `Application/Receipts` nadie llama `PersonasDeLosUsuarios` fuera de `SegregacionDeRecaudo` y `FuenteDeAprobacionDeRecaudo` | A |
| Auditoría | `withoutSecondPerson` en los eventos de las operaciones aprobadas o confirmadas por la misma persona | A |
| Pendientes | `PendientesDeRecaudoQuery` (conteos por bandeja, con permiso y alcance) en el tablero de caja y en «Mi caja» (`Sesiones.razor`) | A |
| Recaudo para terceros | aviso de cuenta destino (puerto de Tesorería o de Core) antes de liquidar y enlace a `/tesoreria/bandeja` | A |
| Pagar ahora | `Egresos.razor` acepta `?orden={id}`: carga la orden, la revalida si no está lista y arma su lote con «Pagar seleccionadas» de la 034 (sin causar de nuevo; desde la unión con develop del 2026-12-04); `RecaudoParaTerceros.razor` y `SaldosAFavor.razor` enlazan con la orden creada si hay `Treasury.Payables.Pay` | A |
| Medio «Saldo a favor» | clase nueva `PaymentMeansClass.CreditBalance` (sin arqueo), semilla del medio, `ConfirmacionDeRecibo` baja el saldo, la anulación (también la de un solo `AR`) lo devuelve; matriz: rol del medio al pasivo del saldo | B |
| Saldo de un crédito | contrato de obligaciones: devolución interna del saldo a favor dentro de la transacción del recibo | B |
| Cruce automático | `ObligacionCreada` v1 también desde el desembolso y el cargo masivo; `CruceAutomaticoDeAnticipos` sin cambios de regla | B |

## Orden y dependencias

1. ~~La 030 en develop~~: hecho el 2026-12-02 (PR #365). La fase A arranca ya.
2. Fase A en un PR (incluye «pagar ahora», que dejó de esperar a producción porque sólo agrega una entrada a la pantalla de la 030); fase B en otro, después
   de que el dueño responda Q1 y Q2.
3. Desplegar la A exige la 030 en el mismo despliegue (o antes): el enlace a la Bandeja y a Egreso directo no existe sin ella.
4. Migraciones: la fase A no tiene; la B, a lo sumo la semilla del medio y, si hace falta, una columna del saldo usado por recibo (migración aditiva nueva,
   fechada después de `EsquemaBase`).
