# Lista de aprobación — Punto de venta

| | |
|---|---|
| Ventana | Punto de venta (`/pos`) |
| Molde | Ventana de cobro |
| Ola | 4 |
| Tareas | T450 (partir), T451 (versión con el kit), T452 (validación y retiro, del dueño) |
| Recorrido de la etapa 1 | `tests/IngenIA365ERP.Navegador.Tests/Recorridos/PuntoDeVentaRecorrido.cs` |
| Recorrido de T450 | `tests/IngenIA365ERP.Navegador.Tests/Recorridos/CobroDelPuntoDeVentaRecorrido.cs` |
| Interruptor | ventana `punto-de-venta` |

Archivos de la ventana:
  - `src/Presentation/IngenIA365ERP.Shared/Pages/Pos/PuntoDeVenta.razor`

Cómo se llena: ver [README.md](README.md). Cada casilla lleva la fecha y el PR o la prueba que la respalda.

## 1. Base

- [x] El recorrido pasa en verde con la versión de hoy. Fecha y commit: 2026-12-17, sobre `1c9e0cae0`; el de T450, también (20 pruebas entre los dos).

## 2. Partir sin cambiar nada (T450)

- [x] La lógica está en una clase de estado y ningún archivo de la ventana pasa de 400 líneas. PR: T450 (2026-12-17), rama
      `claude/036-punto-de-venta-partir`. `PuntoDeVenta.razor`, de 1.563 a 386 líneas; la mayor de las siete clases, 292.
- [x] El recorrido pasa con las capturas idénticas, sin regenerar ninguna. 2026-12-17, los dos recorridos, cinco corridas. El de T450 se grabó con la
      pantalla sin partir. Cubre: tres medios de pago con sus datos, descuentos, vueltas, tirilla y reimpresión, venta a crédito que espera aprobación,
      rechazos del servidor, respuesta que se demora (F10, Enter y clic) o se pierde, dos Enter casi juntos, caja sin abrir o sin punto de venta,
      impresión directa, ventas suspendidas, el lector en cada momento, vendedor, cotización y la otra ventana sobre la misma venta. Lo que se manda a
      la API es igual antes y después. No cubre: cheque, placa o lote en la línea, la impresora de verdad, al usuario sin permiso ni la app de
      escritorio y móvil. Anular una venta no es de esta ventana: se hace en el documento.
- [ ] Integrado en `develop` y desplegado solo, sin la versión nueva. Fecha:

## 3. Versión con el kit, detrás del interruptor (T451)

- [x] Hay una versión nueva sobre la misma clase de estado, y está apagada por defecto. PR: T451 (2026-12-17), rama
      `claude/036-punto-de-venta-kit` (`Components/Pos/PuntoDeVentaConElKit/`; el cobro es el de la factura, `Components/Pagos/CobroConElKit/`).
      Antes se partieron, sin cambiar nada y con las capturas de hoy iguales, la aprobación en la caja, la campana de las suspendidas, las ventas que
      esperan a la DIAN y la reimpresión. El kit ganó `CampoDeLectura`, el campo donde escribe el lector.
- [x] Con el interruptor encendido, el recorrido y el guion de teclado pasan igual: las mismas teclas llevan al mismo resultado (2026-12-17, cinco
      corridas de los dos recorridos con cada versión y, tras el último cambio del campo de lectura, cinco más de la versión con el kit sola; las capturas
      de hoy no se regeneraron). Lo que se manda a
      la API es igual con las dos versiones en los seis guiones que lo guardan: mismas rutas, mismos cuerpos y las claves con la misma regla. Cubre lo
      mismo que T450 y deja por fuera lo mismo.
      En esas corridas falla siempre un paso **de la versión de hoy**: «Esc en el cobro» con el cursor en «Cerrar la venta» deja el cursor en ninguna
      parte. Falla igual en `develop` sin este cambio, según el orden de las pruebas; la causa y la traza están en el PR de T446. Con el kit, ese paso pasa.
- [x] Digitar no es más lento: el tiempo por tecla y por paso no pasa de 110 % del de la versión de hoy, sin teclas perdidas y con
      los mismos casos (mediana de 3 corridas, como en la etapa 0). *2026-12-17, `PuntoDeVentaRecorrido`, milisegundos hasta que el cursor llega a
      donde debe. Por tecla, 47,0 ms hoy y 47,1 con el kit.*

      | Paso | Hoy | Con el kit | |
      |---|---|---|---|
      | después de las tres lecturas | 225 | 226 | 100 % |
      | F3 | 117 | 110 | 94 % |
      | F10 con la cantidad abierta | 534 | 533 | 100 % |
      | Enter en la cantidad | 41 | 42 | 101 % |
      | Enter en «Aplicar» (descuento) | 574 | 243 | 42 % |
      | F10 | 458 | 467 | 102 % |
      | digitar: lo que entrega en efectivo | 239 | 233 | 98 % |
      | Enter en el valor | 39 | 38 | 97 % |
      | Enter en el medio | 67 | 67 | 101 % |
      | F10 (cerrar la venta) | 1271 | 319 | 25 % |
      | Enter en «Nueva venta» | 34 | 33 | 95 % |
      | digitar: cantidad «1500» | 195 | 192 | 99 % |
      | Enter en «1500» | 45 | 37 | 83 % |
      | digitar: cantidad «1.500» | 230 | 241 | 105 % |
      | Enter en «1.500» | 35 | 39 | 110 % |
      | digitar: cantidad «1,5» | 144 | 147 | 102 % |
      | Enter en «1,5» | 36 | 42 | 117 % |
      | digitar: cantidad «0.125» | 232 | 230 | 99 % |
      | Enter en «0.125» | 37 | 36 | 97 % |
      | Esc en la cantidad | 445 | 35 | 8 % |
      | el cursor vuelve a la lectura al cerrar una ventana (F3, F7, F8) | 445 a 450 | 30 a 38 | 7 a 9 % |
      | Tab desde la opción del descuento | 45 | 42 | 95 % |

      Pasa de 110 % un paso, y queda para que el dueño decida: **Enter en «1,5»** en la ventana «Cantidad» (6 ms más; **el dueño lo aceptó el
      2026-12-19**). «F10 (cerrar la venta)» y «Enter
      en "Aplicar"» bajan mucho, pero en la factura se vio que el servidor de pruebas tarda más con lo primero que confirma en cada corrida, y aquí
      las dos versiones corrieron juntas: no se cuentan como ganancia del kit. La vuelta del cursor a la lectura al cerrar una ventana sí es del kit:
      la ventana deja el cursor donde lo pone la pantalla (`CursorDeLaPantalla`), sin esperar a que Syncfusion lo devuelva.
- [x] En la versión nueva no queda ninguna tabla, campo, lista ni botón escritos directo (`revisar-pantalla` sin hallazgos, 2026-12-17).
      `SelectorDeProducto`, `SelectorDeLote`, `PersonSearchPicker` y el menú los comparten otras pantallas: siguen como hoy por dentro.
- [x] Ningún archivo de la versión nueva pasa de 400 líneas (el mayor, `DialogosDelPos.razor`, 125).

Lo que cambia a propósito y el dueño tiene que ver al validar:

- **Dos Enter casi juntos en el cobro ya no cierran la venta.** Es el cobro de la factura con el kit: un Enter sostenido, o el que llega antes de 200
  milésimas de que el cursor llegue a los medios, a «Cerrar la venta» o a «Nueva venta», no cuenta. En la versión de hoy, dos Enter sobre el medio
  registran el pago y cierran la venta (a 15, 60 y 150 ms; ver el PR de T450).
- **F10 sirve con el cursor en los medios**, y Esc con el cursor en «Cerrar la venta» vuelve a la venta con el cursor en la lectura.
- **Al cerrar una ventana, el cursor vuelve a la lectura enseguida** (unos 30 ms; hoy, unos 450).
- **La lectura, las líneas y los totales** llevan el marco, el rótulo y las medidas del kit; los medios ya registrados salen en una tabla.
- **Sigue igual que hoy**: las teclas, la línea elegida, la campana, la impresión y las claves de operación.

## 4. Validación (T452, del dueño)

- [ ] QA. Fecha y quién probó:
- [ ] PRUEBAS COOFLOPAL en producción, encendida para esa cooperativa. Fecha:
- [ ] El usuario del dueño en la cooperativa real, encendida sólo para ese usuario. Fecha:
- [ ] Todos los usuarios de la cooperativa real. Fecha de encendido:

## 5. Retiro de la versión anterior (T452, del dueño)

- [ ] Pasaron 10 días hábiles desde el encendido para todos sin regresos (sin apagar el interruptor). Fecha:
- [ ] PR que borra la versión anterior; la ventana sale de las tres listas de pendientes. PR:

## Firma

Aprobada por el dueño: ______________________ Fecha: ____________
