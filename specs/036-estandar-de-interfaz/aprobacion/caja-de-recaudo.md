# Lista de aprobación — Caja de Recaudo

| | |
|---|---|
| Ventana | Caja de Recaudo (`/recaudo/caja`) |
| Molde | Ventana de cobro |
| Ola | 4 |
| Tareas | T455 (partir), T456 (versión con el kit), T457 (validación y retiro, del dueño) |
| Recorrido de la etapa 1 | `tests/IngenIA365ERP.Navegador.Tests/Recorridos/CajaDeRecaudoRecorrido.cs` |
| Recorrido de T455 | `tests/IngenIA365ERP.Navegador.Tests/Recorridos/CobroDeLaCajaRecorrido.cs` |
| Interruptor | ventana `caja-de-recaudo` |

Archivos de la ventana:
  - `src/Presentation/IngenIA365ERP.Shared/Pages/Recaudo/Caja.razor`

Cómo se llena: ver [README.md](README.md). Cada casilla lleva la fecha y el PR o la prueba que la respalda.

## 1. Base

- [x] El recorrido pasa en verde con la versión de hoy. Fecha y commit: 2026-12-17, sobre `1af178549`; el de T455, también (17 pruebas).

## 2. Partir sin cambiar nada (T455)

- [x] La lógica está en una clase de estado y ningún archivo de la ventana pasa de 400 líneas. PR: T455 (2026-12-17), rama
      `claude/036-caja-partir`. `Caja.razor`, de 1.780 a 394 líneas; la mayor de las nueve clases, 397.
- [x] El recorrido pasa con las capturas idénticas, sin regenerar ninguna. 2026-12-17, los dos recorridos, cinco corridas. El de T455 se grabó con la
      pantalla sin partir. Cubre: dos medios de pago con vueltas, tirilla, carta, correo e impresión sola; cada cosa que se paga con sus campos
      (créditos al día, en mora y con la cuota enviada, aportes, facturas y conceptos varios); lo exigible, repartir y todo para cancelar; elegir cuotas
      por dentro; rechazos del servidor; origen de los fondos, quién efectúa, aprobación de otra persona y retención; respuesta que se demora (F10,
      Enter y clic) o se pierde; dos Enter casi juntos; caja sin abrir o de ayer; cancelar, columnas y otra ventana. Lo que se manda a la API es igual
      antes y después. No cubre: crear a la persona desde la caja, subir el soporte, cheque, la impresora de verdad, al usuario sin permiso ni la app de
      escritorio y móvil. Anular un recibo no es de esta ventana: aquí sólo se pide.
- [ ] Integrado en `develop` y desplegado solo, sin la versión nueva. Fecha:

## 3. Versión con el kit, detrás del interruptor (T456)

- [x] Hay una versión nueva sobre la misma clase de estado, y está apagada por defecto. PR: T456 (2026-12-18), rama `claude/036-caja-kit`
      (`Components/Recaudo/CajaConElKit/`; el cobro es el de la factura y el Punto de venta, `Components/Pagos/CobroConElKit/`, que ganó
      `BajoLosMedios` para el origen de los fondos y quién efectúa el pago). Antes se partió, sin cambiar nada, el detalle de la obligación
      (`DetalleDeObligacionEnCajaBase`).
- [x] Con el interruptor encendido, el recorrido y el guion de teclado pasan igual: las mismas teclas llevan al mismo resultado (2026-12-18, cinco
      corridas de los dos recorridos con cada versión; las capturas de hoy no se regeneraron). Lo que se manda a la API es igual con las dos versiones
      en los siete guiones que lo guardan: mismas rutas, mismos cuerpos y las claves con la misma regla. Cubre lo mismo que T455 y deja por fuera lo
      mismo.
- [x] Digitar no es más lento: el tiempo por tecla y por paso no pasa de 110 % del de la versión de hoy, sin teclas perdidas y con
      los mismos casos (mediana de 3 corridas, como en la etapa 0). *2026-12-18, `CajaDeRecaudoRecorrido`, milisegundos hasta que el cursor llega a
      donde debe. Cada versión se midió sola en su corrida, como en la factura. Por tecla, 48,6 ms hoy y 48,0 con el kit.*

      | Paso | Hoy | Con el kit | |
      |---|---|---|---|
      | digitar: documento del asociado | 485 | 477 | 98 % |
      | Enter en el buscador | 838 | 840 | 100 % |
      | F10 | 477 | 475 | 100 % |
      | digitar: lo que entrega en efectivo | 247 | 243 | 98 % |
      | Enter en el valor del abono | 40 | 39 | 98 % |
      | Enter en el medio | 57 | 77 | 135 % |
      | F10 (confirmar) | 1920 | 1974 | 103 % |
      | Enter en «Nueva operación» | 53 | 49 | 92 % |
      | F2 en la operación nueva | 34 | 33 | 98 % |

      Pasa de 110 % un paso: **Enter en el medio** (20 ms más; **el dueño lo aceptó el 2026-12-19**). Es el mismo cobro de la factura, donde también
      pasa (134 %): con el kit, los pagos registrados se dibujan en una tabla con su lista y su campo de valor.
- [x] En la versión nueva no queda ninguna tabla, campo, lista ni botón escritos directo (`revisar-pantalla` sin hallazgos, 2026-12-18).
      `PersonSearchPicker`, `SubirSoporte`, la aprobación de otra persona y los avisos de la persona los comparten otras pantallas: siguen como hoy por
      dentro.
- [x] Ningún archivo de la versión nueva pasa de 400 líneas (el mayor, `ProductoQuePaga.razor`, 123; `Caja.razor` queda en 399).

Lo que cambia a propósito y el dueño tiene que ver al validar:

- **Dos Enter casi juntos en el cobro ya no confirman el recibo.** Es el cobro de la factura con el kit. En la versión de hoy, dos Enter sobre el
  medio registraban el pago y confirmaban (a 15, 60 y 150 ms; ver el PR de T455); desde #572 tampoco confirman.
- **El Enter que elige a quién efectúa el pago sólo lo elige**: el cursor pasa a «Registrar y confirmar», y ese botón registra y confirma. En la
  versión de hoy, ese Enter ya confirma sin haber registrado a la persona.
- **La aprobación de otra persona sale dentro de la ventana del cobro**, donde se puede pulsar. En la versión de hoy queda detrás.
- **F10 sirve con el cursor en los medios**, y Esc con el cursor en «Confirmar el recibo».
- **«Nueva operación» no cuenta el Enter pegado al que confirmó** (`data-sin-rebote`).
- **Sigue igual que hoy**: la distribución apilada o en columnas, las zonas, las teclas, la lista de lo que puede pagar y las claves de operación.

## 4. Validación (T457, del dueño)

- [ ] QA. Fecha y quién probó:
- [ ] PRUEBAS COOFLOPAL en producción, encendida para esa cooperativa. Fecha:
- [ ] El usuario del dueño en la cooperativa real, encendida sólo para ese usuario. Fecha:
- [ ] Todos los usuarios de la cooperativa real. Fecha de encendido:

## 5. Retiro de la versión anterior (T457, del dueño)

- [ ] Pasaron 10 días hábiles desde el encendido para todos sin regresos (sin apagar el interruptor). Fecha:
- [ ] PR que borra la versión anterior; la ventana sale de las tres listas de pendientes. PR:

## Firma

Aprobada por el dueño: ______________________ Fecha: ____________
