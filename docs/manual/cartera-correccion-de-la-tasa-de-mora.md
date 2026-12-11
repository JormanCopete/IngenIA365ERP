# Corregir la tasa de mora de créditos vivos

Desde el 2026-12-11 (decisión del dueño). Sirve cuando una línea quedó con una **tasa de mora equivocada** (por ejemplo, en 0 %) y sus créditos ya
vivos causaron días con ella. Corregir la línea sólo arregla los créditos **nuevos**; los vivos tienen sus condiciones selladas. Y cambiar sólo la tasa
de los vivos tampoco basta: el ciclo diario causa cada día **una sola vez** (la marca `LND_LoanControls.LastAccruedDate`), así que los días ya causados
quedarían sin la mora que faltó.

La corrección hace las dos cosas: cambia la tasa de mora de los créditos desde una fecha y **causa con fecha valor la diferencia** de los días ya
causados, en Cartera y en Contabilidad, igual que la corrección por valor nacional.

## Quién

Soporte del **administrador de Cartera**: permiso `Lending.Integrity.CorrectDefaultRate` (lo trae `Lending.*`; el jefe de cartera no). No tiene
pantalla.

## Cómo se invoca

```http
POST /api/lending/integrity/default-rate-corrections
Content-Type: application/json
Idempotency-Key: <un GUID nuevo por corrida>

{
  "loanNumbers": ["…", "…"],
  "loanPublicIds": [],
  "creditLineCode": null,
  "defaultRate": 0.268242,
  "fromDate": "2026-11-30",
  "reason": "La línea quedó con la mora en 0 % por error; decisión del 2026-12-11"
}
```

- **Créditos**: al menos uno de `loanNumbers`, `loanPublicIds` o `creditLineCode` (todos los de la línea). Se corrigen sólo los **vigentes**; los demás
  vuelven en `skipped` con su motivo (`NotFound`, `NotActive`, `Locked`).
- **`defaultRate`**: la mora **EA como fracción** (0.268242 = 26,8242 %), a lo sumo seis decimales. Queda como mora **fija**.
- **`fromDate`**: la fecha valor desde la que rige (no puede ser futura). Los días anteriores no cambian.
- **`reason`**: obligatorio; queda en la corrida.
- **`Idempotency-Key`**: obligatoria, como toda escritura de Cartera; reenviar la misma clave devuelve la misma respuesta sin volver a correr.

Responde `200` con la corrida (`processRunPublicId`, también visible en Cartera › Corridas como «Corrección de la tasa de mora»), cuántos créditos
recorrió y ajustó, cuántas versiones de condiciones selló, cuántas filas registró y la suma del ajuste de causación.

Corre en la misma petición, por tandas de `Lending:Process:BatchSize` créditos (250 por defecto), cada tanda en su transacción y bajo el cerrojo de sus créditos
(espera a que el ciclo diario los suelte).

## Qué hace, crédito por crédito

1. **Sella una versión de condiciones nueva** (`LND_LoanTermsVersions`, causa `DefaultRateCorrection`): copia de la vigente con `DefaultRateKind = Fixed`,
   la tasa nueva, `EffectiveValueDate = fromDate` y su huella (`InputsSha256`) recalculada sobre la anterior más la corrección. La versión 1 (las
   condiciones pactadas) **no se edita** (Principio XI).
2. **La reconstrucción la aplica día por día** desde `fromDate` (`CondicionesDeCredito.CorreccionesDeMora`, que arma
   `CargadorDeReconstruccion.ConLasCorreccionesDeMora`): un día anterior se reconstruye igual que antes. Por eso se eligió una versión nueva y no editar
   la primera: editarla cambiaría también los días anteriores y la verificación del libro vería diferencias donde no las hay. La tasa general de mora de
   la empresa, si rige, sigue mandando sobre la del crédito; y la usura topa la mora como siempre.
3. **Causa la diferencia** de los días ya causados desde `fromDate` (hasta la marca de cada crédito), con la misma pieza que la corrección por valor
   nacional (`AjusteDeCorreccionPorFechaValor`):
   - la mora que faltó, por día, concepto y cuota, como `AccrualAdjustment` con el hecho `AjusteDeCausacionPorFechaValor` (causa
     `DefaultRateCorrection`, partes `CTM-AAAAMMDD-nnnn`);
   - si hubo **pagos** en esos días, su reparto cambia (el pago ahora cubre la mora que se causó antes de él): `PaymentReallocation` con
     `PagoRedistribuidoPorValorNacional`, el día valor del pago. Lo recibido no cambia y **el pago y su comprobante no se tocan**;
   - todo con la **fecha contable del período abierto** y una versión nueva de la posición de cada día cambiado.
4. Desde el día siguiente el **ciclo diario** causa con la tasa nueva, sin hacer nada más.

## Repetirla

Repetirla con la misma tasa y fecha **no duplica nada**: no sella otra versión (la última corrección ya dice lo mismo) y el libro ya cuadra, así que no
hay diferencias que registrar. Sirve para completar los créditos que una corrida dejó en `skipped` o `FailedLoans`.

## Qué revisar antes

- Que Contabilidad pueda registrar `AjusteDeCausacionPorFechaValor` y `PagoRedistribuidoPorValorNacional` (la matriz de Cartera). Con la validación
  previa en «Bloquear», una tanda que Contabilidad no puede registrar no se guarda y la corrida queda `Failed`.
- Que el mes de la fecha contable (hoy) esté abierto.
- Un crédito que no se puede reconstruir (le falta la usura o sus condiciones) cuenta en `FailedLoans` y la corrida queda `CompletedWithErrors`.
