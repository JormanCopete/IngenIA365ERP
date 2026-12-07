# Investigación I0 — 033 (2026-12-03, develop `fc1f2cfa`)

## R1 Precio con impuestos incluidos — resuelto

`SaveInventoryDraftLine.AgreedPrice` (feature 020, R9) es «el precio pactado, impuestos incluidos»; la línea lo toma
como precio de lista, no es descuento ni pide aprobación, y **no se lee del JSON**: sólo lo pone un proceso del
servidor. La venta por integración manda `AgreedPrice = valor recibido` y la referencia del vehículo en
`ItemReference`. Después de precificar, si `AmountDue ≠ valor` (redondeo, producto sin tarifa) la transacción va a
`EnRevision` con `Integracion.ValorNoCuadra` y el borrador se descarta. No hace falta `PriceEnteredAtSale`.

## R2 Contado sin sesión de caja — resuelto, con un ajuste al modelo

`ReglasDeConfirmacionDeVenta` exige sesión de caja **sólo** a los medios que se arquean
(`PaymentMeans.CountMethod != None`). El efectivo se arquea; una transferencia o un recaudo, no. El cliente de
integración elige un **medio de pago sin arqueo**. Ese medio es el «Recaudo por integración» de D-02, y la cuenta
contable donde cae **es la del medio**, configurada donde hoy se configura la de todo medio. Así, la «cuenta puente por
cliente» se logra con un medio por cliente, y **sobra la columna `BridgeAccountId`**: se retira del modelo. Al guardar
el cliente se valida `CountMethod == None`, activo y ofrecido para el tipo de documento de venta.

## R3 Actor — resuelto

En segundo plano, `IActorActual` devuelve lo que fija `IEjecutorEnCooperativa`. `Actor.ProcesoDeIntegracion(origen)`
ya existe y admite el origen `Tarea:{nombre}`; se usa `Tarea:EntradaDeIntegracion:{publicId}`. Los permisos se exigen
en la ruta, no en el pipeline de MediatR, así que los comandos de Comercial corren con el actor de proceso, como la
bandeja (012) y la DIAN asíncrona (023). Si la confirmación devuelve `Status != Confirmed` (una aprobación pendiente),
la transacción va a `EnRevision` con `Integracion.VentaPendienteDeAprobacion`.

## R4 Factura electrónica — resuelto

- La venta sin contraparte la emite `ConstructorDelCanonico` como consumidor final, igual que el POS.
- **Cliente de la factura** (D-01):
  - el propietario, si el vehículo es del parque;
  - si es externo, el pagador, cuando su documento coincide con una **persona existente** del maestro;
  - si no coincide, consumidor final.
- No se crean personas desde la integración (Principio V: la persona se escribe en un solo sitio). El documento del
  pagador que no se encontró queda en la observación de la factura.
- La emisión va por la cola asíncrona de la 023: su estado se lee y no detiene la transacción.

## R5 Doble cobro con la corrida mensual — resuelto

`VentasDeServiciosDeVehiculo.AlConfirmarVentaAsync` crea un cargo por línea con
`Period = mes de la fecha de operación` y `VehicleId`. `CalculoDeCargosDelPeriodo` descuenta los cargos no anulados
del vehículo en el período, así que la corrida mensual **no vuelve a cobrar** un servicio pagado por la integración en
ese mes.

Consecuencia que el dueño debe conocer: el período es el **mes de la venta**. Un pago de diciembre recibido el
28 de noviembre cuenta para noviembre. La venta se fecha con `pagadoEn`, ya en hora local, y si ese mes está cerrado
en Comercial, con la fecha del día. Que la integración diga el período pagado queda para una versión siguiente, si
hace falta.

## Aviso: cómo entra la decisión

`EmisionDeSolicitudDeConector.EmitirAsync` mira el interruptor y, si está apagado, marca `ChargeReviewFlag.NoticeOff`.
Se agrega:

- un servicio **scoped**, `ContextoDeAvisoEntrante`, que el procesador llena antes de confirmar la venta (en el mismo
  scope);
- después del interruptor, si el contexto dice «no avisar», se marca el valor nuevo
  `ChargeReviewFlag.NoticeByIntegration = 5` y no nace el envío.

Fuera de una transacción entrante el contexto está vacío y todo sigue igual.

## Venta existente

El reintento busca la venta por `ExternalReference = INT:{clientId}:{transactionId}`:

- **confirmada**: sólo se enlaza;
- **en borrador**: se descarta y se vuelve a armar.
