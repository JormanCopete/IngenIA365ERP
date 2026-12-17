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

- [ ] Hay una versión nueva sobre la misma clase de estado, y está apagada por defecto. PR:
- [ ] Con el interruptor encendido, el recorrido y el guion de teclado pasan igual: las mismas teclas llevan al mismo resultado.
- [ ] Digitar no es más lento: el tiempo por tecla y por paso no pasa de 110 % del de la versión de hoy, sin teclas perdidas y con
      los mismos casos (mediana de 3 corridas, como en la etapa 0).
- [ ] En la versión nueva no queda ninguna tabla, campo, lista ni botón escritos directo (`revisar-pantalla` sin hallazgos).
- [ ] Ningún archivo de la versión nueva pasa de 400 líneas.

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
