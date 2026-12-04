# Plan — 035

## Lo que ya existe y se reusa

| Pieza | Qué aporta | Dónde |
|---|---|---|
| Egreso directo (030/034) | El orquestador **fuera de los módulos** que, en una transacción, arma un comprobante con cuentas elegidas (`SaveDraftDocumentCommand` + `PostDocumentCommand`) y corre los comandos del módulo por `ISender`; revisión previa que dice todo antes de grabar | `Application/Egresos/EgresoDirecto.cs` |
| Recibo sin caja | `AplicacionNoInteractiva`: partes a créditos (todas las modalidades), cuentas, conceptos varios y facturas, por los contratos, con su clave; ya lo usan el cruce de anticipos (`AdvanceCrossing`) y la recogida (`LoanDisbursement`, medio `RECOGIDA` de clase `InternalOffset`) | `Application/Receipts/BankItems/AplicacionNoInteractiva.cs` |
| Saldos a favor y anticipos | Medio «Saldo a favor» (`Caja.MedioDeSaldoAFavor`), anticipos de concepto, plantilla `recaudo.anticipos-al-corte` | `Application/Receipts/CreditBalances/` (031) |
| Condonación | Operación `Waiver` y hecho `CondonacionAprobada` (contra deterioro y gasto) | `Application/Lending/Waivers/` |
| Cargo | Operación `Charge` (hoy sólo gasto de cobranza) | `Application/Lending/Collections/Fees/` |
| Contrato de cuentas | Consignar, retirar, trasladar, reversar | `IContratoDeCuentas` |
| Plantillas | `EjecutorDeImportacion` (revisar = mismas reglas sin guardar; aplicar todo o nada), `ImportarPlantilla.razor` (componente único), plano sobre un borrador con la columna del número (cargo masivo, cuotas masivas de aportes) | `Application/Common/Imports/`, `CargoMasivoDetalle.razor` |
| Aprobaciones | `MotorDeAprobaciones` con niveles por monto, segundo factor, `ExcepcionesDeAutoaprobacion` (patrón de «una persona hace todo») | `Application/Common/Approvals/` |
| Matrices | Rol por hecho y dimensiones; puentes que cuadran solos (recogida, 028) | `Accounting/RecaudoYTesoreria`, `ACC_LendingPostingRules` |

## Constitución (verificación)

- **I (spec primero)**: esta especificación antes del código.
- **IV (multi-tenancy)**: parámetros, motivos y notas por cooperativa.
- **XI (inmutabilidad)**: aplicar crea operaciones y comprobantes nuevos; anular crea sus reversos. Nada se edita.
- **Puertos**: Cartera, Captaciones y Recaudo **siguen sin conocer cuentas**. La cuenta la elige la persona en el comprobante de Contabilidad, que valida
  sus reglas; los módulos sólo emiten hechos por rol (el puente). El orquestador vive fuera de los módulos, como el egreso directo.
- **Parametrizable**: aumentar, una persona, cruces entre personas, soporte, máximo de líneas y tipo de comprobante son parámetros con vigencia; de fábrica
  nada cambia.
- **IndicadorDeCarga** por zona en la lista, el encabezado, la grilla, la revisión y la ventana del plano.

## Diseño

### Cómo se contabiliza: el puente

```
Nota: crédito X baja 100 contra la cuenta del fondo F (tercero el asociado)

Comprobante de la nota (tipo de Ajustes.TipoDeComprobante)   Recibo sin caja (canal Ajuste, medio AJUSTE)     Cartera (PagoAplicado)
  D  F (fondo)                       100                       D  MedioPorCobrar[AJUSTE] = puente  100          D  RecaudoPorAplicar  100
  C  Ajustes de cartera por aplicar  100                       C  PuenteDelModulo (Cartera)        100          C  Capital X          100
```

El rol del medio `AJUSTE` y el puente de la nota van a la **misma cuenta** («Ajustes de cartera por aplicar»): queda en cero por nota. La completitud de la
matriz y la revisión (FR-006) avisan si falta una regla. Las operaciones nuevas de Cartera y Captaciones (entrega B) usan el rol `PuenteDeAjustes` en su
matriz, llevado a la misma cuenta.

### Piezas

| Pieza | Dónde | Entrega |
|---|---|---|
| Tablas `AJU_AdjustmentNotes` (encabezado, estado, huella, referencias al comprobante y a los recibos), `AJU_AdjustmentNoteLines` (persona, clase, producto, operación, concepto, modalidad, valor, cuenta, tercero, centro, sucursal, cruce, detalle, resultado), `AJU_AdjustmentReasons` | migración aditiva `NotasDeAjusteDeCartera`, fechada después de `EsquemaBase` | A |
| Parámetros `Ajustes.UnaPersonaHaceTodo`, `.AumentarSaldos`, `.CrucesEntrePersonas`, `.SoporteDesdeMonto`, `.MaximoDeLineas`, `.TipoDeComprobante` | `ParametrosDeCartera` (LND), en la pantalla de parámetros de Cartera | A |
| `AccountingModules.Adjustments` (bandera nueva de la cuenta) y el filtro de cuentas | Contabilidad, plan de cuentas | A |
| Canal `ReceiptChannel.Adjustment`, clase de documento `AdjustmentReceipt`, medio `AJUSTE` sembrado, de la clase nueva `PaymentMeansClass.Adjustment = 23` (también en `ClaseDeMedioDeRecaudo`, firmeza inmediata) | Recaudo; el puerto `IAjustesEnRecaudo` (`AjustesEnRecaudo`) envuelve `AplicacionNoInteractiva`, la anulación y los saldos (`SaldoAFavorAjustado`) | A |
| Crear y usar saldo a favor sin caja | Recaudo: `PayerCreditBalance` con origen `Adjustment` (crear: débito al puente, crédito a `SaldoAFavorDePagadores`); usar = medio «Saldo a favor» en el recibo sin caja | A |
| Orquestador `Application/AjustesDeCartera`: `ReglasDeLaNotaDeAjuste` (revisión FR-006, huella), comandos `Save/Review/Submit/Apply/Void`, consultas, informe | fuera de los módulos, como `Application/Egresos` | A |
| Aprobación | fuente nueva `AdjustmentNote` en el motor; `ExcepcionesDeAutoaprobacion` gana `AjustesDeCartera` (parámetro) | A |
| Plano `lending.adjustments` | `DefinicionDePlantilla` con hoja de movimientos, instrucciones y listas; columna «nota» = número del borrador (como el cargo masivo); llena las líneas, no aplica | A |
| Guía del plano | `GuiaDePlantillaReport` (QuestPDF) generada desde la definición; `GET /api/lending/adjustments/plano/guide.pdf` (y `/plano/guide` en JSON para la ventana) | A |
| Pantallas | `/cartera/ajustes` (lista), `/cartera/ajustes/{id}` (encabezado → grilla → revisión → aprobación), `/cartera/ajustes/motivos`; ventana `Components/Cartera/PlanoDeNotaDeAjuste.razor` (SfDialog con el visor de la guía, la descarga y `ImportarPlantilla`) | A |
| Estado de cuenta e informe `adjustments` | Cartera (número y motivo en el movimiento); `/cartera/informes?vista=adjustments` | A |
| Bajar un concepto con contrapartida | Cartera: variante de `Waiver` con destino `PuenteDeAjustes` (no deterioro ni gasto) y su reverso | B |
| Subir un concepto | Cartera: `Charge` generalizado por concepto (`ChargeKind = Adjustment`), con `Ajustes.AumentarSaldos` | B |
| Bajar o trasladar aportes y ahorros | Captaciones: retiro sin efectivo por el contrato con recaudador `Ajuste` y su puente; traslado existente | B |
| Un solo comprobante | opción `Accounting.AdjustmentNoteSingleVoucher`, como `CashReceiptSingleVoucher` | C |

### Guardas de arquitectura

- `LasNotasDeAjusteNoEscribenTablasDeLosModulos`: el orquestador sólo llama comandos y contratos.
- `ElComprobanteDeLaNotaSoloLoReversaLaNota`.
- Las existentes siguen: `CarteraNoConoceContabilidad`, `LasCuentasSeTocanSoloPorElContrato`, `NadieEscribeElLibroDeCarteraFueraDelRegistro`.

## Orden de los cerrojos

El orquestador toma los de Recaudo antes que los de Cartera y Captaciones, como la recogida (`IRecogidaEnRecaudo.TomarCerrojosAsync`), y los de
Contabilidad al final; la numeración de la nota, del recibo y del comprobante va después de todos.

## Entregas y pruebas

1. **A** — un PR: documento, grilla, plano con su ventana y su guía, revisión, aprobación, aplicación y anulación de lo de la caja (abonar créditos,
   subir aportes y ahorros, conceptos varios, facturas, saldos a favor y anticipos) y las cuentas. Casos de prueba de la revisión (cuadre, parámetros,
   permisos, huella), e2e del ciclo completo en PostgreSQL y SQL Server, y una prueba del puente en cero.
2. **B** — otro PR: bajar y subir conceptos de crédito, bajar y trasladar aportes y ahorros, con sus reversos.
3. **C** — opcional: un solo comprobante.

## Riesgos

- **Fecha valor anterior** recalcula el crédito y puede redistribuir pagos posteriores (`EfectoEnElLibro`): la vista previa lo muestra y la anulación lo
  deshace.
- **Reverso de la condonación** no existe hoy: la B lo construye; sin él, una nota con «bajar concepto» no se podría anular.
- **Volumen**: 1.000 líneas en una transacción es el tope inicial; si el piloto muestra tiempos altos se baja el tope o se aplica por tandas con la nota en
  `Aplicando`.
- **La cuenta puente** debe existir en las matrices de Recaudo y de Cartera; la completitud lo muestra antes de usar la opción.

## Decisiones tomadas (confirmar)

- D1. La misma persona aprueba sólo con `Ajustes.UnaPersonaHaceTodo` (pedido del dueño). Defecto: No.
- D2. Subir saldos sólo con `Ajustes.AumentarSaldos` (pedido del dueño). Defecto: vacío.
- D3. Contrapartidas: los motivos proponen la cuenta y la cuenta libre exige el permiso `.FreeAccount`.
- D4. No se pasa valor entre asociados (`Ajustes.CrucesEntrePersonas = No`).
- D5. Se construye primero la entrega A.
