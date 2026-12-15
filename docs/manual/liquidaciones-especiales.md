# Liquidaciones especiales de nómina (feature 010, entrega N1)

Prima de servicios, cesantías e intereses del año, vacaciones y liquidación definitiva por
retiro. Las cuatro comparten **un ciclo**, **un motor** y **un contabilizador**; cada una
tiene su ruta, su permiso y su pantalla. Este manual dice cómo se usan y por qué se
comportan así; el runbook de lo que hay que dejar cargado antes de la primera está en
`docs/operaciones/nomina-primer-periodo.md` § «Antes de la primera liquidación especial».

Documentos que mandan: `specs/010-nomina-prestaciones-pila-dian/spec.md` (FR-001..FR-035),
`plan.md` («Decisiones de integración» D-01..D-41) y `contracts/api.md`.

---

## 1. El ciclo común

Toda liquidación especial es una **corrida** (`PAY_PayrollRuns`) con `Kind` distinto de
`Ordinary` (`ServiceBonus = 1`, `Severance = 2`, `Vacation = 3`, `Settlement = 4`), sin
período de pago, con `CutoffDate` (la fecha de corte que fija el cálculo) y `PayDate`
(cuándo se paga). Como la ordinaria, es **inmutable**: recalcular crea la versión N+1 y deja
la anterior `Superseded`; nada se edita.

| Paso | Qué pasa | Permiso |
|---|---|---|
| Calcular | El cargador arma las entradas desde corridas ordinarias **aprobadas** (bases por mes de imputación, provisiones acumuladas, ausencias), saldos iniciales, movimientos y deudas; el motor puro (`Domain/Payroll/Settlements/SettlementCalculationEngine`) devuelve líneas con **explicación paso a paso** y la corrida nace `Draft`. Quien no tiene derecho queda en `excluded` **con razón** (`SalarioIntegral`, `AprendizLectiva`, `Pasante`, `YaPagadaEnDefinitiva`, `SinDiasEnElSemestre`…). | `*.Calculate` (`Vacations.Register` para registrar el movimiento) |
| Revisar | Pestañas Resumen / Empleados (cada valor con `ExplicacionDeLinea`) / Excluidos / Relación de pago / Historial. Los avisos (`warnings`) no bloquean; los `blockers` sí. | `*.View` |
| Aprobar | Segregación como la ordinaria: quien calculó no aprueba salvo que la política `AllowSameUserApproval` lo permita y se confirme dos veces. Genera el comprobante `NM` **en la misma transacción**, con `SourceType` por tipo (`ServiceBonusRun`, `SeveranceRun`, `VacationRun`, `SettlementRun`), fechado por defecto al **corte** (D-04/D-21; se puede elegir otra fecha entre el corte y hoy). **Antes del corte también se aprueba** (2026-12-10: la prima de diciembre se paga a más tardar el 20 con corte el 31; las vacaciones se pagan antes de salir): el comprobante va por defecto con fecha de **hoy**, entre el primer día del mes en curso y hoy, nunca futura (`SettlementAccountingPoster.RangoDeFecha`) y consume el saldo inicial que usó (`ConsumedByRunId`). | `*.Approve` (sólo `CompanyAdmin` por defecto) |
| Pagar | Relación de pago propia por `runId` y comprobantes del empleado (`/api/payroll/runs/{runId}/payments`, `/payslips`), como la ordinaria. | `Payroll.Payments.Mark` |
| Reversar | Asiento espejo por el contrato contable, la corrida queda `Reversed`, el saldo inicial vuelve a estar disponible y lo propio de cada tipo se deshace (ficha reabierta, movimiento a `Registered`). Con pagos marcados no se puede (`Payroll.PaymentBlocksReversal`). | `*.Reverse` |
| Descartar | Un borrador se descarta con motivo (`Superseded` con `DiscardedAt/By/Reason`). | `*.Calculate` |

Las rutas de la ordinaria (`/api/payroll/runs/{runId}/approve|reverse|discard`) **rechazan**
una corrida especial con 422 `Payroll.Settlement.UseSettlementRoute` y la ruta correcta en
`data`; las de lectura, pagos y comprobantes sirven a cualquier `Kind`.

**Un borrador se marca desactualizado (`Stale`)** cuando cambia algo de lo que leyó: se
aprueba o reversa una ordinaria de su rango, cambia un salario, se registra un saldo inicial,
o —entre la definitiva y la ordinaria del período del retiro— se aprueba la otra (D-29,
D-35). Aprobar una `Stale` responde `Payroll.Settlement.NotDraft`: hay que recalcular.

### Contabilidad y provisiones (SC-003)

Cada rubro con provisión par (`PRIMA` ↔ `PROV_PRIMA`, `CESANTIAS` ↔ `PROV_CESANTIAS`,
`INT_CESANTIAS` ↔ `PROV_INT_CESANTIAS`, `VACACIONES_LIQ`/`VACACIONES_COMP` ↔ `PROV_VACACIONES`)
se contabiliza **contra la provisión acumulada** del empleado (corridas ordinarias aprobadas
por año/mes de imputación + saldo inicial − lo ya consumido), y la diferencia va al gasto
(`*_AJUSTE_PROV` positivo) o se libera (negativo, el contabilizador invierte débito y crédito).
Un empleado **sin provisión acumulada** lleva toda la liquidación al gasto: el lector de
provisiones informa siempre las cuatro, aunque valgan cero (hasta el 2026-09-21 no lo hacía y
la provisión quedaba en negativo). En un disfrute o compensación **parcial** de vacaciones el
ajuste es proporcional a los días liquidados, no a toda la provisión (D-30). El cuadre de la
corrida (`GET /api/payroll/runs/{runId}/balance-check`) trae el bloque `provision` con
`accrued`, `consumed`, `released`, `difference` por código.

Las cuentas de los 16 conceptos nuevos van en Nómina › Conceptos › Cuentas; sin ellas
aprobar responde `Payroll.Settlement.ConceptAccountsMissing` con la lista, y **no escribe
nada** en el libro.

### La explicación de cada valor

Cada línea trae `explanation` con la forma, la base, los pasos y el parámetro legal usado
(código y vigencia). Los valores no están en el código: viven en `PAY_LegalParameters` con
vigencia (`PRIMA_DIAS_ANIO`, `CESANTIAS_DIAS_ANIO`, `INT_CESANTIAS_PCT`, `VACACIONES_DIAS_ANIO`,
`VACACIONES_COMPENSABLE_PCT`, `INDEMNIZACION_TABLA`, `INDEMNIZACION_UMBRAL_SMMLV`, las tablas
y topes de retención, las fechas límite `*_FECHA_LIMITE*` con `Kind = DateInYear`…). Lo que
falte para un proceso lo dice `GET /api/payroll/legal-parameters/missing?process=Settlements`
(Nómina › Parámetros legales › selector de proceso).

---

## 2. Prima de servicios — `/nomina/prima`

Una corrida **por empresa, año y semestre** (D-02): corte 30-06 o 31-12. Proporcional a los
días del semestre y al salario base de prestaciones (promedio cuando hubo variaciones, con
auxilio de transporte si aplica). Excluye al salario integral, al aprendiz en etapa lectiva,
al pasante (FR-009) y a quien ya cobró la prima del semestre en una **definitiva**
(aprobada **o en borrador**, D-29); una segunda del mismo semestre responde `Duplicate`
mientras la anterior siga viva (FR-005). Retención propia (`RETEFTE_PRIMA`, procedimiento 1:
se depura aparte con su 25 % exento). Fecha límite legal en pantalla (`PRIMA_FECHA_LIMITE_S1/S2`).

**Aprobada antes del corte** (lo normal en diciembre): la nómina ordinaria **deja de provisionar prima**
en los períodos que terminan en o antes del corte de la prima aprobada del empleado
(`EmployeeInput.ServiceBonusPaidThrough`, lo carga `CalculationInputLoader`); aprobar o reversar la
prima deja `Stale` los borradores ordinarios del semestre (`MarkOrdinaryDraftsStaleAsync`). Sin esto la
quincena del 16 al 31 de diciembre provisionaba días ya pagados.

**Arranque a mitad de semestre** (`ArranqueNominaFecha`, la vigente hoy): no se crean ni se mueven
períodos que empiecen antes (`Payroll.PeriodBeforePayrollStart`), y quien **se retiró antes del
arranque** queda fuera de la prima y de las cesantías anuales con `RetiradoAntesDelArranque` (su
retiro se liquidó por fuera). Lo acumulado antes del arranque entra por **Saldos iniciales**.

## 3. Cesantías e intereses del año — `/nomina/cesantias-anuales`

Una corrida por empresa y año (corte 31-12 por defecto). `CESANTIAS` deja la cuenta por pagar
**al fondo** de cada empleado (la persona vinculada al fondo, FR-088) e `INT_CESANTIAS` al
empleado; la relación de pago y la marca de pago cubren **sólo lo que va al empleado**
(intereses menos retención). La **consignación por fondo** (`GET /{runId}/deposit-schedule`)
lista por fondo con NIT, empleados, días y valor, se exporta con el centro de reportes
(`consignacion-cesantias`: en Excel, una hoja por fondo) y se marca consignada por fondo con
fecha y referencia (`mark-deposited`; dos veces → `AlreadyDeposited`). Excluye integral,
aprendiz lectivo, pasante y al retirado con definitiva (aprobada o en borrador). El archivo
plano por fondo responde `FundFormatMissing` hasta N4. `/nomina/cesantias` sigue siendo el
catálogo de fondos.

## 4. Vacaciones — `/nomina/vacaciones`

- **Saldo derivado**, nunca guardado: causado (días trabajados × `VACACIONES_DIAS_ANIO` / 360,
  descontando suspensiones desde el ingreso) + saldo inicial − disfrutado − compensado ± ajustes.
  `GET /api/payroll/vacations/employees/{id}/balance` trae la explicación.
- **Vista previa obligatoria** de días hábiles antes de registrar (`working-days`): usa la
  política `SemanaLaboral` vigente (L–S por defecto, o L–V) y `PAY_Holidays` (Ley 51 sembrada
  2026–2028 + decretados/manuales). Un año sin festivos cargados avisa
  (`Payroll.Holiday.YearNotLoaded`).
- **Registrar** disfrute o compensación crea el movimiento y la corrida `Vacation` en borrador
  **en una sola acción** (una corrida por movimiento, D-32). La compensación no pasa del máximo
  legal (`VACACIONES_COMPENSABLE_PCT`; `CompensationOverMax` con `maxDays`); el disfrute exige
  saldo y avisa si es anticipado.
- **Quién paga los días** (D-01, D-31): con `VacacionesPagoAnticipado = sí` la liquidación paga
  los días del descanso contados por el **calendario comercial** (los mismos que la ordinaria
  descuenta), y la nómina ordinaria de los períodos cubiertos recibe la novedad informativa
  `AUSENCIA_VACACIONES` (origen `VacationLeave`) que reduce los días de salario sin pagar
  nada; los aportes de esos días los sigue causando la ordinaria. Sin período de nómina que
  cubra el disfrute, aprobar responde `Payroll.Vacation.PeriodMissing` (D-33): hay que
  crear el período primero. Un disfrute sobre un período ya aprobado responde
  `PeriodApproved` con el período retroactivo; se acepta con `acceptRetroactive`.
- **Reversar** una liquidación cuya ausencia ya descontó una ordinaria aprobada se rechaza
  (`NoveltyAlreadyPaid`, D-34): primero se reversa esa nómina.
- Ajustes manuales del saldo con motivo y cancelación de movimientos, todo auditado.

## 5. Liquidación definitiva por retiro — `/nomina/liquidacion-definitiva`

- **Terminar contrato** se hace desde la ficha del empleado o desde esta pantalla: registra la
  terminación (fecha, motivo del catálogo `PAY_TerminationReasons`, tipo de contrato DIAN,
  fin de contrato, notas) y crea la corrida `Settlement` en borrador en la misma acción. El
  retiro debe caer en un período abierto o calculado (FR-021: `Payroll.Termination.PeriodApproved`).
  La ruta vieja `POST /api/payroll/employees/{id}/terminate` **se retiró sin alias**.
- Rubros: `SALARIO_PENDIENTE` (los días del período del retiro **más las novedades activas de
  ese período** con su concepto, D-29), `PRIMA` proporcional, `CESANTIAS` e `INT_CESANTIAS`
  del período, `VACACIONES_COMP` por los días pendientes, `INDEMNIZACION` según tipo de
  contrato y motivo (tabla `INDEMNIZACION_TABLA` por tramos, D-08; sólo los motivos sembrados
  la generan), `BONIF_RETIRO` si hay novedad, deducciones de ley, retención (`RETEFTE`,
  `RETEFTE_PRIMA`, `RETEFTE_CESANTIAS`, `RETEFTE_INDEMNIZACION`) y **descuentos de Cartera**.
- **Un solo pagador del último tramo** (D-29): el empleado con definitiva aprobada dentro del
  período **no entra** a la nómina ordinaria de ese período; si la ordinaria se aprobó antes,
  la definitiva en borrador queda `Stale` y al recalcular sale sin el tramo. La prima y las
  cesantías ya pagadas por una corrida semestral/anual aprobada se omiten (`YaPagadaEnCorridaSemestral`,
  `YaPagadaEnCorridaAnual`).
- **Descuentos** (`GET/PUT /{runId}/deductions`): las obligaciones de Cartera del empleado,
  que Nómina **pregunta a Cartera** por la consulta de obligaciones (feature 013, enmienda E-03):
  todas las vivas en las que es **deudor** —castigadas incluidas, de cualquier forma de pago;
  nunca las de codeudor—, cada una con su número de obligación. Se proponen según la política
  `DeduccionAlRetiroModo`: `SaldoTotal` (el saldo para cancelar), `SoloCuotasCausadas` (lo
  exigible a la fecha) o `NoProponer`. La responsable sólo puede **bajar** lo aplicado, con
  motivo, y queda auditado (`Payroll.Settlement.DeductionAdjusted`); al bajarlo la pantalla
  muestra el **saldo exacto** que le queda a la obligación —lo simula Cartera, sin escribir—,
  no un aproximado. Si Cartera no responde, aviso (`Payroll.Settlement.PortfolioUnavailable`) y
  la propuesta sale vacía: no bloquea.
- **Aprobar** cierra la ficha (`Status = -1`, `TerminationId`) y aplica en Cartera los
  descuentos **todo o nada**, dentro de la misma transacción: antes vuelve a preguntar las
  obligaciones y, si cambiaron desde la propuesta (entró un pago, nació otra), responde
  `Payroll.Settlement.LoanProposalOutdated` y la pantalla recalcula en un clic; si Cartera
  rechaza un ítem o le sobra plata (el saldo bajó), responde `Payroll.Settlement.LoanAmountsChanged`
  con los valores de Cartera y **no se aprueba nada**, ni siquiera lo que Cartera alcanzó a
  aplicar. Genera el **documento para firma** (PDF, `GET /{runId}/document`; el borrador sale
  marcado «BORRADOR»).
- **Reversar** reabre la ficha y **reversa en Cartera** cada descuento aplicado, en la misma
  transacción: si Cartera rechaza uno, no se reversa nada. Un usuario de Cartera no puede
  reversar esos pagos desde Cartera: son de Nómina. Si la persona ya tiene una ficha nueva por
  reingreso responde `Payroll.Settlement.EmployeeRehired`.
- **«Cartera por activar»**: mientras Cartera no esté activada no hay obligaciones exigibles y la
  definitiva se aprueba sin descuentos de Cartera. Si el empleado está en una carga de migración
  aplicada pero todavía no activada, el cálculo avisa `Payroll.LendingPendingActivation` y
  aprobar exige marcar la casilla de reconocimiento (sin ella,
  `Payroll.LendingPendingActivationAckRequired` con los nombres); quién lo reconoció y cuándo
  queda en la corrida y en la auditoría.
- `DESC_CARTERA` **contabiliza** en la definitiva contra el puente «recaudos por nómina para
  Cartera» (ver `docs/operaciones/nomina-primer-periodo.md` §4f): sin cuentas del concepto, la
  definitiva con descuentos de Cartera no se aprueba (`Payroll.Settlement.ConceptAccountsMissing`).
- Sanción moratoria informativa (`GET /{runId}/late-payment-penalty`): no se contabiliza.

---

## 6. Lo que se parametriza una vez

| Qué | Dónde | Notas |
|---|---|---|
| **Políticas de la empresa** (13 claves con vigencia) | `/nomina/politicas` (`PAY_CompanyPolicies`) | `Exonerada114_1`, `SemanaLaboral`, `VacacionesPagoAnticipado`, `CotizaArlEnVacaciones`, `RetefteTopesAnualesModo`, `P2SecuenciaDepuracion`, `DianPlazoComputo`, `DianMedioPagoMapa`, `DeduccionAlRetiroModo`, `ArranqueNominaFecha`, `AllowSameUserApproval`, `PrelacionDescuentosDeCartera`, `IncapacidadPisoSalarioMinimo` (sí por defecto: el día de incapacidad general no se paga por debajo del salario mínimo diario, en la ordinaria y en la definitiva). La vigencia que cubre la fecha del proceso manda; una retroactiva avisa, y en `Exonerada114_1` se bloquea si ya hay corridas aprobadas desde esa fecha. `PayrollPolicyReader` es el único lector. |
| **Festivos** | `/nomina/festivos` (`PAY_Holidays`) | Ley 51 sembrada 2026–2028 (`FestivosLey51`); decretados y manuales a mano; los sembrados no se borran. |
| **Saldos iniciales de prestaciones** | `/nomina/saldos-iniciales` (`PAY_EmployeeBenefitOpeningBalances`) | Para quien ingresó antes de `ArranqueNominaFecha`: días de vacaciones pendientes, cesantías, intereses y prima acumulados a una fecha. La **fila vigente** (corte más reciente, y a igual corte la última registrada) es el saldo completo; un ajuste se digita como saldo completo con motivo. Se consume al aprobar la primera liquidación que lo usa y se libera al reversarla. |
| **Motivos de retiro** | `/nomina/liquidacion-definitiva` › motivos (`PAY_TerminationReasons`) | 9 sembrados (`RENUNCIA`, `DESP_SINJC`, `DESP_JC`, `VENC_TERM`, `MUTUO_ACDO`, `FIN_OBRA`, `PER_PRUEBA`, `MUERTE`, `PENSION`); los propios no generan indemnización. |
| **Ficha del empleado** | `/nomina/empleados/{id}` | Bloques PILA y DIAN (tipo/subtipo de cotizante, DIVIPOLA, tipo de contrato DIAN, medio de pago), etapa del aprendiz, banco de dispersión, saldo inicial, saldo de vacaciones, porcentaje P2 vigente. La persona tiene segundo apellido y otros nombres. |
| **Cuentas por concepto** | Nómina › Conceptos › Cuentas | Los 16 conceptos nuevos (§1). |

---

## 7. Permisos

| Recurso | Acciones | Operador | Auditor / Sólo lectura |
|---|---|---|---|
| `Payroll.ServiceBonus` | View, Calculate, Approve, Reverse | View, Calculate | View |
| `Payroll.Severance` | View, Calculate, Approve, Reverse, MarkDeposited | View, Calculate | View |
| `Payroll.Vacations` | View, Register, Calculate, Approve, Reverse | View, Register, Calculate | View |
| `Payroll.Settlements` | View, Calculate, Approve, Reverse, AdjustDeduction, Manage | View, Calculate | View |
| `Payroll.BenefitBalances` | View, Manage | View, Manage | View |
| `Payroll.CompanyPolicies` / `Payroll.Holidays` | View, Manage | View | View |

Sin permiso el servidor responde 404 `Generic.NotFound`, como en el resto del ERP. Los
reportes del centro de reportes (`liquidacion-especial-resumen/detalle`, `consignacion-cesantias`,
`saldos-vacaciones`, `movimientos-vacaciones`, `terminaciones`, `saldos-iniciales-prestaciones`)
exigen el `View` del tipo de la corrida.

---

## 8. Cómo se prueba

- **Casos dorados** en `tests/IngenIA365ERP.Domain.Tests/Payroll/Settlements/Casos/` (JSON
  con la derivación a mano; el motor tiene que coincidir al peso o al centavo según la
  política de redondeo). Agregar uno nuevo es agregar un archivo.
- **Application.Tests** por comando con `NominaTestData` (corridas aprobadas de meses
  anteriores, saldos iniciales, políticas con vigencia, fondos con persona).
- **e2e** con Docker: `PrimaDeServiciosTests`, `CesantiasAnualesTests`, `VacacionesTests`,
  `LiquidacionDefinitivaTests` en la colección «Nomina e2e» (`NominaE2E.PrepararAsync` abre la
  vigencia `AllowSameUserApproval = true` en `PAY_CompanyPolicies`, porque la fila sembrada en
  `false` manda sobre el ajuste heredado de `COR_SystemSettings`).
- Reglas de arquitectura: `LaNominaNoTieneValoresLegalesFijos`, `LosCodigosDeNominaEstanEnElContrato`,
  `LosEnumsDelContratoNumeranComoElDominio`, `LasPantallasDeNominaSiguenAlContrato`,
  `LaAuditoriaSeNombraPorElPublicIdDelTenant`.

## 9. Lo que N1 deja para después

- Aportes patronales, ARL, parafiscales y provisiones de los días del último tramo de una
  definitiva: no los calcula ninguna corrida; N2 (PILA) los toma de la corrida `Settlement`.
- Los devengos variables liquidados en la definitiva no entran al promedio de la prima ni de
  las cesantías de esa misma definitiva.
- Archivo plano de consignación por fondo (N4) y `pilaCode` del fondo (N2). El recaudo en
  Cartera pasa por el contrato de obligaciones de la feature 013; su e2e con créditos reales
  (`NominaRecaudaPorElContratoTests`) llega con el contrato real de Cartera (US5).
- Confirmaciones de la contadora: días del disfrute por calendario comercial (D-31),
  exoneración, `AffectsVacationBase`, aprendiz en práctica.
