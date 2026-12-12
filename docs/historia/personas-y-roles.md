# Personas y roles

> Historia movida **tal cual** desde `CLAUDE.md` el 2026-12-12 (feature 036, etapa 2): el texto es el que tenía la guía raíz,
> con sus fechas y su estado de entonces. Sólo son nuevos este aviso y los títulos. Índice: [README.md](README.md).

## Personas y roles (features 008 y 029)

- **Personas y roles (feature 008, 2026-09-13)**: la persona se escribe desde la interfaz en
  **un solo sitio**, `Components/Personas/PersonaDialog` sobre `PersonasClient`; Empleados y
  Asociados muestran a la persona existente **de sólo lectura** («Editar datos de la persona»
  abre ese diálogo) y con persona nueva registran persona y rol en **un paso**
  (`POST /api/payroll/employees/with-person`, `/api/core/associates/with-person`: un comando, un
  `SaveChangesAsync`, un evento de auditoría). Las banderas `IsEmployee/IsAssociate/IsSalesperson`
  **no están en el contrato** (`PersonInput`): las escribe sólo el handler que crea o retira la
  fila hija; hasta esa fecha `UpdatePersonCommand` sobrescribía las ocho y registrar un empleado
  apagaba «Asociado». Las otras cinco se editan en Personas. El documento es único **incluso
  frente a eliminadas**: `Person.TaxIdDeleted` y `POST /api/core/people/{id}/restore` (misma fila,
  permiso `Core.People.Delete`); una carrera entre dos usuarios se traduce a `Person.TaxIdDuplicate`.
  El **reingreso** de un empleado retirado es una **ficha nueva** (`UK_PAY_Employees_PersonId`
  filtrado a fichas vivas; `by-person` devuelve sólo la viva). `/api/core/people`, `/associates` y
  `/payroll/employees` exigen `Core.People.*`, `Core.Associates.*`, `Payroll.Employees.*`
  (Operador crea y edita; eliminar/restaurar y terminar contrato son del administrador; todo rol
  existente conserva la lectura); el cliente los conoce por `GET /api/admin/permissions/mine`
  (`PermisosDelUsuario`) y `PermissionGate` vive en `Shared` —antes estaba en `Web.Client`,
  `Shared` no lo veía y era inerte—. `GET /api/core/people/{id}` devuelve la persona **completa**:
  antes faltaban 13 campos y editar en Personas los borraba. **Fase 2 (2026-10-30)**: Vendedores
  también en un paso (`POST /api/inventory/salespeople/with-person`, con `Idempotency-Key`); Proveedores,
  Clientes y Terceros son **marcas sin pantalla maestra** y su alta desde Compras, el POS y las líneas de
  comprobante abre `PersonaDialog` con `RolSimpleInicial` (antes Compras y el POS creaban la persona sin
  la marca); elegir una existente no la marca. No queda ningún buscador ad-hoc. Receta:
  `docs/manual/alta-de-persona-desde-modulos.md`. Lo fijan `LaPersonaSeEscribeEnUnSoloSitio`,
  `LosEndpointsProtegidosExigenPermiso` y la e2e `AltaDePersonaEnUnPasoTests`.
  De paso: `PAY_Employees.TerminationCause` era el `varchar(4)` del código SOLIDO y la pantalla lo
  pedía como texto libre (500 con cualquier motivo real); pasó a 120 con validador
  (`MotivoDeRetiroComoTexto`).
  **Feature 029 (2026-11-28, rama `029-ficha-persona-con-rol`, sin merge)**: Asociados, Empleados y Vendedores corrigen la persona
  **en la misma ficha** (con `Core.People.Update`; sin él, campos bloqueados con aviso) y guardan persona y rol en **un paso**
  (`PUT …/{id}/with-person`, `POST …/for-person`: un comando que llama al manejador del rol directo dentro de `EdicionConPersona`, un
  `SaveChangesAsync`, un evento). Las reglas de editar persona viven en `EdicionDePersona` (las usa también `UpdatePersonCommand`), que
  no sella `UpdatedAt` si nada cambió. Las lecturas devuelven `version` (`VersionDeRegistro`) y una versión vieja responde 409
  `*.ChangedMeanwhile`. Las cuatro secciones de persona (con Datos tributarios) van primero en las tres fichas, que abren en la pestaña
  del rol al editar. Sin migración.

## Reingreso del asociado

- **Reingreso del asociado (2026-12-09, pedido del dueño)**: «Reingresar…» en la pestaña Afiliación de Asociados › Registro
  (`POST /api/core/associates/{id}/rejoin`, `Core.Associates.Rejoin`, sólo el administrador, con motivo y `Idempotency-Key`). Deja `Status = "A"`
  con `RejoinDate` y **conserva** `WithdrawalDate`; sacar de «Retirado» editando la ficha o por plantilla responde `Associate.UseRejoin`. En la
  misma transacción Cartera, por el puerto `IReingresoEnCartera`, desiste el retiro radicado o aprobado sin liquidar, levanta el bloqueo
  `AssociateWithdrawal` y avisa si no hay cuenta de aportes (no la abre); un retiro liquidado o por rehacer lo impide
  (`Lending.MembershipWithdrawal.SettledBlocksRejoin`). **«Retirado» es una sola regla**, la de la ficha (`Associate.RetiradoEn`, y
  `RetiradoPorFechasEn` para cortes pasados), que leen originación, ventas a crédito, cargos masivos, Transporte, el ciclo diario, la pérdida
  esperada y la carga de captaciones. La antigüedad del reingresado la decide `Originacion.AntiguedadAlReingresar` (`Reinicia` de fábrica,
  `SumaPeriodos`). Sin migración. Receta: `docs/manual/reingreso-del-asociado.md`.
