# Corridas masivas de aportes: cuotas masivas y apertura masiva

Desde el 2026-12-01, a pedido del dueño. Hay dos opciones en **Captaciones y aportes → Cuentas**:

- **Cuotas masivas de aportes** (`/cartera/cuotas-de-aportes`) cambia la cuota de muchas cuentas de aportes de una línea a la vez, desde un mes. También
  puede cambiar sólo el canal de pago.
- **Apertura masiva de aportes** (`/cartera/apertura-de-aportes`) abre una cuenta de aportes a cada asociado elegido.

Las dos trabajan igual:

1. Se arma un borrador, con filtros o con un plano.
2. Se revisa la vista previa, cuenta por cuenta.
3. Se confirma con un motivo, que queda en la auditoría.

Cada corrida tiene un número `APM-000001` y guarda cada cuenta con lo que tenía antes y lo que tendrá después.

## 1. Cuándo se usa

**La cuota de una cuenta de aportes sale de uno de dos sitios** (ver [cartera-captaciones-lineas-y-apertura.md](cartera-captaciones-lineas-y-apertura.md) §3):

- **De la línea.** Cambia sola cuando se registra una versión nueva de la línea con otra cuota.
- **De la cuenta (cuota propia).** Es un valor escrito en la cuenta, que no sigue a la línea.

**Cuando la línea sube el aporte**, las cuentas con cuota propia hay que cambiarlas. Para eso es esta opción. Al registrar la versión nueva, la pantalla
de la línea avisa cuántas cuentas siguen la línea y cuántas tienen cuota propia, con cuántas tienen la cuota anterior. El botón «Actualizar las de cuota
propia…» abre una corrida nueva con estos datos puestos:

- la línea;
- las cuentas con la cuota anterior;
- la cuota nueva;
- el mes de la versión.

## 2. Cuotas masivas de aportes

### Datos

- **Qué se le hace a la cuota**:
  - **Poner un valor**: queda como cuota propia. 0 = la cuenta no cobra cuota.
  - **Subir o bajar un porcentaje**: sólo cambia una cuota propia mayor que cero, con el redondeo de la línea. La cuenta que sigue la línea queda fuera
    con su motivo.
  - **Volver a la cuota de la línea**: quita la cuota propia. Desde ahí la cuenta sigue la línea y sus versiones nuevas.
  - **Cambiar sólo el canal de pago**: deja la cuota como está.
- **Canal de pago**: vacío = no cambia. Si se elige, rige para las cuentas que cambian.
- **Rige desde el mes**: el primer día de un mes, no anterior al mes en curso.

### A quién

- **Filtros** sobre las cuentas vivas de la línea (activas o inactivas):
  - oficina, estado y canal de pago actual (también «sin canal fijo»);
  - cuota propia o de la línea;
  - rango de la cuota que rige hoy.
- **Plano** (`lending.contribution-installments`): una fila por cuenta con:
  - `corrida`;
  - `cuenta`, el número;
  - `cuota` y `canal` propios, opcionales. Vacío = la acción de la corrida.

  Se baja la plantilla y se sube en el borrador con origen «plano».

### Quedan fuera, con su motivo

- La cuenta que ya tiene ese valor.
- La que sigue la línea, en un porcentaje.
- La que no cobra cuota, en un porcentaje.
- La que está en otra actualización programada.
- La cerrada.
- La de otra línea o repetida en el plano.
- La que está fuera del alcance de oficinas de quien prepara.

### Confirmar

Se confirma con la huella de la vista previa. Si algo cambió desde que se revisó (una cuenta cambió de cuota o de canal, o se cerró), no se confirma y la
pantalla recarga la vista previa.

- **Si rige desde el mes en curso**, las cuentas cambian al confirmar. La cuota de este mes que ya se generó no cambia; el valor nuevo rige para las
  siguientes.
- **Si rige desde un mes futuro**, la corrida queda **programada**. El paso de captaciones del ciclo diario la aplica el primer día de ese mes, antes de
  generar la cuota (`IInicioDelDiaDeCaptaciones`). Si la cuenta cambió por otra vía entretanto, queda fuera como «Cambió desde la vista previa».
- **La programada se cancela** con motivo («Cancelar la programación…»).

### Deshacer

«Deshacer…» se hace con motivo y devuelve cada cuenta a la cuota y el canal que tenía antes. Se puede mientras ninguna cuenta haya generado una cuota
después de aplicarse la corrida (lo decide el último período generado de la cuenta, que la línea guardó al aplicar). Una cuenta cuya cuota cambió después
por otra vía se deja como está.

## 3. Apertura masiva de aportes

- **Datos**:
  - **Cuota**: sólo si la cooperativa digita la cuota de cada cuenta (`Aportes.OrigenDeLaCuota = DeLaCuenta`). Propone la de la línea.
  - **Fecha del primer descuento**: no anterior a hoy.
  - **Canal**: obligatorio con «DeLaCuenta».
  - **Oficina**: la de la cuenta cuando el asociado no tiene oficina en su ficha.
- **A quién**:
  - **Filtros**: asociados activos que no tienen una cuenta viva en la línea (con una sola cuenta por asociado, ninguna cuenta de aportes). Se filtran
    por agencia, tipo y período de descuento.
  - **Plano** (`lending.contribution-openings`): una fila por asociado con:
    - `corrida`;
    - `persona` (documento);
    - opcionales: `numero`, `cuota`, `primerDescuento` y `canal`.

    Con varias cuentas por asociado (`Aportes.VariasCuentasPorAsociado`), el `numero` es el elegido de la cuenta (por ejemplo, el del vehículo): la
    cuenta se numera `APORTES-{usuario}-{numero}`. Sin número, el siguiente.
- **Quedan fuera**:
  - no asociados, retirados, fallecidos o con retiro en trámite;
  - a quien le faltan datos de la persona;
  - quien ya tiene la cuenta o el número pedido;
  - quien no tiene oficina;
  - quien está fuera del alcance.
- **Confirmar y abrir**: se confirma con motivo. Después, «Abrir las cuentas» las abre por tandas de 20, por el mismo camino que la apertura de una en una
  (listas restrictivas, titularidad, número, control). Si la apertura de una falla, la línea queda «fallida» con el error y sigue la siguiente. Si algo
  corta, «Continuar la apertura» sigue con las que faltan; una cuenta no se abre dos veces. La cuenta que retienen las listas queda en apertura y la línea
  lo dice.

## 4. Permisos, rutas y auditoría

- **Permisos**:
  - `Lending.Accounts.BulkInstallments` para las cuotas masivas.
  - `Lending.Accounts.BulkOpen` para la apertura masiva.
  - Ver las corridas y sus cuentas pide además `Lending.Accounts.Read`.
  - Exportar las cuentas a Excel pide `Lending.Reports.Export` y `Lending.Reports.ExportPersonalData`.
  - El administrador de la cooperativa los tiene por su comodín; a los demás roles se los asigna el administrador.
- **Rutas**: `/api/lending/contribution-installment-runs` y `/api/lending/contribution-opening-runs`. Cada una tiene:
  - `options`;
  - la lista y el detalle;
  - `lines` y `lines/export`;
  - crear, cambiar y `preview`;
  - `discard` y `confirm`;
  - el plano en `/plano`.

  Además, `undo` en la actualización, `next` en la apertura y `own-installments?line=`, que es el aviso de la línea. Toda escritura lleva
  `Idempotency-Key`.
- **Auditoría**:
  - `Lending.ContributionBulk.Confirmed`, `.Applied` (al confirmar, al llegar el mes o al terminar la apertura), `.Discarded` (la programada cancelada) y
    `.Undone`.
  - El cambio de cada cuenta queda en la línea de la corrida, no en un evento por cuenta.
- **Datos**: tablas `LND_ContributionBulkRuns` y `LND_ContributionBulkRunLines` (migración aditiva `CorridasMasivasDeAportes`).
