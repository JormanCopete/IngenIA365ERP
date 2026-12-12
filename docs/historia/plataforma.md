# Plataforma: ubicaciones, pila técnica, migraciones y reglas generales

> Historia movida **tal cual** desde `CLAUDE.md` el 2026-12-12 (feature 036, etapa 2): el texto es el que tenía la guía raíz,
> con sus fechas y su estado de entonces. Sólo son nuevos este aviso y los títulos. Índice: [README.md](README.md).

## Ubicaciones del Proyecto
- **Proyecto activo**: D:\OneDrive - INGENIA 365\PSNL\AplicacionesWeb\IngenIA365ERP\
- **Constitución del proyecto**: `.specify/memory/constitution.md` (doce principios vinculantes — leer antes de cualquier cambio significativo; desde la v2.1.0 del 2026-11-08, también la sección «Sistemas satélite», que rige al canal digital `canal/` de la feature 021)
- **Documentación completa**: docs/ (ver docs/INDICE-DOCUMENTACION.md)
- **Proyecto original VB.NET**: D:\OneDrive - INGENIA 365\PSNL\AplicacionesDesktop\SOLIDO\solido.sln
- **ERP.Core (Fase 1)**: D:\OneDrive - INGENIA 365\PSNL\AplicacionesDesktop\SOLIDO\Plugins\PluginsComplete\ERP.Core\ (también copiado a `legacy/ERP.Core/`)
- **Base de datos DDL**: database/schema/ — **CONGELADO**, referencia histórica.
  El esquema vivo son las migraciones EF por proveedor
  (`src/Infrastructure/IngenIA365ERP.Persistence.Migrations.*`); esos .sql no se
  aplican ni se mantienen.
- **Migraciones consolidadas (2026-11-15)**: el árbol operativo empieza en `EsquemaBase`, una por motor
  (`20261115190150` en PostgreSQL, `20261115190204` en SQL Server), que absorbió las 90 anteriores. Esas 90 siguen en
  git, con la etiqueta `migraciones-historicas-2026-11`.
  - **Lo congelado** es la base, su Designer, sus complementos (`EsquemaBase.Complementos.cs`: `pg_trgm`, 16 valores por
    defecto heredados y las filas fijas que sembraban las absorbidas) y su lista de absorbidas
    (`EsquemaBase.Absorbidas.cs`). Lo vigila `LasMigracionesCongeladasNoSeRegeneran`.
  - **Todo cambio de esquema es una migración nueva, nunca una regeneración de la base**, y se fecha después de ella:
    `Ninguna_migracion_operativa_se_ordena_antes_de_la_base` rechaza una rama vieja que no se regeneró con marca nueva.
  - **Las bases existentes sólo reciben la fila de la base**; las nuevas llevan sellado el historial completo. Lo decide
    `ConsolidacionDeMigraciones` antes y después de cada `MigrateAsync`, en el arranque, el aprovisionador y el
    DbMigrator.
  - **Una base a medias se rechaza** sin escribir (`[Database.ConsolidacionIncompleta]`).
  - **`DbMigrator consolidacion`**, de sólo lectura, dice el estado de cada base. Se corre antes de sincronizar cada
    ambiente.
  - **Se reconsolida** al pasar de unas 30 migraciones o cada trimestre, con el mismo procedimiento.
  - El árbol administrativo no se consolidó.
  - Propuesta, evidencia y pasos por ambiente: `docs/operaciones/consolidacion-de-migraciones.md`. Guiones para
    regenerar: `tools/scripts/consolidar-migraciones/`.
- **Scripts migración datos**: database/migration/

## Visión General
IngenIA365ERP es un ERP financiero SaaS multi-tenant para cooperativas colombianas, migrado desde el sistema desktop SOLIDO (VB.NET WinForms) a una arquitectura web moderna.

## Stack Tecnológico
- **Backend**: .NET 10.0.5, Minimal APIs con Carter, CQRS con MediatR
- **Frontend**: Blazor Hybrid MAUI + Web + WebAssembly, Syncfusion 33.2.8 **por paquetes
  de componente** (`Syncfusion.Blazor.Grid`, `.Inputs`, `.Buttons`… en `Shared.csproj`;
  Web y Web.Client sólo `Syncfusion.Blazor.Core`). El meta-paquete `Syncfusion.Blazor`
  **no se referencia**: es una sola DLL de 27 MB con toda la suite que el cliente
  WebAssembly descargaba entera y que hacía tardar ~8 min el publish (desde el
  2026-09-13; hoy los ensamblados Syncfusion pesan 9 MB, 2,4 MB en Brotli). Al usar un
  componente nuevo se agrega su paquete, misma versión en todos. En `App.razor` todo CSS
  y JS va con `@Assets[...]` (URL con huella, `immutable`): sin huella, Cloudflare
  cacheaba 4 h y tras cada despliegue se veían los estilos viejos.
- **BD**: PostgreSQL / SQL Server (transaccional) + MongoDB (auditoría) + Redis (caché)

## JSON de la API

- **JSON de la API**: los enums **entran por nombre o por número y salen como número**
  (`Application/Common/Json/EnumPorNombreONumero`, registrado en `ConfigureHttpJsonOptions`).
  Las pantallas mandan el nombre («Earning», «Monthly») y los DTOs de Shared leen `int`; hasta
  el 2026-09-18 System.Text.Json sólo aceptaba números y crear un concepto o un plan de nómina
  desde la pantalla respondía un 400 vacío —sin sobre, sin log— antes de llegar al handler. Un
  enum con su propio `[JsonConverter]` (`TipoDeColumna`, que viaja por nombre) queda fuera del
  convertidor global: en STJ el de las opciones pisa al atributo del tipo, y el 2026-09-19
  Reportes de nómina volvió a caer por eso. Un cuerpo que no se puede leer responde **400 con el
  sobre** `Request.BodyInvalid` y el motivo («“Lunar” no es un valor de PayrollPeriodicity.
  Admite: …»): `RouteHandlerOptions.ThrowOnBadRequest = true` en todos los ambientes y el
  manejador de excepciones lo traduce; antes era un 400 vacío en producción y un 500 en Development.

## Menú

- **Menú**: todo `NavLink` del menú apunta a una página con `@page`
  (`TodoEnlaceDelMenuTieneSuPagina`); una ruta sin página muestra «Página no encontrada» con el
  layout mínimo y parece que la app se sale. Los informes contables (E2) y Beneficiarios no
  tienen enlace hasta que exista la pantalla.

## Una base de datos por cooperativa

- **Multi-tenancy**: Una base de datos por cooperativa (constitución v2.0.0, Principio IV).
  El aislamiento es físico. La base administrativa `IngenIA365ERP_Admin` es una sola y
  vive fuera de toda base de cooperativa. Desde la 013 guarda también los **valores nacionales** con vigencia
  (`ADM_NationalValues`: usura, UVR, topes, tipos de organización, Anexo 2) y sus soportes (`ADM_RegulatoryDocuments`),
  que se replican a `COR_` de cada cooperativa.

## Códigos de catálogo

- **Códigos de catálogo** (desde el 2026-09-12): en todo catálogo el código es la
  nomenclatura de la cooperativa —alfanumérico, en mayúsculas, sin espacios, único en su
  tabla— y nunca un identificador del sistema (para eso están `Id` y `PublicId`). Lo
  fija `CodigoDeCatalogo` (Application/Common/Catalogos): 10 caracteres, 20 en centros
  de costo. En nómina (EPS, ARL, pensiones, cesantías, cajas, causas de retención) es
  `Code`, obligatorio; en Core es `LegacyCode`, opcional (índice único filtrado). Las
  clases ARL siguen numéricas 1..5 porque el motor las traduce. Un duplicado responde
  `Catalogo.CodigoDuplicado` con el nombre del existente, y la pantalla lo consulta
  antes (`GET /api/catalogos/{catalogo}/codigo/{codigo}`, componente `CampoCodigo`).

## Reportes

- **Reportes**: QuestPDF (16 reportes)

## Arquitectura
Clean Architecture en 4 capas:
- `src/Core/` — Domain, Application
- `src/Infrastructure/` — EF Core, repositorios, servicios externos
- `src/Presentation/` — APIs Carter, Blazor Web, Blazor MAUI

## Cómo Empezar
Ver `README.md` para instrucciones de ejecución y `docs/INDICE-DOCUMENTACION.md` para la documentación completa por fase.
