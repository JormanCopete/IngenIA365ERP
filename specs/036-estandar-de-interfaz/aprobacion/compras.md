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
      los mismos casos (mediana de 3 corridas, como en la etapa 0). 2026-12-16, en Windows, cada versión sola: por tecla, 48,2 ms contra
      47,6 ms (101 %), y todo lo digitado llegó entero; un Enter entre campos, 34 ms contra 33 ms. **Varios pasos pasan de 110 %**, y el que más
      importa es digitar en una factura larga. Falta que el dueño diga si lo acepta:

      | Paso | Hoy | Con el kit | | Linux (una corrida) |
      |---|---|---|---|---|
      | Factura con 30 líneas y su lista en cada una: Enter en la cantidad | 54 ms | 108 ms | 200 % | 68 → 140 ms |
      | Compra directa con 30 líneas, sin listas: Enter en la cantidad | 61 ms | 68 ms | 110 % | 58 → 79 ms |
      | Factura: aparecen las 30 líneas, con lista | 400 ms | 527 ms | 132 % | 522 → 797 ms |
      | Compra directa: aparecen las 30 líneas, sin listas | 145 ms | 169 ms | 117 % | 140 → 227 ms |
      | F10 abre «Recibir y confirmar» (dos listas) | 20 ms | 34 ms | 165 % | 25 → 44 ms |
      | F2 abre la búsqueda del producto | 21 ms | 24 ms | 116 % | 25 → 30 ms |
      | F4 abre «Buscar proveedor» (sin listas) | 50 ms | 47 ms | 94 % | 69 → 62 ms |
      | Enter en «Leer los productos» | 50 ms | 66 ms | 132 % | 67 → 67 ms |
      | Enter en la unidad | 113 ms | 147 ms | 130 % | 78 → 128 ms |
      | Enter después de escribir el precio (línea 3) | 28 ms | 37 ms | 131 % | 34 → 48 ms |
      | Enter en la bodega, en la fecha y en el número | 26 a 33 ms | 35 a 49 ms | 134 a 148 % | 33 a 47 → 43 a 51 ms |
      | Enter con el código del producto | 165 ms | 184 ms | 111 % | 177 → 199 ms |
      | El lector sobre el campo del producto | 200 ms | 200 ms | 100 % | 191 → 192 ms |
      | F9 guarda el borrador | 834 ms | 822 ms | 99 % | 316 → 309 ms |
      | F10 confirma la compra directa | 1.348 ms | 1.344 ms | 100 % | 238 → 235 ms |
      | Abrir «Compra directa», con la aplicación desde cero | 2.019 ms | 2.244 ms | 111 % | 2.495 → 2.746 ms |
      | Abrir «Factura de proveedor», con la aplicación desde cero | 2.049 ms | 2.191 ms | 107 % | 2.478 → 2.800 ms |

      **La lista desplegable, medida aparte**: el mismo XML de 30 líneas, en la compra directa (ninguna lista en las líneas) y en la factura (una por
      línea). Con la pantalla de hoy las listas no cuestan al digitar. Con el kit, cada Enter tarda unos 40 ms más en la factura que en la compra
      directa, cerca de 1,4 ms por lista y por Enter, aunque la lista no cambie. **Confirma el indicio de T426**: el grueso de la demora es de
      `CampoLista` (el `SfDropDownList` de Syncfusion). No es todo: sin listas, 30 líneas con el kit también tardan algo más (7 ms por Enter en
      Windows, 21 ms en Linux). No se cambió nada por esto.
- [x] En la versión nueva no queda ninguna tabla, campo, lista ni botón escritos directo (`revisar-pantalla` sin hallazgos, 2026-12-16).
      `SelectorDeProveedor`, `SelectorDeProducto`, `ResultadoDeValidacionPrevia`, `ImpactoEnCostos`, `AnularLaCompra` e `ImprimirDocumentoDeCompra` los
      comparten otras pantallas: siguen como hoy por dentro. El archivo del XML se elige con `InputFile`, que el kit no tiene.
- [x] Ningún archivo de la versión nueva pasa de 400 líneas (el mayor, `ContenidoDeLaFactura.razor`, 126).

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
