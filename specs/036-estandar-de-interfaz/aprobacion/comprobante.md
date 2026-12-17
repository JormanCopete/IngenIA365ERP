# Lista de aprobación — Comprobante contable

| | |
|---|---|
| Ventana | Comprobante contable (`/contabilidad/comprobantes`) |
| Molde | Documento con líneas |
| Ola | 3 |
| Tareas | T435 (partir), T436 (versión con el kit), T437 (validación y retiro, del dueño) |
| Recorrido de la etapa 1 | `tests/IngenIA365ERP.Navegador.Tests/Recorridos/ComprobanteRecorrido.cs` |
| Recorrido de T435 | `tests/IngenIA365ERP.Navegador.Tests/Recorridos/VentanasDelComprobanteRecorrido.cs` |
| Recorrido de T436 | los dos de arriba corren con las dos versiones; `LineasDelComprobanteRecorrido.cs` mide 30 líneas |
| Interruptor | ventana `comprobante-contable` (cubre el comprobante y la lista de comprobantes) |

Archivos de la ventana:
  - `src/Presentation/IngenIA365ERP.Shared/Pages/Contabilidad/Comprobantes.razor`
  - `src/Presentation/IngenIA365ERP.Shared/Pages/Contabilidad/Comprobante.razor`
  - `src/Presentation/IngenIA365ERP.Shared/Components/Contabilidad/LineasDeComprobante.razor`

Cómo se llena: ver [README.md](README.md). Cada casilla lleva la fecha y el PR o la prueba que la respalda.

## 1. Base

- [x] El recorrido pasa en verde con la versión de hoy. Fecha y commit: 2026-12-16, sobre `8d825f125`, dos corridas; el de T435, también.

## 2. Partir sin cambiar nada (T435)

- [x] La lógica está en una clase de estado y ningún archivo de la ventana pasa de 400 líneas. PR: T435 (2026-12-16), rama
      `claude/036-comprobante-partir`. `Comprobante.razor`, de 804 a 320 líneas; `LineasDeComprobante.razor`, de 695 a 268; `Comprobantes.razor`, de
      367 a 230.
- [x] El recorrido pasa con las capturas idénticas, sin regenerar ninguna. 2026-12-16, los dos recorridos, tres corridas. El de T435 se grabó con las
      pantallas sin partir y comprueba lo que se manda al servidor de la prueba: el borrador que se guarda solo, los saldos de la línea, F7 y F8,
      duplicar, cuadrar y quitar líneas, los errores, imprimir y Excel, subir un soporte y descartar un borrador que lo tiene, anular, F2 en una
      ventana, crear un tercero desde la línea, la apertura, y los filtros, el orden y las columnas de la lista. Simulados: el egreso de caja por
      legalizar y el comprobante de otro módulo. No cubre al usuario sin permiso de contabilizar o con sucursales restringidas, la fecha fuera de
      período ni la app de escritorio y móvil.
- [x] Integrado en `develop` y desplegado solo, sin la versión nueva. Fecha: 2026-12-16, en DEV y QA, corrida 49913251824 sobre `98a7e4b3a`.

## 3. Versión con el kit, detrás del interruptor (T436)

- [x] Hay una versión nueva sobre la misma clase de estado, y está apagada por defecto. PR: T436 (2026-12-16), rama
      `claude/036-comprobante-kit` (`Components/Contabilidad/ComprobanteConElKit/`).
- [x] Con el interruptor encendido, el recorrido y el guion de teclado pasan igual: las mismas teclas llevan al mismo resultado (2026-12-16; las
      capturas de hoy no se regeneraron). El mismo guion corre con las dos versiones y comprueba lo mismo en lo que se manda al servidor: también que un
      valor que no se entiende («50.000») no se guarda ni se copia, los botones ⧉, ⚖, × y ≡ de una línea que no es la activa, que el cursor siga en su campo al cerrar F2, F7 y F8, y que al presionar el número de una línea el
      panel de saldos y el pie pasen a ella. Lo que T435 no cubre, tampoco
      aquí: el usuario sin permiso de contabilizar o con sucursales restringidas, la fecha fuera de período y la app de escritorio y móvil.
- [ ] Digitar no es más lento: el tiempo por tecla y por paso no pasa de 110 % del de la versión de hoy, sin teclas perdidas y con
      los mismos casos (mediana de 3 corridas, como en la etapa 0). 2026-12-17, en Windows, cada versión sola. **Con muchas líneas el kit es más
      rápido**; con pocas es igual en total; pasan de 110 % la mediana del Enter, 4 ms más, y dos pasos, 10 y 17 ms más. No son los mismos de la medida de la víspera (entonces era F3,
      10 ms más): son la variación de pasos cortos. Falta que el dueño diga si lo acepta. «Antes» es la versión con la lista de
      Syncfusion en las líneas (PR #547):

      | Medida | Hoy | Con el kit | | Antes |
      |---|---|---|---|---|
      | 30 líneas: un Enter | 67 ms | 36 ms | 54 % | 47 % |
      | 30 líneas: por tecla | 61 ms | 48 ms | 77 % | 76 % |
      | 30 líneas: Enter en el último «Detalle», línea nueva | 83 ms | 51 ms | 62 % | 66 % |
      | 3 líneas: por tecla | 47,2 ms | 46,9 ms | 99 % | 100 % |
      | 3 líneas: un Enter (mediana) | 37 ms | 41 ms | 113 % | 97 % |
      | 3 líneas: la suma de los Enter y las teclas de función | 699 ms | 723 ms | 103 % | 114 % |
      | 3 líneas: F3, línea nueva | 57 ms | 62 ms | 108 % | 148 % |
      | 3 líneas: Enter en el primer débito | 38 ms | 48 ms | **127 %** | |
      | 3 líneas: Enter en el último «Detalle», línea nueva | 61 ms | 57 ms | 93 % | 131 % |
      | 3 líneas: F10 contabiliza | 120 ms | 137 ms | **114 %** | 123 % |

      **Por qué mejoró**: crear una línea creaba tres listas desplegables de Syncfusion, unos 5 ms cada una. Ahora las listas de las líneas son
      `CampoListaDeLinea`, el select del navegador con el marco del kit. Y cada línea sigue siendo un componente que se vuelve a dibujar sólo si cambió;
      en la versión de hoy se dibujan todas.
- [x] En la versión nueva no queda ninguna tabla, campo, lista ni botón escritos directo (`revisar-pantalla` sin hallazgos, 2026-12-16).
      `BuscadorDeCuenta`, `PersonSearchPicker`, `PersonaDialog`, `ConfirmDialog`, `PanelDeSaldosDeLinea`, `FilaDeSaldosDeLinea` y los adjuntos los
      comparten otras pantallas: siguen como hoy por dentro.
- [x] Ningún archivo de la versión nueva pasa de 400 líneas (los mayores, `LineasDelComprobante.razor` y `LineaDelComprobante.razor`, 140).

Lo que cambia a propósito y el dueño tiene que ver al validar:

- **Lo que se dice de todo el comprobante** (no cuadra, la fecha no sirve) va en el pie y no sobre las líneas: así no las corre bajo el ratón.
- **Las listas** de cruce, centro y sucursal son algo más anchas y la tabla se desplaza un poco más a los lados.
- **En F8**, Enter sobre «Elegir y cancelar el saldo» cancela el saldo. En la versión de hoy, Enter elige el documento sin cancelarlo.
- **En los filtros de la lista**, Enter busca con lo que se acaba de escribir; en una lista desplegable pasa al campo siguiente en vez de buscar.
- **Las fechas** se escriben día/mes/año con el calendario del kit, y los botones «Contabilizar» y «Descartar» llevan los colores del kit.

## 4. Validación (T437, del dueño)

- [ ] QA. Fecha y quién probó:
- [ ] PRUEBAS COOFLOPAL en producción, encendida para esa cooperativa. Fecha:
- [ ] El usuario del dueño en la cooperativa real, encendida sólo para ese usuario. Fecha:
- [ ] Todos los usuarios de la cooperativa real. Fecha de encendido:

## 5. Retiro de la versión anterior (T437, del dueño)

- [ ] Pasaron 10 días hábiles desde el encendido para todos sin regresos (sin apagar el interruptor). Fecha:
- [ ] PR que borra la versión anterior; la ventana sale de las tres listas de pendientes. PR:

## Firma

Aprobada por el dueño: ______________________ Fecha: ____________
