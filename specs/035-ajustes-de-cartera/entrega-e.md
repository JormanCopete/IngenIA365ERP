# 035 — Entrega E: la nota con la grilla del comprobante

> Pedido del dueño del 2026-12-09, después de ver la entrega D en producción. Enmienda a la A y a la D; lo demás sigue igual.
>
> 1. Que cada línea ocupe un renglón, como en `/contabilidad/comprobantes/nuevo`, con un segundo medio renglón de información.
> 2. Que no haga falta el desplazamiento, ni el vertical ni el horizontal.
> 3. Que la «Cuenta contable» pida tercero, documento cruce, centro y sucursal como el comprobante, con los mismos componentes y los saldos.
> 4. Que la nota sugiera la modalidad de los abonos a créditos y aportes sin obligar, y que «Revisar» avise de los saldos volteados o sobregirados.

## Diagnóstico (contra el código del 2026-12-09)

| # | Qué pasa hoy | Por qué |
|---|---|---|
| 1 | Una línea ocupa hasta cinco renglones | La celda «Persona» lleva el documento, el nombre completo y dos botones con texto («Cambiar», «Estado de cuenta»), y todo se parte. En la celda «Detalle», la línea contable apila el tercero con sus dos botones, el centro, la sucursal y el cruce (`CamposContables`). La tabla es `data-grid`, que no recorta. El comprobante usa `grilla-lineas`: un control por celda, sin saltos de línea, con el texto largo cortado con «…» (`buscador-compacto .cuenta-elegida`) y la información en `FilaDeSaldosDeLinea`, que sólo sale bajo la línea activa |
| 2 | Aparece el desplazamiento horizontal | Hay 11 columnas y varios `select` con `min-width` (clase, operación, producto con «número · descripción · saldo»). El producto puede medir más de 40 caracteres |
| 3 | La cuenta contable no se comporta como en el comprobante | `CamposContables` es propio: el tercero se busca en `VentanaDeTercero` (sin la lista de terceros con saldo), el cruce es un texto libre sin tipo (`AJU_AdjustmentNoteLines.CrossDocument`, 40, y al contabilizar el tipo siempre es `OT`), y no hay saldos. Los componentes del comprobante (`VentanaDeTercerosConSaldo`, `VentanaDeDocumentosCruce`, `FilaDeSaldosDeLinea`) leen `/api/accounting/documents/entry-balances*`, que exige `Accounting.Vouchers.Create`, y quien hace notas tiene `Lending.Adjustments.*` |
| 4a | La modalidad no se sugiere | La lista arranca en «Valor libre». Sólo el estado de cuenta F5 la pone al usar un valor |
| 4b | «Revisar» no avisa de sobregiros | Bloquea lo que no alcanza en facturas, saldo a favor y anticipos. Un abono a crédito mayor que lo que lo cancela no se nota: el ensayo lo aplica y el resto queda como saldo a favor. El retiro de una cuenta mayor que su disponible se ve en el ensayo, pero como el error del contrato. Una cuenta contable que queda contra su naturaleza para el tercero o el cruce no se mira |

## Decisiones

- **E-1 La grilla del comprobante.** La tabla pasa a `grilla-lineas`, una línea por renglón:

  | Columna | Qué lleva |
  |---|---|
  | # | El número de la línea |
  | Persona | El documento con «…» y el nombre completo en el título; `≡` abre el estado de cuenta (F5), F4 cambia la persona |
  | Clase | Un control |
  | Operación | Un control |
  | Producto o cuenta | Una sola línea con «…»; el saldo pasa al medio renglón |
  | Modalidad | Un control |
  | Débito | El valor |
  | Crédito | El valor |
  | Detalle | El texto |
  | Acciones | `⧉`, `⚖` y `×`, como en el comprobante |

  Los botones con texto desaparecen: F4 y F5, la barra de atajos y los botones de un carácter.
- **E-2 El medio renglón**, sólo bajo la línea activa, con la clase `fila-de-saldos`:
  - **Producto**: el nombre de la persona, el saldo, lo vencido, lo exigible, la cuota, lo que cancela y **cómo queda** con lo que suma la nota (como «Quedaría» del comprobante). En rojo si se voltea o se sobregira.
  - **Cuenta contable**: los campos que la cuenta exige —tercero (`PersonSearchPicker` y `≡` = `VentanaDeTercerosConSaldo`, F7), documento cruce (tipo y número, y `≡` = `VentanaDeDocumentosCruce`, F8), centro y sucursal— **y debajo de cada uno su saldo**, como hace `FilaDeSaldosDeLinea`. Sin cuenta, «Elija la cuenta para ver su saldo».

  Así la grilla tiene siempre 10 columnas y la línea contable no las agranda. Las líneas que no están activas muestran lo contable en el título de la celda de la cuenta.
- **E-3 Sin desplazamiento.** La grilla ocupa el ancho de la ventana con anchos fijos y `table-layout: fixed`. Persona, producto y detalle se cortan con «…». Las ventanas y la revisión quedan debajo como hoy. La página toma la altura con la regla de `ventana-transaccional` del comprobante, así que sólo se desplazan las líneas cuando son más de las que caben.
- **E-4 Los mismos componentes, con la fuente de la nota.** Los tres componentes ganan un parámetro de fuente, como `BuscadorDeCuenta.Buscar` en la entrega D. De fábrica leen Contabilidad; la nota los alimenta de rutas suyas que mandan **las mismas consultas** (`EntryBalancesQuery`, `EntryThirdPartiesQuery`, `EntryCrossDocumentsQuery`) con `Lending.Adjustments.Register`:
  - `GET /api/lending/adjustments/accounting/entry-balances`;
  - `…/third-parties`;
  - `…/cross-documents`;
  - `…/cross-types`, los tipos de cruce.

  Ninguna regla contable se repite.
- **E-5 El cruce con tipo.** Migración aditiva `TipoDeCruceEnNotaDeAjuste`: `AJU_AdjustmentNoteLines.CrossDocumentType` (varchar 10, nula). Se toca en tres sitios:
  - la línea y el plano la llevan;
  - `ComprobanteDeLaNota` y la validación de la línea usan el tipo elegido;
  - sin tipo, `OT` como hoy, así las notas viejas no cambian.
- **E-6 La modalidad sugerida.** La sugiere un solo sitio del cliente, `ModalidadSugerida`, cada vez que cambia el producto o el valor, **mientras la persona no la haya cambiado a mano**. Al lado se ve «sugerida». Las reglas:

  | Clase | Situación | Sugiere |
  |---|---|---|
  | Crédito | Valor ≥ lo que lo cancela | Cancelación |
  | Crédito | Tiene vencido y el valor ≤ lo vencido | Lo vencido |
  | Crédito | Valor = la cuota del ciclo, sin vencido | La cuota del ciclo |
  | Crédito | Cualquier otro caso | Valor libre (cubre en orden lo exigible) |
  | Aporte o ahorro | Tiene cuotas pendientes | Cuotas |
  | Aporte o ahorro | Sin cuotas pendientes | Libre |

  Las cuotas pendientes de la cuenta se suman a `ProductoDeLaPersonaDto`. Nada se bloquea por la sugerencia.
- **E-7 «Revisar» avisa (no bloquea) de lo volteado o sobregirado**, en `ReglasDeLaNotaDeAjuste`, sumando por producto todas las líneas de la nota:

  | Caso | Mensaje o efecto |
  |---|---|
  | Crédito con abono mayor que lo que lo cancela | «el crédito X se cancela con Y y la nota abona Z: quedan W como saldo a favor» |
  | Crédito con modalidad Cancelación y valor menor | Lo bloquea el ensayo como hoy, ahora con un mensaje claro |
  | Retiro de cuenta mayor que su disponible | **Bloquea**, porque el contrato lo rechaza, con un mensaje claro antes del ensayo |
  | Aporte con «Cuotas» y valor mayor que lo pendiente | Aviso |
  | Cuenta contable | Por tercero y cruce, con la misma lectura de saldos: si la nota la deja contra su naturaleza, «sobregira la naturaleza Débito/Crédito» (el aviso del comprobante) |

  Los avisos salen en la lista de la revisión, pegados a su línea.

## Tareas

- [x] TE01 Migración `TipoDeCruceEnNotaDeAjuste`; la línea, el DTO, el plano, el comprobante y la validación con el tipo.
- [x] TE02 Rutas de saldos, terceros, cruces y tipos de cruce bajo `/api/lending/adjustments/accounting` con las consultas de Contabilidad; clientes.
- [x] TE03 Fuente intercambiable en `VentanaDeTercerosConSaldo`, `VentanaDeDocumentosCruce` y `FilaDeSaldosDeLinea` (o su lectura), sin cambiar el comprobante.
- [x] TE04 `ProductoDeLaPersonaDto` con las cuotas pendientes de la cuenta; `ModalidadSugerida` en el cliente con pruebas.
- [x] TE05 Avisos de «Revisar» (E-7) con pruebas unitarias.
- [x] TE06 Pantalla: `grilla-lineas`, columnas fijas, medio renglón del producto y de la cuenta contable, F7 y F8, sin desplazamiento horizontal.
  - Al construir (2026-12-09): la columna «Operación» se quitó porque con ella no cabían nueve columnas útiles en una pantalla de portátil sin
    desplazamiento; la operación la dice la columna donde se digita el valor, como en el comprobante, y se lee en el título de la clase y en el medio
    renglón. La página sigue de arriba abajo (encabezado, líneas, revisión): las líneas tienen su propio desplazamiento vertical, hasta el 62 % del alto,
    en vez de la regla de `ventana-transaccional`, para que la revisión quede debajo como antes.
- [x] TE07 Receta del manual, CLAUDE.md, pruebas unitarias y de arquitectura.
- [ ] TE08 Prueba a mano del dueño en pruebascooflopal (web y MAUI).
