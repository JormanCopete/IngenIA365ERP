# Tareas — 029 Ficha de persona con rol homogénea

E2e una sola vez al final.

## Fase 1 — Servidor común
- [x] T001 `EdicionDePersona` (aplicar sin guardar, sólo sella si cambió, revertir); `UpdatePersonCommandHandler` lo usa
- [x] T002 `VersionDeRegistro` y `version` en el detalle de persona, asociado, empleado y vendedor
- [x] T003 `EdicionConPersona` + `CorreccionDePersona` (permiso, versión, transacción, reversión, colisión)

## Fase 2 — Comandos y rutas por rol
- [x] T010 Asociados: `UpdateAssociateWithPersonCommand`, `RegisterAssociateForPersonCommand`, rutas
- [x] T011 Empleados: `UpdateEmployeeWithPersonCommand`, `RegisterEmployeeForPersonCommand`, rutas
- [x] T012 Vendedores: `UpdateSalespersonWithPersonCommand`, `RegisterSalespersonForPersonCommand`, rutas (idempotentes)

## Fase 3 — Interfaz
- [x] T020 `PersonaEnFicha` y `AvisoDePersonaEnFicha`; métodos nuevos de `PersonasClient`
- [x] T021 RegistroAsociado: edición en la ficha, Datos tributarios, pestaña inicial, errores a su pestaña, sin `PersonaDialog`
- [x] T022 Empleados: ídem
- [x] T023 Vendedores: ídem

## Fase 4 — Pruebas y cierre
- [x] T030 Arquitectura: ampliar `LaPersonaSeEscribeEnUnSoloSitio`
- [x] T031 Pruebas de `PersonaEnFicha` (Shared.Tests)
- [x] T032 Suites sin contenedores verdes
- [x] T033 E2e en `AltaDePersonaEnUnPasoTests` (PostgreSQL y SQL Server)
- [x] T034 Manual `docs/manual/alta-de-persona-desde-modulos.md` y CLAUDE.md
- [ ] T035 Recorrido a mano en web y MAUI (del dueño)
