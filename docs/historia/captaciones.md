# Captaciones y aportes

> Historia movida **tal cual** desde `CLAUDE.md` el 2026-12-12 (feature 036, etapa 2): el texto es el que tenía la guía raíz,
> con sus fechas y su estado de entonces. Sólo son nuevos este aviso y los títulos. Índice: [README.md](README.md).

## Captaciones y aportes (feature 014)

- **Captaciones y aportes (feature 014, rama `014-ahorros-aportes-cdt`, K7 a K11 y Polish, 2026-10-19; rama local, sin
  merge ni despliegue)**: ahorro a la vista, permanente, contractual, CDAT y aportes sociales **dentro de la Cartera de la
  013**, en reemplazo de las captaciones heredadas, retiradas con `RetiroDeCaptacionesHeredadas` (destructiva con guarda;
  el dueño autorizó y es el segundo revisor, D15) junto con `/api/savings` y sus pantallas. **La línea es común**
  (`LND_CreditLines.Nature`: colocación, captación, aportes) con versión de condiciones propia por naturaleza, y la cuenta
  es una sola entidad, `MemberAccount`. Reglas que no se negocian: **un solo escritor del libro de cuentas**,
  `RegistroDeCuentas`, y **una sola fuente de saldos**, `ReconstruccionDeCuenta` (a la fecha D con lo conocido hasta R);
  **los movimientos de caja entran sólo por el contrato de cuentas** (`IContratoDeCuentas` v1: consignar, retirar,
  trasladar, reversar), como los pagos por el contrato de obligaciones —la cancelación en efectivo por el contrato sigue
  rechazada hasta que exista Recaudo—; **Captaciones no conoce cuentas**: emite hechos por la misma matriz
  `ACC_LendingPostingRules` y `DestinoContabilidad` (17 roles, 5 dimensiones nuevas que no pesan, comprobantes `MA`, `CC`,
  `TD`, `AO`, `RA`) con la validación previa de `Contabilidad.FaltaDeRegla`; el ciclo diario corre por
  `PasoDeCaptaciones`/`ISubpasoDeCaptaciones` y `CicloDelCdat`; lo que sale de la transacción (el correo de una reversión
  tardía) va por `TareasTrasElCommit`; **sin valores legales en el código** (componente inflacionario, inembargable, tope
  del seguro de depósitos y tope de entrega sin sucesión son valores nacionales; lo demás, parámetros con vigencia);
  motores puros con **67 casos dorados** (`Domain.Tests/Lending/Deposits/Casos`, recalculados con `calcular.py`);
  requisitos de activación en **todos** los ambientes (D14), activación por naturaleza y roles sugeridos `DeCaptaciones`
  (D18). Entregas: **K7** aportes, cuota, recaudo por Nómina y pagadurías, retiro del asociado con cruce de deuda; **K8**
  ahorro a la vista, intereses, retención con componente inflacionario, GMF, cargos, débito automático, bloqueos,
  embargos con límite inembargable, documentos al titular; **K9** CDAT (título no negociable, tasa negociada) y ahorro
  contractual; **K10** revalorización, excedentes y amortización de asamblea, inactividad, no reclamados y fallecimiento;
  **K11** fondo de liquidez (Decreto 976 de 2026), IRL y brecha, depósitos asegurados, SICSES 9026, 9068, 9013, 169 y
  9067 y exógena 1019 y 1020, **sin cotejar** (`verified = false`; plazos informativos, como en la 013).
  **`EntregaVigente = K11`**: las cinco salen juntas y ninguna va a producción sin Recaudo y Tesorería reales.
  **Migraciones**: una sola par, `CaptacionesAportes` (53 tablas `LND_`, SQL a mano para T044, `NOM` y `ASO`),
  **congelada el 2026-10-19 (T225)** con `RetiroDeCaptacionesHeredadas` y las de la 013. Desde el 2026-11-15 está absorbida
  en `EsquemaBase` (ver «Migraciones consolidadas»); todo cambio de esquema es una migración nueva. 180 rutas nuevas bajo `/api/lending/...` (`Endpoints/Lending/Deposits/`), permisos `Lending.*` (163,
  los siembra la API); pantallas `/cartera/captaciones/*`, `/cartera/fondo-de-liquidez`,
  `/cartera/captaciones/reportes-regulatorios`; la ficha de la persona muestra sólo lo del titular y las cuentas como
  cotitular salen aparte (`GET /api/core/people/{id}/co-held-accounts`). Recetas: `docs/manual/cartera-captaciones.md`
  (índice y ocho temáticos), `contabilidad-contrato-de-contabilizacion.md` §10, runbooks
  `docs/operaciones/captaciones-puesta-en-marcha.md`, `captaciones-despliegue.md` y `captaciones-retiro-heredado.md`.
  Pendiente del dueño: medir el piloto (T234), validar con la contadora la matriz y sus cuentas CUIF, los casos dorados y
  los siete layouts (T235), promover (T236), MAUI a mano y cargar los valores nacionales sin semilla; preguntas abiertas
  en `specs/014-ahorros-aportes-cdt/research.md`.

## Corridas masivas de aportes

- **Corridas masivas de aportes (2026-12-01, pedido del dueño)**: «Cuotas masivas de aportes» (`/cartera/cuotas-de-aportes`, `Lending.Accounts.BulkInstallments`)
  y «Apertura masiva de aportes» (`/cartera/apertura-de-aportes`, `Lending.Accounts.BulkOpen`): borrador con filtros o plano, vista previa con huella,
  confirmar con motivo (`LND_ContributionBulkRuns`/`Lines`, `APM-…`, migración aditiva `CorridasMasivasDeAportes`).
  - **Actualización**: poner un valor, subir o bajar un porcentaje, volver a la cuota de la línea o sólo el canal, desde un mes. El mes en curso se aplica
    al confirmar (la cuota ya generada no cambia); el futuro queda `Scheduled` y lo aplica `CuotasMasivasProgramadas` al empezar el paso de captaciones del
    primer día del mes, antes de generar la cuota (`IInicioDelDiaDeCaptaciones`). La cuenta que cambió desde la vista previa queda fuera. Se deshace mientras
    ninguna cuenta haya generado cuota después (`LastPeriodAtApply`).
  - **Apertura**: cada cuenta por `AperturaDeCuentas.AbrirAsync`, por tandas (`/next`), la línea marcada dentro de la transacción de la apertura.
  - La versión nueva de una línea de aportes con otra cuota avisa cuántas cuentas tienen cuota propia (`own-installments`) y abre la actualización llena.
    Receta: `docs/manual/cartera-captaciones-corridas-masivas.md`.
