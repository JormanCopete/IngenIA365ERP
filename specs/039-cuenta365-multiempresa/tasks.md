# Tasks: Cuenta365 — entrega M1

**Input**: [spec.md](spec.md), [plan.md](plan.md), [data-model.md](data-model.md), [contracts/opciones.md](contracts/opciones.md)

`[P]` = se puede hacer en paralelo. M2 a M6 tendrán sus tareas al empezar cada una.

## Fase 1 · Catálogo y tablas (ERP)

- [x] T001 Catálogo, zonas, íconos y reglas de las opciones propias en `Domain/Platform/CatalogoDeOpciones.cs`
- [x] T002 `ChannelOption` y su configuración; `DbSet` en `IApplicationDbContext`
- [x] T003 `ChannelOptionAvailability` y `ChannelPlatformOption` en la base administrativa; `DbSet` en `IAdminDbContext`
- [x] T004 Migraciones en par: `OpcionesDeCuenta365` (Application) y `OpcionesDeCuenta365Admin` (Admin); paridad

## Fase 2 · US2: la empresa y la plataforma deciden (ERP)

- [x] T005 Requisitos de cada opción y lista resuelta (`Application/Channel/Options`)
- [x] T006 `GetChannelOptionsQuery` y `SaveChannelOptionsCommand` con validador y auditoría de antes y después
- [x] T007 Maestro: disponibilidad por empresa y opciones de las zonas pública y personal (`Application/Platform/ChannelOptions`)
- [x] T008 `GET /tenants` con `options` y `logoVersion`; `GET /platform`; `GET /tenants/{t}/logo`
- [x] T009 Rutas de administración y del maestro; permisos `Channel.Options.View` y `.Manage`; aviso al canal
- [x] T010 [P] Pruebas de dominio, comandos, requisitos y lista resuelta

## Fase 3 · US2: el canal hace cumplir (Go)

- [x] T011 `00008_opciones.sql`, consultas y sqlc; el cliente del ERP lee `options`, `logoVersion`, `/platform` y `/logo`
- [x] T012 Sincronización de opciones, plataforma y logo; ERP anterior = las seis de hoy
- [x] T013 `internal/opciones`: comprobación por ruta, páginas, zona pública y logo
- [x] T014 `/me` con opciones, logo y la última entidad usada de primera (US1)
- [x] T015 Rutas de conceptos, documentos, crédito y pagos con su opción
- [x] T016 [P] Pruebas: apagada = 403 en cada ruta, herencia, orden, página, logo

## Fase 4 · US1, US2 y US12: la app y la web

- [x] T017 Catálogo de pantallas, íconos y guarda de ruta en `src/opciones`
- [x] T018 Zona pública, inicio de la entidad con opciones, barra de accesos rápidos y menú
- [x] T019 Página informativa con Markdown seguro y aviso al salir a un enlace
- [x] T020 Zona personal para quien no tiene entidades
- [x] T021 Aviso de versión nueva y de falta de señal en toda la app
- [x] T022 [P] Pruebas de Vitest y de Playwright

## Fase 5 · Marca

- [x] T023 Nombre, ícono, colores y textos en la web, los correos y las notificaciones
- [x] T024 Nombre, identificador e ícono en `canal/app`

## Fase 6 · Pantallas del ERP

- [x] T025 `/canal/opciones` con el kit
- [x] T026 `/saas/cuenta365` (maestro) con el kit
- [x] T027 Menú, `MapaDelMenu.g.cs` y permisos

## Fase 7 · Cierre

- [x] T028 Historia, manual, `canal/README.md` y guías de operación
- [x] T029 Suites sin contenedores del ERP; `go test`, `vitest`, `lint` y `build` del canal
- [x] T030 Integración del canal (Docker), una vez
- [x] T031 PR hacia `develop`, sin integrar (<https://github.com/JormanCopete/IngenIA365ERP/pull/602>)

# M2 · Cuenta personal y Mis finanzas

Contratos en [contracts/cuenta-y-finanzas.md](contracts/cuenta-y-finanzas.md); decisiones R10 a R17.

## Fase 1 · Reglas

- [x] T032 Enmienda 2.2.0 de la constitución (reglas 4 y 6), pendiente del visto bueno del dueño en el PR
- [x] T033 Research, modelo de datos y contratos de M2

## Fase 2 · ERP

- [x] T034 Opción de la plataforma `finances`: `Code`, tipo `System`, comandos y validación
- [x] T035 `ADM_ChannelPlatformLegalTexts`: entidad, publicar, listar, `GET /platform`; migración Admin en par
- [x] T036 `/saas/cuenta365`: agregar «Mis finanzas» y publicar los textos legales
- [x] T037 [P] Pruebas de dominio, comandos y contrato de servicio

## Fase 3 · Canal: la cuenta

- [x] T038 `00009_cuenta_personal.sql`, consultas, espejo de los textos y variables
- [x] T039 Cuenta sin documento e ingreso y recuperación con correo
- [x] T040 Registro gratuito
- [x] T041 Sesión con nivel personal, `unlock` y `PUT /session/personal`
- [x] T042 Textos de la plataforma y mayoría de edad
- [x] T043 Ligar documento y unir cuentas
- [x] T044 Eliminar, recuperar y trabajo de supresión
- [x] T045 [P] Pruebas: respuestas iguales, documento ajeno, sesión que no sube, supresión

## Fase 4 · Canal: Mis finanzas

- [x] T046 `00010_finanzas.sql` y consultas
- [x] T047 Catálogo, movimientos, resumen y presupuestos con aviso único
- [x] T048 Recurrentes y su trabajo de cada hora
- [x] T049 Exportar a hoja de cálculo
- [x] T050 [P] Pruebas: cifras a mano, fechas, aislamiento entre cuentas, repetición

## Fase 5 · Web y app

- [ ] T051 Registro e ingreso con correo; pedir la clave al pasar a la empresa
- [ ] T052 Mis finanzas: tablero, movimientos, cuentas, categorías, presupuestos y recurrentes
- [ ] T053 Perfil: correo para ingresar, ligar documento, unir, mantener abierta y eliminar; `/cuenta/eliminar`
- [ ] T054 App: la sesión personal en el almacén seguro con biometría
- [ ] T055 [P] Vitest y Playwright

## Fase 6 · Cierre

- [ ] T056 Historia, manual, `canal/README.md` y quickstart
- [ ] T057 Suites del ERP y del canal; integración una vez
- [ ] T058 Demostración al dueño y PR, si lo autoriza
