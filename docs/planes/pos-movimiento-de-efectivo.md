# Plan: «Nuevo movimiento de caja» del punto de venta igual a «Movimiento de efectivo» de Recaudo

Estado: **implementado el 2026-12-07** en la rama `claude/pos-movimiento-de-efectivo` (servidor, ventana común, pruebas unitarias y manual: `docs/manual/mi-caja-y-arqueo.md`). Falta la prueba a mano. Base revisada: `origin/develop` en `80bc7b190`.

Pedido del dueño: la ventana «Nuevo movimiento de caja» del punto de venta (Punto de venta → Movimientos de caja → «Nuevo movimiento»,
`/pos/movimientos-de-caja`) es muy distinta a «Movimiento de efectivo» de Recaudo (Recaudo → Mi caja) y, con tantas opciones, facilita
errores. Debe funcionar igual.

## 0. Lo que pasó en la prueba, en corto

- La opción «entregar a la caja principal» **sí existe** en el punto de venta, pero **no se llama así**: es la clase **«Retiro a caja
  fuerte»** (`WithdrawalToSafe`). Con `Caja.PuntoDeVentaEntregaALaCajaPrincipal = Sí` (o `Caja.PuntoDeVentaEnRecaudo = Concentrar`), y en
  una oficina cuya bóveda trabaja en modo caja principal, **todo** retiro a la caja fuerte de una caja suelta del punto de venta le aparece a
  la caja principal en Mi caja como entrega por recibir. Allí lo cuenta y lo confirma (`EntregasDelPuntoDeVenta.RecibirAsync`).
  - Lo da `ListPosWithdrawalsToSafeQuery` en `Application/Inventory/Cash/RetirosParaLaCajaPrincipal.cs:26-44`.
  - Lo recibe `EntregasDelPuntoDeVenta.PendientesAsync` en `Application/Receipts/Sessions/EntregasDelPuntoDeVenta.cs:39-48`.
- No aparece en la captura porque la ventana **no consulta los destinos de la oficina**. Muestra siempre las cinco clases fijas de
  `TextosDeVentas.ClasesDeMovimiento` (`Shared/Services/Ventas/TextosDeVentas.cs:204-211`) y ningún texto dice que «Retiro a caja
  fuerte» acaba en la caja principal. El dueño eligió, con razón, la que parecía: «Traslado a otra caja».
- **Qué hace hoy «Traslado a otra caja»** (`WithdrawalToRegister`):
  - Ofrece las **cajas del mismo punto de venta**, abiertas o no (`Pages/Pos/MovimientosDeCaja.razor:116-121`, `ListarCajasAsync(punto)`).
    Nunca ofrece la caja principal de Recaudo. Por eso salió «CAJA3 · PUESTO 1».
  - Al confirmar, el dinero **entra de una vez** en la sesión abierta de la caja destino (`EfectoMovimientoDeCaja.ValidarAsync`,
    `CashMovementCommands.cs:382-388`, y `CalculadoraDeEsperado.cs:139-142`). **Nadie lo cuenta al recibir**: no hay confirmación del que
    recibe, ni segregación, ni diferencia. `Caja.EntregaConConfirmacion` es un parámetro de Recaudo y el punto de venta no lo lee.
  - Si la caja destino no tiene sesión abierta, el error sale **al confirmar**: `Inventory.CashMovement.DestinationRegisterClosed`. Al
    guardar el borrador sale sólo como aviso.
  - **Admite cualquier medio**, no sólo efectivo: Visa o transferencia pasan de una caja a otra. El tope es lo esperado de ese medio
    (`ReglasDeMovimientoDeCaja.Campos` y `ExcesoAsync`, `CashMovementCommands.cs:101-178`).
  - **«Guardar borrador»** deja un documento en borrador que **impide cerrar la caja**: `CloseCashSessionCommand.cs:155-161`,
    `HasPendingMovements`. Lo mismo pasa si «Guardar y confirmar» guarda y luego falla al confirmar: el borrador queda.
  - `Caja.MovimientoSinTopeDeEfectivo` no rige aquí: es de Recaudo y lo pensaron para la caja única.
  - Contablemente es caja contra caja del mismo medio, entre los dos puntos (`ConstructorDeLineasDeInventario.cs:519-522`).

## 1. Comparación campo a campo

| Aspecto | Recaudo «Movimiento de efectivo» (`Pages/Recaudo/Sesiones.razor:174-254`, `548-601`) | Punto de venta «Nuevo movimiento de caja» (`Pages/Pos/MovimientosDeCaja.razor:89-172`, `243-311`) |
|---|---|---|
| Dónde se abre | Botón en Mi caja, sólo con la sesión abierta (`:114-118`). | Página aparte `/pos/movimientos-de-caja`, a la que se llega desde Mi caja del POS (`Pages/Pos/Sesiones.razor:87`). |
| Lista de opciones | **Sale de la oficina** (`OpcionesDeMovimiento`, `:386-396`, con `GET …/cash-destinations`): «Entregar a la caja principal (CAJA1 · cajera)» sólo si está abierta, «Llevar a / Sacar de la caja fuerte o bóveda» sólo si se puede usar, y «Pasar a otra caja». | **Fija** (cinco clases): retiro a caja fuerte, traslado a otra caja, retiro para consignar, ingreso de base y reclasificación entre medios. No sabe si hay caja principal ni bóveda. |
| Avisos | Advierte si la caja principal no ha abierto y muestra el saldo de la caja fuerte (`:180-191`). | Ninguno. |
| Medio | No se elige: siempre el **efectivo sellado** de la sesión (`PrecondicionesDelMovimiento`, `SesionCommands.cs:414`). | Se elige cualquier medio activo; viene marcado el efectivo (`:99-104`, `:275`). |
| Destino | Implícito en la opción. | Campo «Destino» **deshabilitado** que repite la clase (`:106-113`): no aporta nada. |
| Otra caja | Las **sesiones abiertas** de Recaudo (`_otrasAbiertas`, `:565-566`). | Las **cajas** del punto de venta, abiertas o cerradas (`:119`). |
| Caja fuerte | Custodio o segundo custodio y sello, según la política (`:210-228`). | Nada. En el POS la «caja fuerte» es una cuenta contable, sin saldo por billete. |
| Valor | `ConteoDelEfectivo` + `BilletesYMonedas` (`Components/Comunes`), según `Caja.FormaDeConteoDelEfectivo`. Lo que toca la caja fuerte va siempre por billetes (`:233-246`). | Un `input type=number` (acepta decimales) y, aparte, «Contar por denominaciones» plegado con `ConteoPorDenominaciones`, otro componente (`:105`, `:157-163`). No lee la forma de conteo. |
| Motivo | Obligatorio. | Obligatorio. |
| Botones | «Registrar»: un solo paso. | «Guardar y confirmar» o «Guardar borrador». |
| Aprobación | No hay. | La política del tipo de documento puede dejarlo «en aprobación» (`:318`). |
| Confirma quien recibe | Con `Caja.EntregaConConfirmacion` (Sí de fábrica), la entrega a otra caja o a la principal queda **por recibir**. La otra caja la cuenta y la diferencia vuelve al arqueo de quien entregó (`SesionCommands.cs:336-339`, `EntregasEntreCajas`). | **Traslado**: entra sin contar. **Retiro a caja fuerte** con entrega a la principal: la principal lo cuenta en Recaudo, pero la ventana del POS no lo dice. |
| Tope | Lo esperado en efectivo, salvo `Caja.MovimientoSinTopeDeEfectivo` (`SesionCommands.cs:475-490`). | Lo esperado del medio elegido, o lo contado si ya se contó (`ExcesoAsync`). |
| Comprobante | Se imprime en el acto; queda la lista «Movimientos de efectivo de esta caja» con «Imprimir» (`:126-156`, `:599`). | PDF «Comprobante con firmas» descargable desde la lista, sólo si está confirmado (`:73-75`). |
| Reclasificar medios | Ventana aparte, «Reclasificar un medio», con aprobación presente desde efectivo (`:311-343`). | Es una clase más del mismo formulario (`:132-154`). |
| Consignar | Va por Egresos, con remesa en tránsito y `Caja.ConsignacionDesdeLaCaja` (`ConsignacionDesdeLaCaja.cs`). | «Retiro para consignar», sin remesa: sale a la cuenta de la caja fuerte con destino `Deposit`. |
| Base | «Sacar de la caja fuerte», por billetes, contra el saldo de la bóveda. | «Ingreso de base», sin saldo de bóveda. |

## 2. Qué es error o riesgo y qué tiene razón de ser

### Errores o riesgos (hay que corregirlos)

1. **R1. La opción correcta tiene otro nombre.** Con la entrega a la principal en `Sí`, «Retiro a caja fuerte» **es** «Entregar a la
   caja principal (CAJA1 · cajera)», pero la ventana no lo dice. El cajero elige «Traslado a otra caja» y el efectivo termina en otra caja
   del POS sin que nadie lo cuente. Así le pasó al dueño.
2. **R2. Traslado sin recepción contada.** Contradice `Caja.EntregaConConfirmacion`: el dinero cambia de caja sin conteo ni firma del que
   recibe, y en esa caja aparece como sobrante o faltante de su cajero.
3. **R3. Retiros con medios que no son efectivo.**
   - `ListPosWithdrawalsToSafeQuery` **no filtra por medio**. Un «Retiro a caja fuerte» en Visa le aparece a la caja principal como
     efectivo por contar y entra a su efectivo sellado (`RecibirAsync`, `EntregasDelPuntoDeVenta.cs:105`).
   - El traslado y el retiro para consignar con tarjeta tampoco tienen sentido físico. El único que necesita otro medio es la reclasificación.
4. **R4. El borrador traba el cierre.** El POS no cierra con un movimiento en borrador o en aprobación (`HasPendingMovements`).
   - «Guardar borrador» no hace falta en una entrega de efectivo.
   - Si «Guardar y confirmar» guarda y la confirmación falla (caja destino cerrada, sobre lo esperado), el borrador queda huérfano.
5. **R5. Lista de cajas destino cerradas o ajenas.** Se ofrecen cajas sin sesión y el error sale al confirmar. Si la oficina concentra el
   efectivo en la principal, tampoco debería poder ir a otra caja suelta.
6. **R6. El valor no sigue `Caja.FormaDeConteoDelEfectivo`.** Admite decimales y otro componente de conteo. Además, la recepción en la
   principal llega **sin billetes**: `EntregasDelPuntoDeVenta.Dto` pasa `[]`. La cajera recuenta desde cero aunque el POS haya contado
   billete por billete.
7. **R7. No hay «Llevar a la caja fuerte» a mano.**
   - El cierre del POS sí lo tiene (`ToVault`). Se marca con el **texto del motivo** (`RetiroDeCierreALaBoveda`,
     `RetirosParaLaCajaPrincipal.cs:52`), así que un movimiento manual no puede pedirlo.
   - En Recaudo, «Llevar a la caja fuerte» es una opción de la misma ventana.
8. **R8. Nada en el POS dice si la principal ya recibió.** El cajero del punto de venta no sabe si su entrega está «por recibir» o
   «recibida por X, contó Y».

### Diferencias con razón de ser (se conservan)

- **Documento de inventario con número y anulación por documento contrario.** Es la regla del módulo (`LoDeInventarioNoSeReversa`) y la
  contabilidad va por mensajes (`EmisorDeMensajes`). No se cambia por el modelo de Recaudo. Sólo se esconde el borrador.
- **Política de aprobación del tipo de documento.** Si la cooperativa la configuró, se respeta. Sin política, confirma en el acto.
- **La caja fuerte del POS no lleva saldo por billete.** «Llevar a la caja fuerte» desde el POS no toca la bóveda directamente: la
  principal lo recibe y lo pasa con los mismos billetes, que es lo que ya hace el cierre.
- **El tope del POS sobre lo esperado.** `Caja.MovimientoSinTopeDeEfectivo` existe por la caja única (el efectivo del POS está en el cajón
  de Recaudo). En una caja suelta del POS no aplica.
- **Reclasificación entre medios.** Se queda en el POS: tiene datáfono, venta y pago. Pasa a su propia ventana, como en Recaudo.
- **Retiro para consignar e ingreso de base.** Siguen existiendo para oficinas **sin** caja principal. Con caja principal no se ofrecen:
  la consignación va por Recaudo (Egresos) y la base sale de la principal.

## 3. Plan de mejora

### 3.1 Servidor

1. **Destinos del efectivo del punto de venta (consulta nueva).**
   - Consulta: `GetPosCashDestinationsQuery(CashSessionPublicId)` → `PosCashDestinationsDto`. Ruta:
     `GET /api/inventory/cash-sessions/{id}/cash-destinations`, bajo `Inventory.CashSessions.View`. Se ubica junto a
     `CajasDelPuntoDeVentaParaRecaudo.cs`.
   - Toda la lógica de Recaudo entra por puerto. Inventario ya llama a `Receipts.Common.PuntoDeVentaEnRecaudo` desde
     `SesionesDeCaja.ConcentraEnLaCajaPrincipalAsync`; la parte nueva va en `Receipts.Common` y se llama de la misma forma. Hay que comprobar
     que `InventarioNoConoceContabilidadNiCartera` siga en verde.
   - Devuelve:
     - `MainCashBox`: código, cajera y si está abierta hoy. Sólo si la bóveda de la oficina está en modo caja principal **y** rige
       `Caja.PuntoDeVentaEntregaALaCajaPrincipal = Sí` o `PuntoDeVentaEnRecaudo = Concentrar`. Se reutiliza
       `EntregasDelPuntoDeVenta.AlcanceAsync` del lado de la principal, o se extrae su condición.
     - `VaultUsable` (hay bóveda en la oficina) y `Concentra`.
     - `OtherOpenRegisters`: las sesiones abiertas de las otras cajas del mismo punto. Vacía si `Concentra`, si la sesión es de la caja
       única o si hay entrega a la principal (ver la decisión D1).
     - `FormaDelEfectivo` (ya está en la política).
     - `Message`: «La caja principal CAJA1 no ha abierto hoy: lo que entregue le quedará por recibir cuando abra».
2. **Sólo efectivo en los retiros y la base.** `ReglasDeMovimientoDeCaja.Campos` recibe la clase del medio de origen. En `WithdrawalToSafe`,
   `WithdrawalToRegister`, `WithdrawalForDeposit` y `BaseIncome` exige la clase efectivo; si no, `Inventory.CashMovement.Invalid`, campo
   `sourcePaymentMeansPublicId`. Además, `ListPosWithdrawalsToSafeQuery` filtra a medios de clase efectivo, como defensa ante lo ya
   registrado (R3).
3. **«Llevar a la caja fuerte» explícito (R7).**
   - Columna `INV_CashMovementDetails.ForVault bool not null default false`, con **migración aditiva** `MovimientoDelPuntoDeVentaALaBoveda`
     en los dos proveedores.
   - El cierre la escribe en lugar de depender del motivo.
   - `ListPosWithdrawalsToSafeQuery` lee `ForVault || Reason == RetiroDeCierreALaBoveda`, para no perder lo ya registrado.
   - `CashMovementInput` suma `ForVault` (sólo en `WithdrawalToSafe`).
   - Alternativa sin migración, si el dueño la prefiere: un valor nuevo `CashMovementDestination.Vault = 4`. Es más frágil porque la
     contabilidad usa el destino como `ReasonCode` (`ConstructorDeLineasDeInventario.cs:516`) y obligaría a tocar la matriz. No la
     recomiendo.
4. **Billetes hasta la recepción (R6).** `RetiroDelPuntoDeVentaDto` suma las denominaciones (desde `DenominationsJson`) y
   `EntregasDelPuntoDeVenta.Dto` las pasa en lugar de `[]`. La ventana de recepción ya rellena con ellas (`Sesiones.razor:440-442`).
5. **Registrar en un paso, sin dejar borrador (R4).**
   - Endpoint `POST /api/inventory/cash-movements/register`: guarda y confirma con la misma `Idempotency-Key`.
   - Si la confirmación falla por regla (destino cerrado, exceso, medio), **descarta el borrador** con el motivo «No se pudo registrar:
     …» y devuelve el error. Si queda en aprobación, lo deja así, que es lo esperado.
   - Es un orquestador sin transacción propia, como `CajaUnica`. «Guardar borrador» sigue existiendo en la API para quien la use, pero la
     pantalla nueva no lo ofrece.
6. **Estado de la entrega vista desde el POS (R8).**
   - Consulta `GetPosDeliveryStatusQuery(sesion)` por el puerto de Recaudo: para cada retiro a la caja fuerte de la sesión, «por recibir» o
     «recibida por X el hh:mm, contó Y». Se lee de `RCD_CashMovements.PosMovementDocumentPublicId`.
   - El listado de movimientos del POS la muestra.
7. **Traslado entre cajas del POS con la oficina que entrega a la principal (R2, R5).** Depende de la decisión D1: con D1 = A, el servidor
   rechaza `WithdrawalToRegister` en esas oficinas con `Inventory.CashMovement.GoesToMainCashBox`, como ya hace el cierre con
   `ClosingGoesToMainCashBox`.

### 3.2 Pantalla

Objetivo: misma ventana, mismas palabras y mismas piezas que Recaudo.

1. **Botón «Movimiento de efectivo» en Mi caja del POS** (`Pages/Pos/Sesiones.razor`, sesión abierta). Abre la ventana sin cambiar de
   página. `/pos/movimientos-de-caja` queda como consulta, con la lista y el estado de cada entrega.
2. **Componente común `Components/Comunes/MovimientoDeEfectivo.razor`**, extraído de `Recaudo/Sesiones.razor:174-254`.
   - Recibe las opciones (valor, texto), el aviso, el saldo de referencia, la forma de conteo y las denominaciones, y devuelve
     `(opción, contraparte, billetes | valor, motivo, custodio, sello)`.
   - Recaudo y el POS lo usan, cada uno con su cliente, como ya hacen `ArqueoDeCaja` y `AperturaDeCaja`.
   - Usa `ConteoDelEfectivo` y `BilletesYMonedas` y retira `ConteoPorDenominaciones` de esta pantalla.
3. **Opciones en el POS**, construidas desde el DTO del punto 3.1-1 y en este orden:

   | Opción | Cuándo aparece | Qué registra |
   |---|---|---|
   | «Entregar a la caja principal (CAJA1 · cajera)» | Si `MainCashBox`. Aparece aunque la principal no haya abierto, con el aviso de que queda por recibir. | `WithdrawalToSafe` |
   | «Llevar a la caja fuerte» | Si `VaultUsable`, con entrega a la principal. | `WithdrawalToSafe` con `ForVault`, por billetes |
   | «Pasar a otra caja» | Sólo si `OtherOpenRegisters` no está vacía (las sesiones abiertas, con su cajero). | `WithdrawalToRegister` |
   | «Retiro a la caja fuerte» | Sólo en oficinas **sin** caja principal. | `WithdrawalToSafe` |
   | «Retiro para consignar» | Sólo en oficinas **sin** caja principal. | `WithdrawalForDeposit` |
   | «Ingreso de base (sacar de la caja fuerte)» | Sólo en oficinas **sin** caja principal. | `BaseIncome` |

   - Sin campos «Medio» ni «Destino»: el medio es el efectivo de la sesión, lo pone el cliente y lo valida el servidor.
   - «Registrar» llama al endpoint del punto 3.1-5.
   - El mensaje de éxito es el de Recaudo: «Entrega N registrada: queda por recibir hasta que la caja principal la cuente y la confirme».
   - El comprobante se imprime en el acto con `descargas.imprimirPdf`, como `ImprimirMovimientoAsync` de Recaudo.
4. **«Reclasificar un medio» en su propia ventana**, con los campos de hoy (`MovimientosDeCaja.razor:132-154`) y el medio de origen libre.
5. **`IndicadorDeCarga`** en las dos ventanas nuevas, con una `EstadoDeCarga` por zona (`LasPantallasDicenQueEstanCargando`).
6. **Textos:**
   - `TextosDeVentas.ClasesDeMovimiento` sigue para la lista.
   - La columna «Destino» muestra «Caja principal CAJA1 (por recibir | recibida, contó X)» cuando aplique.
   - Ningún texto nombra al sistema anterior.

### 3.3 Parámetros que lo gobiernan (no se crea ninguno nuevo)

| Parámetro | Qué rige |
|---|---|
| `Caja.PuntoDeVentaEntregaALaCajaPrincipal` (RCD) | Si aparece «Entregar a la caja principal» en el POS y si la principal lo recibe contado. |
| `Caja.PuntoDeVentaEnRecaudo` (`Concentrar`) | Lo mismo, y además prohíbe el traslado entre cajas sueltas. |
| `Caja.FormaDeConteoDelEfectivo` | Cómo se cuenta al entregar y al recibir. |
| `Caja.EntregaConConfirmacion` | Ya la cumple la entrega a la principal. Con D1 = B, también el traslado entre cajas del POS. |
| `Caja.BovedaConCustodio`, `Caja.ArqueoEstricto` | Quién recibe lo que va a la caja fuerte, del lado de la principal. Sin cambio. |
| Política de aprobación del tipo de documento del movimiento de caja (Inventario) | Puede dejarlo en aprobación. Sin cambio. |

### 3.4 Decisiones del dueño (antes de implementar)

- **D1. «Pasar a otra caja» en el POS cuando la oficina entrega a la principal.**
  - **A (recomendada):** no se ofrece y el servidor lo rechaza. El efectivo del POS sólo va a la principal o a la caja fuerte, como en el
    cierre con «Concentrar». Es lo más simple y cierra R2.
  - **B:** se mantiene, pero queda por recibir y la otra caja del POS lo cuenta. Exige recepción en el POS, una tabla o estado nuevo y su
    contabilidad diferida. Es bastante más trabajo y no lo pidieron.
  - En oficinas **sin** caja principal el traslado sigue como hoy, sólo entre sesiones abiertas y sólo en efectivo.
- **D2. Columna `ForVault` (migración aditiva) o valor nuevo del destino.** Recomiendo la columna.
- **D3. ¿Desaparece «Guardar borrador» de la pantalla?** Recomiendo que sí: en Recaudo no existe y el borrador traba el cierre.

**Decisión del dueño (2026-12-07):** «que sea sencillo y seguro como se hace en Recaudo». Con eso se toman las tres recomendaciones:

- **D1 = A.** Con caja principal en la oficina, el punto de venta no pasa efectivo a otra caja del punto: sólo entrega a la principal, que
  lo recibe contando, o lo lleva a la caja fuerte por medio de la principal. El servidor rechaza el traslado
  (`Inventory.CashMovement.GoesToMainCashBox`).
- **D2 = columna `ForVault`**, con migración aditiva.
- **D3 = sin borrador.** La pantalla tiene un solo botón, «Registrar», y si la confirmación falla no queda nada pendiente.

La ventana del punto de venta queda así:

- **Con caja principal:** como mucho dos opciones, «Entregar a la caja principal (CAJA1 · cajera)» y «Llevar a la caja fuerte».
- **Siempre:** valor y motivo; el valor se cuenta según `Caja.FormaDeConteoDelEfectivo`, por billetes cuando va a la caja fuerte. No hay
  campos de medio, destino ni caja destino: el medio es el efectivo de la sesión y lo exige el servidor.
- **Sin caja principal** (otras oficinas): las mismas palabras de Recaudo («Llevar a la caja fuerte», «Sacar de la caja fuerte», «Pasar a
  otra caja» sólo entre cajas abiertas), también sólo efectivo.
- **Seguro:**
  - quien recibe cuenta, y la diferencia va a quien entregó;
  - nada que no sea efectivo llega a la principal;
  - el comprobante se imprime en el acto;
  - el punto de venta ve si su entrega quedó «por recibir» o «recibida, contó X».

### 3.5 Pruebas a tocar

- `tests/IngenIA365ERP.Application.Tests/Inventory/Cash/CashCommandsTests.cs`:
  - el medio que no es efectivo se rechaza en retiros y base;
  - el traslado se rechaza con entrega a la principal (D1 = A);
  - `ForVault` sólo en `WithdrawalToSafe`;
  - registrar en un paso descarta el borrador si falla.
- `tests/IngenIA365ERP.Application.Tests/Receipts/Sessions/EntregasDelPuntoDeVentaTests.cs`:
  - un retiro en tarjeta no aparece;
  - `ForVault` manual va a la caja fuerte;
  - la recepción llega con los billetes del POS.
- Prueba nueva de la consulta de destinos del POS:
  - sin bóveda;
  - bóveda modo caja fuerte;
  - modo caja principal con el parámetro en No o en Sí;
  - principal sin abrir;
  - `Concentrar`;
  - caja única.
- Arquitectura: `InventarioNoConoceContabilidadNiCartera` (el puerto nuevo), `LosComandosDeInventarioLlevanClave` (el endpoint de
  registrar) y `LasPantallasDicenQueEstanCargando`.
- Shared: si se extrae `MovimientoDeEfectivo`, una prueba bUnit de opciones y conteo, si las hay para `ArqueoDeCaja`.
- Casos dorados contables `18-caja-retiro-a-caja-fuerte.json` y `19-caja-retiro-a-otra-caja.json`: no cambian, y hay que comprobar que
  siguen verdes. El asiento del retiro es el mismo con o sin `ForVault`.
- e2e (sólo al final): `tests/IngenIA365ERP.API.IntegrationTests/Ventas/CierreDeCajaPorMedioTests.cs`, más un caso «retiro manual del POS
  → la principal lo recibe contado → el POS lo ve recibido».
- Manual: `docs/manual/mi-caja-y-arqueo.md` §«Las cajas del punto de venta que no están en la caja única» y la ayuda de la pantalla en
  `ManualCatalogo.cs`.

### 3.6 Orden sugerido

1. Servidor sin pantalla: puntos 3.1-2 (sólo efectivo), 3.1-4 (billetes) y 3.1-3 (`ForVault` + migración). Cierran riesgos aunque la
   pantalla no cambie.
2. Consulta de destinos (3.1-1) y registrar en un paso (3.1-5).
3. Componente común y ventana del POS (3.2), con Recaudo pasado al componente sin cambiar su comportamiento.
4. Estado de la entrega en el POS (3.1-6) y el manual.
5. Pruebas completas y e2e al final.

**Sin cambios en bases de datos ni producción** hasta que el dueño apruebe D1–D3. La única migración prevista es aditiva.
