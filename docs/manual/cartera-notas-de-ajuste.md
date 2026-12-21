# Cartera: notas de ajuste

> Feature 035 (pedido del dueño del 2026-12-04), entrega A. Especificación: `specs/035-ajustes-de-cartera/`.

Una **nota de ajuste de cartera** hace en un solo documento lo que antes pedía pasar por la caja o digitar un comprobante a mano:

- abonar créditos, consignar en cuentas de aportes o ahorro, abonar facturas a crédito y conceptos varios, **sin dinero**;
- crear o usar saldos a favor y anticipos de concepto;
- llevar la contrapartida a una o varias **cuentas contables**, con su tercero, centro de costo, agencia y documento cruce.

Es como un recibo de caja, pero más flexible: el medio es la nota misma y la contrapartida la elige quien la prepara.

**La nota cuadra por persona**: lo que entra a los productos de cada asociado sale de sus cuentas contables o de sus saldos, y no se pasa valor de
un asociado a otro. Con `Ajustes.CrucesEntrePersonas` en «Sí» **basta que cuadre la nota**: una persona puede llevar el débito y otra el crédito, y
la revisión sólo avisa de lo que no cuadra por persona (ver «Cruces entre personas»).

**Se revisa antes de enviarla**: la revisión mira todas las reglas de Cartera, Recaudo y Contabilidad sin grabar nada.

**La aprueba otra persona**, y al aprobarla **se aplica entera o no se aplica nada**.

Pantallas:

- **Cartera → Notas de ajuste** (`/cartera/ajustes`): la lista.
- `/cartera/ajustes/{id}`: el detalle.
- `/cartera/ajustes/motivos`: los motivos.

## 1. Qué hace cada línea

Cada línea es de una persona y va de un lado, como en un comprobante: crédito si baja lo que la persona debe o sube lo que se le debe, débito si
es lo que paga.

| Clase | Operación | Lado | Qué pasa al aplicar |
|---|---|---|---|
| Crédito | Abonar (modalidad: valor libre, vencido, cuota del ciclo, anticipo, abono a capital o cancelación) | Crédito | Pago por el contrato de obligaciones |
| Cuenta de aportes o ahorro | Consignar (libre o por cuotas) | Crédito | Consignación por el contrato de cuentas |
| Cuenta de aportes o ahorro | Bajar (si `Ajustes.BajarCuentas` lo deja) | Débito | Retiro de la cuenta sin dinero, por Captaciones (ver «Bajar una cuenta») |
| Factura a crédito | Abonar | Crédito | Abono a la cuenta por cobrar comercial |
| Concepto vario (de ingreso) | Abonar | Crédito | Como en la caja |
| Saldo a favor | Crear / Usar | Crédito / Débito | Crea un saldo a favor de la persona o usa uno disponible |
| Anticipo de concepto | Crear / Usar | Crédito / Débito | Igual, sobre el anticipo del concepto |
| Cuenta contable | Débito / Crédito | El que diga | Una línea del comprobante de la nota |

**Los abonos y consignaciones** de cada persona van en **un recibo sin caja** de Recaudo:

- clase de documento «Nota de ajuste de cartera»;
- medio del sistema «Ajuste de cartera» (`AJUSTE`);
- número de la nota en la referencia;
- clave del recibo `AJU:{nota}:{persona}`; cada abono o consignación, `REC:AJU:{nota}:{persona}:{n}`, porque los contratos de Cartera y Captaciones
  sólo admiten de Recaudo claves que empiezan con `REC:`.

En el estado de cuenta, el pago sale con ese recibo, y el movimiento dice «Nota de ajuste AJ-… · motivo» (sin motivo, la justificación). Al anular la
nota, su reverso dice «Anulación de la nota de ajuste AJ-…». Lo mismo en el detalle del crédito y en los movimientos de la cuenta.

**Los saldos a favor y los anticipos** se mueven en Recaudo con el hecho `SaldoAFavorAjustado`.

**Bajar una cuenta** (desde el 2026-12-10) saca valor de una cuenta de aportes o de ahorro **sin dinero** para llevarlo, en la misma nota y a la
misma persona, a otra línea: otra cuenta, un crédito, un concepto o una cuenta contable. Lo aplica Captaciones como un retiro del recaudador
«Nota de ajuste» (`AJU`), con la clave `AJU:{nota}:L{línea}` y un número `AJC-…` que queda en la columna «Recibo» de la línea. No va en el recibo
sin caja. Reglas:

- sólo si `Ajustes.BajarCuentas` incluye la clase de la cuenta (`Aportes`, `Ahorros`); de fábrica no baja ninguna;
- no cobra GMF ni cargos, no cuenta para los topes del día ni para los retiros gratuitos del titular, y no reactiva una cuenta inactiva;
- toma del disponible de la cuenta (saldo menos lo retenido, embargado y en canje); si no alcanza, no se aplica nada;
- **aportes**: no deja al asociado por debajo del aporte mínimo de su línea, contando sus otras cuentas de aportes y lo que la misma nota les
  consigna antes; no deja **en cero** los aportes de quien tiene créditos vivos; y no deja el capital de la entidad por debajo de su mínimo. La
  baja se reparte entre los conceptos de la cuenta como un débito de aportes;
- el movimiento dice «Nota de ajuste AJ-… · motivo»; no se reversa desde la cuenta: se anula la nota, que lo reversa con todo lo demás.

Dentro de cada persona, la nota aplica primero el recibo (lo que consigna), después las bajas y por último los saldos a favor.

**Las cuentas contables** van en **un comprobante** del tipo que diga `Ajustes.TipoDeComprobante`. Ese comprobante salda el puente.

## 2. Preparar (una sola vez)

### Contabilidad (la contadora)

1. **Plan de cuentas.** En cada cuenta que se vaya a usar como contrapartida, marque el módulo **«Ajustes de cartera»**. Una nota sólo admite cuentas
   que cumplan tres condiciones:
   - de movimiento;
   - activas;
   - habilitadas para ese módulo.

   Con `Ajustes.CualquierCuentaDelPlan` en «Sí» (ver «Cualquier cuenta del plan» en §5) basta la primera: la nota acepta cualquier auxiliar del
   plan, aunque esté inactiva o no esté habilitada para Ajustes.
2. **Tipo de comprobante.** En **Contabilidad → Tipos de comprobante**, cree uno de uso **«Módulo»** y módulo **«Ajustes de cartera»** (por ejemplo `AJ`).
   **Póngalo en el parámetro** `Ajustes.TipoDeComprobante` (Cartera → Parámetros). Sin él, una nota con líneas contables no se aplica y la revisión lo
   dice. Lo contabilizado con ese tipo **no se reversa desde Comprobantes**: se anula la nota.
3. **El puente.** En **Recaudo → Matriz contable**, ponga la cuenta del rol **«Ajustes de cartera por aplicar»** (`PuenteDeAjustes`). La usan el medio
   `AJUSTE` de los recibos, los saldos ajustados y la línea de puente del comprobante, con las mismas dimensiones. Por eso queda **en cero por
   nota y por persona**. Si falta, la revisión lo dice.

   La completitud de la matriz lo muestra como **«Opcional: se exige al usarlo»** y **no lo cuenta**. Así una cooperativa que no usa notas activa
   Recaudo al 100 % sin esa cuenta. Quien sí las usa la necesita antes de aplicar la primera.
4. **Para bajar cuentas** (sólo si `Ajustes.BajarCuentas` tiene algo). En **Contabilidad → Cartera → Matriz**, cree la regla del rol **«Recaudo por
   aplicar»** con el recaudador **«Nota de ajuste»** y la **misma cuenta del puente** del paso 3. La baja la contabiliza Cartera (retiro de la
   cuenta: débito al capital de captación o a los aportes sociales, crédito a esa cuenta); como es la del puente, el puente queda en cero por persona.
   Si falta o es otra cuenta, la revisión de la nota lo dice en la línea.

### Recaudo

- En **Recaudo → Configuración → Tipos de documento**, cree un tipo de la clase **«Nota de ajuste de cartera»**.
- El medio **«Ajuste de cartera»** (`AJUSTE`) lo deja la semilla. Debe estar activo. No se ofrece en la caja ni en el punto de venta.
- Sin el tipo o sin el medio, la revisión dice qué falta.

### Motivos

En **Notas de ajuste → Motivos** se definen las causas de las notas: cruce de aportes, corrección de una aplicación, saldo inicial, etc. Cada motivo
tiene:

- código y nombre;
- **la cuenta contable que propone**: al elegir el motivo, la línea contable la trae. Usar otra cuenta exige el permiso «cuenta libre»;
- si **exige soporte**.

### Permisos

**Ningún rol integrado los trae.** El administrador los asigna en Seguridad → Roles. Sólo la lectura llega sola: los perfiles sugeridos de sólo
consulta de Cartera (contador, auditor y revisor fiscal) traen `Lending.*.Read`, que incluye `Lending.Adjustments.Read`. Quien se asigna un rol con
permisos que no tiene recibe `Security.Users.SelfEscalation`: el rol de las notas se lo asigna otro administrador.

| Permiso | Para |
|---|---|
| `Lending.Adjustments.Read` | Ver las notas, sus líneas y su comprobante (con datos personales) |
| `Lending.Adjustments.Register` | Preparar, revisar, enviar, retirar y descartar notas; administrar los motivos |
| `Lending.Adjustments.Approve` | Aprobar (y aplicar) o devolver. Se puede poner un monto máximo por atribución |
| `Lending.Adjustments.FreeAccount` | Usar una cuenta contable distinta de la que propone el motivo |
| `Lending.Adjustments.Backdate` | Fecha valor anterior a hoy |
| `Lending.Adjustments.Import` | Cargar las líneas desde el plano |
| `Lending.Adjustments.Void` | Anular una nota aplicada |

### Parámetros (Cartera → Parámetros, grupo «Ajustes»)

| Parámetro | De fábrica | Qué decide |
|---|---|---|
| `Ajustes.UnaPersonaHaceTodo` | No | Con «Sí», quien preparó, cambió, revisó o envió la nota puede aprobarla. Con «No», la aprueba otra persona |
| `Ajustes.BajarCuentas` | (vacío) | Qué cuentas puede **bajar** una nota: `Aportes`, `Ahorros`, o las dos separadas por coma. Vacío: ninguna. Puede ir por línea |
| `Ajustes.AumentarSaldos` | (vacío) | Qué puede **subir** una nota: `Aportes`, `Ahorros` (consignar sin dinero), `SaldoAFavor`, `Anticipos` (crearlos). También `Capital`, `Interes`, `Mora`, `Seguro` y `Otros`, reservados para la entrega B. Vacío: ninguno. Se separan con coma; puede ir por línea de crédito |
| `Ajustes.CrucesEntrePersonas` | No | Con «Sí», basta que cuadre la nota: el valor puede pasar de un asociado a otro y lo que no cuadra por persona sólo se avisa. Con «No», cada persona cuadra sola |
| `Ajustes.CualquierCuentaDelPlan` | No | **Ajustes: aceptar cualquier cuenta del plan.** Con «Sí», la nota usa cualquier cuenta auxiliar del plan, aunque esté inactiva o no esté habilitada para «Ajustes de cartera» (ver §5). Siguen rigiendo las demás reglas de la cuenta. Con «No», sólo cuentas activas y habilitadas |
| `Ajustes.SoporteDesdeMonto` | 0 | Total de la nota desde el cual se exige soporte. 0: siempre |
| `Ajustes.ExigeSoporte` | Sí | Con «No», la nota avanza sin soporte y la revisión sólo avisa. El motivo marcado «exige soporte» lo sigue exigiendo |
| `Ajustes.UnSoloComprobante` | No | Con «Sí», la nota entera va en **un solo comprobante** del tipo de `Ajustes.TipoDeComprobante` (ver §5) |
| `Ajustes.MaximoDeLineas` | 1.000 | Líneas por nota (1 a 5.000). Un archivo más grande se parte en varias notas |
| `Ajustes.TipoDeComprobante` | (vacío) | El tipo de comprobante de las líneas contables (ver arriba) |

## 3. El recorrido

1. **Encabezado.** En «Nueva nota», diga:
   - la fecha valor (anterior a hoy, sólo con `Backdate`);
   - la oficina;
   - el motivo y la descripción;
   - y oprima «Crear la nota». Queda en **borrador** con su número `AJ-…`.

   Después se sube el **soporte**: queda colgado de la nota, se puede subir sólo mientras es borrador y no se borra nunca. Es obligatorio desde
   `Ajustes.SoporteDesdeMonto` mientras `Ajustes.ExigeSoporte` diga «Sí», y siempre si el motivo lo exige.
2. **Líneas.** Debajo del encabezado está la grilla, como la de Comprobantes: **una línea por renglón**, columnas de ancho fijo y sin desplazamiento
   horizontal (lo largo se corta con «…» y se lee completo al pasar el ratón). En cada fila:
   - la persona: su documento y, debajo, su nombre; `≡` abre su estado de cuenta;
   - la clase;
   - el producto, el concepto o la cuenta contable;
   - la modalidad;
   - el valor, en la columna **Débito** o **Crédito**. **La columna dice la operación**, como en Comprobantes: al crédito se abona, se consigna o se
     crea el saldo a favor o el anticipo; al débito se usa el saldo o el anticipo. En una cuenta contable, el lado;
   - el detalle;
   - `⧉` duplica, `⚖` cuadra la persona, `×` quita. Los tres se ven siempre, también a 1366 px de ancho.

   **Bajo la línea activa sale un medio renglón** con lo que no cabe en ella:
   - de un **producto**: el nombre de la persona, la operación, el saldo (lo que cancela el crédito, lo vencido con sus días, lo exigible y la cuota; lo
     disponible y las cuotas pendientes de la cuenta) y **cómo quedaría** con todas las líneas de la nota sobre ese producto. En rojo, si se voltea:
     un crédito al que le sobra el abono o un saldo a favor que no alcanza;
   - de una **cuenta contable**: la cuenta con su saldo, el **tercero** (de fábrica, la persona de la línea; `≡` o **F7** lista los terceros con saldo
     en la cuenta), el **documento cruce con su tipo** (`≡` o **F8** lista los documentos del tercero con saldo), el centro de costo y la sucursal,
     según lo que exija la cuenta, **cada uno con su saldo**, y cómo quedaría. Si la nota deja la cuenta contra su naturaleza, lo dice (sólo aviso).
     Son los mismos componentes y las mismas consultas del comprobante, por las rutas de la nota y con su permiso; los saldos son los contabilizados a
     la fecha valor.

   **La modalidad se sugiere** (en cursiva) cada vez que cambian el producto o el valor, mientras no la cambie a mano. No obliga a nada:

   | Clase | Si | Sugiere |
   |---|---|---|
   | Crédito | El valor alcanza lo que lo cancela | Cancelación total |
   | Crédito | Tiene vencido y el valor cabe en él | Lo vencido |
   | Crédito | Sin vencido, el valor es la cuota del ciclo | La cuota del ciclo |
   | Crédito | Otro caso | Valor libre |
   | Aportes o ahorro | Tiene cuotas pendientes y el valor cabe en ellas | Cuotas |
   | Aportes o ahorro | Otro caso | Libre |

   Los totales van **en un pie aparte, bajo la grilla**: débitos, créditos y la diferencia (o «Cuadrada»), cada cifra entera, sin «$» ni «COP», por
   grande que sea. «Guardar las líneas» reemplaza todas las del borrador. Si hay muchas, las líneas se desplazan solas dentro de la grilla.

   **Al elegir la persona** sale su **estado de cuenta** en una ventana: sus créditos con la mora, lo vencido, lo exigible, la cuota del ciclo y lo que
   vale cancelarlos; sus cuentas, sus facturas a crédito, su saldo a favor y sus anticipos, todo sin «COP». «Ver cuotas» muestra las cuotas pendientes
   del crédito con **todos sus rubros**: capital, interés corriente, interés de mora, seguro, administración y otros (en una vencida, lo que debe de cada
   uno; en una por vencer, los del plan). Se **marcan los rubros y las cuotas** que se quieren —de entrada, todos los rubros de las cuotas vencidas— y
   «Usar lo marcado» pone **la suma** como valor de la línea, en modalidad valor libre. Marcar sirve para calcular cuánto abonar: Cartera lo aplica
   **según la prelación del crédito**, como cualquier abono de valor libre, no rubro por rubro. Un clic en un valor, o en «Usar», llena la línea con la
   clase, el producto, la modalidad y el valor, y deja el cursor en el valor.

   **Las líneas contables** buscan la cuenta por código o nombre, como Comprobantes, entre las habilitadas para «Ajustes de cartera» (con `Ajustes.CualquierCuentaDelPlan`, entre todas las auxiliares). Lo que la cuenta
   pide va en el medio renglón. El documento cruce lleva **tipo** (los de Contabilidad: FV, CC…) y número; sin tipo se contabiliza como `OT`, como
   antes. **Al salir de cada campo** la línea se valida con las reglas de la cuenta —las mismas con que se contabiliza— y el error se ve debajo de la
   línea.

   **Lo que la cuenta pide lo dice el servidor** con cada línea guardada, como está hoy en el plan de cuentas. Por eso una cuenta habilitada para
   Ajustes después de abrir la nota sigue mostrando su centro de costo, su cruce o su sucursal después de guardar. Hasta el 2026-12-11 la pantalla
   tomaba las reglas de la lista de cuentas leída al abrir: con una cuenta habilitada después, al guardar desaparecía el centro de costo que la
   cuenta exigía y la revisión rechazaba la nota sin forma de corregirla (había que recargar la página). La cuenta que propone el motivo se vuelve a
   leer si no estaba en esa lista.

   **Con el teclado** (y con los botones de la barra de abajo):

   | Tecla | Qué hace |
   |---|---|
   | Enter | Siguiente campo. En el último de una línea, va a la siguiente; en la última, abre una línea nueva |
   | F2 | Buscar la cuenta de la línea contable |
   | F3 | Línea nueva debajo de la activa, con la misma persona |
   | F4 | Elegir la persona de la línea |
   | F5 | El estado de cuenta de la persona de la línea |
   | Ctrl+D | Duplicar la línea |
   | F6 | Cuadrar la persona: una línea contable con la cuenta del motivo por lo que le falta |
   | Ctrl+Supr | Quitar la línea |
   | F7 | Terceros con saldo en la cuenta de la línea contable |
   | F8 | Documentos cruce con saldo del tercero |
   | F9 | Guardar las líneas |
   | F10 | Revisar |
   | Ctrl+Alt+P | Cargar desde plano |

   F7 y F8 son las mismas del comprobante; hasta la entrega E eran el plano y «Revisar».
3. **Revisar.** La revisión no graba nada. Dice:
   - **los problemas**: los que bloquean y los avisos, con fila y campo;
   - **el cuadre de cada persona** (con cruces entre personas, la diferencia de cada una es un aviso y lo que bloquea es que no cuadre la nota);
   - **los recibos que saldrán**;
   - **el comprobante previsto**, validado por el contrato contable.

   **Avisa** (sin bloquear) de **lo que la nota deja volteado o sobregirado**, sumando todas sus líneas sobre el mismo producto:
   - a un crédito le abona más de lo que lo cancela a la fecha valor (lo que sobra no lo recibe el crédito), o le abona justo la cancelación sin la
     modalidad «Cancelación», o tiene «Cancelación» con otro valor;
   - a una cuenta con «Cuotas» le consigna más de lo pendiente, o no tiene cuotas exigibles;
   - una cuenta contable queda contra su naturaleza —por documento cruce si la cuenta lo exige, por tercero si lo exige, o la cuenta— y fue la nota la
     que la empujó. Se consultan a lo sumo 60 saldos contables por revisión; si hay más, lo dice.

   Además **ensaya** los recibos y saldos contra Cartera y Recaudo en una transacción aparte que siempre se revierte. Lo que esos contratos
   rechazarían lo dice aquí: un crédito sin saldo, una cuenta cerrada, una factura ya pagada. La revisión sella una **huella** del contenido.
4. **Enviar a aprobar.** Exige la huella de la última revisión. Si algo cambió después, hay que revisar otra vez. La nota queda **por aprobar** y
   aparece en la bandeja de aprobaciones (fuente «Nota de ajuste de cartera»). La bandeja la muestra como «Nota de ajuste AJ-… · descripción»,
   cortada a 80 caracteres y terminada en «…» si la descripción es larga; la nota conserva la descripción entera. Hasta el 2026-12-09 una
   descripción de más de unos 50 caracteres hacía fallar el envío con «Ocurrió un error inesperado».
5. **Aprobar.** Lo decide quien tiene `Approve`, con un monto máximo suficiente, desde la nota o desde la bandeja. No la aprueba nadie que la
   haya **preparado, cambiado (encabezado o líneas, por la grilla o el plano), revisado o enviado**, salvo `Ajustes.UnaPersonaHaceTodo`. La nota
   anota a cada uno y los conserva aunque la devuelvan a borrador. **Aprobar aplica**, en la misma transacción:
   - vuelve a revisar todo y exige la misma huella;
   - emite los recibos, mueve los saldos y contabiliza el comprobante.

   Si algo cambió o un contrato la rechaza, la aprobación no queda: quien aprueba ve el error y la nota sigue por aprobar.
6. **Devolver o retirar.** Quien aprueba puede devolverla con motivo. Quien la envió puede retirarla. En los dos casos vuelve a **borrador**.
7. **Anular** (con `Void` y motivo). Anula, con fecha de hoy y todo o nada:
   - sus recibos, con el espejo de su asiento;
   - lo que hizo con saldos a favor y anticipos;
   - su comprobante, que se reversa.

   No se anula si un saldo que creó ya se usó, o si un contrato ya no admite deshacer lo suyo (por ejemplo, un crédito con pagos posteriores). La
   nota lo dice y no anula nada.
8. Un borrador que no sirve se **descarta** (queda de baja).
9. **Imprimir** (botón arriba, junto al estado, o Ctrl+P; basta `Lending.Adjustments.Read`). Baja la nota en PDF, carta vertical, en cualquier
   estado. Lleva:
   - la empresa;
   - el número, la fecha valor y el estado;
   - la oficina, el motivo, la descripción, el comprobante contable que dejó y, si se anuló, cuándo y por qué;
   - las líneas **por persona**, con el documento y el nombre, y en cada línea el producto, la operación, el detalle, el débito o crédito y el
     recibo sin caja que produjo;
   - el subtotal de cada persona, los totales y las firmas de quien elaboró, quien aprobó y quien revisó.

   La nota que no está aplicada sale con una marca de agua: BORRADOR, POR APROBAR, ANULADA o DESCARTADA. Se imprime lo guardado: si hay cambios
   sin guardar en la grilla, la pantalla avisa. Cada impresión queda en la auditoría de exportaciones de Cartera. El asiento contable completo es el
   comprobante `AJ`, que se imprime aparte desde Contabilidad › Comprobantes.

## 4. El plano

Para muchas líneas, el botón **«Cargar desde plano»** del borrador abre una ventana con:

- **los pasos** y la tabla de **columnas** de la plantilla: obligatoria, tipo, qué admite y ejemplo;
- **«Descargar la guía (PDF)»**: los mismos pasos y columnas en un documento para imprimir o compartir. Sale de la misma definición que arma el
  Excel y revisa el archivo, así que no se desactualiza;
- la plantilla vacía, **«Revisar»** (no graba: dice fila por fila qué está mal) y **«Cargar»**.

El archivo (`lending.adjustments`, una hoja «Datos») es **de una sola nota**: la columna `nota` lleva el número del borrador en todas las filas.
Las columnas son:

| Columna | Qué lleva |
|---|---|
| `persona` | Documento; la persona tiene que existir |
| `clase` | `Credito`, `Cuenta`, `SaldoAFavor`, `Anticipo`, `Factura`, `ConceptoVario` o `CuentaContable` |
| `operacion` | `Abonar`, `Consignar` o `Pagar` (los tres son lo mismo), `Bajar` (cuentas), `Crear`, `Usar`, `Debito` o `Credito` |
| `valor` | Hasta 2 decimales |
| `producto` | Número del crédito, de la cuenta o de la factura |
| `concepto` | Código del concepto vario |
| `modalidad` | Del crédito o de la cuenta |
| `cuentaContable` | Código de la cuenta |
| `tercero` | Documento, si no es la persona |
| `centroDeCosto` y `sucursal` | Código o nombre |
| `documentoCruce` | Si la cuenta lo exige |
| `tipoDeCruce` | Código del tipo de documento cruce de Contabilidad (FV, CC…); vacío = `OT` |
| `detalle` | Texto libre |

Cargar **reemplaza las líneas** de la nota y llena su grilla. Las líneas se resuelven igual que en la pantalla: persona, producto, concepto y
cuenta, con un error por fila y columna. Las reglas completas (cuadre, saldos, contratos) las dice después **la revisión de la nota**, como si se
hubieran digitado.

## 5. Contabilidad de una nota

Ejemplo: una cuenta contable (`F`, un fondo) paga 100 de capital de un crédito.

| Comprobante | Débito | Crédito |
|---|---|---|
| Comprobante de la nota (tipo de `Ajustes.TipoDeComprobante`) | F 100 (tercero el asociado) | Ajustes de cartera por aplicar 100 |
| Recibo sin caja (Recaudo, `ReciboEmitido`) | Ajustes de cartera por aplicar 100 (medio `AJUSTE`) | Puente del módulo (Cartera) 100 |
| Pago (Cartera, `PagoAplicado`) | Recaudo por aplicar 100 | Capital del crédito 100 |

Crear un saldo a favor debita el puente y acredita «Saldos a favor de pagadores» (o el concepto del anticipo). Usarlo hace lo contrario.

Bajar 100 de aportes para abonar 100 a un crédito de la misma persona:

| Comprobante | Débito | Crédito |
|---|---|---|
| Retiro de la cuenta (Cartera, `RetiroDeCuentaAplicado`) | Aportes sociales 100 | Recaudo por aplicar, recaudador «Nota de ajuste» (= el puente) 100 |
| Recibo sin caja (Recaudo, `ReciboEmitido`) | Ajustes de cartera por aplicar 100 (medio `AJUSTE`) | Puente del módulo (Cartera) 100 |
| Pago (Cartera, `PagoAplicado`) | Recaudo por aplicar 100 | Capital del crédito 100 |

El puente queda en cero por nota y por persona: la línea del puente de cada persona en el comprobante de la nota salda lo que dejaron sus recibos,
bajas y saldos. La revisión no deja enviar una nota descuadrada.

### Cruces entre personas

Con `Ajustes.CrucesEntrePersonas` en «Sí» (2026-12-18), una nota puede, por ejemplo, recibir 500 en caja a nombre de un asociado, abonar 425 a su
crédito y llevar 75 a una cuenta por pagar de otro asociado:

| Línea | Persona | Débito | Crédito |
|---|---|---|---|
| Caja general | A | 500 | |
| Abono al crédito | A | | 425 |
| Cobros jurídicos (tercero B) | B | | 75 |

A queda con 75 más al débito y B con 75 al crédito: la revisión lo **avisa** en cada uno y deja seguir, porque la nota cuadra. El comprobante de la
nota lleva la caja, la cuenta por pagar y el puente de A por 425, que salda su recibo. B no tiene puente: no tiene recibo ni saldos. Una nota que pasa
valor entre asociados sin cuentas contables (usar el saldo a favor de uno para abonar el crédito de otro) también lleva comprobante, sólo con el puente de
cada persona.

### Cualquier cuenta del plan

Con `Ajustes.CualquierCuentaDelPlan` en «Sí» (2026-12-20, pedido del dueño; «No» de fábrica) las líneas contables de la nota aceptan **cualquier
cuenta auxiliar del plan**, aunque esté **inactiva** o **no esté habilitada** para «Ajustes de cartera». Sólo se sigue exigiendo que sea de
movimiento y que no esté eliminada; el resto de lo que la cuenta pide (tercero, documento cruce, centro de costo, sucursal, base) se exige igual. El
parámetro se lee a la **fecha valor de la nota** y vale en todos los puntos:

- **el buscador** de cuentas de la línea (sin fecha, la de hoy) y los saldos de la línea (terceros, documentos cruce);
- **la validación al salir del campo**, con su comprobante de prueba;
- **la revisión** al enviar y al aprobar (el permiso «cuenta libre» sigue siendo necesario para usar otra cuenta que la del motivo);
- **la cuenta que propone el motivo**, al guardarlo (con el parámetro de hoy);
- **el comprobante** de la nota: lo pide al contrato contable con una bandera propia que sólo perdona las líneas de la nota. **El puente** de Recaudo
  y lo que Cartera contabiliza en el mismo comprobante siguen con sus reglas: su cuenta tiene que estar activa y habilitada para su módulo.

Ningún otro módulo puede pedir eso: una prueba de arquitectura (`SoloLaNotaDeAjusteAceptaCualquierCuenta`) fija que sólo la nota pone la bandera. La
anulación de una nota aplicada así hereda la bandera del comprobante de la nota. Si se apaga el parámetro después, una nota nueva vuelve a las reglas de
fábrica; para anular en un solo comprobante una ya aplicada con una cuenta que sigue inactiva, encienda el parámetro a la fecha de la nota.

### Un solo comprobante

Con `Ajustes.UnSoloComprobante` en «Sí», la nota se contabiliza en **un solo comprobante** del tipo de `Ajustes.TipoDeComprobante`, aunque no
tenga líneas contables. Lleva las cuentas de la nota y, detrás, las líneas que habrían ido en el recibo (Recaudo) y en los pagos y movimientos
(Cartera y Captaciones), resueltas con las mismas matrices. En el ejemplo:

| Comprobante | Débito | Crédito |
|---|---|---|
| Comprobante de la nota | F 100 (tercero el asociado); Ajustes de cartera por aplicar 100 (medio `AJUSTE`); Recaudo por aplicar 100 | Ajustes de cartera por aplicar 100; Puente del módulo 100; Capital del crédito 100 |

El puente sigue en cero. La revisión muestra el comprobante completo y lo valida entero: si una regla de una matriz falta, lo dice antes de enviar.

**Anular** una nota de un solo comprobante deja también un solo comprobante: el reverso del original si lo de los módulos se anula a las mismas cuentas;
si una regla cambió entre tanto, uno nuevo con el espejo de las cuentas de la nota y lo que dicen hoy los módulos.

Las notas aplicadas antes de encender el parámetro se anulan como se aplicaron, en varios comprobantes.

## 6. El informe «Ajustes de cartera»

Está en **Cartera → Informes**, vista «Ajustes de cartera» (`/cartera/informes?vista=adjustments`), y la lista de notas lo abre con «Informe».

**Qué trae.** Una fila por línea de las notas **aplicadas o anuladas** con fecha valor en el rango:

- la nota, su estado, su motivo y su justificación;
- la oficina y la persona;
- la clase y la operación de la línea, el producto o la cuenta contable y el tercero;
- el débito o el crédito;
- el recibo sin caja, el comprobante, quién la elaboró y quién la aprobó.

Los borradores, las pendientes y las descartadas no movieron nada y no salen. Las anuladas salen resaltadas y no suman en los totales. Una fila abre su nota.

**Filtros.** Además del período y la oficina:

- estado (aplicadas o anuladas);
- motivo (su código);
- usuario (quien la elaboró o la aprobó);
- documento de la persona;
- clase de línea;
- cuenta contable (el código o su comienzo: `2450` trae sus auxiliares).

**Permisos.** Ver el informe pide `Lending.Reports.View` y `Lending.Adjustments.Read`. Trae datos de las personas: exportarlo pide además
`Lending.Reports.Export` y `Lending.Reports.ExportPersonalData`.

## 7. Lo que no hace todavía

Lo hacen las entregas siguientes:

- **Entrega B**: bajar o subir un concepto de un crédito (interés, mora, seguro, otros) con contrapartida. Bajar aportes y ahorros ya está
  (`Ajustes.BajarCuentas`, §1).
- **Entrega C**: ya está, como la opción `Ajustes.UnSoloComprobante` (§5).

**Pasar valor entre asociados** (D4) no está previsto.
