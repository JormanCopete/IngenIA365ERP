# 035 — Entrega D: nota ágil y un solo comprobante

> Pedido del dueño del 2026-12-08, después de probar la entrega A en la base de pruebas (un abono a crédito contra una cuenta por cobrar y el excedente a
> una cuenta por pagar que paga Tesorería). Adelanta la entrega C del plan («un comprobante para toda la nota») y suma la agilidad de la Caja de Recaudo
> y del comprobante contable. Spec y plan de la A siguen valiendo; esto es una enmienda.

## Lo que había y lo que faltaba (validado contra el código el 2026-12-08)

| # | Pedido | Había | Faltaba |
|---|---|---|---|
| 1 | Un solo comprobante AJ, sin RR aparte | El orquestador contabiliza las líneas contables en el AJ (`ComprobanteDeLaNota` + `AccountingPoster`) dentro de la aprobación; el recibo sin caja deja sus hechos (`ReciboEmitido`, `SaldoAFavorAjustado` de Recaudo y `PagoAplicado`/consignaciones de Cartera) en la bandeja, y el despachador los contabiliza **después**, cada uno con su comprobante (RR, RC…). `ReciboEnUnSoloComprobante` y `ComprobantePorRecibo` juntan sólo lo que pasa por el despachador | Juntar en el acto: el AJ con las líneas de la nota **y** las de esos hechos, y la anulación en un solo espejo |
| 2 | Soporte opcional | `Ajustes.SoporteDesdeMonto` (0 = siempre) y `RequiresSupport` del motivo | No había cómo decir «nunca» sin un monto absurdo |
| 3 | Enter al final de la línea → otra línea | Enter avanza de campo (teclado.js); «Agregar línea» con el mouse | Enter en el último campo no creaba la línea |
| 4 | Buscador de cuentas y validación al salir | `<datalist>` con 200 cuentas; las reglas de la cuenta las decía la revisión al final | `BuscadorDeCuenta` (Contabilidad) pide `Accounting.Accounts.View`; no había validación por línea |
| 5 | Estado de cuenta de la persona | `GET …/persons/{id}/options` con productos y saldo | Lo exigible, lo vencido, la cuota, cancelar y las cuotas, y elegir desde ahí |
| 6 | Teclas y ayuda al pie | Nada | `BarraDeAtajos` + `TablaDeComandos` + `ingeniaTeclado` (feature 022) |

## Decisiones

- **D-D1 Un solo comprobante por parámetro** `Ajustes.UnSoloComprobante` (Sí/No, **No** de fábrica, como `Accounting.CashReceiptSingleVoucher`). Con «Sí», al aprobar
  la nota el orquestador guarda (dentro de la misma transacción), toma los mensajes **a Contabilidad** que emitieron Recaudo y Cartera en esa unidad de trabajo
  (`EmisorDeMensajes.Marca` / `AContabilidadDesde`) y se los pasa a `ComprobanteUnicoDeAjuste` (Contabilidad), que arma cada hecho con su constructor de
  siempre (`ConstructorDeComprobanteDeModulo` para Recaudo, `ConstructorDeLineasDeCartera` para Cartera), suma las líneas propias de la nota y contabiliza
  **un** comprobante del tipo `Ajustes.TipoDeComprobante` (módulo `AJU`) por `AccountingPoster`. Cada línea se valida con el módulo que la manda
  (`PostingLine.Module`). Los recibos de `ACC_ReceiptsPostings` y `ACC_LendingPostings` nombran ese comprobante: cuando el despachador llega a esos hechos,
  responde «ya procesado». El puente queda **a la vista y en cero** dentro del mismo comprobante (entra por la nota y sale por el recibo).
- **D-D2 Todo o nada.** Si un hecho no se arma (falta una regla de la matriz, otra fecha contable) la nota no se aplica y dice por qué; la revisión lo ensaya
  antes (en el ámbito aparte que se revierte) y muestra el comprobante completo que saldría.
- **D-D3 Anulación en un solo espejo.** Si la nota se aplicó en un solo comprobante (sus recibos están contabilizados en el AJ), anularla reversa el AJ con
  `PrepareReversalAsync` (espejo exacto) y registra ahí los hechos de la anulación (`ReciboAnulado`, `PagoReversado`, saldos revertidos), después de
  comprobar que, cuenta por cuenta, esos hechos espejan lo que el AJ trajo de los módulos. Si no lo espejan (p. ej. la anulación redistribuyó otros pagos),
  la anulación sale en **un** comprobante nuevo del mismo tipo con el espejo de las líneas propias y las de esos hechos. Una nota aplicada antes, en dos
  comprobantes, se anula como siempre.
- **D-D4 Soporte**: parámetro nuevo `Ajustes.ExigeSoporte` (Sí/No, **Sí** de fábrica: nada cambia hasta que la cooperativa lo apague). Con «No» el monto no
  exige soporte y la revisión sólo avisa que va sin soporte; un motivo con «Exige soporte» lo sigue exigiendo (lo decide quien crea el motivo).
- **D-D5 Cuentas**: el `BuscadorDeCuenta` de Contabilidad gana un parámetro `Buscar` (la fuente): la nota lo alimenta de `GET …/adjustments/accounts`
  (permiso de la nota, no de Contabilidad), que ahora trae las cinco reglas de la cuenta. Al salir de la línea, `POST …/adjustments/{id}/lines/validate` la
  valida con el contrato contable (`AccountingPoster.ValidarAsync`, el mismo de `/documents/validate`), con las reglas de la nota para la cuenta (activa,
  de movimiento, habilitada para Ajustes, cuenta libre), y pinta los errores debajo de la línea. La línea va con su espejo para que el comprobante de
  prueba cuadre; los errores de encabezado (tipo, período) siguen siendo de la revisión.
- **D-D6 Estado de cuenta**: `GET …/persons/{id}/options` suma a cada crédito lo exigible, lo vencido, la mora, la cuota del ciclo y lo de cancelar
  (contrato de obligaciones, como la caja) y `GET …/persons/{id}/loans/{loan}` el detalle con las cuotas (`IContratoDeObligaciones.DetalleAsync`). La
  ventana `EstadoDeCuentaEnAjuste` los muestra en pequeño —sale sola al elegir la persona de una línea sin clase— y «Usar» llena la línea con producto,
  modalidad y valor. Una cuota del detalle se usa como **valor libre** (la nota no admite la cuota específica): se aplica en el orden del crédito.
- **D-D7 Teclado**: F2 buscar la cuenta, F3 línea nueva, F4 persona de la línea, F5 estado de cuenta, Ctrl+D duplicar, F6 cuadrar la persona (una línea
  contable con la cuenta del motivo por la diferencia), Ctrl+Supr quitar la línea, F7 cargar desde plano, F8 revisar, F9 guardar las líneas; todas también
  como botones de la `BarraDeAtajos`. Cada fila es una zona de teclado (`data-zona-teclado`, `data-linea`) cuyo `data-siguiente` es la fila de abajo; la
  última apunta a un marcador que, al recibir el foco, abre la línea nueva. Así Enter (y Tab) en el último campo pasa a la siguiente línea o crea una, sin
  tocar `teclado.js`.

## Tareas

- [x] TD01 Parámetros `Ajustes.UnSoloComprobante` y `Ajustes.ExigeSoporte`; regla del soporte.
- [x] TD02 `EmisorDeMensajes`: marca y mensajes a Contabilidad emitidos desde la marca.
- [x] TD03 `ComprobanteUnicoDeAjuste` (Contabilidad): armar, contabilizar y anular; pruebas unitarias del espejo.
- [x] TD04 Aplicar y anular con el parámetro; el ensayo de la revisión valida el comprobante único y lo muestra.
- [x] TD05 Cuentas con reglas, validación de una línea, estado de cuenta y detalle del crédito (API y cliente).
- [x] TD06 Pantalla: buscador de cuentas, validación al salir, ventana de estado de cuenta, teclas, barra de atajos y Enter al final.
- [x] TD07 Receta del manual y CLAUDE.md.
- [ ] TD09 Prueba a mano (del dueño): las teclas, la ventana de estado de cuenta y la validación al salir, en web y MAUI.
- [ ] TD08 e2e (al final, decisión del dueño): nota con abono a crédito + cuenta por cobrar + excedente a cuenta por pagar, con `Ajustes.UnSoloComprobante`
      en «Sí»: un AJ, sin RR, puente en cero; anularla deja un espejo.
