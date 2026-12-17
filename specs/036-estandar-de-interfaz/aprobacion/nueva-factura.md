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
- [ ] Integrado en `develop` y desplegado solo, sin la versión nueva. Fecha:

## 3. Versión con el kit, detrás del interruptor (T446)

- [ ] Hay una versión nueva sobre la misma clase de estado, y está apagada por defecto. PR:
- [ ] Con el interruptor encendido, el recorrido y el guion de teclado pasan igual: las mismas teclas llevan al mismo resultado.
- [ ] Digitar no es más lento: el tiempo por tecla y por paso no pasa de 110 % del de la versión de hoy, sin teclas perdidas y con
      los mismos casos (mediana de 3 corridas, como en la etapa 0).
- [ ] En la versión nueva no queda ninguna tabla, campo, lista ni botón escritos directo (`revisar-pantalla` sin hallazgos).
- [ ] Ningún archivo de la versión nueva pasa de 400 líneas.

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
