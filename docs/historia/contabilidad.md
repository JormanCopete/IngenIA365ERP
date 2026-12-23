# Contabilidad

> Historia movida **tal cual** desde `CLAUDE.md` el 2026-12-12 (feature 036, etapa 2): el texto es el que tenía la guía raíz,
> con sus fechas y su estado de entonces. Sólo son nuevos este aviso y los títulos. Índice: [README.md](README.md).

## Contabilidad NIIF (feature 009)

- **Contabilidad (feature 009, en la rama `009-contabilidad-niif`, entrega E1)**: contabilidad
  NIIF nueva sobre 29 tablas `ACC_*`; las 33 heredadas se retiran con la migración par
  `ContabilidadNiif`, que es **destructiva con guarda** (falla si `ACC_JournalEntries` o
  `ACC_Documents` tienen filas; marcador `MIGRACION-DESTRUCTIVA-APROBADA` con respaldo y
  segundo revisor) y **vacía `PAY_ConceptDefinitionAccounts`**: tras iniciar la contabilidad
  hay que reparametrizar las cuentas por concepto. Reglas que no se negocian: **un solo
  camino al libro**, `AccountingPoster` (`Application/Accounting/Posting`) —nadie más hace
  `new AccountingDocument`/`JournalEntry` ni toca `VoucherType.NextNumber`; lo vigila
  `NingunModuloEscribeMovimientosFueraDelContrato`—; **no hay saldos guardados** (todo es una
  suma sobre `ACC_JournalEntries` con `IsPosted`); **las reglas viven en la cuenta**
  (módulos habilitados, exige tercero/documento/centro/sucursal, bancaria, de impuesto con
  tarifas) y las evalúa `AccountLineRules`; lo contabilizado **no se edita ni se borra**: se
  reversa, y sólo el módulo dueño reversa lo suyo (`Accounting.Document.ModuleOwned`). «Fecha
  ≤ hoy» sólo aplica al digitar: un módulo fecha según su operación (la nómina, al fin del
  período). El borrador manual se guarda con errores, se valida al salir de cada campo
  (`POST /documents/validate`, errores con `lineNumber`/`field`) y contabilizar es otro
  permiso (`Vouchers.Post`; cuatro ojos opcional por empresa). Toda línea lleva sucursal (la
  propuesta si no viene); el tercero es una **persona** y las entidades institucionales
  (EPS, ARL, fondos, cajas, bancos) se vinculan a la suya (`PersonId`, FR-088). Semillas
  JSON embebidas: PUC solidario —el **CUIF oficial** de la Supersolidaria, formato SIAC 2023-11-03,
  2.110 cuentas, desde el 2026-09-18; antes era una transcripción con 695 códigos, varios
  inexistentes— y comercial (1.869), **pendientes de validar por el contador**; un catálogo
  sembrado se pone al día al cambiar `version` (`SincronizacionDeCatalogo`: en su sitio, sin
  duplicar, y el plan se vuelve a copiar sólo si sigue intacto). Los códigos son regla fija por
  nivel (`LongitudDeAuxiliar`: 2/4/6 exactos; nivel 5 de 7 a 9; nivel 6 de 10 a 12) y **donde el
  catálogo no trae hijos** (127 cuentas y 6 grupos del CUIF: reservas, fondos, provisiones,
  excedentes, contras de orden) la empresa crea **cuentas propias** del nivel siguiente; donde sí
  los trae, no, salvo que la cooperativa encienda `Accounting.OwnAccountsUnderCatalog` en Parámetros del
  sistema (apagado por defecto; `CuentasPropiasBajoCatalogo`, pedido del dueño para COOFLOPAL el 2026-11-04):
  esas cuentas no existen en el CUIF. 69 rubros NIIF, 18 tipos de comprobante, 8 documentos cruce, 30 permisos
  (`Operator` digita y exporta, no contabiliza). El ingreso a cada opción del ERP queda en
  la auditoría con módulo `Navigation` (`RegistroDeAccesos` → `POST /api/audit/access`).
  Entregas: E1 (núcleo, esta rama), E2 consultas/cierres/apertura, E3 los otros seis módulos
  sobre el contrato (sus escritores muertos llevan el marcador `E3 (feature 009)`), E4
  conciliación, impuestos, exógena, activos. Recetas:
  `docs/manual/contabilidad-contrato-de-contabilizacion.md` y
  `docs/operaciones/contabilidad-primer-ejercicio.md`.
  **E2 consultas e informes + presupuesto (rama `009-e2-consultas-presupuesto`, 2026-09-20; US5
  completa y US9 adelantada de E4; US6 y US13 el 2026-09-21, abajo)**: todo saldo es una suma sobre `ACC_JournalEntries` con `IsPosted` por **un solo
  punto de lectura**, `MovimientosContables` (`Application/Accounting/Reports`): alcance de
  sucursal, todos los filtros combinables (`FiltrosDeInforme`), la **apertura siempre es saldo
  inicial**, el **cierre del ejercicio consultado queda fuera salvo `includeClosing`** (los de años
  anteriores siempre cuentan), y la reversa muestra original y espejo. `JerarquiaDelPlan` agrega
  hacia arriba en memoria (no hay saldos guardados, FR-046); los signos van **por naturaleza de la
  cuenta** y el encabezado lo dice. Trece vistas en `/api/reports/accounting/{vista}?format=`
  (`ledger` con `node=` para clase → … → auxiliar → tercero → documento cruce → comprobante →
  línea; `trial-balance`, `journal`, `general-ledger`, `voucher-list`, `third-party-statement`,
  `pending-documents`, `daily-average`, `financial-position`, `income-statement`,
  `equity-changes`, `cash-flow`, `budget-execution`; filtro `niifItem` para llegar del rubro del ESF/ERI al
  libro; rango de hasta 5 años), todas `TablaExportable` con **columnas
  ocultas** (`Clave` que empieza con `_`: `_nodo`, `_cuenta`, `_comprobante`, `_tipo`, `_rubro`)
  que la pantalla y los exportadores omiten; `Accounting.Reports.View` para json y
  `Accounting.Reports.Export` para archivo (`RequirePermissionWhenExporting`, mismo 404), cada
  exportación audita `Accounting.Report.Exported`. Los estados financieros salen del rubro NIIF
  de cada cuenta de movimiento (`SaldosPorRubro`, que mide cada cuenta **por el lado que el rubro
  espera** —clase del código, invertida si `Sign < 0`—, no por la naturaleza de la cuenta: 3510,
  1899 o 6220 descuadraban); el ESF inyecta el resultado del ejercicio en
  `ESF-PT-REJ` y deja las cuentas de orden como memorando; ECP y EFE indirecto se derivan del ESF
  con mapeos fijos (`RubrosNiif`). Presupuesto (`/api/accounting/budgets`, `ACC_Budgets` por
  versión: modificar uno aprobado exige motivo y crea otra versión) sobre cuentas de movimiento, en
  pesos, con alcance de sucursal; la ejecución compara con la vigente y muestra la inicial, y se
  sirve también bajo `Accounting.Budget.View` (`/api/accounting/budgets/execution`). Pantallas en el módulo
  (`/contabilidad/libro-auxiliar` con migas de pan, `/informes?vista=`, `/estados-financieros?estado=`,
  `/terceros?person=` —la vista consolidada del tercero—, `/presupuesto`), enlazadas desde
  `/reportes`; `TodoEnlaceDelMenuTieneSuPagina` ahora también revisa los `NavigateTo` del Centro
  de Reportes (hasta esa fecha cinco tarjetas contables llevaban a «Página no encontrada»). Dos
  defectos que las e2e destaparon fuera del módulo: **`ICurrentUserService.TenantId` es el Id
  interno** de la cooperativa («3»); la auditoría se escribe y se lee por el **PublicId** de
  `ICurrentTenantService`, así que `AccountingAuditEmitter` y `PayrollAuditEmitter` usaban la base
  Mongo equivocada y ninguna exportación ni evento explícito de nómina aparecía en la consola; y
  `COR_Branches.TenantBranchPublicId` (el vínculo sucursal contable → oficina, del que depende el
  alcance de sucursal FR-035) no lo escribía ningún comando: `CreateBranch`/`UpdateBranch` ya lo
  aceptan (una oficina, una sola sucursal: `Branch.OfficeAlreadyLinked`) y la pantalla de Agencias
  (`/maestros/agencias`) lo elige, quita y avisa qué agencias no tienen oficina; la oficina de otra
  agencia sale con su nombre y deshabilitada (`VinculoAgenciaOficina`, 2026-10-30). Una agencia sin
  oficina queda **fuera** del alcance de quien tiene oficinas asignadas (no la ve ni digita en ella);
  quien no tiene asignaciones no tiene restricción. Los filtros de los informes contables
  (`FiltrosDeInforme`) dicen el alcance (`GET /api/reports/accounting/branch-scope`,
  `MiAlcanceDeSucursalQuery`) y, si queda vacío, por qué los informes salen vacíos (2026-10-31). **No hay
  pantalla para asignar oficinas a un usuario**: sólo `POST /api/admin/users/{id}/branches`, sin quitar.
  **E2 cierre del ejercicio y saldos de apertura (2026-09-21, US6 y US13; con esto E2 está completa
  y las cinco e2e que E1 dejó pendientes —T056, T066, T077, T084, T091— escritas y verdes)**: el
  **cierre** (`CloseFiscalYearCommand`, `POST /api/accounting/periods/years/{year}/close`) exige los
  doce meses cerrados, el anterior cerrado y `AccountingSetup.ResultAccountId`, y genera por el
  contrato un `CI` (`Kind = Closing`) **fechado el 31/12 en período cerrado** —el poster lo admite
  sólo por su clase, y también le perdona «fecha futura» y el alcance de sucursal— que cancela lo
  acumulado en las clases 4 a 7 **por sucursal y centro de costo** y lleva el excedente a la cuenta de
  resultado sucursal por sucursal; sin resultados cierra sin comprobante. `ContextoDeReglas` lleva
  ahora el `DocumentKind`: al cierre no se le exige cuenta activa/habilitada, tercero, cruce ni base
  gravable (cancela lo que ya pasó), a la apertura sólo se le perdona «habilitada para el módulo».
  Reabrir (`/reopen` con motivo) reversa el CI **en su misma fecha y de su misma clase** (el reverso
  es `Closing`: las consultas lo tratan igual y todo sigue neteando), deja los meses cerrados y sólo
  admite el último ejercicio cerrado (`NotLast`); el CI no se reversa desde Comprobantes
  (`Accounting.Document.IsClosing`) y una reversión de cualquier clase tampoco (`ReversesDocumentId`).
  La **apertura** (`Application/Accounting/Opening`, `/api/accounting/opening`, pantalla
  `/contabilidad/apertura`, permiso `Accounting.Opening.Manage`) importa la plantilla —`PlantillaDeImportacion`
  escribe **sólo encabezados en la fila 1** y las instrucciones en otra hoja, porque el exportador de
  informes pone el título arriba y el lector no lo entendería— o se digita con `voucherTypeCode = "AP"`;
  cada fila pasa por las reglas de cuenta y **con un error no se guarda nada** (422 `Opening.Invalid`
  con `row`/`column`), el descuadre no es error de importación, el borrador queda `Kind = Opening`
  **fechado la víspera del primer período y sin período**, se contabiliza por `/documents` (una sola
  vigente: `Opening.AlreadyExists`; `PostDocumentCommand` la referencia en `OpeningDocumentId`) y su
  reversión es también `Opening` de la misma fecha y suelta la referencia. Las e2e que cambian todo el
  libro corren en **cooperativas aisladas del mismo host** (`ContabilidadE2E.CooperativaAisladaAsync`:
  «cierre» con primer ejercicio 2025, «apertura» con 2026), no en la compartida. Receta: runbook §7a.
  **Implantación (2026-09-22, pedido del dueño al implantar COOFLOPAL)**: (1) **carga masiva de
  auxiliares** (`ImportAccountsCommand`, `GET/POST /api/accounting/accounts/template.xlsx|import`,
  botones en `/contabilidad/plan-de-cuentas`) con la mecánica de la apertura —plantilla con
  encabezados en la fila 1, todo-o-nada, `data.errors[] { row, column }`— y **las mismas reglas que
  crear una a una**, porque reusa `CreateAccountCommandHandler.AplicarReglasAsync`: el padre es la
  cuenta viva cuyo código es el prefijo más largo (una propia y su auxiliar pueden ir en el mismo
  archivo: se ordenan por código), un código que ya existe **actualiza** —con movimientos sólo el
  nombre (`Account.Locked`), del catálogo nunca (`FromCatalog`)— y una cuenta que no recibe
  movimiento no admite reglas. (2) **la apertura se fecha donde el corte real de SOLIDO**: la
  víspera del primer período es sólo la propuesta y la fecha se mueve hasta el fin del primer
  ejercicio, nunca a un mes cerrado (`Opening.DateOutOfRange` / `.DateClosed`, en
  `AccountingPoster.FechaDeAperturaInvalidaAsync` para que el contrato y el borrador digan lo mismo);
  su `PeriodId` sigue **nulo** aunque la fecha caiga dentro de un período, que es lo que la mantiene
  como saldo inicial y fuera del cierre mensual. El borrador se edita entero hasta contabilizarlo
  (líneas por `PUT /documents/drafts/{id}` con tipo `AP`, fecha, descartar) y **volver a importar
  reemplaza sus líneas** conservando el mismo comprobante (las viejas quedan de baja, Principio XI).
  **E3 cerrada y E4 (2026-10-30, rama `claude/009-e4-contabilidad-8d71c2`, sin merge)**: E3 la absorbieron las features 012–015 (ningún
  escritor con el marcador quedó; sólo faltaban el enlace del resumido de Recaudo y validar `COR_Banks.AccountingAccountCode` como
  cuenta de Tesorería). La **conciliación bancaria es de Tesorería** (enmienda E-04 de la 015). **Activos** (`Application/Accounting/Assets`,
  `/contabilidad/activos`, módulo `ACT`, tipo `DP`): **las cuotas pendientes no se guardan** —`CalculoDeDepreciacion` (puro) reparte el
  neto en los meses que quedan, así cambiar vida útil o residual es prospectivo y un mes sin correr se acumula—; una corrida por período,
  en orden, sólo se reversa la última con su período abierto (la reversada y sus cuotas quedan de baja lógica `Reversed` para liberar el
  índice único); el activo con historia entra con `OpeningAccumulated`/`OpeningElapsedMonths`. **Impuestos** (`Application/Accounting/Taxes`):
  `TaxKind` gana `VatWithholding` e `IcaWithholding` (los certificados salen sólo de cuentas de retención; la matriz de Inventario las
  acepta para ReteIVA/ReteICA), vistas `withholdings`, `vat`, `ica`, `gmf`, `tax-form/{code}`; formularios por prefijos con selectores
  `Base|Amount|Debit|Credit|BaseDebit|BaseCredit` y 350/300 sugeridos por catálogo (semilla JSON validada); **certificados** con consecutivo por clase,
  huella del libro (desactualizado → reexpedir anula el anterior), PDF y envío, **sin los módulos de `AccountingSetup.CertificatesExcludedModules`**
  (defecto `CAR`: Captaciones certifica lo suyo). **Exógena** (`Application/Accounting/Exogenous`): formatos por año con la disposición
  como dato (`ACC_ExogenousFormats.LayoutJson`), semilla embebida `exogena-2026.json` (1001, 1003, 1005–1010, 1012; validada por la contadora el
  2026-10-31; la 1019/1020 son de la 014 y la 2276 no está) según el catálogo, menores cuantías, inconsistencias bloqueantes y avisos,
  Excel y XML `Dmuisca_…` ISO-8859-1 guardado como adjunto `ExogenousRun`. **Se siembran la primera vez y cada empresa los
  ajusta** (2026-10-31): `InitializeAccountingCommand` siembra los formularios y la exógena de los años con semilla; desde ahí, en pantalla
  (formularios, formatos nuevos con su disposición, conceptos y cuentas) o con el **plano** (`/forms/plano.xlsx|import`,
  `/exogenous/formats/{year}/plano.xlsx|import`: se baja lleno, se sube con la mecánica de la carga de auxiliares, todo o nada, y cada
  formulario o formato del archivo se reemplaza por la misma puerta que la pantalla). Una migración aditiva, `ContabilidadSatelites`. Receta:
  `docs/manual/contabilidad-satelites.md`; runbook §7d.

## Feature 037 — Auxiliar por usuario y módulo (2026-12-19)

En COOFLOPAL la cuenta de caja la movían también las notas de ajuste (AJU) y los comprobantes manuales (CNT), y al cerrar la caja no se veía
qué movió cada módulo. Se evaluó llevar todo al cierre de caja y se descartó: el arqueo cuenta lo que pasó por la caja y Recaudo no lee la
contabilidad. Se hizo un informe contable que sirve para cualquier cuenta. Reglas: el servidor arma una sola tabla para la pantalla y los
tres archivos (filas con `Nivel` y `Clase`); **el saldo es de la cuenta** y sólo sale en los grupos de cuenta y de día, sin filtros de
movimiento; con filtro va el bloque «Referencia de las cuentas»; el usuario es `RegisteredBy` (el cajero), no quien contabilizó. El tope del
rango es por cooperativa (`Accounting.UserModuleLedger.MaxRangeMonths`, 12). Las vistas guardadas van en la preferencia
`contabilidad.auxiliar-usuario-modulo.vistas`, con lista cerrada de claves y sin fechas. El kit ganó `TablaDeInforme` (`SfTreeGrid`).
Receta: `docs/manual/contabilidad-auxiliar-por-usuario-y-modulo.md`.

## Feature 038 — Comprobante desde un archivo (2026-12-21)

«Cargar desde archivo» en Comprobantes: plantilla, revisión línea por línea que no guarda y carga como **borrador nuevo**; contabilizar sigue
aparte. Reglas: valida el mismo contrato de digitar y contabilizar (`AccountingPoster.ValidarAsync`) y el importador sólo lleva cada infracción a su
fila y columna; todo o nada, y el archivo tiene que cuadrar aunque un borrador digitado pueda no hacerlo; «1.234» se rechaza, no se adivina; el mismo
archivo ya cargado se avisa por su SHA-256 en la auditoría y no se impide. Pide `Accounting.Vouchers.Import` además de `Create`, y sólo el
administrador lo trae de fábrica. La búsqueda de terceros, centros y sucursales (`ReferenciasDePlano`) es común con la apertura, y escribir el
borrador (`EscrituraDeBorrador`), con la digitación. Receta: `docs/manual/contabilidad-comprobante-desde-archivo.md`.

## Centavos en los informes contables (2026-12-21)

Los balances, estados financieros, libros, terceros, impuestos, presupuesto, activos y la exportación de comprobantes mostraban pesos enteros:
los centavos estaban en el libro y se perdían al pintar. Regla: **un valor de un informe contable es `TipoDeColumna.MontoContable`**
(1,234,567.89), nunca `Moneda`. Siguen en pesos enteros los renglones de los formularios de impuestos, la exógena y la plantilla de apertura.
Lo vigila `LosInformesContablesLlevanCentavosTests`.

## Comprobante sin desplazamiento horizontal (2026-12-21)

Los avisos escritos dentro de las celdas ensanchaban la grilla y las listas del buscador quedaban recortadas por ella. Reglas: **ningún aviso va
dentro de una celda** (la celda se marca y el texto va en `FranjaDeAvisos`, de alto fijo); las columnas llevan ancho en porcentaje y las que se
ven las decide `VistaDeDigitacion` (Shared, sin interfaz): nunca se oculta algo exigido, con error o con un dato propio; la lista de cuentas y la
de terceros **flotan** sobre la grilla (`ingeniaTeclado.flotar`). Los valores que admiten las cinco preferencias `contabilidad.comprobante.*`
están en `Domain/Accounting/VistaDeDigitacion` y los compara `LaVistaDelComprobanteEsLaMisma`. Lo recorre `SinDesplazamientoHorizontalRecorrido`.

## Los saldos de la línea, siempre a la vista (2026-12-22)

Al pasar a la línea siguiente con la grilla ya llena, sólo bajaba lo necesario para ver los campos y los saldos quedaban escondidos. Ahora, al cambiar de
línea, `FilaDeSaldosDeLinea` llama a `ingeniaTeclado.mostrarSaldos`: baja sólo la caja de las líneas y sólo lo que falte; en la última, hasta el final. Si la
línea crece después (el tercero ocupa dos renglones), la sigue. Si quien digita se desplaza a mano, no se le deshace. Lo cuida `LineasDelComprobanteRecorrido`.

## Informes contables con presentación gerencial (2026-12-21)

El dueño pidió los estados financieros y los informes contables configurables —en pesos, miles o millones, acumulados y comparables entre sí— y sus
archivos con el diseño del informe diario de ventas. Reglas:

- **La presentación va en un solo sitio**, `PresentedReportQuery` (Application), que envuelve la consulta de cada informe: resuelve el acumulado
  (desde enero del año de «Hasta»), el período con que se compara, la unidad y el encabezado. Una consulta de informe sigue dando pesos y no sabe
  de esto. Un informe nuevo declara su `VistaContable`: qué columna se compara y qué identifica un renglón.
- **Comparar por renglones** consulta dos veces y junta por la clave; un renglón que sólo está en el otro período entra en cero. El libro diario y
  la relación de comprobantes comparan **totales** (`Bloques`); los activos, a hoy, no comparan. Sólo la primera consulta deja auditoría de exportación.
- **«Período anterior»**: unos meses completos, los mismos meses justo antes; un acumulado o un corte, un mes atrás; otro rango, los mismos días antes.
- **La unidad divide sin redondear**: se redondea al pintar (`MontoSinCentavos` en miles) y Excel guarda el valor exacto.
- **`TablaExportable.Gerencial`** es el diseño de tabla larga: la sección como título de grupo y los subtotales en el tono de la marca. En Excel la
  tabla va sola en su hoja, con filtro y encabezado fijo, y el resumen en la hoja «Resumen».
- El libro auxiliar y el estado de cuenta de un tercero sólo toman el diseño en los archivos (el presupuesto, desde la 042, tiene su propia familia de informes); el libro abre siempre en pesos.
- Las preferencias `contabilidad.informes.*` y `contabilidad.estados-financieros.comparar` recuerdan lo elegido; «Otro período» no se recuerda.

El mismo día: con «Mostrar movimientos de cada cuenta» recordado, entrar al libro auxiliar sin cuenta daba un error. Ahora no consulta y dice qué elegir.

## Presupuesto flexible (feature 042, 2026-12-22)

El dueño pidió que el presupuesto sirviera a distintos usuarios: cargarlo desde archivo o cuenta a cuenta, proyectarlo con el IPC, el salario mínimo o un
porcentaje a partir de uno o varios años, e informes flexibles. El plan está en `specs/042-presupuesto-flexible/plan.md`. Reglas que dejó:

- **Se guarda sólo lo que cambió y con la revisión leída** (`PATCH /lines`): si otra persona guardó, 409, y la pantalla reúne los dos trabajos.
  Toda escritura pasa por `GuardaDelPresupuesto`, que dice si se puede y si el cambio queda aprobado o en borrador.
- **La proyección es un motor puro** (`MotorDeProyeccion`, Domain): sin base, sin reloj y con casos dorados. Un escenario nunca es el presupuesto:
  se pasa a él. Recalcular conserva los ajustes hechos a mano.
- **Lo ejecutado sale de un solo sitio**, `FuenteDeEjecucion`: la ejecución de siempre y los ocho informes (`BudgetReportQuery`) dan lo mismo. Una cuenta de
  naturaleza contraria a la de su superior (una devolución en ventas) **resta** al subir, como en el balance de prueba; antes sumaba. Los informes nuevos
  no traen cuentas de balance sin presupuesto: la caja se mueve todos los días y no es ejecución de nada.
- **Con filtro de sucursal o centro, lo presupuestado para toda la empresa sale aparte**, sin repartirlo. Lo ejecutado antes de la apertura sólo
  entra si se pide (en la proyección de cierre, siempre) y sólo si el período empieza en enero: no se puede partir por meses.
- **«Favorable» depende de la cuenta** (`SemaforoDePresupuesto`): más ingreso lo es; más gasto, no. Los límites son parámetros de la empresa (`PRE`).
- **Aprobar es un permiso aparte.** Con `ExigeOtroAprobador` o `UsaResponsables` encendidos, un cambio sobre lo aprobado nace en borrador y la versión
  aprobada **sigue rigiendo** en los informes hasta que se apruebe la nueva. Con los dos apagados, todo funciona como antes.
- **Responsables**: quien está en `ACC_BudgetOwners` cambia sólo lo suyo; quien no está, todo. Enviado, nadie lo edita hasta aprobarlo o devolverlo.
- La ventana nueva va detrás del interruptor `presupuesto`. El envío y la devolución sólo están en ella: no encender responsables sin ella.
