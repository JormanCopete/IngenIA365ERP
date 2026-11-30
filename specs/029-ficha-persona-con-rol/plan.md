# Plan — 029 Ficha de persona con rol homogénea

**Rama**: `029-ficha-persona-con-rol` · **Spec**: [spec.md](spec.md) · **Fecha**: 2026-11-28

## Resumen

Las fichas de Asociados, Empleados y Vendedores pasan a editar la persona en la misma ficha y a guardarla con el rol en **un comando**.
No hay migración. Se agregan, por rol, dos operaciones «con corrección de persona» (editar el rol y registrar el rol de una persona
existente) que reutilizan, sin copiarlas, las reglas de `UpdatePersonCommand` y los manejadores del rol.

## Contexto técnico

- .NET 10, Minimal APIs (Carter), MediatR, EF Core (PostgreSQL y SQL Server), Blazor (Shared) con Syncfusion.
- Reglas que se respetan: la persona se escribe por un solo camino (feature 008, `LaPersonaSeEscribeEnUnSoloSitio`); un comando = un
  evento de auditoría (`AuditBehavior`); los comandos de Inventario llevan `Idempotency-Key` (`LosComandosDeInventarioLlevanClave`);
  `IndicadorDeCarga` en toda pantalla modificada.

## Diseño

### Servidor

1. **`EdicionDePersona`** (nuevo, `Application/Core/People/Services`): el cuerpo de `UpdatePersonCommandHandler` sin el guardado.
   `AplicarAsync(Person, PersonInput, ct) → Result` valida documento, colisión y ciudad, asigna los campos y **sólo sella
   `UpdatedAt`/`UpdatedBy` si algo cambió** (FR-004; lo pregunta al `ChangeTracker`). `Revertir(Person)` deshace lo asignado.
   `UpdatePersonCommandHandler` pasa a usarlo: comportamiento igual.
2. **`VersionDeRegistro`** (nuevo, `Application/Common`): el sello de concurrencia de una fila, `(UpdatedAt ?? CreatedAt).Ticks` en texto.
   Las consultas de detalle de persona, asociado, empleado y vendedor lo devuelven en `version` (campo nuevo, opcional).
3. **`EdicionConPersona`** (nuevo, `Application/Core/People/Services`): el coordinador común.
   `GuardarAsync(personaId, CorreccionDePersona?, Func<Task<Result>> guardarRol, ct)`:
   - sin corrección, sólo corre el rol;
   - con corrección: exige `Core.People.Update` (`ICurrentUserPermissions`; el maestro pasa) → `Person.UpdateNotAllowed`;
     compara la versión leída → `Person.ChangedMeanwhile`; aplica con `EdicionDePersona`;
   - corre el manejador del rol **dentro de `TransaccionExplicita`**: su único `SaveChangesAsync` guarda persona y rol juntos;
   - si el rol falla, revierte la persona; una colisión de documento en el guardado se traduce como en Personas.
4. **Comandos compuestos**, uno por operación y rol, que llaman al manejador del rol **directo** (sin `ISender`: un solo evento de
   auditoría, FR-003) y validan el rol con su validador:
   - `UpdateAssociateWithPersonCommand`, `RegisterAssociateForPersonCommand` (Asociados);
   - `UpdateEmployeeWithPersonCommand`, `RegisterEmployeeForPersonCommand` (Nómina);
   - `UpdateSalespersonWithPersonCommand`, `RegisterSalespersonForPersonCommand` (Inventario, con clave de idempotencia).
   Cada uno lleva `RoleVersion` (opcional) y rechaza `…ChangedMeanwhile` si el rol cambió.
5. **Rutas** (6): `PUT /api/core/associates/{id}/with-person`, `POST /api/core/associates/for-person`, y lo mismo bajo
   `/api/payroll/employees` y `/api/inventory/salespeople`. Permiso del rol (Update o Create); el de la persona lo decide el handler
   sólo si viene corrección. Ver [contracts/api.md](contracts/api.md).

### Interfaz

5. **`PersonaEnFicha`** (nuevo, `Shared/Models/Personas`): el estado de la persona dentro de una ficha de rol: modelo, si es nueva, si
   se puede editar, versión y huella original; `Correccion()` devuelve la corrección sólo si se puede editar y algo cambió;
   `OtrosRoles(rol)` y `SeccionDelError(código, mensaje)` (FR-009).
6. **`AvisoDePersonaEnFicha.razor`** (nuevo, `Components/Personas`): el aviso sin permiso (FR-005) y el de otros roles (FR-011).
7. **Las tres páginas**: quitan el bloque «Editar datos de la persona» y su `PersonaDialog`; `Deshabilitado="@(!_persona.Editable)"`;
   suman la pestaña **Datos tributarios**; `SfTab` con `SelectedItem` (abre en el rol al editar, en Identificación con persona nueva);
   guardar llama a `PersonasClient` (métodos nuevos) con la corrección; un error de persona lleva a su pestaña; el aviso de versión
   ofrece recargar.
8. **`PersonasClient`**: seis métodos nuevos (la persona sigue escribiéndose sólo desde `PersonaDialog` y `PersonasClient`).

### Pruebas

- Arquitectura (`LaPersonaSeEscribeEnUnSoloSitio`): las tres fichas no abren `PersonaDialog` para editar, muestran las cuatro secciones
  de persona y guardan por `PersonasClient` (FR-006, FR-013, SC-002).
- Aplicación: `PersonaEnFicha` (Shared.Tests) y `VersionDeRegistro`.
- E2e (`AltaDePersonaEnUnPasoTests`, al final): editar persona y rol en un paso, sin cambio no toca la persona, sin permiso 404/rechazo,
  error del rol no guarda la persona, versión vieja rechazada.

## Constitución

Sin migración ni datos; no toca contabilidad ni identidad central. Principio V (un solo sitio) se refuerza; Principio X (auditoría):
un evento por guardado. Sin conflictos.

## Fuera de alcance

El detalle del empleado en Nómina; las altas al vuelo (siguen con `PersonaDialog`).
