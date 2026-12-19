# Lista de aprobación — Nueva factura

| | |
|---|---|
| Ventana | Nueva factura (`/ventas/facturas/nueva`) |
| Molde | Ventana de cobro |
| Ola | 4 |
| Tareas | T445 (partir), T446 (versión con el kit), T447 (validación y retiro, del dueño) |
| Recorrido de la etapa 1 | `tests/IngenIA365ERP.Navegador.Tests/Recorridos/NuevaFacturaRecorrido.cs` |
| Recorrido de T445 | `tests/IngenIA365ERP.Navegador.Tests/Recorridos/CobroDeLaFacturaRecorrido.cs` |
| Interruptor | ventana `nueva-factura` |

Archivos de la ventana:
  - `src/Presentation/IngenIA365ERP.Shared/Pages/Ventas/NuevaFactura.razor`

Cómo se llena: ver [README.md](README.md). Cada casilla lleva la fecha y el PR o la prueba que la respalda.

## 1. Base

- [x] El recorrido pasa en verde con la versión de hoy. Fecha y commit: 2026-12-17, sobre `7d3b1d67e`; el de T445, también.

## 2. Partir sin cambiar nada (T445)

- [x] La lógica está en una clase de estado y ningún archivo de la ventana pasa de 400 líneas. PR: T445 (2026-12-17), rama
      `claude/036-nueva-factura-partir`. `NuevaFactura.razor`, de 1.060 a 352 líneas; la mayor de las cinco clases, 359.
- [x] El recorrido pasa con las capturas idénticas, sin regenerar ninguna. 2026-12-17, los dos recorridos, cinco corridas. El de T445 se grabó con la
      pantalla sin partir. Cubre: tres medios de pago con sus datos, vueltas, descuento de línea y al total, venta a crédito, rechazos del servidor,
      respuesta que se demora o se pierde, caja sin abrir o de ayer, tirilla, carta y reimpresión, borrador que falla, cotización y remisión, y la
      ventana independiente. Lo que se manda a la API es igual antes y después: mismas rutas y mismos cuerpos, la misma clave al reintentar lo mismo y
      otra si cambió. No cubre: cheque, bono, confirmar una factura desde remisiones (pide resolución), placa o lote en la línea, al usuario sin permiso
      ni la app de escritorio y móvil. Anular una factura no es de esta ventana: se hace en el documento.
- [x] Integrado en `develop` y desplegado solo, sin la versión nueva. Fecha: 2026-12-17, #556, en QA.

## 3. Versión con el kit, detrás del interruptor (T446)

- [x] Hay una versión nueva sobre la misma clase de estado, y está apagada por defecto. PR: T446 (2026-12-17), rama `claude/036-nueva-factura-kit`
      (`Components/Ventas/FacturaConElKit/` y el cobro, `Components/Pagos/CobroConElKit/`, que usan también las otras dos ventanas de la ola). Antes se
      partieron, sin cambiar nada y con las capturas de hoy iguales, el panel de medios, la evaluación del crédito, las cotizaciones, las remisiones y la
      factura confirmada.
- [x] Con el interruptor encendido, el recorrido y el guion de teclado pasan igual: las mismas teclas llevan al mismo resultado (2026-12-17, cinco
      corridas de los dos recorridos con cada versión; las capturas de hoy no se regeneraron). Lo que se manda a la API es igual con las dos versiones en
      los cuatro guiones que lo guardan: mismas rutas, mismos cuerpos y las claves con la misma regla. Cubre lo mismo que T445 y deja por fuera lo mismo.
- [x] Digitar no es más lento: el tiempo por tecla y por paso no pasa de 110 % del de la versión de hoy, sin teclas perdidas y con
      los mismos casos (mediana de 3 corridas, como en la etapa 0). *2026-12-17, `NuevaFacturaRecorrido`, milisegundos hasta que el cursor llega a donde
      debe. Las dos versiones se midieron solas en su corrida: la primera factura que confirma el servidor de pruebas tarda unos 600 ms más, y al
      medirlas juntas le tocaba siempre a la primera. Por tecla, 47,6 ms hoy y 48,0 con el kit.*

      | Paso | Hoy | Con el kit | |
      |---|---|---|---|
      | digitar: documento del cliente | 421 | 433 | 103 % |
      | al elegir el cliente | 49 | 57 | 116 % |
      | digitar: código del producto | 93 | 99 | 106 % |
      | Enter con el código del producto | 371 | 371 | 100 % |
      | digitar: cantidad con punto decimal | 240 | 231 | 96 % |
      | Enter en la cantidad | 40 | 35 | 87 % |
      | Enter en la cantidad | 34 | 28 | 83 % |
      | Enter en el precio (vacío: el de la lista) | 34 | 34 | 101 % |
      | Enter en el descuento | 33 | 34 | 102 % |
      | el lector sobre el campo del producto | 217 | 215 | 99 % |
      | F3 (línea nueva) | 31 | 32 | 102 % |
      | F10 | 714 | 728 | 102 % |
      | digitar: lo que paga en efectivo | 238 | 240 | 101 % |
      | Enter en el valor | 32 | 38 | 117 % |
      | Enter en el medio | 57 | 76 | 134 % |
      | F10 (confirmar) | 1000 | 953 | 95 % |

      Pasan de 110 % tres pasos, y queda para que el dueño decida: **elegir el cliente** (8 ms más), **Enter en el valor** (6 ms) y **Enter en el
      medio** (19 ms; con el kit, los pagos registrados se dibujan en una tabla con su lista y su campo de valor). **El dueño los aceptó el
      2026-12-19.**
- [x] En la versión nueva no queda ninguna tabla, campo, lista ni botón escritos directo (`revisar-pantalla` sin hallazgos, 2026-12-17).
      `PersonSearchPicker`, `SelectorDeProducto`, `SelectorDeLote`, los campos de la cooperativa y el indicador de carga los comparten otras pantallas:
      siguen como hoy por dentro.
- [x] Ningún archivo de la versión nueva pasa de 400 líneas (el mayor, `PanelDeCobroDelKit.razor`, 137).

Lo que cambia a propósito y el dueño tiene que ver al validar:

- **Dos Enter casi juntos en el cobro ya no confirman la factura.** Un Enter sostenido, o el que llega antes de 200 milésimas de que el cursor
  llegue a los medios, a «Confirmar» o a «Nueva factura», no cuenta. En la versión de hoy, dos Enter sobre el medio registran el pago y confirman.
- **F10 sirve con el cursor en los medios**, y Esc con el cursor en «Confirmar». En la versión de hoy no hacen nada.
- **En las cotizaciones de F8, Enter carga la fila**, como ya decía la ayuda. En la versión de hoy no la carga.
- **Las cantidades van sin ceros de más**: «2», no «2,0000».
- **Las listas, las fechas y los avisos** son los del kit; «Volver a las ventas» es un botón sin borde, y los medios ya registrados salen en una tabla.
- **Sigue igual que hoy**: si se pierde la respuesta de una factura que sí quedó confirmada, al reintentar dice «ya no es un borrador» y la ventana se
  queda en el cobro.

## 4. Validación (T447, del dueño)

- [ ] QA. Fecha y quién probó:
- [ ] PRUEBAS COOFLOPAL en producción, encendida para esa cooperativa. Fecha:
- [ ] El usuario del dueño en la cooperativa real, encendida sólo para ese usuario. Fecha:
- [ ] Todos los usuarios de la cooperativa real. Fecha de encendido:

## 5. Retiro de la versión anterior (T447, del dueño)

- [ ] Pasaron 10 días hábiles desde el encendido para todos sin regresos (sin apagar el interruptor). Fecha:
- [ ] PR que borra la versión anterior; la ventana sale de las tres listas de pendientes. PR:

## Firma

Aprobada por el dueño: ______________________ Fecha: ____________
