# Lista de aprobación — Compras

| | |
|---|---|
| Ventana | Compras (`/compras/compra-directa`) |
| Molde | Documento con líneas |
| Ola | 3 |
| Tareas | T430 (partir), T431 (versión con el kit), T432 (validación y retiro, del dueño) |
| Recorrido de la etapa 1 | `tests/IngenIA365ERP.Navegador.Tests/Recorridos/ComprasRecorrido.cs` |
| Recorrido de T430 | `tests/IngenIA365ERP.Navegador.Tests/Recorridos/VentanasDeComprasRecorrido.cs` |
| Recorridos de T431 | `ComprasConElKitRecorrido.cs`, `VentanasDeComprasConElKitRecorrido.cs` y `ListasDeLasLineasRecorrido.cs` (sólo mide) |
| Interruptor | ventana `compras` |

Archivos de la ventana:
  - `src/Presentation/IngenIA365ERP.Shared/Pages/Compras/CompraDirecta.razor`
  - `src/Presentation/IngenIA365ERP.Shared/Pages/Compras/FacturaProveedor.razor`

Cómo se llena: ver [README.md](README.md). Cada casilla lleva la fecha y el PR o la prueba que la respalda.

## 1. Base

- [ ] El recorrido pasa en verde con la versión de hoy. Fecha y commit: 2026-12-16, sobre `5965acc1b`; el de T430, también.

## 2. Partir sin cambiar nada (T430)

- [ ] La lógica está en una clase de estado y ningún archivo de la ventana pasa de 400 líneas. PR: T430 (2026-12-16), rama
      `claude/036-compras-partir`. La lógica sí. `CompraDirecta.razor`, de 516 a 268 líneas; `FacturaProveedor.razor`, de 1118 a 455, sólo con
      el dibujo de hoy, que se retira en T432.
- [x] El recorrido pasa con las capturas idénticas, sin regenerar ninguna. 2026-12-16, los dos recorridos, tres corridas. El de T430 se grabó
      con las pantallas sin partir y usa el servidor de la prueba: la compra y la factura desde el XML, la nota aclaratoria, la recepción de
      cada línea, descartar, anular, un evento RADIAN emitido por fuera y el proveedor sin IVA. No cubre emitir los eventos desde el ERP ni
      la factura que queda en aprobación.
- [ ] Integrado en `develop` y desplegado solo, sin la versión nueva. Fecha:

## 3. Versión con el kit, detrás del interruptor (T431)

- [x] Hay una versión nueva sobre la misma clase de estado, y está apagada por defecto. PR: T431 (2026-12-16), rama
      `claude/036-compras-kit` (`Components/Compras/ComprasConElKit/`; ventana `compras` del interruptor). Un solo interruptor cambia las dos
      pantallas: Compra directa y Factura de proveedor.
- [x] Con el interruptor encendido, el recorrido y el guion de teclado pasan igual: las mismas teclas llevan al mismo resultado (2026-12-16;
      las capturas de hoy no se regeneraron). Todo contra el servidor de la prueba, de verdad:
      - La compra directa con el lector y la factura que se recibe y confirma; el XML, la línea que no se reconoce, la nota, la recepción de cada
        línea, descartar, anular, un evento RADIAN emitido por fuera y el proveedor sin IVA. Se comprueba lo mismo que hoy en lo que se manda:
        productos, cantidades, precios, recepción, nota y clave de la operación.
      - El punto es decimal en la cantidad, el precio y el descuento, digitado y pegado, al salir con Enter y con Tab. Un valor que no se entiende
        («1.500» en un precio, donde caben dos decimales) no se adivina: Enter, F9 y F10 no hacen nada.
      - **Sin probar en el navegador**: la pestaña «Cruce» y la factura que queda en aprobación, emitir los eventos desde el ERP, las diferencias
        de costo con la recepción y la app de escritorio y móvil.
- [ ] Digitar no es más lento: el tiempo por tecla y por paso no pasa de 110 % del de la versión de hoy, sin teclas perdidas y con
      los mismos casos (mediana de 3 corridas, como en la etapa 0). 2026-12-16, en Windows, cada versión sola, con las líneas livianas. Por tecla,
      lo mismo que hoy, y todo lo digitado llegó entero. **La factura larga ya no es más lenta**: antes un Enter tardaba el doble. Quedan pasos
      por encima de 110 %, casi todos entre 4 y 17 ms más; los mayores, la compra directa cuando aparecen las 30 líneas (42 ms) y elegir el proveedor
      (61 ms). Falta que el dueño diga si los acepta. «Antes» es la primera versión con el kit:

      | Paso | Hoy | Con el kit | | Antes |
      |---|---|---|---|---|
      | Factura con 30 líneas y su lista en cada una: Enter en la cantidad | 56 ms | 40 ms | 71 % | 200 % |
      | Factura: aparecen las 30 líneas, con lista | 378 ms | 382 ms | 101 % | 132 % |
      | Compra directa con 30 líneas, sin listas: Enter en la cantidad | 56 ms | 35 ms | 63 % | 110 % |
      | Compra directa: aparecen las 30 líneas, sin listas | 139 ms | 180 ms | **130 %** | 117 % |
      | Enter en la unidad | 78 ms | 80 ms | 103 % | 130 % |
      | Enter en la cantidad | 33 ms | 43 ms | **130 %** | — |
      | Enter en el precio, según la línea | 26 a 32 ms | 35 a 37 ms | **111 a 140 %** | 131 % |
      | Enter en la bodega | 28 ms | 38 ms | **137 %** | 134 a 148 % |
      | Enter en el tipo de recepción | 33 ms | 38 ms | **114 %** | — |
      | Enter en la fecha | 34 ms | 49 ms | **146 %** | 134 a 148 % |
      | Al elegir el proveedor en la compra directa | 278 ms | 339 ms | **122 %** | — |
      | Enter en «Leer los productos» | 50 ms | 67 ms | **135 %** | 132 % |
      | Enter con el código del producto | 155 ms | 176 ms | **114 %** | 111 % |
      | F2 abre la búsqueda del producto | 21 ms | 26 ms | **123 %** | 116 % |
      | F10 abre «Recibir y confirmar» (dos listas) | 21 ms | 34 ms | **167 %** | 165 % |
      | F4 abre «Buscar proveedor» | 50 ms | 46 ms | 93 % | 94 % |
      | El lector sobre el campo del producto | 200 ms | 200 ms | 100 % | 100 % |
      | F9 guarda el borrador | 352 ms | 332 ms | 94 % | 99 % |
      | Abrir «Compra directa», con la aplicación desde cero | 1.914 ms | 2.096 ms | 110 % | 111 % |
      | Abrir «Factura de proveedor», con la aplicación desde cero | 1.905 ms | 2.097 ms | 110 % | 107 % |

      **Qué se cambió**: cada línea es un componente que se vuelve a dibujar sólo si cambió algo de lo que se ve de ella (`LineasDeDocumento.Huella`), y la
      unidad y la recepción de cada línea son `CampoListaDeLinea`, el select del navegador con el marco del kit. La lista de Syncfusion costaba unos
      5 ms al nacer, por línea. Que la compra directa siga en 130 % al aparecer sus 30 líneas no es de las listas, porque no tiene; la causa no se
      buscó.
- [x] En la versión nueva no queda ninguna tabla, campo, lista ni botón escritos directo (`revisar-pantalla` sin hallazgos, 2026-12-16).
      `SelectorDeProveedor`, `SelectorDeProducto`, `ResultadoDeValidacionPrevia`, `ImpactoEnCostos`, `AnularLaCompra` e `ImprimirDocumentoDeCompra` los
      comparten otras pantallas: siguen como hoy por dentro. El archivo del XML se elige con `InputFile`, que el kit no tiene.
- [x] Ningún archivo de la versión nueva pasa de 400 líneas (el mayor, `ContenidoDeLaFactura.razor`, 127).

Lo que cambia a propósito y el dueño tiene que ver al validar:

- **«Recepciones», «Facturas de proveedor» y «Volver a la lista»** son botones del kit y no enlaces: Ctrl+clic ya no los abre en otra pestaña.
- **Las fechas** se escriben día/mes/año con el calendario del kit.
- **La tabla de impuestos** es más compacta, y el pie de las líneas dice «3 líneas» donde decía «3 línea(s)».
- **Las cantidades del cruce** se ven sin ceros de relleno: «4» donde decía «4,0000».

En las dos versiones, al confirmar un borrador ya guardado, «Preguntando a Contabilidad…» ya se apaga y el motivo del rechazo se ve
(arreglo aparte, 2026-12-16).

## 4. Validación (T432, del dueño)

- [ ] QA. Fecha y quién probó:
- [ ] PRUEBAS COOFLOPAL en producción, encendida para esa cooperativa. Fecha:
- [ ] El usuario del dueño en la cooperativa real, encendida sólo para ese usuario. Fecha:
- [ ] Todos los usuarios de la cooperativa real. Fecha de encendido:

## 5. Retiro de la versión anterior (T432, del dueño)

- [ ] Pasaron 10 días hábiles desde el encendido para todos sin regresos (sin apagar el interruptor). Fecha:
- [ ] PR que borra la versión anterior; la ventana sale de las tres listas de pendientes. PR:

## Firma

Aprobada por el dueño: ______________________ Fecha: ____________
