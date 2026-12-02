# Corregir créditos de la carga inicial

Desde el 2026-12-02 (pedido del dueño, COOFLOPAL). Sirve cuando la carga de Cartera ya está **activada** y el plano traía otra cosa que lo que se cargó:

- la **fecha de primer descuento** (el primer vencimiento): por ejemplo, una venta con el primer descuento en enero que se cargó venciendo en noviembre y
  quedó en mora sin estarlo;
- la **tasa**: una línea sin interés corriente que se cargó con la tasa de la línea;
- el **interés corriente cargado** que no se debía.

Con la carga activada no se puede volver a cargar. Si el crédito no tiene nada más que su saldo inicial y no se ha causado, también se puede anular
(`cartera-anular-creditos-de-la-carga.md`), pero no se puede volver a cargar: por eso esta plantilla corrige en su sitio.

## Cuándo se puede

Un crédito se corrige por aquí sólo si:

- entró con la **carga inicial** y está **vigente o cancelado**;
- después del saldo inicial sólo tiene **pagos** (no novedades, condonaciones, ciclos pagados al corte ni otra corrección). Un pago anulado y su reverso
  no cuentan. La causación diaria sí se permite: lo causado de más se reversa;
- el primer vencimiento nuevo es **posterior al corte** (la corrección no crea mora hacia atrás) y, si quedan varias cuotas, el crédito es mensual.

## Cómo

1. Cartera → Plantillas → **Corrección de créditos de la carga** (`lending.migrated-load-corrections`; permiso de la migración, `Lending.Migration.Load`).
2. Una fila por crédito:

   | Columna | Qué va |
   |---|---|
   | `documento` | El documento del deudor. |
   | `numeroDeCredito` | El número del crédito en Cartera. |
   | `primerVencimiento` | Vacío = no cambia. Si no, el vencimiento de la primera cuota del plan cargado, también si se cargó vencida antes del corte; las siguientes, un mes después cada una. |
   | `sinInteresCorriente` | `sí` = la tasa corriente queda en cero desde el corte y se reversa el interés corriente causado desde entonces. La mora no cambia. |
   | `quitarInteresCargado` | `sí` = sale el interés corriente (también en suspenso) que traía el saldo inicial. |
   | `observaciones` | Nota libre. |

3. **Revisar** muestra los errores por fila sin guardar nada; **aplicar** corrige todos o ninguno.

## Qué queda

- La operación **«Corrección de la carga»** (`CCG-…`, clase `MigratedLoadCorrection`) fechada al corte, con lo que se corrigió, en el estado de cuenta y
  en la auditoría (`Lending.Operation.Registered`).
- **Primer vencimiento**: una versión nueva del plan, vigente desde el corte, con todas sus cuotas corridas desde la primera (la carga sólo trae lo que se
  debía al corte; desde el 2026-12-02 también la que se cargó vencida). Cada cuota conserva su número y su
  capital. Si el crédito quedó en mora por la fecha equivocada, deja de estarlo.
- **Sin interés corriente**: una versión de condiciones «corrección de la carga» con la tasa en cero desde el corte. El interés del período al corte
  (`InteresDelCorte`) y lo causado después se reversan, cada uno con su hecho contable. La mora sigue con su tasa desde el primer vencimiento.
- **Interés cargado**: sale con una fila de saldo inicial negativa. **No genera comprobante**, como la carga, cuyo saldo entró a Contabilidad por la
  apertura. Si la apertura contable trajo ese interés (o la cuenta de orden del suspenso), la contadora lo ajusta con un comprobante manual.

## Créditos con pagos (desde el 2026-12-02)

Si un pago ya cubrió el interés que se quita, ese pago **se redistribuye**: lo recibido no cambia, pero cubre otros conceptos. La diferencia se registra
con el hecho `PagoRedistribuidoPorValorNacional` (el mismo de la corrección de un valor nacional y del recálculo del corte); el pago y su recibo no se
tocan.

- En un crédito vigente, lo que el pago había llevado a interés pasa a capital. Si con eso el crédito queda sin deuda, pasa a **cancelado** el día de
  su último pago.
- Si el pago ya había cancelado el crédito, lo que cubrió de interés queda como **saldo a favor** del deudor, para devolverlo o usarlo en su próximo pago.

## Contabilidad

| Qué | Hecho |
|---|---|
| Interés del período al corte reversado | `InteresDelCorte` negativo (como los ciclos pagados al corte) |
| Interés causado después del corte reversado | `AjusteDeCausacionPorFechaValor` |
| Interés corriente cargado que sale | Ninguno: comprobante manual de la contadora si la apertura lo trajo |
| Pago que había cubierto ese interés | `PagoRedistribuidoPorValorNacional` (a capital o a saldo a favor) |

## Fecha del crédito

Desde la misma fecha, la carga deja como **fecha del crédito** (la apertura que muestran el estado de cuenta y los informes, y que reportan las centrales y
el SICSES) la del desembolso en el plano, no el corte. Las cargas anteriores se corrigen por soporte.
