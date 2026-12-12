# Totales y pruebas

> Historia movida **tal cual** desde `CLAUDE.md` el 2026-12-12 (feature 036, etapa 2): el texto es el que tenía la guía raíz,
> con sus fechas y su estado de entonces. Sólo son nuevos este aviso y los títulos. Índice: [README.md](README.md).

## Totales

Instantánea del 2026-11-08 (rama de la 020 sobre develop de esa fecha), remedida. **Son cifras que
envejecen**: las de antes llevaban meses desfasadas —decían 113 endpoints cuando había
~619, y 398 pruebas cuando eran 616— y nadie lo notaba porque nada las contrasta. Si
dudás, medí en vez de creerles; el comando está al lado.

| | | cómo medirlo |
|---|---|---|
| Rutas REST | 2.121 (2026-12-05, rama de la 033 sobre develop `b29c88d0`: +20 de las integraciones de entrada —API del integrador, administración y API de servicio del canal— sobre las 2.101 de develop). Antes: 2.012 (2026-11-28, rama de la 028 recogida sobre develop `4222ad20`: +2 de los productos para recoger y su PDF sobre las 2.010 de develop; la vista `payoffs` sale por el registro de informes). Antes: 1.900 (2026-11-15, develop con la 021: +41 de la API de servicio y la administración del canal sobre las 1.859 de develop). Antes: 1.836 (2026-11-08, rama de la 020: Transporte, módulos por cooperativa, conectores del maestro y de la cooperativa, envíos e informes de Transporte, sobre develop con la 016, la 018 y la 019). Antes: 1.733 (2026-10-29, develop con la 015 —Recaudo y Tesorería— y la 017 —identidad con documento—). Antes: 1.403 (2026-10-19, feature 014: +180 de Captaciones y aportes, −74 del ahorro heredado y otras retiradas). Antes: 1.322 (2026-10-17, feature 013: +466 sobre las 856 de I1 —Cartera K1 a K6b, su integración contable, valores nacionales y regulatorios—). Antes: 856 (2026-09-26, I1 de la feature 012: +84 sobre las 772 del cierre de la 011 —catálogo, bodegas, documentos, compras, conteos, traslados, períodos, puesta en marcha, aprobaciones, parámetros, alertas, alcances, informes de inventario, impuestos—, ya descontadas las del inventario heredado que se retiraron) | `grep -rhE "^\s*[a-zA-Z]+\.Map(Get\|Post\|Put\|Delete\|Patch)\(" --include=*.cs src/Presentation/IngenIA365ERP.API/Endpoints/ \| wc -l` |
| Páginas Blazor | 410 con `@page` (2026-12-05, rama de la 033 sobre develop `b29c88d0`: +2, `/admin/integraciones-entrada` y sus transacciones, sobre las 408 de develop). Antes: 396 con `@page` (2026-11-28, develop `4222ad20` con la 028 recogida, que no suma páginas: sus pantallas son componentes de Solicitud, Desembolsos, Crédito y Caja). Antes: 381 con `@page` (2026-11-15, develop con la 021: +6 de `/canal/*` sobre las 375 de develop). Antes: 371 con `@page` (2026-11-08, rama de la 020: `/transporte/*`, `/saas/modulos`, `/saas/conectores`, `/admin/conectores`). Antes: 352 con `@page` (2026-10-29, develop con la 015 y la 017). Antes: 281 con `@page` (2026-10-19, feature 014: retiró las pantallas heredadas de ahorro y sumó `/cartera/captaciones/*` y `/cartera/fondo-de-liquidez`). Antes: 283 (2026-10-17, feature 013: +82, `/cartera/*` y las de Contabilidad para Cartera). Antes: 201 (2026-09-26; I1 de la 012 retiró las 21 pantallas del inventario heredado y sumó las suyas: `/inventario/*`, `/compras/*`, `/ventas/canales`, `/ventas/vendedores`, `/maestros/impuestos`) | `grep -rl "@page" --include=*.razor src/Presentation/IngenIA365ERP.Shared/Pages/ \| wc -l` |
| Reportes PDF | 22 clases `*Report` (2026-11-28, develop `4222ad20` con la 028 recogida; la nueva es `SimulacionDeRecogidaReport`). Antes: 19 clases `*Report` (2026-11-15, develop con la 021; la nueva es `SalesQuoteReport`, la cotización; el canal no suma ninguna). Antes: 18 clases `*Report` (2026-11-08; los informes de Transporte salen por `TablaExportable`, sin clase propia). Antes: 18 clases `*Report` (2026-10-29, develop con la 015 y la 017). Antes: 16 clases `*Report` (2026-10-19, feature 014: se retiraron `PersonPortfolioReport`, `CdtCertificateReport` y `SavingsStatementReport` y se sumó `DocumentosDeCaptacionesReport`, en la subcarpeta `Reports/Captaciones/`: por eso el comando ahora es recursivo). Antes: 18 (2026-10-17, feature 013: +6, documentos al deudor y de Cartera) | `grep -rhoE "static class [A-Za-z]+Report\b" --include=*.cs src/Presentation/IngenIA365ERP.API/Reports/ \| wc -l` |
| Pruebas sin contenedores | 14.314 el 2026-11-28, rama de la 028 recogida unida a develop `4222ad20` (3.277 Domain, 9.307 Application, 938 Architecture, 792 Shared), todas pasan. Antes: 12.206 el 2026-11-15, develop con la 021 (2.948 Domain, 7.624 Application, 1.015 Architecture, 619 Shared), todas pasan; el canal suma `go test ./...` y Vitest (99). Antes: 11.682 el 2026-11-08, rama de la 020 (2.936 Domain, 7.223 Application, 995 Architecture, 528 Shared), todas pasan (dos guardas de arquitectura fallan sólo bajo carga y pasan solas). Antes: 11.375 el 2026-10-29, cierre de la 017 sobre develop con la 015 (2.842 Domain, 7.092 Application, 921 Architecture, 520 Shared), todas pasan. Antes: 10.078 el 2026-10-19, cierre local de la 014 (2.630 Domain, 6.193 Application, 757 Architecture, 498 Shared), todas pasan. Antes: 9.109 el 2026-10-17, cierre local de la 013 (2.298 Domain, 5.706 Application, 638 Architecture, 467 Shared), todas pasan. Antes: 3.215 el 2026-09-26 (516 Domain, 2.324 Application, 209 Architecture, 164 Shared, 2 Load) | `dotnet test tests/IngenIA365ERP.<X>.Tests` |
| Pruebas de integración | 809 el 2026-11-28 (rama de la 028 recogida, antes de unir develop `4222ad20`): en PostgreSQL el proyecto completo, 763 pasan, 20 omitidas y 26 fallan; en SQL Server las colecciones de Cartera, Recaudo, Contabilidad y Transporte (293), 276 pasan, 10 omitidas y 7 fallan. Todo lo que falla falla igual en la nocturna de develop del mismo día, y al unir develop el K1 del registro de informes de Cartera, que fallaba allí por cinco vistas nuevas, pasa (`ff5fda4c`, PostgreSQL 27 y SQL Server 26): 15 de adjuntos (Testcontainers no casa con `ContainerConfiguration`), 4 de Cartera que adelantan el reloj a 2027-01 sin ejercicio contable, las autorizaciones sin evidencia (#176), el arqueo no estricto, la placa del externo (#236), dos de facturación electrónica, la semilla de 41 tipos de comprobante y la consolidación de migraciones. Antes: 753 el 2026-10-29 en PostgreSQL **y** SQL Server (cierre de la 017 sobre develop con la 015): 718 pasan y 20 omitidas con su motivo en cada motor; las 15 de adjuntos sobre S3 fallan porque `quay.io/minio` responde 401 al bajar la imagen (ambiente, no código). Antes: 601 el 2026-10-17 en PostgreSQL **y** SQL Server: 585 pasan y 16 omitidas con su motivo en cada motor (Lending 108 y 7, las de rendimiento que piden `RUN_PERF_TESTS=1`); filtro por módulo `--filter "FullyQualifiedName~IntegrationTests.Lending"`, motor por `DB_PROVIDER`. Antes: 404 el 2026-09-26 con Docker en PostgreSQL: 398 pasan y 6 omitidas con su motivo (la de hashes, `[Fact(Skip)]`, y cinco de la 012: tres de volumen que sólo corren con `RUN_PERF_TESTS=1`, una que espera los tipos fiscales de I3/I4 y una que por HTTP no puede fechar la foto de un conteo en un mes ya terminado); una cayó por un contenedor de Mongo que no arrancó (código 48) y pasó al repetirla. Las colecciones «Nomina e2e», «Contabilidad e2e» e «Inventario e2e» corren en paralelo sobre contenedores distintos; las de adjuntos suman MinIO de Chainguard (`cgr.dev/chainguard/minio`; quay.io responde 401 desde octubre de 2026) y el host «Adjuntos sobre S3» (`ApiConAlmacenS3Fixture`) | `dotnet test tests/IngenIA365ERP.API.IntegrationTests` |
| Errores de compilación | 0 | `dotnet build IngenIA365ERP.slnx` |

**Las de integración** levantan contenedores (Testcontainers) y exigen Docker Desktop
corriendo, y **nada más**: desde el 2026-09-23 la fixture pone su propio WebAuthn, su maestro
(`MasterAdmin:*` con sus constantes de prueba) y un par de llaves JWT generado por corrida. Hasta esa
fecha dependía de tres cosas que git ignora —`appsettings.Development.json`,
`appsettings.Development.local.json` y `Keys/`— y en un clon limpio o un worktree todas caían en
`ObjectDisposedException`. Las 13 de nómina (`Payroll/`, colección «Nomina e2e», una cooperativa
compartida) recorren por HTTP el ciclo entero contra PostgreSQL, Mongo y Redis reales, y
`PayrollCyclePerformanceTests` sólo mide con `RUN_PERF_TESTS=1`. **Hay una sola fixture**,
`CentralIdentityApiFixture` (contenedor por proveedor según `DB_PROVIDER`, migraciones EF,
maestro con segundo factor, cooperativas por `/api/saas/tenants/with-admin`). **En PostgreSQL cada
cooperativa se copia de una base plantilla ya migrada** (`CREATE DATABASE … TEMPLATE`, una por
fixture, `Infrastructure/AprovisionadorDesdePlantilla`, desde el 2026-11-15): una corrida crea ~300 cooperativas
y, aun con las migraciones consolidadas, migrar cada una era lo que más pesaba (la completa bajó de 1 h 30 a 1 h 05 min). El aprovisionador real sigue
corriendo después de la copia —migración vacía y semilla—; SQL Server sigue migrando cada base. Las clases
que sólo comprueban la puerta comparten host por la colección «Identidad central
compartida». `ApiTestFixture`, la de Fase 0 (SQL Server fijo, cooperativa «demo» sobre
`dbo`), se retiró el 2026-09-06: sus 18 pruebas llevaban desde el 2026-08-24 cayendo en
1 ms porque el store multi-tenant (`ErpTenantInfo`) insertaba `ProvisioningState` en NULL
explícito sobre una columna `NOT NULL DEFAULT 'Pending'`; el default en el mapeo lo cerró
y `DosContextosUnaTablaTests` lo vigila.

La única omitida es `PasswordHashIntegrityTests.AllHashes_must_meet_cost_threshold`,
marcada `[Fact(Skip)]`. Pero **el verde tapa siete métodos más** que hacen `return`
al principio según una variable de entorno y se cuentan como **pasados** sin haber
comprobado nada: `AuditPerformanceTests` (`RUN_PERF_TESTS`), `LoginThroughputFact`
(`RUN_LOAD_TESTS`), cuatro de multi-tenancy (`ERP_TEST_PG`) y
`PrincipioVI_PublicIdOnly`. Es una forma de no correr que no aparece en el resumen.
Eran ocho: `AuditExportPdfSignatureTests` pegaba **anónima**, recibía 401 y lo
afirmaba como el estado esperado, de modo que la verificación HMAC de la
exportación no se había ejecutado nunca. Ya corre de verdad, y con la mitad que le
faltaba —un PDF con un byte cambiado tiene que dar `valid: false`—.
