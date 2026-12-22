# CLAUDE.md — IngenIA365ERP

ERP financiero SaaS multi-tenant para cooperativas colombianas. .NET 10, Minimal APIs con Carter y CQRS con MediatR; Blazor Web + WebAssembly + MAUI
con Syncfusion 33.2.8 por paquetes de componente; PostgreSQL o SQL Server, MongoDB (auditoría) y Redis; un satélite en `canal/` (Go y React).

Esta guía es corta a propósito (feature 036): dice **cómo se trabaja** y **dónde está cada cosa**. Lo que cada feature decidió, por qué y qué regla
dejó está en [docs/historia/](docs/historia/README.md), movido tal cual desde aquí el 2026-12-12. **Antes de tocar un módulo se lee su archivo de
historia y el `CLAUDE.md` de la carpeta donde se va a trabajar.**

## Antes de cambiar algo

1. **La constitución**, [.specify/memory/constitution.md](.specify/memory/constitution.md): doce principios vinculantes y la sección «Sistemas
   satélite», que rige `canal/`.
   I. Spec-first · II. Clean Architecture estricta · III. CQRS + MediatR en todo Application · IV. Una base de datos por cooperativa ·
   V. La persona es la tabla maestra · VI. `PublicId` hacia afuera, `Id` hacia adentro · VII. Baja lógica y auditoría obligatorias ·
   VIII. Validación en cliente y en servidor · IX. Errores visibles, nunca callados · X. Trazabilidad regulatoria (SIPLA / SARLAFT) ·
   XI. Movimientos contables inmutables · XII. Migraciones idempotentes y reversibles.
2. **El plan vigente** de spec-kit: el bloque del final de esta guía.
3. **La historia del módulo** y **la guía de su carpeta**: las dos tablas de abajo.

## Mapa de carpetas

| Carpeta | Qué hay |
|---|---|
| `src/Core/` | `Domain` (entidades y motores puros) y `Application` (comandos, consultas, validadores, puertos entre módulos en `Common/Integration`). |
| `src/Infrastructure/` | `Persistence` (EF Core), `Persistence.Migrations.PostgreSql` y `.SqlServer` (el esquema vivo, siempre en par), `Identity`, `Audit`, `Caching`, `Storage`, `ElectronicInvoicing`, `ExternalChannels`, `Messaging`. |
| `src/Presentation/IngenIA365ERP.API/` | Rutas Carter (`Endpoints/`) e informes (`Reports/`). |
| `src/Presentation/IngenIA365ERP.Shared/` | **Toda la interfaz**: pantallas (`Pages/`), componentes (`Components/`), clientes tipados (`Services/`), estilos y JavaScript (`wwwroot/`). Tiene su guía. |
| `src/Presentation/IngenIA365ERP.Web`, `.Web.Client`, `.App` | Los hosts: servidor web, cliente WebAssembly y app MAUI. No llevan pantallas. |
| `tests/` | `Domain`, `Application`, `Architecture` y `Shared` (sin contenedores); `API.IntegrationTests` (Testcontainers); `Load`. Tiene su guía. |
| `tools/` | `IngenIA365ERP.DbMigrator`, `IngenIA365ERP.DataMigrator`, `scripts/` e `implantacion/`. |
| `canal/` | El satélite del canal digital: `api` (Go), `web` (PWA en React) y `app` (MAUI de tiendas). Ver `canal/README.md`. |
| `docs/` | `INDICE-DOCUMENTACION.md`, `manual/` (recetas por tema), `operaciones/` (guías de operación) e `historia/`. |
| `specs/NNN-nombre/` | Especificación, plan y tareas de cada feature (spec-kit). |
| `database/` | DDL **congelado**, referencia histórica. El esquema vivo son las migraciones EF. |
| `legacy/` | Código del sistema anterior. Sólo consulta. |
| `.claude/` | Habilidades (`skills/`) y configuración compartida (`settings.json`: la revisión de pantallas al guardar). |

## Comandos

```powershell
dotnet build src/Presentation/IngenIA365ERP.Shared -m:1                   # un proyecto: lo normal mientras se trabaja
dotnet build IngenIA365ERP.CI.slnf -c Release -m:1                         # todo lo que se despliega (sin MAUI)
dotnet test tests/IngenIA365ERP.Architecture.Tests --filter "FullyQualifiedName~LasPantallasUsanElKit"
dotnet test tests/IngenIA365ERP.Domain.Tests                               # sin contenedores: Domain, Application, Architecture, Shared
dotnet test tests/IngenIA365ERP.API.IntegrationTests --filter "FullyQualifiedName~IntegrationTests.Lending"   # con Docker; motor por DB_PROVIDER
.\tools\scripts\add-migration.ps1 -Name X -Context Application             # o Admin; genera el par PostgreSQL y SQL Server
.\tools\scripts\check-migration-parity.ps1
docker compose -f docker-compose.dev.yml up -d postgres redis smtp4dev    # servicios locales (PostgreSQL en el 5433)
node tools/scripts/revisar-pantalla.mjs <archivo.razor>                    # qué componente del estándar va en esa pantalla
node tools/scripts/comprobar-historia-de-la-guia.mjs                       # nada de la guía anterior se perdió
```

El SDK está fijado en `global.json` (10.0.302): otra banda genera una aplicación web sin su guion de arranque.

## Cómo se trabaja

- **Ramas y entregas**: se parte de `origin/develop`; un PR por entrega hacia `develop`. Nadie integra ni despliega sin la autorización del dueño, que
  promueve a mano. En este repositorio `gh pr merge --auto` integra de inmediato: no se usa.
- **Compilar**: el equipo de desarrollo se queda sin memoria con varias compilaciones a la vez. Máximo dos procesos compilando, siempre `-m:1`, y
  mientras se trabaja se compila **por proyecto**.
- **Pruebas**: una suite a la vez. Las que no usan contenedores se corren al cerrar cada etapa; las de integración (Docker), **una sola vez al
  final**. Las cifras se miden, no se creen: ver [totales y pruebas](docs/historia/totales-y-pruebas.md).
- **El repositorio es público**: ni datos de cooperativas ni credenciales. `tools/implantacion/cooperativas/*/` no se sube.
- **El sistema anterior no se nombra** en el producto ni en documentos nuevos: se dice «el sistema anterior».
- **Idioma**: pantallas, mensajes y documentos en español llano.
- **Esquema**: todo cambio es una **migración nueva en par**, fechada después de `EsquemaBase`; la base no se regenera. Una migración destructiva
  lleva guarda, respaldo y segundo revisor (Principio XII). Ver [plataforma](docs/historia/plataforma.md).
- **Spec-kit**: cada feature tiene su carpeta en `specs/` y se abre con las habilidades `speckit-*`.

## Reglas que cruzan módulos

Las que más se rompen. El detalle y el porqué de cada una están en la historia de su módulo.

- **Un solo camino al libro contable**, `AccountingPoster`. Lo contabilizado no se edita ni se borra: se reversa, y sólo el módulo dueño reversa lo suyo.
- **No hay saldos guardados**: Contabilidad suma sus movimientos (`MovimientosContables`), Cartera reconstruye (`ReconstruccionDeCredito`) y las
  cuentas también (`ReconstruccionDeCuenta`).
- **Un solo escritor por libro**: `RegistroDeKardex`, `RegistroDeCartera`, `RegistroDeCuentas`. Los pagos entran sólo por los contratos
  (`IContratoDeObligaciones`, `IContratoDeCuentas`).
- **Los módulos no se conocen**: lo que cruza va por mensajes nacidos en la misma transacción (`EmisorDeMensajes`) o por un puerto de
  `Application/Common/Integration`. Ningún módulo operativo conoce cuentas contables ni escribe asientos.
- **Sin valores legales en el código**: parámetros con vigencia y valores nacionales.
- **Toda escritura lleva `Idempotency-Key`** y todo trabajo de fondo corre por `IEjecutorEnCooperativa`.
- **La sesión**: la cabecera `Authorization` la pone sólo el handler y la sesión la administra `RenovadorDeSesion`.
- **La persona se escribe en un solo sitio** (`PersonaDialog` sobre `PersonasClient`; las reglas, en `EdicionDePersona`).
- **JSON de la API**: los enums entran por nombre o por número y salen como número.
- **Menú**: todo `NavLink` apunta a una página con `@page`.
- **Adjuntos**: el archivo no pasa por el servidor y nada se borra solo.
- **Auditoría**: se escribe y se lee por el `PublicId` de la cooperativa, no por `ICurrentUserService.TenantId`, que es el Id interno.
- **Las pruebas de arquitectura** (`tests/IngenIA365ERP.Architecture.Tests/Principles/`) vigilan casi todas estas reglas por su nombre. Si una
  falla, el mensaje dice qué hacer: se corrige el código, no la prueba.

## Dónde está cada cosa

Las guías de carpeta están bajo `src/Presentation/IngenIA365ERP.Shared/` salvo donde se indica.

| Tema | Historia | Guía de carpeta y recetas |
|---|---|---|
| Plataforma, migraciones, una base por cooperativa, JSON, menú | [plataforma](docs/historia/plataforma.md) | `docs/operaciones/consolidacion-de-migraciones.md`, `docs/operaciones/estado-y-pendientes.md` |
| Identidad, sesión, segundo factor, ventanas | [identidad-y-sesion](docs/historia/identidad-y-sesion.md) | `docs/manual/usuarios-e-identidad.md` |
| Personas, asociados, empleados, vendedores | [personas-y-roles](docs/historia/personas-y-roles.md) | `docs/manual/alta-de-persona-desde-modulos.md` |
| Contabilidad | [contabilidad](docs/historia/contabilidad.md) | [Pages/Contabilidad](src/Presentation/IngenIA365ERP.Shared/Pages/Contabilidad/CLAUDE.md), `docs/manual/contabilidad-contrato-de-contabilizacion.md` |
| Adjuntos | [adjuntos](docs/historia/adjuntos.md) | `docs/operaciones/adjuntos-en-s3.md` |
| Nómina | [nomina](docs/historia/nomina.md) | `docs/operaciones/nomina-primer-periodo.md`, `docs/manual/liquidaciones-especiales.md` |
| Inventario, compras y ventas | [inventario-y-comercial](docs/historia/inventario-y-comercial.md) | [Pages/Compras](src/Presentation/IngenIA365ERP.Shared/Pages/Compras/CLAUDE.md), [Pages/Ventas](src/Presentation/IngenIA365ERP.Shared/Pages/Ventas/CLAUDE.md), `docs/manual/inventario-documentos-y-kardex.md` |
| Facturación electrónica | [facturacion-electronica](docs/historia/facturacion-electronica.md) | `docs/manual/emision-asincrona-y-mensajes-muertos.md` |
| Recaudo, cajas y punto de venta | [recaudo-y-cajas](docs/historia/recaudo-y-cajas.md) | [Pages/Recaudo](src/Presentation/IngenIA365ERP.Shared/Pages/Recaudo/CLAUDE.md), [Pages/Pos](src/Presentation/IngenIA365ERP.Shared/Pages/Pos/CLAUDE.md), `docs/manual/mi-caja-y-arqueo.md` |
| Tesorería | [tesoreria](docs/historia/tesoreria.md) | `docs/manual/tesoreria-egreso-directo.md` |
| Cartera | [cartera](docs/historia/cartera.md) | [Pages/Cartera](src/Presentation/IngenIA365ERP.Shared/Pages/Cartera/CLAUDE.md), `docs/manual/cartera.md` |
| Captaciones y aportes | [captaciones](docs/historia/captaciones.md) | `docs/manual/cartera-captaciones.md` |
| Transporte y conectores | [transporte-y-conectores](docs/historia/transporte-y-conectores.md) | `docs/manual/transporte.md` |
| Integraciones de entrada | [integraciones-de-entrada](docs/historia/integraciones-de-entrada.md) | `docs/manual/integraciones-de-entrada.md` |
| Canal digital del asociado | [canal-digital](docs/historia/canal-digital.md) | `canal/README.md`, `docs/manual/canal-digital.md` |
| Implantación | [implantacion](docs/historia/implantacion.md) | `docs/manual/cotejo-cifras-de-referencia.md` |
| Interfaz | [interfaz](docs/historia/interfaz.md) | [la guía de Shared](src/Presentation/IngenIA365ERP.Shared/CLAUDE.md), `docs/manual/estandar-de-interfaz.md` |
| Totales y pruebas | [totales-y-pruebas](docs/historia/totales-y-pruebas.md) | [tests/CLAUDE.md](tests/CLAUDE.md) |

El índice de toda la documentación es `docs/INDICE-DOCUMENTACION.md`; el estado de los ambientes, `docs/operaciones/estado-y-pendientes.md`.

## Interfaz: el estándar

Syncfusion es el motor y el **kit** (`Components/Kit/`, desde la etapa 3 de la 036) son los moldes con las medidas ya puestas. Una pantalla no
elige anchos, tamaños de página ni estilos de botón, no escribe tablas, campos, listas ni botones directos, y no pasa de 400 líneas.

- La tabla «qué se usa para cada cosa», los moldes y el contrato de teclado: [la guía de Shared](src/Presentation/IngenIA365ERP.Shared/CLAUDE.md).
- Ejemplos por componente y por molde: `docs/manual/estandar-de-interfaz.md`.
- Pantalla nueva: la habilidad `pantalla-nueva`, que parte de la plantilla del molde (`.claude/skills/pantalla-nueva/plantillas/`).
- Cada componente en cada estado: el catálogo vivo, `/dev/kit`, sólo fuera de producción.
- Al guardar un `.razor`, `tools/scripts/revisar-pantalla.mjs` dice qué componente va en vez de lo encontrado.
- Lo vigilan `LasPantallasUsanElKit`, `LasPantallasNoPasanDeSuTamano` y `LasMedidasLasPoneElKit`, cada una con su lista de pendientes, que sólo
  puede encogerse.

<!-- SPECKIT START -->
For additional context about technologies to be used, project structure,
shell commands, and other important information, read the current plan at
[specs/036-estandar-de-interfaz/plan.md](specs/036-estandar-de-interfaz/plan.md)
along with its companion artifacts:
- [spec.md](specs/036-estandar-de-interfaz/spec.md)
- [research.md](specs/036-estandar-de-interfaz/research.md)
- [contracts/](specs/036-estandar-de-interfaz/contracts/)
- [tasks.md](specs/036-estandar-de-interfaz/tasks.md)

The 036 makes Syncfusion the UI standard in stages: a measured trial (0), a browser safety net with Playwright (1), agent context and
architecture tests with shrink-only pending lists (2), a component kit over Syncfusion (3) and the 10 most used windows moved to the kit
behind a per-cooperative and per-user switch (4). It changes no database, API or business rule.

In parallel, `canal/` and the ERP `Channel` module follow [specs/039-cuenta365-multiempresa/plan.md](specs/039-cuenta365-multiempresa/plan.md)
(Cuenta365: per-company options, public zone, personal finances, content, payments, voting and events, in six deliveries).
<!-- SPECKIT END -->
