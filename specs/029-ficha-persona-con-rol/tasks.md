# Tareas — 029 Ficha de persona con rol homogénea

E2e una sola vez al final.

## Fase 1 — Servidor común
- [ ] T001 `EdicionDePersona` (aplicar sin guardar, sólo sella si cambió, revertir); `UpdatePersonCommandHandler` lo usa
- [ ] T002 `VersionDeRegistro` y `version` en el detalle de persona, asociado, empleado y vendedor
- [ ] T003 `EdicionConPersona` + `CorreccionDePersona` (permiso, versión, transacción, reversión, colisión)

## Fase 2 — Comandos y rutas por rol
- [ ] T010 Asociados: `UpdateAssociateWithPersonCommand`, `RegisterAssociateForPersonCommand`, rutas
- [ ] T011 Empleados: `UpdateEmployeeWithPersonCommand`, `RegisterEmployeeForPersonCommand`, rutas
- [ ] T012 Vendedores: `UpdateSalespersonWithPersonCommand`, `RegisterSalespersonForPersonCommand`, rutas (idempotentes)

## Fase 3 — Interfaz
- [ ] T020 `PersonaEnFicha` y `AvisoDePersonaEnFicha`; métodos nuevos de `PersonasClient`
- [ ] T021 RegistroAsociado: edición en la ficha, Datos tributarios, pestaña inicial, errores a su pestaña, sin `PersonaDialog`
- [ ] T022 Empleados: ídem
- [ ] T023 Vendedores: ídem

## Fase 4 — Pruebas y cierre
- [ ] T030 Arquitectura: ampliar `LaPersonaSeEscribeEnUnSoloSitio`
- [ ] T031 Pruebas de `PersonaEnFicha` (Shared.Tests)
- [ ] T032 Suites sin contenedores verdes
- [ ] T033 E2e en `AltaDePersonaEnUnPasoTests` (PostgreSQL y SQL Server)
- [ ] T034 Manual `docs/manual/alta-de-persona-desde-modulos.md` y CLAUDE.md
- [ ] T035 Recorrido a mano en web y MAUI (del dueño)
