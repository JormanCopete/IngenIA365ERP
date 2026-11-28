# Alta de persona desde los módulos (feature 008; edición en la misma ficha, feature 029)

Cómo un módulo registra a una persona **y** su rol en un solo paso, cómo muestra una persona
que ya existe, y qué hay que hacer para sumar un módulo nuevo. Está hecho en Personas, Empleados,
Asociados y —desde la fase 2 (2026-10-30)— Vendedores; Proveedores, Clientes y Terceros siguen la
receta de rol marca en Compras, el POS y las líneas de comprobante.

## Las tres reglas

1. **La persona se escribe en un solo sitio.** Desde la interfaz sólo `PersonaDialog`
   (`Components/Personas`) y los compuestos «con persona» crean o editan una persona. Ningún
   módulo hace `PUT /api/core/people/{id}`. Con una persona **existente**, la ficha de rol
   (Asociados, Empleados, Vendedores) la deja corregir **ahí mismo** si se tiene `Core.People.Update`
   y guarda persona y rol en **un paso** (feature 029, 2026-11-28): `PUT /api/<módulo>/<rol>/{id}/with-person`
   y `POST /api/<módulo>/<rol>/for-person`, un comando, un `SaveChangesAsync`, un evento de auditoría,
   con las reglas de Personas (`EdicionDePersona`). Sin el permiso los campos se ven bloqueados con
   un aviso y el rol se guarda igual. Ya no hay «Editar datos de la persona» ni diálogo encima. La
   prueba de arquitectura `LaPersonaSeEscribeEnUnSoloSitio` lo vigila.
2. **Las banderas con ficha propia las escribe el servidor.** `IsEmployee`, `IsAssociate` e
   `IsSalesperson` son el reflejo de una fila viva en `PAY_Employees`, `COR_Associates` e
   `INV_Salespeople`; las enciende y apaga el handler que crea o retira esa fila
   (`RegisterEmployee*`, `TerminateEmployee`, `RegisterAssociate*`, `CreateSalesperson`,
   `DeleteSalesperson`). No están en `PersonInput`: un cliente que las mande no rompe nada, pero
   tampoco cambia nada. Las otras cinco (cliente, proveedor, asesor, tercero, recibe factura) son
   marcas y se editan en Personas.
3. **Toda ruta de personas, empleados, asociados y vendedores exige permiso** (`Core.People.*`,
   `Core.Associates.*`, `Payroll.Employees.*`, `Inventory.Salespeople.*`); sin él la API responde el
   404 indistinguible. Lo vigila `LosEndpointsProtegidosExigenPermiso`, que también exige los dos
   permisos en cada `with-person`. La
   interfaz oculta lo que el usuario no puede hacer con `PermissionGate` sobre
   `PermisosDelUsuario`, que pide los permisos una vez por cooperativa a
   `GET /api/admin/permissions/mine`.

## El flujo en una pantalla de módulo

```
«Nuevo X»  →  PersonSearchPicker (PermitirCrear si tiene Core.People.Create)
   ├─ elige existente → ficha del módulo abierta en la pestaña del rol; PersonaCampos EDITABLES
   │                    con Core.People.Update (si no, bloqueados con aviso) + pestañas del rol
   │                    → un «Guardar» → PUT …/{id}/with-person (o POST …/for-person si aún no tiene el rol)
   │                      con { person: { data, version }?, <rol>, <rol>Version } — person sólo si cambió
   │                      · 409 *.ChangedMeanwhile → recargar; 403 Person.UpdateNotAllowed sin el permiso
   └─ «Crear persona nueva con "…"» → diálogo del módulo: PersonaCampos EDITABLES + pestañas del rol
                        → un «Registrar» → POST /api/<modulo>/<rol>/with-person
                            · 422 Person.TaxIdDuplicate → «Usar esa persona» (GET /by-document?taxId=)
                            · 422 Person.TaxIdDeleted  → «Restaurar persona» (Core.People.Delete) o texto
```

Piezas, todas en `IngenIA365ERP.Shared`:

| Pieza | Qué hace |
|---|---|
| `Services/Core/PersonasClient` + `PersonasDtos` | Toda la conversación con `/api/core/people`: obtener, crear, actualizar, buscar (con `rol`), por documento, restaurar, altas con persona |
| `Services/Core/CatalogosDePersona` | Tipos de documento, persona, género, estado civil, nivel educativo, estado: **un solo sitio** |
| `Models/Personas/PersonaFormularioModelo` | El modelo del formulario: `Nuevo(documento)`, `DesdeDto`, `AInput()`, `Validar()`; derivadas de sólo lectura |
| `Models/Personas/PersonaEnFicha` | Feature 029: la persona dentro de una ficha de rol — `Editable`, `Correccion()` (sólo si cambió), `OtrosRoles`, `SeccionDelError` |
| `Components/Personas/AvisoDePersonaEnFicha` | Feature 029: el aviso sin permiso y el de otros roles de la persona |
| `Components/Personas/PersonaCampos` | Los campos de una sección (`Identificacion`, `Contacto`, `Demografia`, `DatosTributarios`, `Roles`) con `Deshabilitado` |
| `Components/Personas/PersonaFormulario` | Las cuatro secciones en una `SfTab` (lo usa el diálogo de Personas) |
| `Components/Personas/PersonaDialog` | Crear / editar una persona; duplicado → «Abrir esa persona»; eliminada → «Restaurar persona» |
| `Components/Shared/PersonSearchPicker` | El buscador: `PermitirCrear`, `OnCrearPersona`, `FiltroRol`, `TextoSinResultados`; detecta documentos de eliminadas |
| `Components/Shared/PermissionGate` | Oculta según `PermisosDelUsuario`; `MostrarAviso="true"` para una sección entera |

Por qué **`PersonaCampos` por sección** y no una pestaña completa: en Syncfusion un componente
hijo no puede emitir `TabItem` dentro del `TabItems` del padre de forma fiable, así que el módulo
arma su propia `SfTab` y pone una sección por pestaña.

## Receta para sumar un módulo con ficha propia

Hecha así en Vendedores (fase 2), que sirve de modelo junto con Asociados.

Servidor (Application → API):

1. La operación del rol que **no guarda**: valida, construye o restaura la fila con `Person = persona`
   y enciende la bandera (`AssociateRegistrar.PrepareAsync`, `RolDeVendedor.Asignar`).
2. El comando sobre persona existente (`RegisterAssociateCommand`, `CreateSalespersonCommand`) la usa.
3. El compuesto `Register<Rol>WithPersonCommand(PersonInput Person, <Rol>Input …, AutorizacionAlCrear?
   Authorization)` llama a `AltaConAutorizacion.GuardarAsync(persona, autorización, persona =>
   operación del rol, ct)`: **un** `SaveChangesAsync` y la colisión del documento ya traducida. Si el
   módulo exige `Idempotency-Key` (Inventario), el compuesto implementa `IOperacionIdempotente`.
4. `POST /api/<modulo>/<rol>/with-person` con `.AddEndpointFilter<ErrorEnvelopeFilter>()` y **dos**
   `RequirePermission` (el de crear el rol y `Core.People.Create`); sumar el caso a
   `Las_altas_con_persona_exigen_crear_la_persona_y_el_rol`.
4a. Feature 029, la edición en un paso: `Update<Rol>WithPersonCommand` y `Register<Rol>ForPersonCommand`
   con `CorreccionDePersona? Person` (y la versión del rol), que llaman al manejador del rol **directo**
   (inyectado como `IRequestHandler<…>`, no por `ISender`: un solo evento) dentro de
   `EdicionConPersona.GuardarAsync`; rutas `PUT …/{id}/with-person` y `POST …/for-person` con el permiso
   del rol (el de la persona lo comprueba `EdicionConPersona`). El detalle del rol devuelve `version`
   (`VersionDeRegistro`).

Cliente (`Shared`):

5. El método del cliente con su DTO (`PersonasClient.Registrar*ConPersonaAsync`, o el cliente del
   módulo si lleva clave de operación: `InventarioClient.RegistrarVendedorConPersonaAsync`).
6. En la pantalla: `PersonSearchPicker` con `PermitirCrear`/`OnCrearPersona`; `PersonaEnFicha`
   (`DeNueva`/`DeExistente(dto, puedeEditar)`); `AvisoDePersonaEnFicha`; `SfTab @bind-SelectedItem`
   con las **cuatro** secciones de persona en el orden de Personas (`Deshabilitado="@(!_persona.Editable)"`)
   seguidas de las pestañas del rol, abierta en el rol con persona existente; guardar manda
   `_persona.Correccion()` por la ruta `with-person`/`for-person` y lleva el error a su pestaña
   (`SeccionDelError`); `[SupplyParameterFromQuery(Name = "persona")]` para llegar desde Personas; el aviso
   `aviso-documento` con «Usar esa persona» / «Restaurar persona». `Vendedores.razor` es el modelo
   más corto.
7. En `Personas.razor` → `CalcularRolesRegistrablesAsync`: agregar el rol si tiene el permiso de
   crear, y en `RegistrarRolAsync` la ruta `…?persona={id}`. `PersonaCampos` ya pinta el distintivo
   y el botón «Registrar como …».

## Receta para un rol que es sólo una marca (Proveedores, Clientes, Terceros)

No hay compuesto ni pantalla maestra: la marca se guarda con la persona. El módulo abre
`PersonaDialog` con `RolSimpleInicial="supplier"` (`customer`, `advisor`, `thirdparty`, `invoice`) y
la casilla llega premarcada; al guardar, `OnGuardado(Guid)` devuelve la persona para seguir con lo
del módulo. Así lo hacen `SelectorDeProveedor` (Compras), `ClienteDelPos` (POS) y
`LineasDeComprobante` (tercero), y `Las_altas_de_un_rol_marca_llegan_con_la_marca` lo fija. Elegir
una persona **existente** no le pone la marca: es informativa y se edita en Personas.
`PersonSearchPicker` con `FiltroRol="supplier"` limita la búsqueda a quienes ya tienen la marca.

## Migrar un buscador ad-hoc

La lista `LaPersonaSeEscribeEnUnSoloSitio.BuscadoresAdHocHeredados` está vacía: los dos que
quedaban se fueron con el crédito heredado (013). La prueba cuenta como buscador toda pantalla que
llame a `/api/core/people/search`, `/by-document` o `/api/core/people?…` fuera de
`PersonSearchPicker`, `PersonasClient` y la grilla de Personas. Uno nuevo se cambia por
`<PersonSearchPicker OnPersonSelected="…" />`; el resultado `PersonSearchItem` trae las ocho
banderas y el `PublicId`.

## Casos que ya están resueltos y no hay que reinventar

- **Documento de una persona eliminada**: el índice único del documento no distingue eliminadas;
  la API responde `Person.TaxIdDeleted` y sólo quien tiene `Core.People.Delete` restaura
  (`POST /api/core/people/{id}/restore`, misma fila). Nunca se crea una segunda fila.
- **Reingreso de un empleado retirado**: ficha nueva; la retirada es historial;
  `GET /api/payroll/employees/by-person/{id}` devuelve sólo la viva y responde 404 si no hay.
- **Dos usuarios crean la misma persona a la vez**: el segundo recibe `Person.TaxIdDuplicate`
  con el nombre, no un 500 (el handler traduce la violación de `UK_COR_People_TaxId`).
- **Prerender del Web**: `PermisosDelUsuario` no pregunta sin sesión y el gate queda cerrado en
  silencio; sólo avisa si la API falla con sesión.

## Dónde mirar

- Especificación, plan y contratos: `specs/008-alta-persona-un-paso/` (`contracts/api.md` tiene
  cada ruta con su permiso y sus códigos de error).
- Pruebas que fijan las reglas: `Architecture.Tests/Principles/LaPersonaSeEscribeEnUnSoloSitio`,
  `LosEndpointsProtegidosExigenPermiso`; `Application.Tests/Core/People/*`;
  `API.IntegrationTests/Core/AltaDePersonaEnUnPasoTests` (recorre todo por HTTP).
