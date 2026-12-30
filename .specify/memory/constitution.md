<!--
SYNC IMPACT REPORT — v2.2.0
===========================
Version change: 2.1.0 → 2.2.0
Fecha: 2026-12-22
Bump rationale: MINOR — las reglas 4 y 6 de «Sistemas satélite» ganan cada una un
párrafo que permite, con condiciones, algo que antes no estaba previsto. No se retira
ninguna obligación y no cambia nada de lo que rige al ERP.

Motivo: la entrega M2 de la feature 039 (Cuenta365). El dueño decidió el 2026-12-21
que «Mis finanzas» funcione con un registro gratuito, sin empresa. Eso trae dos cosas
que la v2.1.0 no contemplaba: el canal guarda anotaciones de dinero que son de la
persona y no de una cooperativa (regla 4 prohibía «saldos, movimientos»), y quien se
registra tiene que poder irse y que sus datos se supriman (regla 6 prohibía borrar en
flujo de usuario). La ley de datos personales y las dos tiendas de aplicaciones exigen
lo segundo.

Principios modificados: ninguno.
Secciones modificadas: «Sistemas satélite» — reglas 4 y 6.
Secciones añadidas: ninguna.  Secciones retiradas: ninguna.

Plantillas y documentos:
  ✅ .specify/templates/plan-template.md — sin cambios: la fila «Satélite» remite a las
     reglas 1–9.
  ✅ specs/039-cuenta365-multiempresa/plan.md — Complexity Tracking cita esta enmienda.

Revisión: PENDIENTE del visto bueno del dueño del producto y líder técnico (Jorman
Copete), que la recibe en el PR de la entrega M2. Mientras no la apruebe, M2 no se
integra. Governance pide issue [Constitution] y dos revisores; hoy hay uno solo.

Follow-up TODOs: cambiar «PENDIENTE» por la fecha de aprobación al integrar M2.
-->

<!--
SYNC IMPACT REPORT — v2.1.0
===========================
Version change: 2.0.2 → 2.1.0
Fecha: 2026-11-08
Bump rationale: MINOR — sección nueva «Sistemas satélite» con nueve reglas
vinculantes, y el prefijo `CDG_` en los Estándares Técnicos Adicionales. No
redefine ni retira ningún principio y no cambia nada de lo que rige al ERP.

Motivo: la feature 021 (canal digital del asociado y pagos en línea). El dueño
decidió (D1–D2, 2026-11-08) que el canal sea un servicio aparte en Go, con interfaz
React y envoltura MAUI HybridWebView. Los Principios II y III no tienen sentido
fuera de .NET y el IV prohibiría lo que el canal necesita (conocer a la persona en
varias cooperativas); la sección confina ese stack al satélite y le impone reglas
propias. Texto propuesto en specs/021-canal-asociados-pagos/enmienda-constitucion.md.

Principios modificados: ninguno.
Secciones añadidas: «Sistemas satélite» (entre Estándares Técnicos Adicionales y
  Flujo de Desarrollo y Compuertas de Calidad).
Secciones modificadas: Estándares Técnicos Adicionales — «Tablas SQL»: + `CDG_`.
  (Al integrar la 021 en develop, el 2026-11-15, la v2.0.2 de la 020 —prefijo `TRN_`— ya
  estaba en develop: esta enmienda va sobre ella y la lista lleva los dos prefijos.)
Secciones retiradas: ninguna.

Plantillas y documentos:
  ✅ .specify/templates/plan-template.md — fila «Satélite (reglas 1–9)» en la
     Constitution Check, que aplica sólo a features que tocan un satélite.
  ✅ .specify/templates/spec-template.md — sin cambios.
  ✅ .specify/templates/tasks-template.md — sin cambios.
  ✅ CLAUDE.md — la referencia a la constitución nombra la sección nueva.
  ✅ specs/015-recaudo-tesoreria/spec.md — FR-091 y FR-174 enmendados por la 021
     (no son de la constitución, pero acompañan esta enmienda).

Revisión: propuesta redactada por la sesión de la 021 y aprobada por el dueño del
producto y líder técnico (Jorman Copete) el 2026-11-08. Governance pide issue
[Constitution] y dos revisores; como en la v2.0.0 y la v2.0.1, queda escrito aquí
que hoy hay uno solo.

Follow-up TODOs: ninguno.
-->

<!--
SYNC IMPACT REPORT — v2.0.2
===========================
Version change: 2.0.1 → 2.0.2
Fecha: 2026-11-08
Bump rationale: PATCH — enmienda de los Estándares Técnicos Adicionales, no de un
principio: la lista de prefijos de tabla suma `TRN_` (Transporte). No agrega
obligaciones ni cambia ningún principio.

Motivo: la feature 020 (Transporte, servicios por vehículo y conectores externos)
construye un módulo que cada cooperativa puede no tener (se habilita por empresa).
Un prefijo propio deja ver de un vistazo qué tablas son de ese módulo (research.md
R2 de la 020). Los conectores externos no son de Transporte: van en `ADM_` y `COR_`.

Principios modificados: ninguno.
Secciones modificadas:
  Estándares Técnicos Adicionales — «Tablas SQL»: + `TRN_`.
Secciones añadidas: ninguna.  Secciones retiradas: ninguna.

Plantillas y documentos:
  ✅ .specify/templates/*.md — sin cambios (no listan prefijos).
  ⚠ README.md y CLAUDE.md — se actualizan al cerrar la 020 (tarea T192).

Revisión: a pedido del dueño del producto (Jorman Copete), revisor de esta
enmienda (2026-11-08). Como en la v2.0.1, hay un solo revisor.

Follow-up TODOs: ninguno.
-->

<!--
SYNC IMPACT REPORT — v2.0.1
===========================
Version change: 2.0.0 → 2.0.1
Fecha: 2026-10-23
Bump rationale: PATCH — enmienda de los Estándares Técnicos Adicionales, no de un
principio: la lista de prefijos de tabla suma `RCD_` (Recaudo) y `TES_` (Tesorería
nueva) y aclara que `TRS_` queda sólo para lo heredado de Tesorería hasta su retiro.
No agrega obligaciones ni cambia ningún principio; la sección dice que un cambio
aquí «no exige bump MAJOR pero sí PR y revisión».

Motivo: la feature 015 (Recaudo y Tesorería) construye dos módulos nuevos que
conviven con la Tesorería heredada (`TRS_Checks`, `TRS_Concepts`, `TRS_Invoices`)
hasta T2, cuando ésta se retira con migración destructiva con guarda. Un prefijo
distinto del heredado deja visible, tabla por tabla, qué se retira (research.md
R-03 de la 015, hallazgo CO3 del /speckit-analyze del 2026-10-23).

Principios modificados: ninguno.
Secciones modificadas:
  Estándares Técnicos Adicionales — «Tablas SQL»: + `RCD_`, + `TES_`; `TRS_`
  marcado como heredado hasta su retiro.
Secciones añadidas: ninguna.  Secciones retiradas: ninguna.

Plantillas y documentos:
  ✅ .specify/templates/plan-template.md — sin cambios (no lista prefijos).
  ✅ .specify/templates/spec-template.md — sin cambios.
  ✅ .specify/templates/tasks-template.md — sin cambios.
  ✅ README.md — tabla «Modulos»: filas Recaudo (`RCD_`) y Tesorería (`TES_`);
     `TRS_` como Tesorería heredada.
  ✅ specs/015-recaudo-tesoreria/{spec,plan,research,decisiones-transversales}.md —
     citan esta enmienda (commit de la 015 que sigue a éste).
  ⚠ CLAUDE.md — no lista prefijos; se actualiza con la sección de la 015 al
     cerrar R0/T0 (tarea de la 015).

Revisión: redactada a pedido del dueño del producto (Jorman Copete), que es el
revisor de esta enmienda (2026-10-23). La descripción del PR de la 015 la cita
(tarea de la 015). Governance pide issue [Constitution] y dos revisores; como en
la v2.0.0, queda escrito aquí que hoy hay uno solo.

Follow-up TODOs: ninguno.
-->

<!--
SYNC IMPACT REPORT — v2.0.0
===========================
Version change: 1.0.0 → 2.0.0
Bump rationale: MAJOR — redefinicion del Principio IV. El aislamiento entre
cooperativas pasa de schema-per-tenant a UNA BASE DE DATOS POR COOPERATIVA, y se
extiende a MongoDB. Invalida practicas vigentes (TranslateSchema,
HasDefaultSchema dinamico, la columna SchemaName) y rompe codigo, que es el
criterio de MAJOR de la seccion Versionado.

Motivo: el schema-per-tenant dejaba el aislamiento en manos de la disciplina del
codigo. Se comprobo en produccion de desarrollo que un unico operador `??`
degradaba el esquema a dbo y las siete cooperativas compartian espacio, sin
excepcion, sin log y sin que ninguna prueba lo detectara.

Principios modificados:
  IV.   Multi-tenancy schema-per-tenant → base-por-cooperativa   [MODIFICADO]
        Alcance: SQL, MongoDB y Redis por cooperativa.
        CORRECCION 2026-08-25: este parrafo decia "Redis global con prefijo".
        Esa fue la primera decision y se revirtio el mismo dia, tambien a
        peticion del propietario: Redis aisla por base logica, con la ranura
        guardada en ADM_Tenants.RedisDbIndex. El texto del Principio IV se
        corrigio para describir lo construido. Las dos consecuencias —techo
        igual al valor de `databases` declarado al arrancar, e incompatibilidad
        con Redis Cluster— siguen siendo ciertas y ahora estan escritas ahi.

Principios que lo referencian y quedan afectados:
  X.    Trazabilidad SIPLA/SARLAFT — el rastro vive en la base de auditoria de
        cada cooperativa, con el TTL de 5 anios aplicado base por base.
  XII.  Migraciones — una migracion esta aplicada solo cuando lo esta en admin y
        en TODAS las bases de cooperativa.

Documentos sincronizados: CLAUDE.md, README.md, .specify/templates/plan-template.md.

Sincronizados el 2026-08-25:
  - specs/004-multi-motor-bd/research.md — decision D-03-REV anadida. La traza
    de D-03 se conserva, como pedia esta lista.
  - specs/004-multi-motor-bd/{plan,quickstart,data-model}.md — nota de vigencia
    al frente; corregidos ademas los pasos que alguien ejecuta.
  - specs/001-cimientos-tecnicos/contracts/auth.md — aviso de superado con la
    tabla de que ruta vive y cual da 404.
  - specs/002-identidad-central-federada/contracts/auth.md — el maestro y su
    segundo factor, y el contrato de logout-all.
  - docs/operaciones/{runbook-fase0,Guia-Prueba-Produccion-Identidad-Central,
    manual-pruebas-identidad-central}.md — el paso 1 de las tres guias no se
    podia ejecutar desde que el maestro necesita segundo factor.
  - CLAUDE.md — cifras remedidas y como recalcularlas.

Pendiente: docs/CONFIGURACION-Y-AUTENTICACION.md (el mas desfasado) y los
guiones de prueba con schemaName en el cuerpo.

Procedimiento: la seccion Governance exige issue [Constitution] con motivacion,
impacto y plan de migracion, mas dos revisores. Esta enmienda se redacto a
peticion directa del propietario del producto; SIGUE PENDIENTE formalizar el
issue y la revision. No lo puede cerrar quien redacta el documento: hacen falta
dos revisores distintos, y por eso queda escrito aqui en vez de darse por
hecho.

---
Historico
---------
Version change: (uninitialized template) → 1.0.0
Bump rationale: Initial ratification — all twelve principles, technical standards,
and governance rules established for the first time.

Modified principles: N/A (initial adoption — twelve principles created)
  I.    Spec-First Development                                  [NEW]
  II.   Clean Architecture estricta                             [NEW]
  III.  CQRS + MediatR para Application                         [NEW]
  IV.   Multi-tenancy schema-per-tenant                         [NEW] (v2.0.0: MODIFICADO)
  V.    Person como tabla maestra centralizada                  [NEW]
  VI.   PublicId hacia afuera, Id interno hacia adentro         [NEW]
  VII.  Soft-delete + auditoría obligatorias                    [NEW]
  VIII. Validación dual — cliente + servidor                    [NEW]
  IX.   Errores visibles, nunca silenciados                     [NEW]
  X.    Trazabilidad regulatoria financiera (SIPLA / SARLAFT)   [NEW]
  XI.   Inmutabilidad de movimientos contables                  [NEW]
  XII.  Migraciones idempotentes y reversibles                  [NEW]

Added sections:
  - Estándares Técnicos Adicionales (convenciones operativas, no principios)
  - Flujo de Desarrollo y Compuertas de Calidad
  - Governance (enmiendas, versionado, revisión de cumplimiento)

Removed sections: N/A

Templates requiring updates:
  ✅ .specify/templates/plan-template.md — Constitution Check ampliada con
     las doce compuertas (gates) derivadas de los principios.
  ✅ .specify/templates/spec-template.md — sin cambios estructurales (compatible).
  ✅ .specify/templates/tasks-template.md — sin cambios estructurales (compatible).
  ✅ CLAUDE.md — añadida referencia a la constitución.
  ✅ docs/INDICE-DOCUMENTACION.md — constitución listada como entrada de Fase 0.

Follow-up TODOs: ninguno. Todos los placeholders se concretaron.
-->

# IngenIA365ERP Constitution

> ERP financiero SaaS multi-tenant para cooperativas colombianas.
> Stack: .NET 10, Blazor Hybrid (MAUI + Server + WebAssembly), SyncFusion 33.1.44,
> PostgreSQL / SQL Server (transaccional, una base por cooperativa), MongoDB
> (auditoría, una base por cooperativa), Redis (caché global con prefijo),
> Carter (Minimal APIs), MediatR (CQRS), QuestPDF (reportes), JWT RS256, ASP.NET Identity.
>
> Idioma: documentación, comentarios de negocio y mensajes al usuario en español;
> código fuente, identificadores y nombres de símbolos en inglés.

## Core Principles

### I. Spec-First Development

Todo cambio que afecte más de una capa de la Clean Architecture o que modifique el
modelo de datos **MUST** pasar por la secuencia Constitution check →
Specification → Plan → Tasks antes de escribir código de producción.

Excepciones explícitas (no requieren spec previa): bug fixes locales contenidos en
un único archivo o método, ajustes cosméticos de UI sin cambio de comportamiento, y
actualizaciones de dependencias menores (PATCH semver de paquetes existentes).

**Rationale**: los cambios sin spec generan bugs en cascada cuyo costo de
diagnóstico y reversión es siempre mayor que el costo del spec mismo. El spec
obliga a explicitar contratos antes de codificarlos.

### II. Clean Architecture estricta

Cuatro capas con dependencia unidireccional hacia adentro:
`Domain ← Application ← Infrastructure` y `Domain ← Application ← Presentation`.

- El proyecto **Domain NEVER** importa EF Core, Carter, SyncFusion, MongoDB.Driver,
  ASP.NET Core ni ninguna otra dependencia de infraestructura o presentación.
- **Application** solo referencia Domain (más abstracciones puras: MediatR,
  FluentValidation, Result types).
- **Presentation NEVER** referencia el proyecto de Persistence ni proyectos de
  Infrastructure directamente; toda interacción ocurre a través de Application
  (vía `ISender` de MediatR).
- Las violaciones se detectan automáticamente en `Architecture.Tests` mediante
  ArchUnitNET; un test rojo bloquea el merge.

**Rationale**: testabilidad de Domain y Application sin spin-up de infraestructura,
sustituibilidad de adapters (SQL Server → otro motor, Carter → otro host),
alineación con la documentación de arquitectura del proyecto.

### III. CQRS + MediatR para todo Application

Toda operación en Application se modela como mensaje MediatR:

- **Lectura**: `IRequest<Result<T>>` (Query). Puede usar proyecciones EF, JOINs,
  vistas materializadas — la query es libre de optimizarse para lectura.
- **Escritura**: `IRequest<Result>` o `IRequest<Result<Guid>>` (Command).
  Debe respetar invariantes de Domain.

Reglas adicionales:

- Carter endpoints **SHALL** únicamente reenviar al `ISender` (mapear request →
  command/query, invocar `_sender.Send(...)`, traducir `Result` a respuesta HTTP).
  Ningún endpoint contiene lógica de negocio.
- Los pipeline behaviors `ValidationBehavior`, `AuditBehavior`, `LoggingBehavior`
  y `PerformanceBehavior` se aplican automáticamente y **NEVER** pueden saltarse
  ejecutando handlers directamente.
- Todo `Command` **MUST** tener un `FluentValidation` validator hermano en el
  mismo namespace (mismo archivo o archivo `*Validator.cs` colateral).

**Rationale**: separar lectura/escritura permite optimizar queries sin contaminar
la lógica de comandos; los pipelines garantizan que validación, auditoría,
logging y métricas se apliquen de forma uniforme sin posibilidad de olvido.

### IV. Multi-tenancy base-por-cooperativa — inviolable

Cada cooperativa tiene su **propia base de datos**. El aislamiento es físico, no
lógico: no existe un espacio de nombres compartido dentro del cual convivan dos
cooperativas.

El destino físico de una cooperativa lo declara su fila en `ADM_Tenants` y
**NEVER** una constante, un sufijo derivado en código ni un valor fijado en el
despliegue. Mover una cooperativa a otra instancia o a otro servidor **MUST** ser
un cambio de DATO, nunca un cambio de código.

La base administrativa central (`IngenIA365ERP_Admin`, tablas `ADM_*`:
identidades centrales, membresías, invitaciones y catálogo de cooperativas) es
**una sola** y vive **fuera** de toda base de cooperativa.

El aislamiento alcanza a las tres tiendas de datos, no solo a la transaccional:

- **SQL** — una base por cooperativa.
- **MongoDB** — una base de auditoría por cooperativa. **NEVER** una colección
  por cooperativa dentro de una base compartida.
- **Redis** — **una base lógica por cooperativa**. La ranura se reserva al
  aprovisionar y se guarda en `ADM_Tenants.RedisDbIndex`: es un **dato**, nunca
  se deriva del nombre ni del índice, por la misma razón que la cadena de
  conexión. La base 0 queda para lo que legítimamente no pertenece a ninguna
  cooperativa: el contador de intentos de acceso (cuenta por correo *antes* de
  elegir cooperativa; por cooperativa, el bloqueo se esquivaría cambiando de
  tenant), los almacenes del segundo factor, el refresco de sesión y las
  membresías de una persona.

  Una ranura entregada **MUST NOT** reciclarse: reutilizar el hueco de una
  cooperativa dada de baja haría que la siguiente heredara su caché de permisos
  —y eso no daría error, daría los permisos de otra—.

  Dos consecuencias que hay que conocer antes de desplegar, ambas verificadas:
  el número de bases lógicas se fija con `databases` **al arrancar el servidor**
  y es inmutable en caliente (`CONFIG SET` lo rechaza), así que el techo es el
  que se haya declarado —16 por defecto, o sea 15 cooperativas—; y **Redis
  Cluster sólo admite la base 0**, de modo que este modelo exige instancia
  dedicada, no clúster. Si el techo aprieta, se sube `databases` y se reinicia,
  o se dedica una instancia — nunca se recicla una ranura.

  Esta viñeta decía «global, con prefijo por cooperativa» y describía una
  decisión anterior que se revirtió a petición del propietario. Se corrige para
  que describa lo construido.

Toda query EF Core **MUST** ejecutarse contra la conexión de la cooperativa
resuelta por `TenantResolutionMiddleware` a partir del claim `active_tenant_id`
del JWT central.

Prohibiciones absolutas:

- **NEVER** cross-tenant joins de ningún tipo.
- **NEVER** queries sin cooperativa resuelta. Un contexto de datos pedido dentro
  de una petición sin cooperativa **MUST** lanzar. Degradar a una base «por
  defecto» o «plantilla» está **PROHIBIDO**: es un fallo de aislamiento que no
  deja rastro.
- **NEVER** trabajos de fondo que barran «todas las cooperativas» desde una única
  conexión; deben recorrer el directorio y abrir la conexión de cada una.
- **NEVER** `SqlConnection` / `NpgsqlConnection` directo, Dapper raw, ni
  composición de cadenas de conexión fuera del único punto autorizado.
- **NEVER** tablas `ADM_*` de identidad central replicadas dentro de la base de
  una cooperativa, ni siquiera vacías.

Aprovisionamiento y migraciones (complementa el Principio XII):

- Una cooperativa nueva **MUST** nacer con su base creada, migrada y sembrada en
  el mismo acto del alta. **NEVER** diferido a un reinicio del servicio.
- El arranque de la API **NEVER** migra las bases de las cooperativas existentes.
  Las verifica, y **MUST** negarse a **servir** a una cooperativa cuya base esté
  desactualizada, sin impedir el arranque ni afectar a las demás. Las migraciones
  de las bases existentes las aplica el comando de despliegue
  (`tools/IngenIA365ERP.DbMigrator`).
- Respaldo, restauración y retención **MUST** poder ejecutarse y verificarse por
  cooperativa.

**Rationale**: requisito legal — los datos financieros de cooperativas distintas
**NEVER** pueden mezclarse, y la trazabilidad de un fallo de aislamiento sería
catastrófica frente a la Superintendencia de la Economía Solidaria. El
schema-per-tenant dejaba esa garantía en manos de la disciplina del código: un
único operador `??` mal puesto degradaba el esquema a `dbo` y las 289 tablas de
todas las cooperativas quedaban en el mismo espacio, sin excepción y sin log
—ocurrió, y no lo detectó ninguna prueba—. La base por cooperativa traslada la
garantía al motor: una conexión apuntada al sitio equivocado no mezcla datos,
falla. Además vuelve granular lo que la Superintendencia exige por entidad
vigilada: respaldo, restauración, retención y entrega de información se hacen de
una cooperativa sin arrastrar las de las demás, y una cooperativa que lo exija
puede trasladarse a su propia instancia sin tocar el producto.

### V. Person como tabla maestra centralizada

`COR_People` es la fuente única de verdad para datos personales: nombre,
documento, contacto, demografía, datos fiscales/contables, banca proveedor/cliente
y flags de rol.

Los roles viven en tablas hijas con FK obligatoria a `Person.Id`:

- `COR_Associates` (afiliación + empleo externo + cónyuge laboral + scoring +
  banca depósito)
- `PAY_Employees` (datos laborales internos + banca nómina)
- `COR_Spouses` (datos personales del cónyuge)
- `COR_PeopleFinancial` (scoring crediticio)
- `INV_Salespeople` (rol vendedor)

Reglas:

- **NEVER** duplicar `FirstName`, `LastName`, `TaxId`, `Email`, `Phone` ni
  `Address` en tablas hijas.
- Una persona puede tener múltiples roles simultáneamente.
- Los flags `IsAssociate`, `IsEmployee`, `IsCustomer`, `IsSupplier`, `IsAdvisor`,
  `IsSalesperson`, `IsThirdParty`, `ReceivesInvoice` en `COR_People` **MUST**
  mantenerse en sincronía con la existencia de las filas hijas (la sincronía es
  responsabilidad del handler que crea/elimina la fila hija).

**Rationale**: prevenir inconsistencia de datos personales — si un asociado
cambia su email en `/maestros/personas`, debe verse fresco al instante en las
vistas de empleados, asociados, vendedores y proveedores sin reconciliación
manual.

### VI. PublicId hacia afuera, Id interno hacia adentro

Toda entity expone:

- `int Id` — PK interna autoincremental. **NEVER** aparece en JSON, URLs, logs
  públicos, MongoDB de auditoría externa, ni en el frontend.
- `Guid PublicId` — **NEVER** ausente; es lo único que viaja en HTTP, cookies,
  logs operativos, MongoDB y URLs del frontend.

Reglas estrictas:

- Los endpoints **NEVER** aceptan `int Id` como parámetro de ruta, query o body.
- Los DTOs **NEVER** devuelven `int Id`.
- Los handlers traducen `PublicId` (recibido) a `Id` interno mediante lookup
  contra el `DbContext`.

**Rationale**: ofuscación contra ataques de enumeración secuencial, portabilidad
entre BDs (un `Id` 17 en SQL Server puede ser 23 tras migración; el `PublicId` no
cambia), y consistencia de identificación frontend ↔ backend ↔ auditoría.

### VII. Soft-delete + auditoría obligatorias

Toda entity **MUST** heredar de `AuditableEntity` y registrar:
`CreatedAt`, `CreatedBy`, `UpdatedAt`, `UpdatedBy`, `IsDeleted`, `DeletedAt`,
`DeletedBy`.

- El DELETE en código de producción es siempre soft: `IsDeleted = true` +
  `DeletedAt = UtcNow` + `DeletedBy = currentUser`.
- Toda EF Core `Configuration` **MUST** declarar
  `builder.HasQueryFilter(e => !e.IsDeleted)`.
- **NEVER** `DELETE FROM` directo en código de producción (ni Dapper, ni
  `context.Database.ExecuteSqlRaw`, ni stored procedure hard-delete).
- **NEVER** entities sin `AuditableEntity`, salvo lookup catalogs muy simples
  cuya inmutabilidad y ausencia de auditoría se justifique explícitamente en la
  spec de la feature que los introduce.

**Rationale**: trazabilidad regulatoria, recuperación ante error humano (un
asociado borrado por equivocación puede restaurarse sin restore de backup).

### VIII. Validación dual — cliente + servidor

Toda operación de escritura tiene dos capas de validación:

1. **Frontend Blazor**: `EditForm` con `DataAnnotations` o validación manual con
   toasts. Su objetivo es UX — bloquear envíos inválidos antes del round-trip.
2. **Backend Application**: `FluentValidation` en el validator del Command, vía
   `ValidationBehavior`. Es la **fuente de verdad legal** — lo que el backend
   rechaza, el frontend debió haberlo bloqueado antes.

Reglas para mensajes:

- En español, claros y accionables ("El documento de identidad ya está
  registrado por otra persona", no "TaxId duplicate").
- Códigos de error con namespace (ej. `Person.TaxIdDuplicate`,
  `Loan.AmountExceedsLimit`).
- Los errores del backend se desempaquetan en el frontend vía
  `Notification.ShowErrorAsync(res, fallback)`. **NEVER** mostrar toast genérico
  tipo "Error 400" o "Algo salió mal".

**Rationale**: defense-in-depth (un cliente malicioso puede saltarse la
validación frontend) y mejor UX (no esperar al servidor para errores triviales).

### IX. Errores visibles, nunca silenciados

El patrón `try { ... } catch { _items = []; }` (o equivalentes que oculten la
excepción sin registrar ni notificar) está **PROHIBIDO** en código nuevo.

Toda excepción **MUST**:

1. Loguearse mediante Serilog con contexto suficiente (tenant, usuario,
   operación, parámetros relevantes — sin PII innecesaria).
2. Mostrarse al usuario con mensaje accionable
   (`Notification.ErrorAsync(ex.Message)` o equivalente).
3. Dejar el sistema en estado conocido (sin colecciones a medio poblar, sin
   formularios en estado intermedio).

Única excepción aceptable: `TaskCanceledException` proveniente de un debounce
controlado (puede ignorarse silenciosamente — es flujo normal).

**Rationale**: los errores silenciados causan bugs invisibles que cuestan días
diagnosticar — el incidente histórico del helper paginado ("no veo registros"
sin error visible) es la lección aprendida.

### X. Trazabilidad regulatoria financiera (SIPLA / SARLAFT)

Toda operación monetaria, alta/baja de asociado, modificación de salario,
exoneración de SIPLA y registro de beneficiario final **MUST** quedar registrada
en MongoDB de auditoría vía `AuditBehavior`, con:

- `Timestamp` en UTC.
- `UserId` y `Username` del actor.
- `TenantId` (cooperativa).
- Tipo de operación (Command type).
- Entidad afectada (tipo + `PublicId`).
- Valores antes/después (diff de los campos modificados).
- IP de origen y User-Agent.

Retención TTL **mínima de 5 años** por norma SARLAFT (la colección de auditoría
configura el TTL en consecuencia).

**NEVER** comandos que escriban datos sensibles fuera del pipeline MediatR — eso
saltaría el `AuditBehavior` y perdería la traza.

**Rationale**: compliance con la Superintendencia de la Economía Solidaria de
Colombia y con SARLAFT; la auditoría es la única defensa frente a un
requerimiento regulatorio posterior.

### XI. Inmutabilidad de movimientos contables

Las transacciones contables ya asentadas son inmutables:

- `ACC_JournalEntries`
- `ACC_AccountBalances`
- `LND_LoanTransactions`
- `PAY_PayrollTransactions`

Reglas:

- **NEVER** editar ni borrar (ni soft, ni hard) un movimiento contable asentado
  como flujo de usuario.
- Para corregir un error → asentar un **movimiento reverso** con referencia al
  original (`ReversesEntryId` / `ReversesTransactionId`). Saldos y reportes
  reflejan siempre la suma neta.
- El soft-delete de estas tablas solo se permite por **mantenimiento técnico
  autorizado** (script de recuperación documentado, ejecutado por administrador
  con justificación escrita), **NEVER** como flujo de usuario o de aplicación.

**Rationale**: trazabilidad fiscal y auditoría externa; la contabilidad no
admite "cambiar de opinión" — el principio universal de partida doble exige que
todo asiento quede para la historia.

### XII. Migraciones idempotentes y reversibles

Toda migración SQL ubicada en `database/migration/` **MUST**:

1. Ser **idempotente** — ejecutable múltiples veces sin error:
   `IF NOT EXISTS`, `IF EXISTS`, `MERGE`, comprobaciones previas.
2. Estar **documentada** con header que indique contexto, problema que resuelve
   y modo de ejecución.
3. Ser **reversible** o declararse explícitamente irreversible. Las migraciones
   destructivas **MUST** declarar que requieren backup previo.
4. Estar **numerada secuencialmente** (`13_X.sql`, `13b_Y.sql` para
   complementarias dentro del mismo lote).
5. **NEVER** mezclar DDL con datos — schema (`database/schema/`) y seeds
   (`database/seed/`) son archivos separados; migración de datos
   (`database/migration/`) tampoco mezcla DDL con DML en el mismo archivo si
   ello impide la idempotencia.

Antes de ejecutar migraciones destructivas en BD productiva: **backup
completo + revisión de un segundo desarrollador**, ambos documentados.

**Rationale**: las migraciones 11, 12, 13a, 13b, 13c demostraron en producción
el valor de la idempotencia — un script idempotente se puede reintentar tras
un fallo parcial sin temor a duplicar o corromper datos.

## Estándares Técnicos Adicionales

Convenciones operativas vinculantes (no son principios; un cambio aquí no exige
bump MAJOR pero sí PR y revisión):

- **Entities**: PascalCase singular (`Person`, `Employee`, `JournalEntry`).
- **Tablas SQL**: prefijo de módulo: `COR_`, `ACC_`, `LND_`, `PAY_`, `INV_`,
  `CDT_`, `DEB_`, `RCD_` (Recaudo), `TES_` (Tesorería), `TRN_` (Transporte, enmienda
  v2.0.2), `CDG_` (canal digital, enmienda v2.1.0), `SEC_`, `AUD_`, `WEB_`, `ADM_`. `TRS_` queda
  sólo para lo heredado de Tesorería hasta su retiro; ninguna tabla nueva lo usa (enmienda v2.0.1).
- **Endpoints REST**: `/api/{module}/{plural-kebab}`
  (ej. `/api/core/people`, `/api/payroll/employees`).
- **Commands / Queries**: verbo en infinitivo + entidad
  (`RegisterEmployeeCommand`, `ListEmployeesQuery`, `GetPersonByPublicIdQuery`).
- **DTOs**: sufijo `Dto`, `record` con `init` properties.
- **Razor pages**: español si UI de usuario final; inglés si pantalla de
  administración o herramienta interna.
- **FKs en DTOs**: salida expone `PublicId`; entrada recibe `PublicId` y el
  handler lo resuelve a `Id` interno.
- **Buscador de personas**: usar siempre `<PersonSearchPicker>` (componente
  compartido); **NEVER** reinventar buscadores ad-hoc.
- **Anti doble-click**: flag `_saving` en cada formulario de escritura.
- **Seguridad**: toda ruta endpoint **MUST** declarar
  `.RequireAuthorization(...)`. HTTPS obligatorio. Passwords almacenadas con
  BCrypt cost ≥ 11.
- **Tests**:
  - `Domain.Tests` — pruebas unitarias puras de Domain.
  - `Application.Tests` — validators y handlers con NSubstitute.
  - `API.IntegrationTests` — endpoints contra BD efímera.
  - `Architecture.Tests` — ArchUnitNET valida el Principio II.

## Sistemas satélite

Un **sistema satélite** es un servicio que vive en el mismo repositorio y el mismo
clúster que el ERP pero fuera de su arquitectura en capas, con su propio lenguaje,
su propia base y su propio ciclo de despliegue. Hoy hay uno: el **canal digital del
asociado** (`canal/`, feature 021), en Go, con interfaz React y una envoltura MAUI
HybridWebView para las tiendas. Crear otro exige una spec que lo justifique y una
enmienda que lo nombre aquí.

Reglas vinculantes para todo satélite:

1. **NEVER** abre una conexión a la base de una cooperativa, a la base
   administrativa, a su Mongo ni a su Redis. Todo lo que necesita del ERP lo pide
   por una API de servicio del ERP, versionada, y todo lo que cambia en el ERP lo
   pide por esa API. El ERP sigue siendo el **único** que escribe en sus libros, y
   lo hace por sus propios comandos MediatR, con su `AuditBehavior` (Principios III
   y X intactos dentro del ERP).
2. Toda llamada entre el satélite y el ERP va autenticada en **ambos sentidos** con
   un token de servicio firmado, de vida corta y con identificador único que no se
   acepta dos veces; la cooperativa viaja en la ruta y en el token, y el ERP la
   resuelve igual que para un usuario (Principio IV: nunca sin cooperativa).
3. Toda escritura que el satélite pide al ERP es **idempotente** por una llave de
   negocio del satélite: repetirla no cambia nada y devuelve el mismo resultado.
4. El satélite guarda de una cooperativa sólo lo indispensable para operar
   —identificador público de la persona, documento, estado de habilitación— y
   **NEVER** saldos, movimientos ni datos contables. Lo que guarda de una persona en
   una cooperativa no se le muestra a otra.
   Lo que una persona **anota por su cuenta** sobre su propio dinero (feature 039,
   «Mis finanzas») no es dato de ninguna cooperativa: puede guardarse en el satélite,
   ligado sólo a su cuenta. **NEVER** se le muestra a una cooperativa, ni se envía al
   ERP, ni se cruza con lo que una cooperativa tiene de esa persona, ni se usa para
   dirigirle publicidad, ni se escribe en logs o en la auditoría.
5. Hacia afuera viaja sólo el `PublicId` del ERP (Principio VI). Los identificadores
   propios del satélite también son opacos (UUID).
6. El satélite cumple, con sus propios medios, la **intención** de los Principios
   VII a IX y XII: nada se borra físicamente en flujo de usuario (estados y fechas en
   lugar de DELETE), validación en cliente y en servidor con mensajes en español y
   códigos con espacio de nombres, ningún error silenciado (log estructurado con
   cooperativa, operación y correlación; sin PII innecesaria), y migraciones
   versionadas, reversibles o declaradas irreversibles. Las acciones de seguridad y
   de dinero quedan en su propia auditoría, sólo de anexar, con retención mínima de
   5 años.
   Hay dos excepciones a «nada se borra físicamente», y sólo sobre datos que la
   persona puso y que son suyos: (a) lo que anotó en «Mis finanzas» se borra cuando
   ella lo borra; (b) al pedir que se **elimine su cuenta**, sus datos personales y sus
   finanzas se suprimen en el plazo publicado, de máximo 30 días. La supresión **MUST**
   conservar los pagos, sus soportes, la auditoría de seguridad y de dinero y la
   constancia de los textos aceptados, ligados a una cuenta ya sin nombre, documento
   ni contacto, **MUST** quedar auditada sin decir qué contenía lo suprimido, y
   **NEVER** la puede pedir otra persona ni una cooperativa.
7. Credenciales y secretos de terceros (pasarelas, proveedores) se guardan
   **cifrados** con llave fuera de la base, nunca en el repositorio, nunca en logs,
   nunca devueltos completos por una API.
8. Claves de personas: hash adaptativo con costo equivalente o mayor que el del ERP
   (BCrypt ≥ 11).
9. Las pruebas del satélite viven con él (`canal/**/…_test.go`, pruebas del
   frontend) y el CI las corre en cada cambio de su carpeta; las pruebas de contrato
   con el ERP viven en ambos lados.

Lo que **no** cambia: los doce principios siguen rigiendo al ERP sin excepción. La
API de servicio que el ERP expone al satélite es código del ERP y cumple los doce.

## Flujo de Desarrollo y Compuertas de Calidad

- Toda feature significativa pasa por: Constitution check → `/speckit-specify`
  → `/speckit-plan` → `/speckit-tasks` → `/speckit-implement`.
- El `plan-template.md` incluye una sección Constitution Check con doce
  compuertas (una por principio); cualquier violación se documenta en
  `Complexity Tracking` con justificación o se rechaza el plan.
- En cada PR significativo el reviewer **MUST** verificar adhesión a los doce
  principios.
- Una violación deliberada de un principio requiere justificación explícita en
  la descripción del PR **Y** aprobación del líder técnico.

## Governance

**Procedimiento de enmienda**

- Las enmiendas se proponen vía issue con título
  `[Constitution] Propuesta: <resumen>`, incluyendo:
  1. Motivación (qué problema resuelve la enmienda).
  2. Impacto (qué código existente queda afectado).
  3. Plan de migración (cómo se actualiza lo existente).
- Se aprueban por consenso de **mínimo dos revisores**. Discrepancias se
  elevan al líder técnico, cuya decisión es definitiva.

**Versionado del documento (Semantic Versioning)**

- **MAJOR**: eliminación o redefinición de un principio que rompe código o
  invalida prácticas vigentes.
- **MINOR**: nuevo principio o expansión material de uno existente (nuevas
  reglas declarativas que añaden obligaciones).
- **PATCH**: clarificaciones, correcciones de redacción o errata, sin cambio
  semántico.

**Revisión de cumplimiento**

- En cada PR significativo el reviewer verifica adhesión a los doce principios
  (lista en la PR template).
- **Revisión trimestral** del estado de cumplimiento para detectar drift, a
  cargo del líder técnico, con informe breve en `docs/`.

**Relación con otros documentos**

- `CLAUDE.md` (raíz) describe el estado del proyecto y **MUST** referenciar
  esta constitución.
- `docs/INDICE-DOCUMENTACION.md` lista esta constitución como entrada de
  **Fase 0 — Fundamentos**.
- En caso de contradicción entre cualquier documento del repositorio y esta
  constitución, **gana esta constitución** hasta que sea formalmente
  enmendada por el procedimiento descrito arriba.

**Version**: 2.2.0 | **Ratified**: 2026-05-03 | **Last Amended**: 2026-12-22
