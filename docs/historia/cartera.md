# Cartera

> Historia movida **tal cual** desde `CLAUDE.md` el 2026-12-12 (feature 036, etapa 2): el texto es el que tenía la guía raíz,
> con sus fechas y su estado de entonces. Sólo son nuevos este aviso y los títulos. Índice: [README.md](README.md).

## Autorización general y cambio de plazo

- **Autorización general y cambio de plazo (2026-11-24, pedido del dueño)**: «Autorización general (todas las finalidades)», preseleccionada en
  Autorizaciones del titular, registra en un paso **una decisión por finalidad y canal** (`AutorizacionGeneral`, `POST …/authorizations/general`): con
  soporte, todas; sin él, sólo las que no lo exigen, y dice cuáles quedaron por fuera. El tratamiento general **nunca implica** las centrales: cada
  consumidor sigue preguntando por su finalidad. El alta de persona ofrece «todas las finalidades» (suma el trámite de crédito). «Cambiar el plazo»
  del crédito (`ChangeLoanTermCommand`, `Lending.Loans.ChangeTerm`) cambia las cuotas de un crédito **sin pagos ni causación**: operación
  `TermsChange` con mecanismo `TermCorrection` y fecha valor del desembolso (no es novedad ni modificación), versión nueva de condiciones y plan, sin
  filas en el libro ni hechos. Parámetros `Creditos.CambioDePlazo` (Sí) y `Segregacion.CambioDePlazoPorOtraPersona` (No). Sin migración. Receta:
  `docs/manual/cartera-novedades-y-condonaciones.md` §3a.

## Editar la solicitud radicada sin devolverla

- **Editar la solicitud radicada sin devolverla (2026-11-25, pedido del dueño)**: `PUT /api/lending/applications/{id}/submitted` (permiso
  `Lending.Applications.EditSubmitted`, motivo obligatorio) en `Submitted`/`PendingDecision`, si `Originacion.EditarRadicadaSinDevolver` (sí de
  fábrica, por cooperativa o línea) lo deja y en los grupos de `Originacion.GruposEditablesAlDevolver`. Vuelve a correr validaciones y
  enrutamiento, deja la fila en `LND_CreditApplicationEdits` (lo muestra el detalle), la intervención `EditarRadicada` (segregable con `Decidir`)
  y el evento `Lending.Application.EditedAfterSubmission`; `EditsAfterSubmission` entra a la huella, así que quien decide con la versión vieja
  recibe `Lending.Decision.ContentChanged`. Migración aditiva `EdicionDeSolicitudRadicada`. Receta: `docs/manual/cartera-originacion.md`.

## Documentos para firma

- **Documentos para firma (2026-11-18, pedido del dueño)**: la solicitud aprobada genera en un PDF el pagaré con espacios en blanco, su carta de
  instrucciones y la libranza cuando el crédito se paga por nómina, desde **plantillas por cooperativa** (`LND_SignatureDocumentTemplates`, por canal
  de pago y línea) con campos del sistema (`CamposDelSistema`) y **campos propios** (`LND_SignatureDocumentFields`: fijos o digitados al generar).
  El lenguaje es puro (`PlantillaDeFirma`: `{{CAMPO}}`, `{{BLANCO:n}}`, `{{#SI}}`, `{{#CADA CODEUDORES}}`, `{{FIRMAS}}`). Generar crea el pagaré
  **físico** con el número de la solicitud si no lo había; cada juego guarda su PDF no borrable (`LND_SignatureDocumentSets`). Las plantillas base
  **no están validadas por un abogado**: cambiar el texto quita la validación. Migración aditiva `DocumentosParaFirma`, permiso
  `Lending.SignatureTemplates.Manage`. Receta: `docs/manual/cartera-documentos-para-firma.md`.
- **Pesos digitados con punto decimal (2026-12-17)**: «150000.50» se imprimía 15.000.050, porque el servidor quitaba los puntos. Lo digitado lo lee
  `PesosDigitados` (la misma regla de `LecturaDeValor`, comparadas por `PesosDigitadosTests`) y conserva los centavos. **Lo guardado** en
  `ConstantValue` y `DefaultValue` se sigue leyendo con `CamposPropios.PesosGuardados` (punto de miles, redondeo al peso) para que ninguna plantilla
  cambie lo que imprime; la pantalla recibe el propuesto ya sin separar y un campo en pesos sólo se guarda entero, que las dos lecturas entienden igual.

## Cartera financiera (feature 013)

- **Cartera financiera (feature 013, rama `013-cartera-financiera`, K1 a K6b construidas (fases 1–23) y Polish local (fase 24,
  2026-10-17); rama local, sin merge ni despliegue)**: Cartera desde cero (créditos del sector solidario) en reemplazo de la heredada, por entregas K1–K6b; K1
  es el mínimo para salir en vivo y **no sale sin Recaudo y Tesorería** (en prueba, un recaudador y una tesorería de
  prueba, que no existen en producción). Hasta aquí: plataforma y retiro de las tablas `LND_` de crédito heredadas
  (fases 1–3), gobierno y seguridad (US17), líneas y usura (US1), originación (US2), desembolso, garantías y pagaré
  (US3), causación diaria y liquidación (US4), pagos por el **contrato de obligaciones** —Cartera no aplica pagos por
  pantalla— (US5), ventas a crédito de Comercial (US6) y la **integración contable** (US7, fase 11). Reglas que no se
  negocian de US7: **Cartera no conoce cuentas ni escribe asientos** —emite hechos `CAR → Accounting` en la misma
  transacción que su operación, ningún hecho lleva una cuenta, y Contabilidad sólo conoce a Cartera por
  `IDimensionesDeCartera` y la bandeja (`CarteraNoConoceContabilidad` en las dos direcciones,
  `LosHechosDeCarteraNoLlevanCuentas`)—; el destino `Accounting` sigue con **un solo consumidor**, `DestinoContabilidad`
  (mudado a `Application/Accounting/Integration` con lo común de los dos emisores), que es un **enrutador de dos
  emisores**: `INV` a los comandos de Inventario sin cambios, `CAR` a `PostLendingFactsCommand` /
  `PostLendingSummaryGroupCommand`, siempre por `AccountingPoster`; la **matriz** `ACC_LendingPostingRules` resuelve
  hecho × rol (26 roles) × dimensiones **por código** (exigidas por igualdad; opcionales con pesos Línea 512, Empleado
  256, Gracia 128, Sub-segmento 64, Reestructurado 32, PorCuentaDelAsociado 16, Sucursal 4 y Hecho 2 **sólo en los roles
  de resultado**; el hecho va en `*` en los roles de saldo, orden, pasivo, puente, diferido y contingentes; el centro de
  costo se asigna y no pesa, C77), con vigencia y sin retroactividad sobre lo contabilizado, plantilla con **filas
  sugeridas sin cuenta** (no se siembra ninguna regla) y completitud; **un comprobante por unidad** (una operación y su
  modo; los acompañantes sellan el del principal y el tipo sale del hecho principal: `DS`, `RC`, `DN` si recauda Nómina,
  `CA`, `PV` y el nuevo `CN` —24 tipos sembrados, 40 permisos contables—) y la causación **por lotes resumida**: un `CA`
  por día con la sucursal en cada línea y una línea por crédito donde la cuenta exige tercero o cruce; los reversos
  heredan el modo de su original; la **validación previa** (`IContabilidadParaCartera.EvaluarAsync`) la gobierna el
  parámetro `Contabilidad.FaltaDeRegla`, que **arranca en «Bloquear»** (A8, decisión del dueño del 2026-10-14): si falta
  la regla, la pantalla no confirma (`Lending.Prevalidation.NotPostable`), el contrato rechaza el pago, Nómina no
  aprueba (`Payroll.LoanDeductionNotPostable`), la venta de Comercial queda en reproceso y el proceso detiene su tanda y
  alerta (`Cartera.HechoNoContabilizable`); con «Advertir» todo se aplica, sella y alerta, y sin contabilidad iniciada o
  con el hecho en «no pasa» nada se bloquea. `.PoliticaSinRespuesta` (Contabilidad no responde) sigue bloqueando sólo
  en pantalla; lo de
  Cartera **no se reversa desde Comprobantes** (`Accounting.Document.ModuleOwned` con mensaje propio y
  `Accounting.Document.LendingCorrectsWithNewVoucher` en `PrepareReversalAsync`): se corrige con un **comprobante
  nuevo** de su propio hecho y fecha, con las dimensiones vigentes del saldo; Contabilidad **no cierra un mes que
  Cartera, activada, no cerró** (`Accounting.Period.LendingNotClosed`, sin reconocimiento; avisos reconocibles
  `LendingPending` y `LendingLoadWillExpire`), leyendo sólo recibos `ACC_LendingPostings` y entregas; la conciliación
  compara **por conjuntos de cuentas** y explica cada diferencia hecho por hecho; `DESC_CARTERA` vuelve a contabilizar
  en Nómina contra el puente «recaudos por nómina para Cartera» (enmienda D-08 de la 010). La 009 quedó enmendada en
  sus artefactos (E-01, 2026-10-13). **Las migraciones de K1 se congelaron el 2026-10-15 (T0802)**:
  `CarteraNucleo` (93 tablas `LND_`), `CarteraRiesgo` (7) e `IntegracionContableDeCartera` (cuatro `ACC_`), en ese orden
  detrás de `RetiroDeLaCarteraHeredada`, todas aditivas. Desde el 2026-11-15 están absorbidas en `EsquemaBase` (ver
  «Migraciones consolidadas»), y todo cambio de esquema es una **migración nueva**, nunca una regeneración. **K2, libranza (fase 15,
2026-10-15)**: migración aditiva `CarteraLibranza` (8 tablas, 6 columnas nulas en tablas de K1, adopción por `CAR` de
`EnvioDeDescuentosConfirmado` y `ResultadoDeDescuentos`); convenios de pagaduría versionados con formatos de ida y vuelta
elegidos **por referencia** (ámbitos 5 y 6 de `COR_BankFileFormats`, genéricos, sin cruce de vigencias; `FlatFileReader` es
el inverso de `FlatFileWriter`), archivo de descuentos inmutable por pagaduría y período que va a Recaudo como
`DescuentosPorPagaduria`, y lo **descontado y no girado no causa mora** al deudor mientras la pagaduría esté dentro del
umbral `LIBRANZA_UMBRAL_MORA_PAGADURIA` (sin valor sembrado: sin él nunca se imputa); el giro se aplica por el contrato con
`DeductionFileLinePublicId` y fecha valor del descuento. Receta: `docs/manual/cartera-libranza-y-pagadurias.md`.
**K3 (fases 16–17, 2026-10-15)**: migración aditiva `CarteraNovedades` (9 tablas; mecanismo y causa en
`LND_AttributionRules`). Las novedades se clasifican por su **causa** (reestructuración o modificación,
`ClasificadorDeNovedad` sobre el `Anexo1`) y regeneran el plan; novación y refinanciación **trasladan** el saldo a un crédito
enlazado (`TransferToLinkedLoan`/`FromLinkedLoan`), no lo recogen por pago, y no giran dinero nuevo (decisión del dueño);
la excepción de cobertura la aprueba **otra persona**; el fracaso de la insolvencia mantiene el bloqueo (se levanta a mano)
y el acuerdo lo levanta solo. Castigo por **lote** que decide el consejo: al aplicar, el crédito que ya no cumple se
excluye y el resto se castiga; el castigado sigue causando en suspenso y concilia contra cuentas de orden. La evaluación
de cartera (comité y consejo) entra al cierre desde su mes de efecto y la última aplicada reemplaza a las anteriores.
Recetas: `docs/manual/cartera-novedades-y-condonaciones.md`, `docs/manual/cartera-castigo-y-evaluacion.md`.
**K4, cobranza (fase 18, 2026-10-16)**: migraciones aditivas `CarteraCobranza` (11 tablas) y `CarteraCobranzaSalida`
(`CollectorUserId` nulo en gestiones y asignaciones). Etapas versionadas por días de mora (semilla de cuatro «pendiente de
validar», Order 92), reparto por reglas, agenda, gestiones, promesas, acuerdos de pago, cobro jurídico, campañas, aviso
previo por episodio y reclamos ante centrales; el paso de cobranza es el paso 7 del ciclo diario (`CobranzaDelCicloDiario`).
Reglas: la **ventana de la Ley 2300 cuenta también las gestiones con contacto directo**; la cobranza nunca contacta
referencias; el ciclo **propone** el gasto y lo avisa (`GASTOCOBR`), y lo **causa una persona** sólo tras el aviso
`Sent`/`Delivered` (`Charge` por `RegistroDeCartera`); el tope del gasto es parámetro (`Cobranza.TopeGasto.Porcentaje` y
`.ValorMaximo`, sin semilla = sin tope); el crédito que se pone al día **sale de la cobranza** (historia `Source = Exit`,
gestión de sistema `LeftCollection` no anulable, asignación cerrada) y si recae es un episodio nuevo; el proceso jurídico
suspendido por insolvencia se reanuda **a mano** (`/resume`, nunca mientras la insolvencia negocia); la etapa migrada se
registra con una corrida (`process-runs` con `kind: MigratedCollectionStages` y motivo, o la tarea de una sola vez
`cartera.etapas-migradas-k4`), no con la semilla. SMS y WhatsApp reales siguen `SIMULADO` hasta que haya proveedor
(T0931/T0952). Recetas: `docs/manual/cartera-cobranza-y-aviso-previo.md`, `docs/operaciones/cartera-despliegue-k4.md`.
**K5, documentos, informes y regulatorios (fases 19–21, 2026-10-16)**: migraciones aditivas `CarteraInformes`
(`LND_RegulatoryFiles` y `LND_RegulatoryFileLines`) y `CarteraComprobanteDeCargue` (`ReceiptAttachmentPublicId` nulo).
Documentos al deudor: **extracto** de un período y **certificado tributario** del año (sólo créditos donde la persona es
deudora; el anticipo aplicado a intereses cuenta sólo si **ingresó** en el año; el saldo al 31/12 por conceptos según
`Documentos.CertificadoTributario.SaldoIncluye`, por defecto los cinco = el saldo de siempre, rige el vigente al emitir).
Informes `quality`, `vintages`, `concentration` (datos del deudor sólo agrupada por deudor o grupo), `issued-documents` y
`bureau-exclusions`, y el **tablero** `GET /api/lending/dashboard` (`/cartera/tablero`, sin datos personales); «vencida» es
más que `Informes.DiasCarteraVencida` (30, pendiente de validar). El **SICSES** (formato 9027, del cierre mensual vigente;
plazo por nivel de supervisión en `sicsesReport` de `TiposDeOrganizacion`, pendiente de validar) y los **archivos de
centrales** (novedades desde el último `Uploaded`; sólo con autorización `CreditBureauReport` con evidencia y, si el dato es
negativo, aviso previo `Complete` del titular —el codeudor recibe el suyo sólo con `AvisoPrevio.IncluirCodeudores`—; la mora
se reporta por **rangos configurables por modalidad**, `Centrales.RangosDeMora`, y es negativa desde el rango que diga; los
demás quedan excluidos con su motivo) salen de un motor genérico puro, `Domain/Common/Layouts` (la PILA no lo usa), sobre
layouts JSON embebidos con vigencia desde 2026-12-01 que **están sin cotejar** (`verified = false`): cada generación lleva
`Lending.Regulatory.LayoutSinCotejar` y la marca D28 va como advertencia, nunca dentro del archivo. Con bloqueantes queda una
versión `Validated` sin archivo (422 `BlockingIssues`); regenerar deja `Superseded`; marcar cargado con radicado y
comprobante cierra el período. Suscriptor por central en `Centrales.CodigosDeSuscriptor`. Rutas `/api/lending/regulatory`
(`RegulatoryFiles.Read`, nunca un `View`), pantallas `/cartera/sicses` y `/cartera/centrales`. Recetas:
`docs/manual/cartera-documentos-al-deudor.md`, `docs/manual/cartera-informes-y-tablero.md`,
`docs/operaciones/cartera-sicses-y-centrales.md`; cotejar los layouts es del dueño (T1011). **Las e2e de K5 están escritas
y se corren una sola vez al final de todas las fases** (decisión del dueño).
**K6a, pérdida esperada (fase 22, 2026-10-17)**: migración aditiva `CarteraPerdidaEsperada` (`LND_ImpairmentModelElections`,
`LND_ArrearsHistoryLoads` y siete columnas nulas de PE en `LND_MonthlyCloseLoans`, para el 9083) y `EntregaVigente = K6a`.
Consumo con y sin libranza y comercial de persona natural se deterioran por el **Anexo 2** (CE 68 de 2024) en las obligadas
desde su primer cierre y en las que lo adoptan: Z → puntaje logístico en `decimal` (`FuncionLogistica`, redondeo E9) → PI
de la tabla del tipo de organización (o `VOLUNTARIA`) × PDI por garantía (con varias, la mayor) × exposición, con la
calificación homologada (`MotorDePerdidaEsperada`). **No hay hechos contables nuevos**. Una obligada no activa sin el Anexo 2
ni el historial de mora completo (`RequirementsMissing`); los meses que faltan entran por la plantilla
`lending.arrears-history` y lo que siga faltando lo completa el cierre con la regla de meses faltantes y lo marca. La no
obligada adopta o desiste con acta, estudio y aviso subidos a la propuesta (pestaña «Modelo de deterioro» de
`/cartera/cierres`). El Anexo 2 sembrado va `verified = false` y **sin la PI voluntaria** (nadie adopta hasta registrarla);
el 9083 espera instructivo. Recetas: `docs/operaciones/cartera-perdida-esperada.md`, `docs/manual/cartera-perdida-esperada.md`.
**K6b, vivienda Ley 546 y UVR (fase 23, 2026-10-17)**: migración aditiva `CarteraVivienda` (15 columnas, ninguna tabla).
Con `EntregaVigente = K6b` se abre la modalidad Vivienda (reglas `LND-2026.2`): tasa fija bajo el menor entre
`TOPE_TASA_VIVIENDA` y la usura, sin mora sobre intereses, prepago sin penalidad; plazo, financiable general y VIS
(`IsSocialHousing`) y cuota-ingreso son cinco `LIMITE` sembrados «pendiente de validar»; el desembolso exige hipoteca de
primer grado (`MortgageRank`). Un crédito en **UVR** (sin tramos) se lleva en UVR a la diezmilésima y se valora en pesos con
la UVR de cada día, registrada **un valor por día** en la central (sin semilla); sin la UVR del día ese crédito no se causa
(`NationalValues.Missing`). La corrección monetaria diaria es el hecho masivo `CorreccionMonetariaUvrCausada` (CMU,
comprobante `CA`; propuesta por defecto de E12). Las respuestas ganan `housing`, `uvr`, `denominationUnit` e
`isSocialHousing` opcionales (api.md §29). Recetas: `docs/manual/cartera-vivienda-y-uvr.md`,
`docs/operaciones/valores-nacionales.md` §3a.
**Reglas transversales de la 013 (cierre local, 2026-10-17)**: **un solo escritor del libro de Cartera**,
`RegistroDeCartera` (`NadieEscribeElLibroDeCarteraFueraDelRegistro`); **una sola fuente de saldos**,
`ReconstruccionDeCredito` (no hay saldos guardados que no salgan de ella); los pagos entran sólo por el **contrato de
obligaciones v1**; los **valores nacionales** (usura, UVR, topes, tipos de organización, Anexo 2) se registran una vez en la
base administrativa (`ADM_NationalValues`, `ADM_RegulatoryDocuments`) y se **replican** a `COR_` de cada cooperativa; corregir
una USURA o una UVR ya replicada encola la corrida `NationalValueCorrection`, que corrige desde el día afectado hasta la última
marca con filas nuevas (nunca edita lo aplicado) y manda el reparto en pesos de un pago de ese día en su propio hecho
`PagoRedistribuidoPorValorNacional` (PRN, comprobante `CA`; decisión del dueño); los **cierres son inmutables**; el modelo de
deterioro va por cooperativa y segmento; **los layouts son dato** con cotejo (`verified`); los documentos al deudor llevan
código de verificación; los permisos `Lending.*` los siembra la API al arrancar; las pruebas de DT §2.25 tienen nombre fijo.
Verde al cierre local: e2e en PostgreSQL y SQL Server (Lending 108 pasan y 7 omitidas de rendimiento; todo el proyecto 585 y
16). Índice de recetas: `docs/manual/cartera.md`. Pendiente del dueño o de ambiente: cotejar layouts y Anexo 2, PI voluntaria,
UVR y topes reales en la central, T1078–T1089 (QA, MAUI, despliegue).
**Decisiones del dueño del 2026-10-18 (T1091–T1097, sin migración)**: el reparto de un pago se corrige con
`PagoRedistribuidoPorValorNacional` (PRN) también en la corrida de una **usura** (el saldo a favor que deja un pago viaja
ahí; mismo asiento neto que C93), y las `reallocations` de `PagoAplicado`/`PagoReversado` se asientan **en el comprobante
del pago o del reverso** con el constructor de PRN (`contabilidad.md` §30–§31). En las centrales, la mora bajo el rango
negativo de `Centrales.RangosDeMora` va **con sus días reales y sin marca negativa**. Plazos y periodicidades regulatorias
son **informativos**: nada se bloquea por ellos; la evaluación de cartera fuera de periodicidad avisa
(`PortfolioEvaluationOutsidePeriodicity`); cada cooperativa fija su periodicidad del SICSES con
`Sicses.MesesDeCorte`/`Sicses.DiasDePlazo`, y el último día hábil descuenta los `FESTIVO` (`ICalendarioHabil`). El
certificado tributario lleva en renglones aparte el **anticipo recibido** en el año y pendiente al 31/12 y la **corrección
monetaria UVR** del año. Los **requisitos de la activación se exigen en todos los ambientes** (no hay `Waived`); fuera de
producción sólo cuentan como recaudador y tesorería los dobles `TST`/`TES`, y las e2e los cumplen con
`CarteraE2E.RequisitosDeActivacionAsync`. Confirmado: SOLIDO sin créditos en UVR, un solo tope de vivienda, UVR sin
tramos, avisar al cargar y bloquear al activar el historial faltante (`78926dd2`); el pago que cambia de cancelar por la
UVR sigue a soporte.
Rutas `/api/accounting/lending/*`, `/api/accounting/regulatory-indicators`,
  `/api/lending/accounting/*` y `/api/lending/messages`; pantallas `/contabilidad/cartera/{matriz, tipos-de-comprobante,
  completitud, lotes, lotes/{id}}`, `/contabilidad/indicadores-regulatorios`, `/cartera/conciliacion-contable`, la
  pestaña «Emitidos» de `/cartera/bandeja-de-mensajes` y los reconocimientos de Cartera en `/contabilidad/periodos`.
  Recetas: `docs/manual/contabilidad-contrato-de-contabilizacion.md` §9 y `docs/manual/cartera-integracion-contable.md`
  (para la contadora, con lo pendiente de validar); las de fases anteriores, `docs/manual/cartera-*.md`.

## Causación por período y tasa mensual (feature 025)

- **Causación por período y tasa mensual (feature 025, rama `025-causacion-por-periodo`, fases 1–5, 2026-11-24; sobre la 024)**: Cartera
  trabaja como las herramientas de origen sin cambiar el cálculo día a día, y **de fábrica nada cambia**. (1) La «Cuota» del estado de cuenta
  es la **cuota regular** del plan (la más frecuente entre las no extra ni de gracia), no la primera. (2) La tasa se pacta en **mensual vencida**
  (`RateBasis`/`MonthlyRate`, migración `TasaMensual`): diaria MV/30, lineal y sólo en 30/360; la usura compara la E.A. derivada y la mora sigue
  en E.A. (3) La clase `CutoverRecalculation` del proceso recalcula desde el corte los créditos cargados: pasa a la MV redonda si está a menos de
  0,005 puntos y carga sin mora, en la primera cuota sin vencer, el interés que la carga dejó por fuera (`CutoverInterestAdjustment`, hecho
  `InteresDelCorte`/`IDC`, marca `LND_LoanControls.CutoverAdjustedAt`, migración `AjusteDelCorte`); una vez por crédito. (4) La carga
  `CauseFullInProgressPeriod` (sí por defecto, migración `CargaConPeriodoCompleto`) causa completo al activar el período en curso. (5)
  **`Causacion.Periodo`** (`CicloDeLaCuota` / `PeriodoCalendario`, general y por línea): el período de una cuota es el tramo del calendario que
  contiene su vencimiento (`PeriodoDeCausacion.TramoQueContiene`); se reconoce el primer día del tramo, el proceso por rango toma las que
  **vencen** en él (`PeriodNotStarted`), la caja ofrece la del tramo en curso (pagada, la siguiente es anticipo), un abono cubre primero lo causado
  del tramo y la cancelación nunca cobra lo de un tramo sin empezar (`InteresNoCobrado` → `RecognitionRelease`); cada pago lo sella
  (`AccrualPeriod`). `Pagos.InteresesAlPagarAntesDelVencimiento` se lee «¿Devuelve los días no corridos al cancelar?» (Sí `Corrido` / No
  `CuotaCompleta`). El reconocimiento admite los filtros de la herramienta anterior —forma de pago, cuotas con o sin extras, ciclo de descuento—
  (migración `FiltrosDelProcesoDeCausacion`; las otras clases los rechazan). Casos dorados 40–49; receta `docs/manual/cartera-causacion-y-liquidacion.md`
  §9.7–§9.9. Pendiente de la contadora validar los casos y la matriz del `IDC`.

## Cargos masivos (feature 026)

- **Cargos masivos (feature 026, rama `026-cargos-masivos`, 2026-11-25; sin merge ni despliegue)**: una corrida crea, por asociado, una obligación
  de una línea marcada «Admite cargo masivo» (`CreditLineVersion.AllowsBulkCharge`, incompatible con codeudores, garantías, documentos, vínculo
  laboral y centrales), **sin solicitud ni giro**, y la contabiliza en **un solo comprobante `CO`** (el caso: `FDOSOL` de COOFLOPAL cada mes).
  - **Nace como cualquier crédito** por `NacimientoDeCargoMasivo` (copia del nacimiento de la venta a crédito): `Origin = BulkCharge`, operación
    `Disbursement` con forma `Charge` (no emite orden de giro), condiciones `BulkCharge`, plan del simulador, posición y vínculo de forma de pago,
    todo por `RegistroDeCartera`.
  - **Contabilidad**: hechos `CargoMasivoRegistrado` (`CMS`) y `CargoMasivoAnulado` (`CMA`), capital contra el rol nuevo **`ContrapartidaDelCargo`**
    con el tercero de la corrida (el deudor o un proveedor). La corrida **sella su modo** (`Batch`, alcance `CargoMasivo:{run}`) y al terminar crea
    el lote con sus entregas: un comprobante. `CM` ya era la mora: el tipo nuevo es `CO`.
  - **La corrida** (`LND_BulkChargeRuns`/`Lines`): borrador con vista previa y huella (no crea nada, no reserva), confirmar recalcula y exige la
    misma huella (`PreviewChanged`), reserva el período (índice único por línea, persona y período sobre `HoldsPeriod`) y encola un
    `LendingProcessRun` `BulkCharge` que conduce `ConductorDeCorridasDeCartera` por tandas, una transacción por asociado. Excluye retirados,
    fallecidos y retiro en trámite (`ReglasDeCargoMasivo`), no el cobro jurídico. Plano `lending.bulk-charges` sobre un borrador «plano».
  - **Anular** sólo sin movimientos (`AnulacionDeCargoMasivo`: espejo del capital, `Active → Voided`, libera el período); la corrida entera en
    segundo plano (`BulkChargeVoid`), un comprobante. Centrales y cobranza dejan fuera estos créditos salvo que la línea diga lo contrario
    (`CargosMasivosFuera`; de fábrica, fuera).
  - Permisos `Lending.BulkCharges.Read/Run/Void`, parámetro `Segregacion.CargoMasivoPorOtraPersona`, pantallas `/cartera/cargos-masivos`. Migración
    aditiva `CargosMasivos`. Receta: `docs/manual/cartera-cargos-masivos.md`. E2e `CargosMasivosTests` verde en PostgreSQL y SQL
    Server. Pendiente: la cuenta de contrapartida de `FDOSOL` (contadora) y la exportación a Excel y PDF del detalle.
  - **Por vehículo** (2026-11-30, pedido del dueño): el origen «Vehículos del parque» (`BulkChargeSource.ChargeUnits`) crea una línea y una obligación por
    vehículo activo con su dueño como deudor, por el puerto **`IUnidadesDeCobroPorReferencia`** (`Common/Integration/Transport`, lo implementa
    `VehiculosComoUnidadesDeCobro`; sin Transporte encendido, `Lending.BulkCharge.ChargeUnitsUnavailable`; lo vigila `LaCarteraNoConoceTransporte`). La
    línea guarda la placa en `Reference` y la unicidad pasa a línea + persona + período + referencia (vacía en los demás orígenes). Migración aditiva
    `CargoMasivoPorUnidad`. **El número** (mismo día): con `CargoMasivo.PrefijoDelNumero` en la línea (vacío de fábrica = el consecutivo `CR-…`), la
    obligación nace con prefijo + aaaamm + lateral en seis dígitos (`ReglasDeCargoMasivo.NumeroPorUnidad`, `43-202612000246`, como el sistema
    anterior); la vista previa lo guarda en `LND_BulkChargeLines.LoanNumber` y un número que ya existe en Cartera queda omitido como ya cargado (así no
    se cobra otra vez el mes migrado). Migración aditiva `NumeroDelCargoPorUnidad`.

## Notas de ajuste de cartera (feature 035)

- **Notas de ajuste de cartera (feature 035, entrega A, 2026-12-04; en develop por el PR #412, sin despliegue)**: una nota
  (`/cartera/ajustes`) abona créditos, cuentas, facturas y conceptos **sin dinero**, crea o usa saldos a favor y anticipos y lleva la contrapartida a
  cuentas contables, con D1–D5 del dueño.
  - **Cuadra por persona**: no se pasa valor entre asociados (D4). El lado lo fija `ContenidoDeLaNota.Lado`.
  - **Se aplica entera o nada al aprobar.** Aprobar exige otra persona salvo `Ajustes.UnaPersonaHaceTodo` (D1) y es la fuente `AdjustmentNote` del
    motor de aprobaciones, con monto por atribución. «Otra persona» que **quien la armó, cambió, revisó o envió** (2026-12-05): la nota los anota en
    `ParticipantUserIdsJson` (migración aditiva `ParticipantesDeLaNotaDeAjuste`) y enviar los pasa al motor como participantes.
  - **La fuente pide Recaudo, las reglas y la aplicación al aprobar** (`IServiceProvider`), nunca en su constructor (2026-12-05): el motor recibe todas
    las fuentes y ese grafo vuelve a él por `IContratoDeCuentas`. El ciclo pasaba por fábricas, el contenedor no lo detectaba y la primera solicitud de
    crédito o borrador de venta se colgaba para siempre. Lo vigila `ElContenedorNoTieneCiclos`, que arma el grafo de Application con las fábricas.
  - **El orquestador vive fuera de los módulos**, en `Application/AjustesDeCartera`:
    - `ReglasDeLaNotaDeAjuste` revisa sin grabar, ensaya los recibos en un ámbito aparte que se revierte y sella la huella que exigen enviar y
      aprobar;
    - `AplicacionDeNotaDeAjuste` toma primero los cerrojos de Recaudo de todos y emite, por persona, un recibo sin caja (canal `Adjustment`, clase de documento
      `AdjustmentReceipt`, medio sembrado `AJUSTE` de la clase nueva `PaymentMeansClass.Adjustment = 23`, también en `ClaseDeMedioDeRecaudo`, firmeza
      inmediata; clave `AJU:{nota}:{persona}`, y sus porciones con `REC:` delante por `AjustesEnRecaudo.ClaveDeLaParte`: sin el prefijo los contratos
      rechazaban los abonos a créditos y cuentas, hasta el 2026-12-05) por el puerto `IAjustesEnRecaudo`;
    - los saldos los mueve el hecho nuevo `SaldoAFavorAjustado` (SFJ);
    - las cuentas van en un comprobante del módulo contable nuevo `AJU`, que no se reversa desde Comprobantes. Su tipo lo fija
      `Ajustes.TipoDeComprobante` (uso «Módulo», módulo «Ajustes de cartera») y su puente es el rol de Recaudo `PuenteDeAjustes`, en cero por persona.
      Ese rol es **opcional** en la completitud de la matriz (`MatricesDeRecaudoYTesoreria.RolesOpcionales`: se muestra y no cuenta), así que activar
      Recaudo no lo exige; lo exige la revisión de la nota.
  - **El motivo propone la cuenta** (D3); otra cuenta pide `Lending.Adjustments.FreeAccount`. Las cuentas deben estar habilitadas para
    `AccountingModules.Adjustments`.
  - **Subir saldos** sólo con `Ajustes.AumentarSaldos` (D2, vacío de fábrica).
  - **Soporte** adjunto a la nota (`LendingAdjustmentNoteSupport`, no borrable).
  - **Plano** `lending.adjustments` con ventana de pasos y guía en PDF (`GuiaDePlantilla`/`GuiaDePlantillaReport`, de la misma definición).
  - Siete permisos `Lending.Adjustments.*`, ningún rol los trae.
  - Migración aditiva `NotasDeAjusteDeCartera` (`AJU_AdjustmentNotes`, `…NoteLines`, `…Reasons`).
  - **El movimiento dice la nota** (T033): el libro del crédito y el de la cuenta reconocen la nota por la clase del medio `Adjustment` y su referencia
    (`MovimientosDeNotasDeAjuste`) y piden el motivo al puerto `INotasDeAjusteEnLosMovimientos`, que implementan las notas: los contratos no cambian y
    Cartera no lee `AJU_`. Informe `adjustments` («Ajustes de cartera», `AdjustmentsReportQuery`, con `Lending.Adjustments.Read`).
  - **e2e** `NotasDeAjusteDeCarteraTests` (T041, 2026-12-05): revisar, aprobar otra persona, aplicar entera y anular entera, verde en PostgreSQL y SQL Server.
  - **Entrega D (2026-12-08, `specs/035-ajustes-de-cartera/entrega-d.md`)**: con `Ajustes.UnSoloComprobante` (No de fábrica) la nota va en **un solo
    comprobante** `AJU`: al aprobar, el orquestador guarda, toma los mensajes a Contabilidad emitidos en la unidad (`EmisorDeMensajes.Marca`/`AContabilidadDesde`)
    y `Accounting/Ajustes/ComprobanteUnicoDeAjuste` los arma con los constructores de siempre, los suma a las líneas propias y registra sus recibos
    (`ACC_ReceiptsPostings`/`ACC_LendingPostings`), así el despachador los ve ya procesados; anular reversa entero si los hechos espejan, o arma uno nuevo.
    `Ajustes.ExigeSoporte` (Sí) deja la nota sin soporte con aviso. La grilla: `BuscadorDeCuenta` con fuente propia (`Buscar`), validación de la línea al
    salir (`POST …/{id}/lines/validate`), ventana `EstadoDeCuentaEnAjuste` (`GET …/persons/{p}/loans/{l}`) y teclas F2–F9 con `BarraDeAtajos`. Sin migración.
  - **Entrega E (2026-12-09, `specs/035-ajustes-de-cartera/entrega-e.md`)**: la grilla del comprobante (`grilla-lineas`, nueve columnas fijas, sin
    desplazamiento horizontal; la columna del valor dice la operación, `TextosDeNotasDeAjuste.OperacionAlDebito/AlCredito`) con un medio renglón bajo la activa:
    del producto, saldo y «quedaría»; de la cuenta contable, tercero (F7), cruce con tipo (F8), centro y sucursal con sus saldos. Los componentes del
    comprobante (`VentanaDeTercerosConSaldo`, `VentanaDeDocumentosCruce`, `FilaDeSaldosDeLinea` por `LecturaDeSaldosDeLinea`) leen de una
    `IFuenteDeSaldosContables`: de fábrica Contabilidad; la nota, `ContabilidadClient.FuenteEn(NotasDeAjusteClient.RutaDeSaldos)`, rutas
    `/api/lending/adjustments/accounting/entry-balances[/third-parties|/cross-documents]` y `…/cross-types` que mandan las mismas consultas de Contabilidad
    con `Lending.Adjustments.*` y sólo para cuentas habilitadas para Ajustes. El cruce lleva tipo (`AJU_AdjustmentNoteLines.CrossDocumentType`, migración
    aditiva `TipoDeCruceEnNotaDeAjuste`, columna `tipoDeCruce` del plano; sin tipo, `OT` y la misma huella de antes). La modalidad se sugiere en el cliente
    (`ModalidadDeCreditoSugerida`/`ModalidadDeCuentaSugerida`) mientras no se cambie a mano. «Revisar» avisa sin bloquear de lo volteado o sobregirado
    (`SaldosQueDejaLaNota`, `RevisionDeSaldosDeLaNota`: créditos, cuentas por cuotas y cuentas contables por cruce, tercero o cuenta, a lo sumo 60
    consultas). Teclas: F7 terceros, F8 cruces, F9 guardar, F10 revisar, Ctrl+Alt+P plano.
  - **Imprimir (2026-12-10, pedido del dueño)**: `GET /api/lending/adjustments/{id}/print` (`Lending.Adjustments.Read`, auditada como exportación) baja la nota
    en PDF en cualquier estado (`PrintAdjustmentNoteQuery` → `NotaDeAjusteReport`): líneas por persona con subtotal, firmas y marca de agua si no está aplicada.
  - **Bajar aportes y ahorros (2026-12-10, pedido del dueño)**: operación `Withdraw` («Bajar», al débito) en las líneas de cuenta, sólo si
    `Ajustes.BajarCuentas` (vacío de fábrica; `Aportes`, `Ahorros`, por línea) lo deja. No va en el recibo: la aplica Captaciones por el puerto
    `IAjustesEnCuentas` (`AjustesEnCuentasDeCartera`, recaudador `AJU` de la clase nueva `ClaseDeRecaudador.Adjustment = 7`, clave
    `AJU:{nota}:L{línea}`, número `AJC-…` en `ReceiptNumber`) con `RetiroDeCuenta` en modo `PorNota`: sin GMF, cargos, topes ni gratuitos; en aportes,
    nunca bajo el mínimo del asociado ni el de la entidad, ni en cero con créditos vivos (`PorcionesDeAportes`). Se aplica después del recibo de la persona
    y antes de sus saldos, y anular la nota la reversa por la clave. El hecho `RetiroDeCuentaAplicado` abona `RecaudoPorAplicar` del recaudador
    «Adjustment», que la revisión exige igual a la cuenta del puente de ajustes (`ComprobanteDeLaNota.PuenteDeLasBajasAsync`). Sin migración.
  - Receta: `docs/manual/cartera-notas-de-ajuste.md`. Pendiente: la entrega B (conceptos de un crédito).

## Recogida de créditos y productos en el desembolso (feature 028)

- **Recogida de créditos y productos en el desembolso (feature 028, rama `028-recogida-de-creditos`, E1–E4, 2026-11-27; sin merge ni
  despliegue)**: un crédito nuevo cancela o abona («recoge»), con su desembolso y **en la misma transacción**, créditos vivos del mismo deudor
  y, si `Recogida.ProductosAdmitidos` lo dice, cuotas o abonos de aportes y ahorros y facturas a crédito de Comercial. Reemplaza «desembolsar y
  cancelar en caja con F7». **De fábrica nada cambia.** Decisiones D1–D13 del dueño = las recomendadas (`research.md` §3), enmiendas E-01 a E-16.
  - **Una sola liquidación**: `Lending/Payoffs/LiquidacionDeRecogida` (`LiquidarCreditoAsync(Loan, D, R)`) la usan la consulta de productos
    (`POST /api/lending/payoffs/candidates`, `Lending.Payoffs.Read`, audita `Lending.Payoff.Viewed`; PDF de la simulación), la solicitud
    (`RecogidasDeLaSolicitud`) y el desembolso (`RequisitosDelDesembolso`): proyección, vista previa y aplicación dicen lo mismo al peso
    (`LaRecogidaSeLiquidaEnUnSoloSitio`). Bloqueos: mora = `Lending.Payoff.RequiresRestructuring` (es reestructuración, D10); castigado,
    insolvencia, sin saldo, no vigente = `Lending.Payoff.NotPayable`; el CDAT no se lista.
  - **La solicitud guarda la proyección** en filas (`LND_CreditApplicationPayoffs`: producto, modo, valor pedido, tratamiento de la cuota,
    modo de intereses, desglose, D, R, huella); `PayoffRequest` se conserva sin escribirse (la migración la copió a filas sin proyección).
    Capacidad, descuento, endeudamiento, cupo y concentración miden **después de recoger** (`RecogidaEnLaValidacion`, `releasedByPayoffs`); el
    enrutamiento sigue con el bruto. Se corrige con el grupo «Recogidas» de `Originacion.GruposEditablesAlDevolver`.
  - **El desembolso toma todas las recogidas de la solicitud** (D9; otra lista = `Lending.Payoff.MustMatchApplication`; sólo el primer tramo),
    las **recalcula** a la fecha valor con causa por concepto (`PayoffDifferenceCause`), omite lo ya cancelado, exige
    `AcknowledgedPayoffDifferences` con cualquier diferencia u omitido, bloquea sobre `Recogida.ToleranciaDeDiferencia` y relee bajo el cerrojo
    (`PreviewChanged`, defensa `AppliedDiffers`). Lo aplicado queda en `LND_DisbursementPayoffs` y **la orden sale por bruto − aplicado**. El
    parcial abona a capital con la preferencia de abono (D7). El giro nuevo lleva las mismas recogidas vivas; anular el crédito nuevo reversa
    todas con su clave derivada. Las garantías del recogido quedan en firme al **girar** el nuevo (`Lending.Collateral.PendingNewLoanDisbursement`).
  - **Los pagos entran por los contratos de siempre**: créditos por `IContratoDeObligaciones` (`CAR`/`OwnLoanPayoff`, clave
    `CAR:{desembolso:N}:{obligación:N}`; `La_recogida_del_desembolso_paga_por_el_contrato`), cuentas por `ConsignacionEnCuentas` +
    `RegistroDeCuentas` con el camino interno (`RecogidaDeCuentas`), facturas por un recibo sin caja de Recaudo por el puerto nuevo
    **`IRecogidaEnRecaudo`** (`Common/Integration/Receipts`, cuatro métodos con `TomarCerrojosAsync`: Cartera toma los cerrojos de Recaudo antes
    que los suyos; canal `LoanDisbursement`, clase de documento `LoanDisbursementReceipt` que **cada cooperativa crea** en Tipos de documento, medio
    sembrado `RECOGIDA` de la clase `InternalOffset`, `ReciboEmitido`).
  - **El DS acredita «desembolsos por girar» por el neto** y el puente `RecaudoPorAplicar`/`OwnLoanPayoff` por cada recogida (tercero el deudor,
    cruce el recogido con el tipo de su recibo, sucursal del recogido): el mismo rol y dimensiones que debita la recogida, **el puente cuadra
    solo**. El `DRV` es su espejo; la conciliación cuenta como abiertas sólo las órdenes `Issued`. Excepción: las facturas, dos matrices (rol de
    Recaudo `RecogidaEnElDesembolso`; aviso `Accounting.LendingRule.InvoicePayoffBridgeMismatch`). Un comprobante opcional:
    `Accounting.LendingDisbursementWithPayoffsInOneVoucher` (`COR_SystemSettings`, `ACC`, `false`). Cartera sigue sin conocer cuentas.
  - **La cuota causada y la enviada** (E2): modalidad del contrato `PayoffExceptCurrentInstallment = 8` («todo menos la cuota causada»: corta el
    plan tras ella y la congela). `Recogida.CuotaCausada` (`Incluir` de fábrica/`Excluir`/`Preguntar`, línea del **recogido**) y en la caja
    `Pagos.CuotaEnviadaAlCancelar` (igual; F7 la propone). **La ley**: dentro del tope legal del prepago (Ley 1555) o sin los valores para saberlo,
    la cuota se deja con el interés proporcional (`InteresesAlCancelar.CuotaDejadaAsync`, E-15); fuera, tal como se envió (D13-A); vivienda, nunca se
    deja. `CuotaEnviadaDelCredito` dice si la cuota está enviada sin respuesta, descontada pendiente de giro o en la nómina propia; ésta por el
    puerto nuevo de Nómina **`IDescuentosDeNominaParaCartera`** (`Common/Integration/Payroll`, un método; Cartera no lee `PAY_`). El resultado de
    libranza sobre un crédito cerrado sella `LoanClosedAtResult` y no deja no aplicado, aviso, pendiente de giro, alerta ni centrales; lo que la
    pagaduría gire después sigue `Recogida.GiroPosteriorDeCreditoRecogido` (`SaldoDeLaPagaduria` de fábrica, `AlCreditoNuevo`,
    `AFavorDelAsociado`; el rechazo del contrato trae el sucesor).
  - **Parámetros** (todos con su defecto = lo de siempre): además de los anteriores, `Recogida.InteresesProporcionales` (`ComoAlCancelar`/`Si`/`No`,
    línea del recogido), `Recogida.ProductosAdmitidos` (`Creditos:Total,Parcial`, línea del nuevo), `Recogida.AlDesembolsar`
    (`Recalcular`/`MantenerLoProyectado`, línea del nuevo) y `Recogida.ToleranciaDeDiferencia` (vacía = sólo avisar). Sin permisos nuevos.
  - Informe `payoffs` («Recogidas», `/cartera/informes?vista=payoffs`), vínculos «Recogido por / Recogió» en el detalle del crédito
    (`VinculosDeRecogida`). Pantallas: `ProductosParaRecoger`, `LoQueRecoge`, `RecogidasDelDesembolso`, aviso de cuota enviada en la caja.
    Migraciones aditivas `RecogidaDeCreditos` y `CuotaDejadaALaPagaduria`. Recetas: `docs/manual/cartera-recogida-de-creditos.md`, runbook
    `docs/operaciones/recogida-de-creditos-despliegue.md` (diagnóstico antes de promover). Pendiente: e2e T096–T099, la contadora (puente propio o
    el mismo, reglas de los productos admitidos), el dueño (vivienda en pesos, `GiroPosterior` de COOFLOPAL).
