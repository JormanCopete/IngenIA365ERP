# Reingreso del asociado

Un asociado retirado vuelve a la cooperativa con **«Reingresar…»**, en **Asociados › Registro**, pestaña **Afiliación**. El
reingreso lo deja **activo** con su **fecha de reingreso** y **conserva la fecha de retiro**: la historia no se borra. Pedido del
dueño del 2026-12-09.

Hasta esa fecha bastaba con cambiar el estado de «Retirado» a «Activo» y guardar. Así no quedaba fecha de reingreso, la fecha de
retiro seguía puesta y cada parte del ERP decidía distinto si la persona era asociada: para Cartera seguía retirada (no podía pedir
crédito ni comprar a crédito) y para otras pantallas no.

## 1. Dónde y quién

- **Pantalla**: Asociados › Registro (`/asociados/registro`), abrir la ficha, pestaña **Afiliación**. Con el asociado retirado, la
  pestaña muestra la fecha de retiro, su motivo, la última fecha de reingreso, un aviso y el botón **«Reingresar…»**.
- **Permiso**: `Core.Associates.Rejoin` («Reingresar un asociado retirado»). Lo trae el **administrador**; el **operador no**. Sin el
  permiso el aviso dice que el reingreso lo hace el administrador.
- **API**: `POST /api/core/associates/{id}/rejoin` con `Idempotency-Key`. Cuerpo:
  `{ "rejoinDate": "2026-12-01", "reason": "…", "version": "…" }`, donde `version` es la versión de la ficha que se leyó.
- **Auditoría**: el evento del comando `RejoinAssociateCommand`, con el motivo.

## 2. Qué pide

- **Fecha de reingreso**: por defecto hoy. No puede ser **futura** (`Associate.RejoinDateInFuture`) ni **anterior a la fecha de
  retiro** (`Associate.RejoinBeforeWithdrawal`). Si el retirado no tiene fecha de retiro, tampoco puede ser anterior a la fecha de
  ingreso (`Associate.RejoinBeforeJoin`).
- **Motivo**: obligatorio, hasta 500 caracteres. Por ejemplo el acta o la solicitud del asociado.

## 3. Qué hace, en una sola operación

1. Comprueba que el asociado **esté retirado hoy** (sección 5). Si no lo está responde `Associate.NotWithdrawn`: no hay reingreso
   doble, tampoco si dos personas reingresan a la vez.
2. **Cartera**, en la misma transacción:
   - **desiste el retiro radicado o aprobado que no se ha liquidado**, con el motivo del reingreso. No hay nada que revertir: aprobar
     sólo avisó a Asociados, y la cuenta de aportes sigue abierta;
   - si el retiro está **liquidado o por rehacer**, **no se reingresa** (`Lending.MembershipWithdrawal.SettledBlocksRejoin`): sus
     aportes ya se cruzaron. Primero se termina de pagar en Cartera › Retiros de asociado y después se reingresa;
   - **levanta en el momento el bloqueo del deudor por retiro** (`AssociateWithdrawal`). Antes sólo lo levantaba el ciclo diario.
3. La ficha queda con estado **Activo** y la **fecha de reingreso**. La fecha y el motivo de retiro se conservan.

Asociados no escribe tablas de Cartera: le pide todo esto por el puerto `IReingresoEnCartera`.

## 4. La cuenta de aportes

El reingreso **no abre ni reactiva la cuenta de aportes**. Si el asociado no tiene una activa, la pantalla lo avisa al terminar.
La cuenta se abre en **Cartera › Captaciones**, una a una o con la **apertura masiva de aportes**
([cartera-captaciones-corridas-masivas.md](cartera-captaciones-corridas-masivas.md)).

## 5. Cuándo está retirado: una sola regla

Todo el ERP usa la misma regla, la de la ficha (`Associate.RetiradoEn`). La usan originación, ventas a crédito, cargos masivos,
Transporte, el consumo del retiro aprobado, la carga de captaciones, el ciclo diario y la pérdida esperada.

- Un asociado está **retirado a una fecha** si su estado es «Retirado» **o** su fecha de retiro ya llegó.
- **Excepción**: si tiene un reingreso en esa fecha o antes, y ese reingreso es igual o posterior al retiro, no está retirado.
- Para un **corte pasado** (el ciclo diario que se pone al día, la pérdida esperada) cuentan sólo las fechas, no el estado de hoy
  (`Associate.RetiradoPorFechasEn`).
- Un asociado que alguien pasó a «Activo» a mano y conserva la fecha de retiro **sigue retirado** por la regla. Se arregla con
  «Reingresar…».
- Un **retiro posterior** al reingreso vuelve a retirarlo: la fecha nueva de retiro queda después del reingreso.

## 6. El estado ya no se cambia a mano

- En la ficha, con el asociado retirado, la lista **Estado** queda deshabilitada.
- La API rechaza sacar de «Retirado» editando la ficha o con la plantilla de asociados (`Associate.UseRejoin`). Remite a
  «Reingresar…».
- Pasar a «Retirado» tampoco se hace a mano: el retiro se tramita en Cartera (`Associate.WithdrawalOwnedByLending`).
- Con el asociado retirado se pueden seguir editando los demás datos de la afiliación.

## 7. La antigüedad del reingresado

La antigüedad como asociado sirve, por ejemplo, para las validaciones de originación. Con un reingreso vigente la decide el
parámetro de Cartera **`Originacion.AntiguedadAlReingresar`**, que tiene vigencia y se fija por cooperativa en
**Cartera › Configuración › Parámetros** (`/cartera/parametros?buscar=Originacion.AntiguedadAlReingresar`):

| Valor | Desde cuándo cuenta |
|---|---|
| `Reinicia` (de fábrica) | Desde la fecha de reingreso. |
| `SumaPeriodos` | Suma lo afiliado hasta el retiro y lo afiliado desde el reingreso: es la fecha de ingreso corrida los días que estuvo retirado. |

Ejemplo: ingresó el 01/03/2020, se retiró el 30/06/2026 y reingresó el 01/12/2026. Con `Reinicia` la antigüedad cuenta desde el
01/12/2026. Con `SumaPeriodos` cuenta desde el 02/08/2020, porque estuvo retirado 154 días.

## 8. Mensajes

| Código | Qué pasó |
|---|---|
| `Associate.NotWithdrawn` | No está retirado: ya se reingresó o nunca se retiró. Recargue la ficha. |
| `Associate.RejoinDateInFuture` | La fecha es posterior a hoy. |
| `Associate.RejoinBeforeWithdrawal` | La fecha es anterior a la de retiro. |
| `Associate.RejoinBeforeJoin` | Sin fecha de retiro, la fecha es anterior a la de ingreso. |
| `Associate.ChangedMeanwhile` | Otra persona cambió la ficha mientras estaba abierta. Ciérrela y ábrala de nuevo. |
| `Lending.MembershipWithdrawal.SettledBlocksRejoin` | El retiro en Cartera ya está liquidado o por rehacer: páguelo primero. |
| `Associate.UseRejoin` | Se intentó sacar de «Retirado» editando la ficha o con la plantilla: use «Reingresar…». |
