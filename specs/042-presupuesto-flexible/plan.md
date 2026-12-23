# 042 — Presupuesto flexible: cargue, proyección e informes

**Estado**: decisiones D-01 a D-04 cerradas; el dueño dio la orden de construir el 2026-12-22; en construcción · **Fecha**: 2026-12-22 · **Base revisada**: `origin/develop` `b6b298cff`
**Pantalla**: `/contabilidad/presupuesto` · **Amplía**: feature 009 (US9, FR-061 a FR-064)

## 1. Qué se pide

1. Que sirva a distintos tipos de usuario, desde quien sólo consulta hasta quien arma y aprueba.
2. Cargar el presupuesto desde un archivo plano, además de cuenta a cuenta.
3. Proyectarlo con IPC, salario mínimo o porcentajes, sobre el año actual o varios años anteriores.
4. Informes flexibles, con las mejoras recientes de `/contabilidad/informes`.

## 2. Qué hay hoy

**Sirve y se conserva**

- Presupuesto anual por cuenta de movimiento, con sucursal y centro opcionales y doce cuotas en pesos.
- Borrador, aprobado y versiones con motivo. La versión 1 se conserva como presupuesto inicial.
- Copiar de otro año con un solo porcentaje; distribuir un total (igual, porcentajes o a mano).
- Ejecución calculada del libro, sin saldos guardados, con exportación y enlace al libro auxiliar.
- Alcance de sucursal al leer y escribir, y auditoría de cada operación.

**Falta o falla** (leído en el código; no se reprodujo en pantalla)

| # | Hallazgo | Consecuencia | Dónde |
|---|---|---|---|
| H1 | No hay cargue desde archivo | Cientos de cuentas se digitan una por una | `Presupuesto.razor` |
| H2 | Copiar exige que el otro año tenga **presupuesto**; no parte de lo ejecutado | El primer año no hay de dónde copiar | `CopyBudgetCommand` |
| H3 | Un solo porcentaje para todo | No distingue nómina, arriendos o ingresos | `CopyBudgetCommand` |
| H4 | Guardar reemplaza todas las líneas y no manda la versión leída | Si dos personas editan el borrador, la última borra lo de la otra sin aviso | `UpdateBudgetCommand` |
| H5 | Distribuir guarda y recarga la grilla | Se pierden los cambios sin guardar de otras filas; hoy sólo se advierte | `DistribuirAsync` |
| H6 | `Budget.Manage` edita **y** aprueba | No se puede separar a quien arma de quien aprueba | `BudgetsEndpoints` |
| H7 | La ejecución excluye el comprobante de apertura | Quien empieza a mitad de año no ve lo ejecutado antes | `MovimientosContables.DelRango` |
| H8 | Una cuenta con línea de toda la empresa **y** línea de una sucursal suma los dos presupuestos contra un solo ejecutado | El presupuesto de la cuenta sale mayor sin aviso | `BudgetExecutionQuery` |
| H9 | Al filtrar por sucursal o centro desaparecen las líneas de toda la empresa | Sale ejecución sin presupuesto, sin explicar por qué | `BudgetExecutionQuery.LineasAsync` |
| H10 | La variación es siempre ejecutado − presupuestado | Gastar de más y vender de más se ven igual | `BudgetExecutionQuery` |
| H11 | La ejecución no ofrece unidad, comparación ni cifras clave en pantalla | No aprovecha lo nuevo de Informes | `VistaContable.Presupuesto` (`Comparacion = No`) |
| H12 | Tabla HTML propia con 12 campos numéricos por fila, sin búsqueda, niveles ni subtotales | Incómoda con muchas cuentas y fuera del estándar 036 | `Presupuesto.razor` |

## 3. Cómo queda para cada usuario

| Usuario | Qué ve al entrar | Qué puede hacer |
|---|---|---|
| Gerencia y consejo | Tablero de ejecución: cifras clave, semáforo y mayores desviaciones | Consultar, comparar, descargar |
| Contador o responsable | Asistente «¿Cómo quiere armarlo?» y la grilla completa | Cargar, proyectar, comparar escenarios, enviar |
| Jefe de área o sucursal | Sólo sus cuentas, sucursal o centro | Digitar lo suyo y explicar desviaciones |
| Quien aprueba | Resumen de cambios contra la versión anterior | Aprobar o devolver con motivo |
| Auditoría | Versiones, supuestos y origen de cada valor | Sólo consultar |

La página queda en cuatro pestañas: **Resumen**, **Elaborar**, **Escenarios** e **Informes**. Cada una aparece según el permiso, y los
enlaces actuales (`?pestana=ejecucion`, `year`, `month`) siguen funcionando.

**Elaborar** abre con cuatro caminos que terminan en la misma grilla y se pueden combinar:

1. Cargar desde archivo.
2. Proyectar desde datos anteriores.
3. Copiar otro presupuesto.
4. Digitar cuenta a cuenta.

**La grilla**: árbol por nivel con subtotales; búsqueda; filtros por clase, sucursal, centro, «sin valor» y «cambiadas»; pegar desde Excel;
cambio masivo a la selección (porcentaje, valor, distribuir); vista mensual, trimestral o anual; deshacer; y el origen de cada valor (digitado,
archivo o proyección). Se construye con el kit, y los campos de dinero son `CampoDinero`.

## 4. Cargue desde archivo

Se reutiliza el motor común `EjecutorDeImportacion`, con el recorrido de la 038: plantilla, guía en PDF, **Revisar** y **Cargar**.

- Formatos `.xlsx`, `.csv` y `.txt`. Plantilla `accounting.budget`.
- Columnas: `cuenta` (obligatoria), `sucursal`, `centroCosto`, `enero` a `diciembre`, o bien `total` con `distribucion` (`igual` o `historica`).
  Una fila trae los meses o el total, no ambos.
- La plantilla se descarga vacía, con las cuentas del plan o con el presupuesto actual para corregirlo y volverlo a subir.
- Dos modos explícitos: **actualizar sólo lo del archivo** (propuesto) o **reemplazar todo**, que muestra lo que se retira.
- La revisión no guarda: muestra nuevas, cambiadas, iguales y retiradas, el total antes y después, y cada error con fila y columna. Un error
  impide cargar.
- Sobre un aprobado pide motivo y crea versión. Sólo toca sucursales asignadas al usuario.
- Mismas reglas que digitar: cuenta de movimiento activa, pesos enteros, no negativos y sin filas repetidas. Un valor ambiguo como «1.234» se rechaza.
- Permiso nuevo `Accounting.Budget.Import`; auditoría con nombre y huella del archivo.

## 5. Proyección

### 5.1 De dónde sale la base

| Fuente | Detalle |
|---|---|
| Libro contable | Lo ejecutado por cuenta y mes, sin el cierre |
| Acumulado de apertura | Si el año empezó con saldos de resultados a un corte, ese acumulado cuenta como los meses transcurridos |
| Histórico cargado | Años anteriores al ERP, por archivo, **sin límite de años** y con varios años en un mismo archivo. Es **informativo**: tabla aparte que nunca toca el libro ni los estados financieros |
| Presupuesto de otro año | Lo que hoy hace «Copiar» |

Un mismo mes no se toma de dos fuentes: manda el libro, después la apertura y por último el histórico. La pantalla dice qué fuente usó cada
cuenta y qué meses faltan; **un mes sin datos no se trata como cero**.

**Archivo de historia** (plantilla `accounting.budget-history`): `anio`, `cuenta`, `sucursal`, `centroCosto` y `enero` a `diciembre`, o `total`
si sólo se tiene el anual. Los valores son el **movimiento** de cada mes, no el saldo acumulado. Mismo recorrido de revisar y cargar; volver a
cargar un año reemplaza ese año, previa confirmación. La pantalla lista los años disponibles, su fuente y si tienen detalle mensual.

### 5.2 Métodos

| Método | Cálculo |
|---|---|
| Mismo mes del año anterior | valor del mes × factor |
| Acumulado anualizado | acumulado ÷ meses con datos × 12 × factor |
| Promedio de varios años | promedio de los años elegidos, con pesos opcionales (p. ej. 50/30/20) |
| Tendencia | crecimiento anual compuesto entre el primer y el último año; exige dos o más años completos y base positiva |
| Últimos N meses | promedio de N meses × 12 × factor |
| Valor fijo o base cero | lo que se escriba; no usa historia |

Se pueden excluir meses o comprobantes atípicos, y el resultado dice cuáles se excluyeron.

### 5.3 Factores

- **IPC**: variación escrita como supuesto del escenario o leída de los valores nacionales si existe.
- **Salario mínimo**: valor del año nuevo ÷ valor del año base − 1. La historia ya está en los valores nacionales.
- **Auxilio de transporte**: valor nuevo ÷ valor base − 1, aparte del salario mínimo porque no suben igual. Se lee de los parámetros de nómina.
- **UVT**, **porcentaje fijo** y **combinado** (p. ej. IPC + 2 puntos), con mes de inicio: un arriendo puede subir desde julio.

Supuestos para el primer presupuesto, 2027 (entregados por el dueño el 2026-12-22 y contrastados con prensa y gremios):

| Supuesto | 2026 | 2027 | Factor | Estado |
|---|---|---|---|---|
| IPC | — | 6,62 % | +6,62 % | Dato oficial a noviembre de 2026; el del año completo sale en enero |
| Salario mínimo | 1.750.905 | 1.927.746 | +10,10 % | Anunciado; falta anotar el decreto |
| Auxilio de transporte | 249.095 | 294.254 | +18,13 % | Anunciado; falta anotar el decreto |

Reglas para los supuestos:

- El dato del año siguiente puede no estar publicado. Se escribe como **estimado**, con su fuente, y queda marcado; el sistema no lo inventa.
- El IPC se guarda como **variación anual**, para no confundirla con el nivel del índice.
- Cuando salga el dato oficial, la pantalla avisa y propone recalcular; nunca cambia sola un presupuesto.

### 5.4 Reglas por cuenta

Cada regla dice a qué cuentas aplica (clase, grupo, prefijo, cuenta, sucursal o centro), con qué método y con qué factor. **Gana la más
específica**; dos igual de específicas se rechazan al guardar.

Ejemplo: clase 5, anualizado + IPC; grupo de gastos de personal, anualizado + salario mínimo; arriendos, IPC desde julio; honorarios, valor fijo.

Las reglas se guardan como plantilla de la empresa para el año siguiente. No se siembra ninguna por defecto.

**Reparto mensual**: estacional (según la historia), igual o por porcentajes. Con sólo un acumulado no hay estacionalidad: se propone igual y se
dice. El redondeo es a pesos, con opción a miles, y la diferencia va al último mes con valor para que los meses sumen el total.

**Bases contrarias o en cero**: una base negativa no se recorta a cero en silencio; queda en «Por revisar» y no pasa al presupuesto hasta
que alguien la resuelva.

### 5.5 Escenarios

Una proyección crea un **escenario** (conservador, esperado, optimista), no un presupuesto. Se ajusta, se compara con otros y uno se convierte en
borrador. Cada valor guarda su explicación: base, meses, método, factor, supuesto y ajuste manual. Recalcular **conserva los ajustes
manuales** salvo que se pida lo contrario.

El cálculo es un motor puro en `Domain/Accounting/Budgeting`, sin base de datos y con casos dorados calculados a mano.

## 6. Informes

Todos usan `TablaExportable`, `PresentedReportQuery`, `FiltrosDeInforme` y `PresentacionDelInforme`: pesos, miles o millones, comparación, diseño
gerencial y Excel, PDF y Word como en `/contabilidad/informes`.

| Informe | Responde |
|---|---|
| Ejecución presupuestal | ¿Cómo vamos? Mes, trimestre, semestre, rango o acumulado |
| Ejecución mes a mes | Doce meses con presupuestado, ejecutado o variación |
| Desviaciones | ¿Qué se salió? Por umbral en porcentaje **y** en pesos, con la explicación del responsable |
| Proyección de cierre | ¿Cómo terminamos? Ejecutado + presupuesto restante, o ejecutado + tendencia |
| Presupuesto contra años anteriores | Presupuesto nuevo, ejecutado anterior y variación |
| Por sucursal o centro | Una columna por sucursal o centro, con total |
| Comparativo de versiones y escenarios | Qué cambió, cuánto y por qué |
| Presupuesto aprobado | Documento para el consejo, con supuestos y firmas |

- **Filtros**: nivel, rama o rango de cuentas, sucursal, centro, versión o escenario, sólo con presupuesto, sólo desviadas y sin movimiento.
- **Columnas elegibles** y su orden. **Vistas guardadas** personales o compartidas con la empresa.
- **Favorable o desfavorable** según la cuenta: más ingreso es favorable, más gasto no (H10). Se dice con texto y color, no sólo con color.
- **Semáforo** con umbrales de la empresa. Un gasto sin presupuesto sale como «Sin presupuesto», no como 0 %.
- Clic en la cuenta: libro auxiliar del mismo período y filtros.
- Se ofrecen también en `/contabilidad/informes` y en el Centro de Reportes, con la misma consulta.
- H7: opción «Incluir lo ejecutado antes de la apertura», en su propia columna. H8: aviso al guardar y nota en el informe. H9: las líneas de toda
  la empresa salen aparte como «Sin asignar a sucursal»; no se reparten.

## 7. Permisos y aprobación

| Permiso | Para qué | Quién lo recibe al desplegar |
|---|---|---|
| `Budget.View` | Ver presupuesto e informes | Sin cambios |
| `Budget.Manage` | Digitar, proyectar y manejar escenarios | Sin cambios |
| `Budget.Import` (nuevo) | Cargar archivos e histórico | Quien ya tiene `Manage` |
| `Budget.Approve` (nuevo) | Aprobar y devolver | Quien ya tiene `Manage`: nadie pierde lo que hoy hace |
| `Budget.Configure` (nuevo) | Umbrales, responsables y vistas compartidas | Administrador |

Parámetros por empresa: `Presupuesto.ExigeOtroAprobador` (No), `Presupuesto.UsaResponsables` (No), umbrales del semáforo y redondeo. Con
responsables encendidos el flujo es elaborar, enviar, aprobar o devolver; apagados, queda como hoy.

## 8. Datos y API

Migración **aditiva** en PostgreSQL y SQL Server. No cambia ni borra lo existente.

| Tabla nueva | Contenido |
|---|---|
| `ACC_BudgetScenarios` / `…ScenarioLines` | Escenario, estado, valores, ajuste manual y explicación |
| `ACC_BudgetAssumptions` | IPC, salario mínimo, UVT y otros: valor, fuente, estimado u oficial |
| `ACC_BudgetRules` | Reglas por cuenta y plantillas de la empresa |
| `ACC_BudgetHistory` | Histórico informativo por año, mes, cuenta, sucursal y centro, con su lote |
| `ACC_BudgetNotes` | Explicación de una desviación, por cuenta y período |
| `ACC_BudgetOwners` | Responsables por cuentas, sucursal o centro |
| `ACC_ReportViews` | Vistas guardadas; sirve a otros informes contables |

`ACC_BudgetLines` recibe `Origin` y `ScenarioLineId`, opcionales.

Rutas nuevas bajo `/api/accounting/budgets`: `PATCH /{year}/lines` (sólo cambios, con la versión leída: H4 y H5), `/{year}/import`,
`/template.xlsx`, `/guide.pdf`, `/history/import`, `/scenarios` (crear, calcular, ajustar, comparar y convertir), `/rules`, `/assumptions`,
`/notes` e `/reports/{vista}`. Las rutas de hoy se conservan.

Si otra persona cambió el borrador, guardar responde 409 y muestra qué cambió; no se pierde lo digitado.

## 9. Entregas

**Se construye todo el plan y sale en un solo despliegue** (D-01). Las cuatro partes son el orden interno de trabajo: cada una va en su propio PR
hacia la rama de la feature, para poder revisarla, y a producción llega completa.

| Parte | Contenido | Depende de |
|---|---|---|
| **P1. Base y cargue** | Correcciones H4, H5, H8 y H9; guardar sólo cambios; grilla nueva; cargue y plantilla; permisos `Import` y `Approve` | — |
| **P2. Proyección** | Motor, apertura e histórico, supuestos, reglas y escenarios | P1 |
| **P3. Informes** | Los ocho informes, presentación común, semáforo, vistas guardadas, H7, H10 y H11 | P1; el comparativo de escenarios, P2 |
| **P4. Trabajo por áreas** | Responsables, enviar y devolver, explicaciones y alertas de desviación | P1 y P3 |

La ventana nueva convive con la actual detrás del interruptor `presupuesto` (`VentanasNuevas`), por empresa y por usuario. Volver atrás es
apagarlo. Orden: QA, cooperativa de pruebas y después producción, con aprobación del dueño en cada paso.

## 10. Cómo se comprueba

- **Motor**: casos dorados de cada método y factor; bases negativas, en cero, con meses faltantes y con apertura; suma exacta de los meses.
- **Cargue**: archivo correcto, con errores, repetido, con otra sucursal, sobre aprobado, y en sus dos modos.
- **Dos usuarios a la vez**: el segundo recibe el aviso y nadie pierde datos.
- **Informes**: total de la ejecución igual al balance de prueba del mismo período; archivo igual a la pantalla; alcance de sucursal respetado.
- **Permisos**: cada ruta con y sin permiso; quien hoy aprueba sigue aprobando.
- **Pantalla**: teclado, lector, 500 cuentas y ancho de portátil; recorrido con las dos versiones de la ventana.
- Mientras se construye sólo se compila; las suites completas corren al terminar todo el plan, antes de pasar a QA.

Aceptación con un caso real: armar un año completo desde archivo y desde proyección, y que el contador coteje a mano diez cuentas de distinto tipo.

## 11. Riesgos

| Riesgo | Cómo se atiende |
|---|---|
| Un acumulado de apertura no tiene detalle mensual | Se reparte igual y se dice, o se carga el histórico mensual |
| Hechos extraordinarios inflan la base | Exclusión de meses y comprobantes, y lista de los mayores valores para revisar |
| Supuestos estimados que luego cambian | Marcados como estimados, con aviso y recálculo a pedido |
| Histórico con códigos de otro plan | La plantilla admite sólo códigos actuales; la revisión lista los que no existen |
| La grilla lenta con muchas cuentas | Filas virtualizadas y guardado de sólo los cambios; se mide con 500 y 5.000 líneas |

## 12. Fuera de alcance

- Bloquear compras o pagos por falta de presupuesto (control de disponibilidad).
- Presupuesto de caja y flujo de efectivo proyectado.
- Presupuesto de nómina empleado por empleado.
- Consultar el IPC en internet automáticamente.
- Presupuesto de varias empresas consolidado.

## 13. Decisiones del dueño (2026-12-22)

| # | Decisión | Respuesta |
|---|---|---|
| D-01 | Orden de las entregas | Todo el plan de una vez |
| D-02 | Historia de años anteriores | Desde archivos, con todos los años que cada entidad quiera cargar |
| D-03 | Quién aprueba | Permiso separado; exigir otra persona es un parámetro que nace apagado |
| D-04 | Responsables por área | Sí, opcional por empresa |
