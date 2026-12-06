# 035 — Notas de ajuste de cartera

**Rama**: `035-ajustes-de-cartera` · **Creada**: 2026-12-04 · **Estado**: especificada, sin código; espera la aprobación del dueño
**Base**: Recaudo y Tesorería (015), la recogida en el desembolso (028), la 031 (saldos a favor en la caja), el egreso directo (030/034), las corridas
masivas de aportes y el cargo masivo (026), la plataforma de plantillas (012/016) y el motor de aprobaciones (012).

**Entrada** (dueño, 2026-12-04):
- «Como se realizó el proceso de cargue de saldos iniciales y ya estamos en producción, hemos detectado que algunos conceptos no se debieron cargar.» Pide
  pagar o condonar un crédito contra la cuenta de donde salió el dinero, la de un fondo o un saldo a favor; bajar intereses causados; subir o bajar aportes.
- «Abonar a conceptos de cartera con cuentas contables que están en saldos a favor o en cuentas por pagar al asociado», y cargar en los saldos iniciales
  un concepto a favor que se cruce después.
- «Una opción que permita hacer ajustes de todos los tipos en cartera, como Recaudo pero más flexible, que permita llevar contrapartidas contables, y
  varias: una combinación entre las transacciones de contabilidad y los recaudos de cartera, mucho más flexible pero segura y con permisos especiales.»
- Ajustes del dueño al plan: (1) aumentar saldos, por un parámetro; (2) que la misma persona pueda aprobar, por un parámetro; (3) cargar desde un plano en
  Excel con todas las condiciones, en una ventana emergente, con los pasos en un archivo que se vea o se descargue, sobre la misma pantalla donde se llenan
  los datos después del encabezado, con vista previa y todas las reglas validadas antes de procesar.

## Problema

1. **Lo de Cartera no se mueve desde Comprobantes** (`Accounting.Document.ModuleOwned`), y en Cartera la contrapartida es siempre fija: el pago entra por la
   caja, la nómina o el cruce del retiro; la condonación va al deterioro y después al gasto; el cargo sólo existe para el gasto de cobranza. Nadie puede
   decir «este abono sale de la cuenta del fondo» o «este saldo a favor sale de la cuenta por pagar al asociado».
2. **Aportes y ahorros** sólo suben con dinero (consignación) y sólo bajan por retiro o traslado; no hay ajuste contra una cuenta.
3. **Las correcciones de la carga** (plantillas de corrección y anulación de la carga) no generan comprobante: la contadora arma el ajuste a mano.
4. **Los saldos a favor** se cargan al corte y se usan en la caja, pero no nacen ni se liquidan contra una cuenta contable.
5. Cada caso se resuelve hoy con un rodeo distinto (egreso y recibo en la misma caja, comprobante manual, cambios por la base de datos).

## Requisitos

### El documento

- **FR-001** Opción nueva **Cartera › Ajustes** (`/cartera/ajustes`): la **nota de ajuste de cartera**, con consecutivo propio, estados `Borrador →
  PorAprobar → Aplicada` y `Anulada`, y una lista con filtros (fecha, estado, persona, motivo, usuario, número).
- **FR-002** **Encabezado primero**: fecha, fecha valor (la de hoy por defecto), alcance (**un asociado** o **varios**, éste sólo desde el plano), el
  asociado (en «un asociado»), el **motivo** (catálogo de FR-012), la descripción (obligatoria) y el soporte adjunto. La grilla de movimientos se habilita
  **sólo después de guardar el encabezado** como borrador; manual o desde el plano, los datos siempre se llenan en esa misma grilla.
- **FR-003** **Una grilla, como un comprobante**. Cada línea lleva la **persona** del ajuste (fija en «un asociado») y es de una de estas clases:

  | Clase | Operaciones | Entrega |
  |---|---|---|
  | Crédito | **Abonar** con las modalidades de la caja (cuota del período, vencido, anticipo, abono extraordinario a capital, cuota específica, valor libre, cancelación) | A |
  | Crédito | **Bajar un concepto** (capital, interés corriente, mora, seguro, otros) contra la contrapartida | B |
  | Crédito | **Subir un concepto** (interés, mora, seguro, otros; capital sólo si el parámetro lo dice) | B |
  | Aportes o ahorro | **Subir** (consignar sin dinero, con la modalidad de la caja) | A |
  | Aportes o ahorro | **Bajar** (retiro sin efectivo) y **trasladar** a otro producto de la misma persona | B |
  | Saldo a favor | **Crear** y **usar** el saldo a favor de la persona en Recaudo | A |
  | Anticipo de concepto | **Crear** y **usar** (los conceptos marcados «Anticipo») | A |
  | Factura a crédito de Comercial | **Abonar** | A |
  | Concepto vario | Como en la caja (incluidos los descuentos de la 032) | A |
  | **Cuenta contable** | **Débito** o **crédito** a una cuenta, con tercero, centro de costo, sucursal y documento cruce | A |

- **FR-004** **El documento cuadra por persona**: cada línea de producto tiene su efecto contable (bajar un crédito o usar un saldo a favor es un crédito
  a la cartera o un débito al pasivo, y así), y la grilla muestra por persona y en total **débitos, créditos y la diferencia por cuadrar**. Con
  `Ajustes.CrucesEntrePersonas = No` (defecto), lo de una persona sólo cuadra con líneas de esa misma persona: no se pasa valor de un asociado a otro.
- **FR-005** **Las cuentas**: sólo se ofrecen y se admiten las cuentas de movimiento, activas y **habilitadas para Ajustes de cartera** (la contadora las
  marca en el plan de cuentas), con las reglas de la cuenta de siempre (exige tercero, centro, sucursal, documento cruce; bancaria; de impuesto). Sin el
  permiso de **cuenta libre**, la persona sólo usa la cuenta que propone el motivo.

### Las reglas (lo que valida «Revisar» y otra vez al aplicar)

- **FR-006** **Revisar** no graba nada y valida, línea por línea y en total: permisos y alcance de sucursal; parámetros; estado del producto; la
  **simulación** de cada contrato (obligaciones, cuentas, Recaudo); las reglas de cada cuenta; período contable y de Cartera abiertos en la fecha valor; la
  matriz completa para el puente y los hechos (validación previa de `Contabilidad.FaltaDeRegla`); el cuadre (FR-004); duplicados; listas restrictivas.
  Muestra los errores y avisos por línea y campo, un resumen (líneas, personas, totales por clase y operación) y la **vista previa de los comprobantes**.
- **FR-007** **Huella**: revisar calcula la huella del contenido; enviar a aprobación, aprobar y aplicar la exigen igual. Si algo cambió (la nota o los
  saldos de los productos), se rechaza con `Lending.Adjustment.PreviewChanged` y hay que revisar otra vez.
- **FR-008** **Fecha valor anterior a hoy** sólo con el permiso de fecha anterior, nunca en un período cerrado (contable o de Cartera) y dentro de lo que
  admita cada contrato.
- **FR-009** **Aumentar saldos, por parámetro** (pedido del dueño): `Ajustes.AumentarSaldos` (LND, general o por línea, con vigencia) es la lista de lo que
  se puede subir: `Capital`, `Interes`, `Mora`, `Seguro`, `Otros`, `Aportes`, `Ahorros`, `SaldoAFavor`, `Anticipos`. **Vacía de fábrica**: sólo se baja o se
  abona. Lo que no está en la lista se rechaza con `Lending.Adjustment.IncreaseNotAllowed`.

### Seguridad

- **FR-010** **Permisos nuevos** (los siembra la API): `Lending.Adjustments.View`, `.Register`, `.Approve` (con monto máximo por permiso,
  `SEC_PermissionAmountLimits`), `.FreeAccount`, `.Backdate`, `.Import`, `.Void`. Ningún rol existente los recibe; los asigna el administrador.
- **FR-011** **Aprobación**: toda nota pasa por el motor de aprobaciones (niveles por monto, aprobador con segundo factor). **La misma persona puede
  aprobar** si `Ajustes.UnaPersonaHaceTodo = Sí` (LND, **No** de fábrica, pedido del dueño); siguen rigiendo su monto máximo y el segundo factor, y la
  auditoría marca `withoutSecondPerson`. Con No, quien registra no aprueba (`Lending.Segregation.Conflict`).
- **FR-012** **Motivos de ajuste** (`/cartera/ajustes/motivos`): código, nombre, cuenta propuesta (opcional), si exige soporte siempre, si se permite en
  «varios asociados», activo. El motivo queda en cada nota y en el estado de cuenta.
- **FR-013** **Soporte**: obligatorio desde `Ajustes.SoporteDesdeMonto` (LND, 0 de fábrica = siempre) o si el motivo lo exige.
- **FR-014** **Auditoría**: un evento por paso (`Lending.Adjustment.Drafted`, `.Reviewed`, `.Submitted`, `.Approved`, `.Applied`, `.Voided`), con la huella
  del plano cuando viene de uno.

### Aplicar y anular

- **FR-015** **Aplicar es todo o nada**, en una transacción: los productos por sus contratos y el comprobante de las cuentas; si una sola línea falla, no
  queda nada y la nota sigue `PorAprobar` con el error.
- **FR-016** **Contabilidad**: el comprobante de la nota (tipo de `Ajustes.TipoDeComprobante`, uno manual que crea la cooperativa; sin él no se aplica)
  lleva las líneas de cuenta y el **puente «Ajustes de cartera por aplicar»**; los módulos contabilizan cada producto como siempre contra ese mismo puente,
  que **queda en cero**. El comprobante de la nota **no se reversa desde Comprobantes**: sólo anulando la nota.
- **FR-017** **Anular** (con `.Void`, motivo y la misma regla de aprobación) reversa todo junto: los recibos sin caja, las operaciones de Cartera y de
  Captaciones y el comprobante de la nota. Si un producto ya no admite el reverso, la anulación se rechaza y dice cuál.
- **FR-018** **Estado de cuenta e informes**: cada movimiento muestra el número de la nota y el motivo; informe «Ajustes de cartera» por período, motivo,
  usuario, persona, clase y cuenta, exportable.

### El plano (pedido del dueño)

- **FR-019** En la nota guardada como borrador, el botón **«Cargar desde plano»** abre una **ventana emergente** con tres pasos:
  1. **Ver los pasos**: la guía de la plantilla (qué es cada columna, valores admitidos, ejemplos por clase de línea, reglas y errores frecuentes) se ve
     dentro de la ventana y se descarga en PDF. La genera el sistema desde la definición de la plantilla, así nunca se desactualiza.
  2. **Descargar la plantilla** (`lending.adjustments`): un libro con la hoja de movimientos (encabezados en la fila 1, las mismas columnas que la grilla), la
     hoja de instrucciones y la de listas (clases, operaciones, conceptos, modalidades) con validación de datos en las celdas.
  3. **Subir el archivo**: elegir si **reemplaza** o **agrega** a las líneas del borrador.
- **FR-020** Las filas del archivo **llenan la grilla de la nota**, debajo del encabezado, y la ventana se cierra. De ahí en adelante es lo mismo que lo
  digitado: se corrige en la grilla, se **revisa** con todas las reglas de FR-006 y se ve la vista previa. Errores de forma (columna que no existe, valor
  que no se entiende) se muestran por fila y columna antes de llenar la grilla, y se pueden bajar en Excel con la columna «resultado».
- **FR-021** **Nada se procesa con un error**: «Enviar a aprobación» y «Aplicar» se habilitan sólo con la revisión sin errores y la huella vigente.
- **FR-022** Hasta `Ajustes.MaximoDeLineas` (LND, 1.000 de fábrica) por nota; un archivo más grande se parte en varias notas.

## Fuera de alcance

- **Corregir la apertura contable** (cambiar líneas de la `AP` contabilizada con una nota de ajuste de apertura): otra especificación.
- Mover valor entre asociados distintos (sólo con `Ajustes.CrucesEntrePersonas`, que queda definido pero apagado; su uso se revisa aparte).
- Un solo comprobante para la nota y los módulos (entrega C, opcional).
- Ajustar créditos castigados, en insolvencia o en cobro jurídico: se rechazan con su motivo en esta versión.

## Criterios de éxito

- **SC-001** Una persona con los permisos baja $50.000 de capital de un crédito de la carga contra la cuenta de un fondo, con soporte y aprobación, y el
  crédito, el estado de cuenta, el comprobante y la conciliación de Cartera contra Contabilidad quedan cuadrados sin comprobante manual.
- **SC-002** Un plano con 300 saldos a favor contra una cuenta por pagar al asociado se carga, se revisa con todos sus errores en una pasada, se corrige y se
  aplica de una vez; después la caja usa esos saldos con el medio «Saldo a favor».
- **SC-003** Con `Ajustes.UnaPersonaHaceTodo = Sí` una sola persona registra, aprueba y aplica; con No, la segunda persona es obligatoria.
- **SC-004** Con `Ajustes.AumentarSaldos` vacío, ninguna nota sube un saldo.
- **SC-005** Anular una nota deja los productos y la contabilidad como estaban, con todo el rastro.
- **SC-006** De fábrica nada cambia en ninguna cooperativa: sin permisos asignados, sin tipo de comprobante y sin cuentas habilitadas, la opción no aplica nada.
