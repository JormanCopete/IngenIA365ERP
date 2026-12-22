# Tasks: Cuenta365 — entrega M1

**Input**: [spec.md](spec.md), [plan.md](plan.md), [data-model.md](data-model.md), [contracts/opciones.md](contracts/opciones.md)

`[P]` = se puede hacer en paralelo. M2 a M6 tendrán sus tareas al empezar cada una.

## Fase 1 · Catálogo y tablas (ERP)

- [ ] T001 Catálogo, zonas, íconos y reglas de las opciones propias en `Domain/Channel/CatalogoDeOpciones.cs`
- [ ] T002 `ChannelOption` y su configuración; `DbSet` en `IApplicationDbContext`
- [ ] T003 `ChannelOptionAvailability` y `ChannelPlatformOption` en la base administrativa; `DbSet` en `IAdminDbContext`
- [ ] T004 Migraciones en par: `OpcionesDeCuenta365` (Application) y `OpcionesDeCuenta365Admin` (Admin); paridad

## Fase 2 · US2: la empresa y la plataforma deciden (ERP)

- [ ] T005 Requisitos de cada opción y lista resuelta (`Application/Channel/Options`)
- [ ] T006 `GetChannelOptionsQuery` y `SaveChannelOptionsCommand` con validador y auditoría de antes y después
- [ ] T007 Maestro: disponibilidad por empresa y opciones de las zonas pública y personal (`Application/Platform/ChannelOptions`)
- [ ] T008 `GET /tenants` con `options` y `logoVersion`; `GET /platform`; `GET /tenants/{t}/logo`
- [ ] T009 Rutas de administración y del maestro; permisos `Channel.Options.View` y `.Manage`; aviso al canal
- [ ] T010 [P] Pruebas de dominio, comandos, requisitos y lista resuelta

## Fase 3 · US2: el canal hace cumplir (Go)

- [ ] T011 `00008_opciones.sql`, consultas y sqlc; el cliente del ERP lee `options`, `logoVersion`, `/platform` y `/logo`
- [ ] T012 Sincronización de opciones, plataforma y logo; ERP anterior = las seis de hoy
- [ ] T013 `internal/opciones`: comprobación por ruta, páginas, zona pública y logo
- [ ] T014 `/me` con opciones, logo y la última entidad usada de primera (US1)
- [ ] T015 Rutas de conceptos, documentos, crédito y pagos con su opción
- [ ] T016 [P] Pruebas: apagada = 403 en cada ruta, herencia, orden, página, logo

## Fase 4 · US1, US2 y US12: la app y la web

- [ ] T017 Catálogo de pantallas, íconos y guarda de ruta en `src/opciones`
- [ ] T018 Zona pública, inicio de la entidad con opciones, barra de accesos rápidos y menú
- [ ] T019 Página informativa con Markdown seguro y aviso al salir a un enlace
- [ ] T020 Zona personal para quien no tiene entidades
- [ ] T021 Aviso de versión nueva y de falta de señal en toda la app
- [ ] T022 [P] Pruebas de Vitest y de Playwright

## Fase 5 · Marca

- [ ] T023 Nombre, ícono, colores y textos en la web, los correos y las notificaciones
- [ ] T024 Nombre, identificador e ícono en `canal/app`

## Fase 6 · Pantallas del ERP

- [ ] T025 `/canal/opciones` con el kit
- [ ] T026 `/saas/cuenta365` (maestro) con el kit
- [ ] T027 Menú, `MapaDelMenu.g.cs` y permisos

## Fase 7 · Cierre

- [ ] T028 Historia, manual, `canal/README.md` y guías de operación
- [ ] T029 Suites sin contenedores del ERP; `go test`, `vitest`, `lint` y `build` del canal
- [ ] T030 Integración del canal (Docker), una vez
- [ ] T031 PR hacia `develop`, sin integrar, y demostración al dueño
