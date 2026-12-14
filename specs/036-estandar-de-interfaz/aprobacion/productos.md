# Lista de aprobación — Productos

| | |
|---|---|
| Ventana | Productos (`/inventario/productos`) |
| Molde | Lista con ficha |
| Ola | 1 |
| Tareas | T415 (partir), T416 (versión con el kit), T417 (validación y retiro, del dueño) |
| Recorrido de la etapa 1 | `tests/IngenIA365ERP.Navegador.Tests/Recorridos/ProductosRecorrido.cs` |
| Interruptor | ventana `productos` |

Archivos de la ventana:
  - `src/Presentation/IngenIA365ERP.Shared/Pages/Inventario/Productos.razor`
  - `src/Presentation/IngenIA365ERP.Shared/Pages/Inventario/ProductoDetalle.razor`

Cómo se llena: ver [README.md](README.md). Cada casilla lleva la fecha y el PR o la prueba que la respalda.

## 1. Base

- [x] El recorrido pasa en verde con la versión de hoy. Fecha y commit: 2026-12-13, `develop` en `46c5b9c28` (los 10 recorridos, 11 de
      11, en el #493); y de nuevo el 2026-12-14 sobre `842bbd8a7`, tres corridas seguidas, sin regenerar capturas.

## 2. Partir sin cambiar nada (T415)

- [ ] La lógica está en una clase de estado y ningún archivo de la ventana pasa de 400 líneas. PR: #493
      (`EstadoDeLaListaDeProductos`, `EstadoDeLaFichaDeProducto`). Productos queda en 297 líneas; **la ficha, en 497**: su dibujo
      solo ya pasa de 400 y partirlo en archivos nuevos no cabe en las listas de pendientes. Baja con el retiro (T417), cuando la
      versión con el kit, que nace en piezas de menos de 400, la reemplace.
- [x] El recorrido pasa con las capturas idénticas, sin regenerar ninguna (2026-12-13, tres corridas seguidas, en el #493).
- [ ] Integrado en `develop` y desplegado solo, sin la versión nueva. Fecha: integrado el 2026-12-14 (`c216a9aef`); el despliegue
      es del dueño.

## 3. Versión con el kit, detrás del interruptor (T416)

- [x] Hay una versión nueva sobre la misma clase de estado, y está apagada por defecto. PR: rama `claude/036-productos-kit`
      (`Components/Inventario/ProductosConElKit/`; ventana `productos` del interruptor).
- [x] Con el interruptor encendido, el recorrido y el guion de teclado pasan igual: las mismas teclas llevan al mismo resultado
      (`ProductosConElKitRecorrido`, 2026-12-14, tres corridas seguidas junto al de hoy). El alta, además, exige que Enter en un
      campo sólo avance, y eso pide el arreglo del #504 en `teclado.js`.
- [x] Digitar no es más lento: el tiempo por tecla y por paso no pasa de 110 % del de la versión de hoy, sin teclas perdidas y con
      los mismos casos (mediana de 3 corridas, como en la etapa 0). 2026-12-14: por tecla, 47,7 ms contra 49,6 ms (96 %); los 12
      Enter suman 401,7 ms contra 403,4 ms (100 %); el paso más alto, 104 % (Enter en «Peso (kg)» y en «Controla serie»); buscar,
      90 %. Todo lo digitado llegó entero al campo.
- [x] En la versión nueva no queda ninguna tabla, campo, lista ni botón escritos directo (`revisar-pantalla` sin hallazgos en los
      once archivos, 2026-12-14).
- [x] Ningún archivo de la versión nueva pasa de 400 líneas (el más grande, `DialogosDeLaLista.razor`, tiene 136).
- [ ] **A mano: Variantes y Componentes**, que el recorrido no ve porque el piloto no siembra plantillas ni combos. Con el interruptor
      encendido: (1) en una plantilla, «Variantes» → elegir valores y «Ver vista previa»; en cada combinación nueva, Enter en «Código»,
      «Nombre» y «Código de barras» pasa al campo siguiente y no elige la fila; generar y ver que salen las variantes. (2) En un combo
      o un kit, «Componentes» → Enter en «Cantidad» pasa al campo siguiente; «Quitar» y «Agregar componente»; guardar.
      (3) Desde un componente, su enlace abre la ficha de ese producto en «Datos», y en «Imágenes» se ven las suyas. La prueba de
      componente fija que una tabla de detalle sin elección deja avanzar a Enter (`TablaDeDetalleTests`). Fecha y quién:
- [ ] **A mano: el «0.xxx» en las cantidades** (decisión del dueño del 2026-12-14): en «Peso», «Volumen», el «Factor» de una unidad
      y la «Cantidad» de un componente, «0.125» y «0,125» dan 0,125; «1.500» da 1.500 y «1,5» da 1,5. El recorrido con el kit ya lo
      exige en «Peso» (en la pantalla y en lo que guarda la API). Fecha y quién:

## 4. Validación (T417, del dueño)

- [ ] QA. Fecha y quién probó:
- [ ] PRUEBAS COOFLOPAL en producción, encendida para esa cooperativa. Fecha:
- [ ] El usuario del dueño en la cooperativa real, encendida sólo para ese usuario. Fecha:
- [ ] Todos los usuarios de la cooperativa real. Fecha de encendido:

## 5. Retiro de la versión anterior (T417, del dueño)

- [ ] Pasaron 10 días hábiles desde el encendido para todos sin regresos (sin apagar el interruptor). Fecha:
- [ ] PR que borra la versión anterior; la ventana sale de las tres listas de pendientes. PR:

## Firma

Aprobada por el dueño: ______________________ Fecha: ____________
