# 029 — Ficha de persona con rol homogénea

**Rama**: `029-ficha-persona-con-rol` · **Creada**: 2026-11-28 · **Estado**: borrador con las decisiones del dueño del 2026-11-28
**Base**: la 008 (alta de persona en un paso; la persona se escribe en un solo sitio) y su fase 2 (Vendedores en un paso).

**Entrada** (pedido del dueño, 2026-11-28): en Asociados, al abrir un asociado para editarlo, la ficha muestra «Guardar cambios» pero no deja
digitar los datos de la persona; hay que pulsar «Editar datos de la persona» para hacerlo. El proceso es confuso. Que Asociados, Personas,
Empleados y las demás opciones que crean personas se comporten igual. Decisiones: editar en la misma ficha, incluir Vendedores e incluir los
datos tributarios en el alta desde las tres fichas de rol.

## Problema

Asociados, Empleados y Vendedores arman su ficha con las pestañas de la persona (Identificación, Contacto, Demografía) y después las del rol.
Con una persona ya registrada:

- Las pestañas de la persona quedan **bloqueadas**, y la ficha **abre justamente en Identificación**, la bloqueada.
- «Guardar cambios» guarda **sólo el rol**, aunque lo que se ve son los datos de la persona.
- Para corregir un apellido hay que abrir **otra ventana encima** («Editar datos de la persona»), guardar ahí y volver.
- Las tres fichas **no piden los datos tributarios** que sí pide Personas: una persona dada de alta desde Asociados queda sin ellos.

Personas, en cambio, edita todo en su propia ventana. El resultado son dos formas de editar a la misma persona según por dónde se entre.

## Principio

- **Una ficha, un botón.** Lo que se ve se edita ahí mismo (si se tiene el permiso) y un solo «Guardar cambios» guarda persona y rol juntos.
- **La persona sigue escribiéndose por un solo camino.** La ficha de rol no inventa otra forma de guardar personas: usa la misma regla y las
  mismas validaciones que Personas, en la misma operación que el rol.
- **Todo o nada.** Si falla el rol, no queda la persona cambiada a medias, ni al revés.
- **Las mismas pestañas de persona en las cuatro pantallas**: Identificación, Contacto, Demografía y Datos tributarios.

## Escenarios de usuario y pruebas *(obligatorio)*

### HU1 — Editar un asociado y su persona en la misma ficha (P1)

Un funcionario abre un asociado desde la lista de Asociados, corrige el segundo apellido en Identificación y la tasa de aporte en Afiliación, y
pulsa «Guardar cambios». Las dos cosas quedan guardadas.

**Por qué primero**: es el pedido; hoy obliga a dos ventanas y dos guardados.

**Prueba independiente**: con un usuario con permiso de editar personas y asociados, abrir un asociado, cambiar un dato de cada lado y guardar
una vez; al reabrir, los dos cambios están.

**Escenarios de aceptación**:

1. **Dado** un asociado existente y un usuario que puede editar personas, **cuando** abre su ficha, **entonces** abre en la pestaña
   «Afiliación» y las pestañas de la persona se pueden digitar.
2. **Dado** cambios en la persona y en la afiliación, **cuando** pulsa «Guardar cambios», **entonces** se guardan los dos en una sola operación
   y queda un solo registro en la auditoría que dice qué cambió de cada uno.
3. **Dado** un dato de la persona inválido (por ejemplo, documento ya usado por otra persona), **cuando** pulsa «Guardar cambios», **entonces**
   no se guarda nada, se dice qué campo está mal y la ficha va a la pestaña de ese campo.
4. **Dado** un dato del rol inválido, **cuando** pulsa «Guardar cambios», **entonces** tampoco se guarda la persona.
5. **Dado** que sólo cambió el rol, **cuando** guarda, **entonces** la persona no se toca (no se registra un cambio vacío de la persona).

---

### HU2 — Lo mismo en Empleados y Vendedores (P1)

**Por qué**: el mismo patrón confunde igual en las tres fichas de rol.

**Escenarios de aceptación**:

1. **Dado** un empleado existente, **cuando** se abre su ficha, **entonces** abre en «Datos laborales», la persona se edita ahí mismo y un solo
   «Guardar cambios» guarda las dos cosas.
2. **Dado** un vendedor existente, **cuando** se abre su ficha, **entonces** abre en «Vendedor» y se comporta igual.

---

### HU3 — Sin permiso de editar personas (P1)

**Por qué**: hoy el bloqueo es mudo; quien no tiene permiso no sabe por qué no puede digitar.

**Escenarios de aceptación**:

1. **Dado** un usuario que puede editar asociados pero no personas, **cuando** abre un asociado, **entonces** las pestañas de la persona se ven
   bloqueadas con el aviso «No tienes permiso para editar los datos de la persona; los cambios del asociado sí se guardan» y puede guardar la
   afiliación.
2. **Dado** ese mismo usuario, **cuando** intenta guardar cambios de la persona por otra vía, **entonces** el sistema los rechaza.

---

### HU4 — Alta con las mismas pestañas que Personas (P2)

**Por qué**: hoy una persona dada de alta desde Asociados, Empleados o Vendedores queda sin datos tributarios.

**Escenarios de aceptación**:

1. **Dado** «Nuevo asociado» con una persona nueva, **cuando** se abre la ficha, **entonces** abre en Identificación y muestra Identificación,
   Contacto, Demografía y Datos tributarios, seguidas de las pestañas del asociado.
2. **Dado** el alta completa, **cuando** pulsa «Registrar», **entonces** persona (con sus datos tributarios) y rol quedan en un paso, como hoy.
3. **Dado** «Nuevo asociado» con una persona que ya existe, **cuando** se elige, **entonces** la ficha se comporta como la de edición (HU1):
   abre en la pestaña del rol y la persona se puede corregir en el mismo paso.

---

### HU5 — Una sola forma de ver la persona (P2)

**Escenarios de aceptación**:

1. **Dado** las fichas de Asociados, Empleados y Vendedores, **entonces** ya no aparece el botón «Editar datos de la persona» ni se abre otra
   ventana encima.
2. **Dado** las pantallas que crean una persona al vuelo (caja, punto de venta, vehículos, conductores, solicitud de crédito, cuentas de ahorro,
   comprobante, entidades de nómina, bancos, exógena), **entonces** siguen con la ventana de Personas, sin cambios de flujo.
3. **Dado** las cuatro pantallas (Personas, Asociados, Empleados, Vendedores), **entonces** las pestañas de la persona tienen los mismos
   nombres, el mismo orden, los mismos campos obligatorios y los mismos mensajes de validación.

### Casos límite

- **Dos personas editando a la vez**: si otro usuario cambió la persona o el rol desde que se abrió la ficha, guardar avisa y pide recargar; no
  pisa en silencio el cambio del otro.
- **Documento duplicado o de una persona eliminada**: los mismos mensajes que da hoy Personas (incluida la opción de restaurar en el alta).
- **Persona compartida por varios roles** (asociado y empleado a la vez): corregirla desde Asociados la corrige para todos sus roles, como hoy
  desde Personas; la ficha lo dice («Esta persona también es empleado»).
- **Ficha abierta desde Personas › Roles** («Registrar como asociado…»): se comporta como el alta con persona existente.
- **Empleado retirado** (ficha cerrada): la persona se sigue pudiendo corregir; los datos laborales de la ficha cerrada no.
- **Validación al salir de cada campo**: igual que en Personas.

## Requisitos *(obligatorio)*

### Requisitos funcionales

- **FR-001**: Las fichas de Asociados, Empleados y Vendedores DEBEN mostrar las pestañas de la persona —Identificación, Contacto, Demografía y
  Datos tributarios— con los mismos campos, orden, obligatoriedad y validaciones que la ventana de Personas, seguidas de las pestañas del rol.
- **FR-002**: Con una persona existente y el permiso de editar personas, las pestañas de la persona DEBEN poder digitarse en la misma ficha.
- **FR-003**: Un solo «Guardar cambios» DEBE guardar persona y rol en una sola operación: todo o nada, un solo registro de auditoría con los
  cambios de los dos.
- **FR-004**: Si los datos de la persona no cambiaron, guardar NO DEBE modificar la persona ni dejar rastro de cambio sobre ella.
- **FR-005**: Sin el permiso de editar personas, las pestañas de la persona DEBEN verse bloqueadas con un aviso que lo explique, y el rol DEBE
  poder guardarse; el servidor DEBE rechazar cambios de la persona de quien no tiene el permiso.
- **FR-006**: El botón «Editar datos de la persona» y la ventana superpuesta DEBEN retirarse de las tres fichas.
- **FR-007**: Al editar (o al elegir una persona existente en un alta) la ficha DEBE abrir en la primera pestaña del rol; en un alta con persona
  nueva, en Identificación.
- **FR-008**: El alta con persona nueva desde las tres fichas DEBE incluir los datos tributarios y guardarse en un paso con el rol.
- **FR-009**: Un error de validación DEBE señalar el campo y llevar la ficha a la pestaña donde está.
- **FR-010**: Si la persona o el rol cambiaron desde que se abrió la ficha, guardar DEBE rechazarse con un aviso de recargar, sin pisar el cambio
  ajeno.
- **FR-011**: La ficha DEBE indicar los otros roles de la persona cuando los tiene.
- **FR-012**: Las pantallas que crean personas al vuelo DEBEN seguir usando la ventana de Personas sin cambios de flujo.
- **FR-013**: La regla «la persona se escribe por un solo camino» DEBE seguir vigilada por una prueba automática, ampliada para admitir la
  edición en un paso de las tres fichas de rol.
- **FR-014**: Web y MAUI DEBEN comportarse igual.

### Entidades clave

- **Persona** (existente): la tabla maestra; sus datos se editan por el mismo camino desde Personas y desde las fichas de rol.
- **Asociado, Empleado, Vendedor** (existentes): el rol de la persona; no cambian sus datos.

## Criterios de éxito *(obligatorio)*

### Resultados medibles

- **SC-001**: Corregir un dato de la persona desde Asociados, Empleados o Vendedores toma una ficha y un guardado (hoy, dos ventanas y dos
  guardados).
- **SC-002**: En las cuatro pantallas las pestañas de la persona son idénticas (nombres, orden, campos y mensajes), verificado por pruebas.
- **SC-003**: El 100 % de las personas dadas de alta desde las tres fichas de rol pueden quedar con sus datos tributarios.
- **SC-004**: Ningún guardado deja la persona cambiada sin el rol, ni al revés (verificado por pruebas).
- **SC-005**: Ninguna pantalla que crea personas al vuelo cambia su flujo.

## Supuestos

- El permiso de editar personas es el existente `Core.People.Update`; los de asociados, empleados y vendedores no cambian.
- No hay migración ni cambio de datos: sólo pantallas y la operación de guardar en un paso.
- La edición en un paso usa las mismas reglas de persona que el alta en un paso de la 008 (documento único, restaurar eliminada, usuario
  derivado del documento).
- Los datos personales de la ficha de empleado de Nómina (detalle) siguen como están; esta feature cubre la ficha de la lista de Empleados.
