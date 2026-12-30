# Nómina

> Historia movida **tal cual** desde `CLAUDE.md` el 2026-12-12 (feature 036, etapa 2): el texto es el que tenía la guía raíz,
> con sus fechas y su estado de entonces. Sólo son nuevos este aviso y los títulos. Índice: [README.md](README.md).

## Nómina: el cálculo (features 005 y 006)

- **Nómina (feature 005)**: el cálculo es un **motor puro en Domain**
  (`Payroll/Calculation/PayrollCalculationEngine`) que recibe todo por parámetro
  —período, empleado con su historial de salarios, novedades, definiciones de
  conceptos y parámetros legales vigentes— y devuelve líneas con explicación. **No hay
  un solo valor legal escrito en el código**: salario mínimo, auxilio, UVT,
  porcentajes y tablas viven en `PAY_PayrollLegalParameters` con vigencia, y la prueba
  de arquitectura `LaNominaNoTieneValoresLegalesFijos` sólo admite en `Domain/Payroll` y
  `Application/Payroll` los literales decimales `0, 1, 2, 0.5, 12, 15, 30, 100, 360`.
  Cinco formas de cálculo (valor fijo, porcentaje sobre base, cantidad × unidad, tabla
  por rangos, suma de conceptos), sin fórmulas libres. Los **casos dorados** son JSON en
  `tests/IngenIA365ERP.Domain.Tests/Payroll/Calculation/Casos/` con valores calculados a
  mano. Las corridas (`PAY_PayrollRuns`, `…RunEmployees`, `…RunLines`, bajo
  `Entities/Payroll/Transactions`) son **inmutables** (Principio XI): recalcular crea
  una versión y deja la anterior `Superseded`; aprobar genera el comprobante `NM` en la
  misma transacción; reversar deja un asiento espejo y reabre el período. La semilla
  deja plan por defecto, 40 conceptos, 33 parámetros con vigencia 2026, las cinco clases
  de riesgo ARL y el `NM`; lo que no deja (cuentas por concepto, período contable, la
  clase ARL de cada ficha) está en `docs/operaciones/nomina-primer-periodo.md`. La ficha
  guarda la **fila** de `PAY_WorkRiskRates`, no la clase: la clase es su `Code`, y hasta
  el 2026-09-11 el cargador tomaba el Id como clase y nadie sembraba la tabla ni la
  pantalla dejaba elegirla, así que toda liquidación salía «sin clase de riesgo ARL». La
  ficha también guarda fondo de cesantías (`SeveranceFundId`, entero desde el 2026-09-12)
  y caja de compensación (`FamilySubsidyId` → catálogo `PAY_FamilyCompensationFunds`,
  sin semilla). La **tabla de retención propia de un plan** (`/nomina/parametros-retencion`,
  `PAY_WithholdingParameters.PayrollPlanId`, desde el 2026-09-19) entra al cálculo por
  `TablaDeRetencionDelPlan`: si el plan del período tiene tramos, reemplazan a
  `RETEFTE_TABLA_UVT` sólo para esa corrida; sin tramos, la tabla legal. Hasta entonces la
  pantalla escribía sobre la «empresa nómina» del legado y la liquidación no la miraba. La **fecha de ingreso** se corrige desde la ficha (`UpdateEmployeeCommand.HireDate`,
  nula = no cambia) mientras no haya nómina aprobada del período, novedad en período cerrado
  antes ni cambio de salario anterior (`Employee.HireDateLocked`); el cambio de salario inicial
  se mueve con ella. Hasta el 2026-09-18 el PUT no la llevaba y la pantalla la mostraba editable.
  **Feature 006 (2026-09-12)**: periodicidades `TenDay=10` y `Weekly=7` (el valor del enum ES la
  base de proporción); cada período lleva `SubPeriodNumber` e `ImputationYear/Month`
  (`PeriodCalendar` los propone y valida la duración); las recurrentes tienen `ApplyOn`
  (cada período / primero / último del mes; **la misma orden no se registra dos veces**:
  `RecurrenteRepetida` rechaza otra recurrente activa del mismo empleado y concepto con vigencia
  cruzada si el concepto no admite repetirse, o idéntica en cantidad y valor si lo admite; el
  materializador aplica la misma regla a las ya registradas —entra la más antigua, el cálculo avisa—
  y **no vuelve a generar una novedad anulada por una persona** en ese período, sólo la anulada por
  el descarte del borrador. El 2026-09-19 en producción quedó una deducción registrada dos veces porque
  «Nueva recurrente» abría con el buscador y los resultados del empleado anterior —los tres diálogos de
  Novedades comparten `_buscarEmpleado`/`_empleadosEncontrados` y ése no los limpiaba—, salía doble en
  cada cálculo y anularla no servía); «Descartar borrador» deja la corrida `Superseded`
  con `DiscardedAt/By/Reason` y el período en `Open`; el centro de reportes
  (`/api/reports/payroll/{vista}?format=`) produce `TablaExportable` y la exporta con
  ClosedXML, OpenXML y QuestPDF desde `API/Reports/Exportadores`. El **cálculo preliminar** anterior
  (`POST /api/payroll/process`, salud y pensión fijas al 4 %) se retiró sin alias.

## Prestaciones y liquidación definitiva (feature 010, entrega N1)

- **Nómina (feature 010, entrega N1, rama `010-nomina-prestaciones-pila-dian`, 2026-09-21)**: prima
  de servicios, cesantías e intereses del año, vacaciones y liquidación definitiva por retiro. Las
  corridas llevan **`Kind`** (`Ordinary`, `ServiceBonus`, `Severance`, `Vacation`, `Settlement`),
  `CutoffDate`, `PayDate` y período nulo en las especiales; el cálculo es **otro motor puro**,
  `Domain/Payroll/Settlements/SettlementCalculationEngine` (casos dorados en
  `Domain.Tests/Payroll/Settlements/Casos/`), sobre el mismo `Explanation` y las mismas listas
  `Required` de parámetros por proceso (`GET /api/payroll/legal-parameters/missing?process=`).
  **Un ciclo común** en `Application/Payroll/Settlements/Common` (`SettlementRunPersister`,
  `SettlementRunWorkflow` con gancho `antesDeGuardar`; `SettlementAccountingPoster` con
  `SourceType` por tipo, comprobante fechado al **corte**, D-04) y una ruta, un permiso y una
  pantalla por tipo (`/nomina/prima`, `/nomina/cesantias-anuales`, `/nomina/vacaciones`,
  `/nomina/liquidacion-definitiva`); las rutas ordinarias `approve/reverse/discard` rechazan
  `Kind != Ordinary` (`Payroll.Settlement.UseSettlementRoute`). Reglas que no se negocian:
  las **políticas de la empresa** viven en `PAY_CompanyPolicies` **con vigencia** (11 claves de
  `CompanyPolicyKeys`; `PayrollPolicyReader` es el único lector y la fila sembrada manda sobre
  `COR_SystemSettings`, por eso `NominaE2E` abre la vigencia `AllowSameUserApproval`); toda
  liquidación se contabiliza **contra la provisión acumulada** del empleado y la diferencia va
  al gasto o se libera (`*_AJUSTE_PROV`; `ProvisionBalanceReader` informa siempre las cuatro
  provisiones, en cero si no hay historia: si no, la provisión quedaba en negativo); el
  **saldo inicial** de prestaciones es la **fila vigente**, no la suma de ajustes; **un solo
  pagador del último tramo** (D-29): el retirado con definitiva aprobada dentro del período no
  entra a la ordinaria, la definitiva liquida el tramo con las novedades del período abierto y
  los dos borradores se marcan `Stale` entre sí; las vacaciones se pagan anticipadas por
  **días del calendario comercial** (D-01, D-31) y la ordinaria recibe `AUSENCIA_VACACIONES`
  informativa (sin período que la cubra, aprobar responde `PeriodMissing`); la definitiva
  propone los **descuentos de Cartera** (crédito y libranza por `DeduccionAlRetiroModo`; cuotas
  causadas con la regla `ApplyOn`) que sólo se bajan con motivo auditado, recauda por
  obligación dentro de la misma unidad de trabajo, cierra la ficha y genera el documento para
  firma; `POST /api/payroll/employees/{id}/terminate` **se retiró sin alias**. Semillas:
  16 conceptos (`WellKnownConceptCodes.SettlementOnly`, sin cuentas), ~40 parámetros con
  `Source`, 9 motivos de retiro (Order 72), festivos Ley 51 2026–2028 (74), políticas (75);
  los permisos (`Payroll.ServiceBonus/Severance/Vacations/Settlements/BenefitBalances/CompanyPolicies/Holidays`
  y los de N2–N4) los siembra la API al arrancar, **no el DbMigrator**. Dos migraciones
  aditivas (`NominaPrestacionesYDian`, `SettlementDeductionsUnicosEntreVivas`). Receta:
  `docs/manual/liquidaciones-especiales.md`; runbook `docs/operaciones/nomina-primer-periodo.md` §4d.
  N3 (nómina electrónica: servicio central **sin estado**, modo «software propio» de cada
  cooperativa primero) sigue pendiente.

## Piso de la incapacidad general (2026-12-15)

- El día de incapacidad general (`INCAP_GENERAL`, o un concepto propio que use
  `INCAPACIDAD_EMPLEADOR_PCT`) **no se paga por debajo del salario mínimo diario** (sentencia
  C-543 de 2007): se compara el valor día ya con su porcentaje contra `SMMLV` / 30 y se paga el mayor.
  Hasta esa fecha se pagaba el 66,67 % a secas. A quien gana menos del mínimo el piso le llega
  **hasta su propio salario diario**. La regla vive en un solo sitio, `SickLeaveFloor`, que usa
  `QuantityTimesUnitRule`, y por eso rige igual en la ordinaria, en la definitiva (D-29) y en el
  «Valor previsto» de Novedades. La gobierna la política con vigencia `IncapacidadPisoSalarioMinimo`
  (**sí** por defecto, sin migración). Lo aprobado no cambia; un borrador la toma al recalcularse.
- Sigue sin separarse la incapacidad a cargo de la empresa de la que reconoce la EPS:
  `INCAPACIDAD_EMPLEADOR_DIAS` está sembrado pero ninguna regla lo usa.

## PILA y procedimiento 2 (feature 010, entrega N2)

- **PILA y procedimiento 2 (feature 010, entrega N2, misma rama, 2026-09-21)**: la planilla de
  aportes (Res. 2388/2016, archivo tipo 2, planilla E) y el porcentaje fijo semestral del art. 386.
  **El layout es dato versionado**, un JSON embebido con vigencia
  (`Application/Payroll/Pila/Layouts/at2-v30-2026-07-24.json`, 22 campos / 358 posiciones y 98 / 693;
  `PilaLayoutCatalog` elige el vigente por fecha): una versión nueva del anexo es un archivo nuevo,
  no lógica. Todos sus campos llevan `verified = false` hasta que el dueño lo coteje con el anexo
  v30 y una planilla pagada (T094); mientras tanto **sí es vigente** y generar deja la alerta
  `Pila.LayoutSinCotejar` (D-43). **Otro motor puro**, `Domain/Payroll/Pila/PilaBuilder` (+
  `PilaValidator`, `PilaWriter`; casos dorados en `Domain.Tests/Payroll/Pila/Casos/` con el archivo
  `.esperado.txt` byte a byte, regenerable sólo a propósito con `PILA_ESCRIBIR_ESPERADO=1`): una
  línea base por cotizante y una por cada novedad con IBC propio (IGE, LMA, VAC, SLN, IRL), ING y
  RET en la misma línea, IBC ≥ 1 SMMLV proporcional y ≤ 25, integral al 70 %, al peso superior,
  aportes al múltiplo de 100 superior, ARL 0 en IGE/LMA y por política en VAC, SLN sólo pensión
  del empleador, FSP con la tabla vigente o **la de transición según la ficha** (Ley 2381 desde
  2027-04), exoneración del art. 114-1 = política **y** lo **devengado** bajo 10 SMMLV (no el IBC).
  Sin valores legales en el código: `PilaParameterCodes.Required` con vigencia. Datos nuevos:
  `PilaCode` (6, admite guion) en EPS, pensiones (+ `IsAccai`), ARL, cesantías y cajas —distinto
  del `Code` de la cooperativa—, `PAY_PilaSettings` (clase de aportante, forma, ARL, operador,
  DIVIPOLA y actividad de la sede). Reglas: **validar no guarda** y lista las inconsistencias con
  la taxonomía del operador (bloqueante / alerta), campo, empleado y ruta; **generar con
  bloqueantes deja una generación `Validated` sin archivo** con las inconsistencias guardadas;
  con alertas exige reconocerlas; regenerar crea la versión siguiente y deja la anterior
  `Superseded` con su archivo; el **cuadre** (FR-027) compara el archivo con los conceptos de
  aportes de las corridas del mes por subsistema **antes de descargar** y con diferencia la
  descarga exige reconocerla —una diferencia de redondeo en la ARL es normal: la ordinaria
  redondea al múltiplo más cercano y la planilla al superior—; marcar cargada anota el radicado y
  el período ya no se regenera (planillas N y A se digitan en el operador). El **procedimiento 2**
  es `Domain/Payroll/Withholding/FixedRateCalculator` sobre la misma `DepuracionDeRetencion` y
  `RangeTableLookup` de la ordinaria: doce meses anteriores (prima sí, cesantías e intereses no),
  aportes reales, secuencia por política `P2SecuenciaDepuracion`, ÷ `RETEFTE_P2_DIVISOR` o los
  meses de vinculación, tabla vigente o del plan; aprobar **cierra** la vigencia anterior de la
  ficha la víspera y abre la nueva con `Origin = Calculated` (R8, D-44: `SetEmployeeWithholding`
  también cierra en vez de reemplazar). Rutas `/api/payroll/pila` (`Payroll.Pila.*`) y
  `/api/payroll/withholding-rates` (`Payroll.WithholdingRate.*`); pantallas `/nomina/pila` y
  `/nomina/retencion-procedimiento-2`; vistas `pila-lineas`, `pila-cuadre`,
  `pila-inconsistencias`, `retencion-p2`. Migración aditiva `NominaPilaYNominaElectronica` (trae
  también las cuatro tablas de N3, D-12). Lo que sigue siendo del dueño: cotejar el layout y pasar
  el `.txt` por el validador de Aportes en Línea (SC-004), cargar los códigos PILA y confirmar la
  secuencia del procedimiento 2 (8h). Recetas: `docs/operaciones/pila-primera-planilla.md`,
  `docs/manual/retencion-procedimiento-2.md`.

## Dispersión bancaria (feature 010, entrega N4)

- **Dispersión bancaria (feature 010, entrega N4, misma rama, 2026-09-21)**: la nómina paga por
  archivo plano y «marcar enviado» deja pagados a todos los del archivo en una transacción
  (`PayrollPayment` con `BankDisbursementFileId`, medio `Transfer`, la misma referencia; la corrida ya
  no se reversa). **El formato es un dato de Core ligado al banco, no de nómina** (D-42, pedido del
  dueño para que los planos de otros bancos y los pagos de tesorería y contabilidad usen lo mismo):
  `COR_BankFileFormats`/`COR_BankFileFormatFields` con `BankId` nulo = genérico, `Scope`
  (`PayrollDisbursement`, `SeveranceDeposit`, `SupplierPayments` reservado) y vigencia; **un solo motor**,
  `Application/Common/BankFiles/FlatFileWriter`, que no conoce la nómina —recibe contexto (empresa,
  cuenta origen, lote) y líneas con orígenes genéricos `Payee*`/`Amount`/`Concept`; los `Employee*`,
  `NetAmount`, `PaymentConcept` del contrato son sinónimos—; nómina aporta `PayrollDisbursementLines` y
  guarda sus archivos inmutables en `PAY_BankDisbursementFiles`/`Lines` (adjunto no borrable con
  SHA-256, subido **antes** de guardar la fila); la consignación de cesantías por fondo ya escribe con
  el mismo motor. Reglas: dos formatos activos del mismo banco y ámbito no se cruzan en el tiempo
  (los genéricos tampoco entre sí, `Core.BankFileFormat.Overlaps`); uno que ya generó archivos **no
  cambia de estructura** (`InUse`: se cierra la vigencia y se crea la versión nueva); la cuenta origen
  no va en el formato sino que se elige al generar entre las cuentas bancarias del plan
  (`GET /api/accounting/accounts/bank-accounts`) y debe ser del banco del formato; un empleado va a lo
  sumo a un archivo no anulado de su corrida; un archivo `Sent` no se anula (las marcas se retiran una a
  una). **D-10 resuelto**: `COR_Banks.TransferCode` **es** el código ACH (el `codtras` de SOLIDO); sin él
  el empleado queda en pendientes (`BankCodeMissing`), igual que sin cuenta (`NoBankAccount`). Rutas
  `/api/core/bank-file-formats` (`Core.BankFileFormats.View/Manage`) y `/api/payroll/disbursements`
  (`Payroll.Disbursement.View/Generate/MarkSent`); pantallas `/maestros/formatos-bancarios` (campo a
  campo o JSON pegado, vista previa con una corrida real) y `/nomina/dispersion`; botón «Archivo de
  dispersión» en las cinco relaciones de pago; vista `dispersion` del centro de reportes. Semilla
  `CSV-GENERICO` (Order 76); `AVVILLAS-1` inactivo y sin campos sólo si hay un banco «VILLAS»: el layout
  real de AV Villas lo aporta el dueño (T147) y se carga como dato. Migración aditiva
  `NominaDispersionBancaria` (su scaffold arrastró un cambio de índice de vacaciones ya hecho y se
  limpió antes de salir). Receta: `docs/manual/dispersion-bancaria.md`; runbook §4e.

## Cuenta contable por entidad

- **Cuenta contable por entidad (2026-11-12, pedido de COOFLOPAL)**: EPS, fondos de pensiones, ARL, fondos de
  cesantías y cajas tienen `PayrollAccountId` opcional (migración par aditiva `CuentaContablePorEntidadDeNomina`).
  Si la entidad de la línea lo tiene, **reemplaza la cuenta crédito del concepto** en `PayrollAccountingPoster` (ordinaria
  y especiales) con la entidad como tercero del crédito; el débito sigue siendo el del concepto. Qué líneas son de una
  entidad lo decide **un solo sitio**, `TercerosDeNomina.EntidadDeLaCuenta`: aportes y provisiones con entidad y las
  deducciones de ley (`SALUD*`, `PENSION*` salvo voluntaria, `FSP`, `FDO_SOLID*`), cuyo débito sigue con el empleado. La
  cuenta se valida como la del concepto (`CuentaDeEntidad.ResolverAsync`) y el diálogo de cuentas de Conceptos avisa
  (`GET /api/payroll/concept-definitions/{code}/entity-accounts`). Receta: `docs/manual/cuenta-contable-por-entidad.md`.

## Nómina electrónica por IngenIA Conecta (feature 010, US6)

- **Nómina electrónica (2026-12-22)**: la emite **IngenIA Conecta**; el servicio central propio (T108–T109, T119–T129) no se hace. El ERP
  traduce (`Domain/Payroll/ElectronicPayroll/ElectronicPayrollTranslator`, puro), Conecta numera, firma y transmite, y el ERP guarda número,
  CUNE y archivos. El mes lo da la **fecha de pago** en hora de Colombia: un documento por empleado, mes y ambiente con todas sus corridas
  aprobadas y pagadas. **Generar nunca transmite** (FR-029). Transmitir congela cuerpo y clave (`nomina:{id}:v{versión}`) y encola en
  `payroll.electronic`; mientras una entrega pueda haber llegado, el contenido no se rehace y se reintenta con la misma clave. Sólo un 409 o
  422 de Conecta libera el documento. Un mes aceptado que cambia se corrige con nota (`AdjustElectronicPayrollCommand`): reemplaza, o elimina
  si no quedan pagos; el original pasa a `Superseded` sólo cuando la DIAN acepta la nota. Nace apagada (`IsEnabled = false`); la credencial
  es la del canal `CONECTA`/`CONECTA-PRUEBAS` y nunca pasa por la pantalla. El redondeo de la nómina no va en el documento porque el
  contrato de Conecta no tiene `rounding`: hasta $ 2 avisa y por encima bloquea. Rutas `/api/payroll/electronic-payroll`, pantalla
  `/nomina/nomina-electronica`, migración par `NominaElectronicaPorConecta`.
