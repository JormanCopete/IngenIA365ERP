# Lista de aprobación — Sesiones de caja y cierre

| | |
|---|---|
| Ventana | Sesiones de caja y cierre (`/recaudo/sesiones`) |
| Molde | Consulta con detalle |
| Ola | 2 |
| Tareas | T425 (partir), T426 (versión con el kit), T427 (validación y retiro, del dueño) |
| Recorrido de la etapa 1 | `tests/IngenIA365ERP.Navegador.Tests/Recorridos/SesionesDeCajaRecorrido.cs` |
| Recorrido de T425 | `tests/IngenIA365ERP.Navegador.Tests/Recorridos/VentanasDeMiCajaRecorrido.cs` |
| Recorridos de T426 | `SesionesDeCajaConElKitRecorrido.cs` y `VentanasDeMiCajaConElKitRecorrido.cs`, en la misma carpeta |
| Interruptor | ventana `sesiones-de-caja` |

Archivos de la ventana:
  - `src/Presentation/IngenIA365ERP.Shared/Pages/Recaudo/Sesiones.razor`
  - `src/Presentation/IngenIA365ERP.Shared/Pages/Recaudo/CierreDeCaja.razor`

Cómo se llena: ver [README.md](README.md). Cada casilla lleva la fecha y el PR o la prueba que la respalda.

## 1. Base

- [x] El recorrido pasa en verde con la versión de hoy. Fecha y commit: 2026-12-15, sobre `43ea686e8`; el de T425, también.

## 2. Partir sin cambiar nada (T425)

- [x] La lógica está en una clase de estado y ningún archivo de la ventana pasa de 400 líneas. PR: #529 (T425, 2026-12-15).
      `Sesiones.razor`, de 680 a 352 líneas; `CierreDeCaja.razor`, de 407 a 150.
- [x] El recorrido pasa con las capturas idénticas, sin regenerar ninguna. 2026-12-15, los dos recorridos, tres corridas. El de T425 se grabó
      con la versión sin partir: movimiento de efectivo, entregas, reclasificación, destino del efectivo, arqueo sorpresivo y corrección, con
      respuestas simuladas (la caja del piloto no tiene con quién intercambiar); comprueba lo que la pantalla manda. No cubre la caja olvidada
      de otra persona ni el arqueo estricto.
- [ ] Integrado en `develop` y desplegado solo, sin la versión nueva. Fecha:

## 3. Versión con el kit, detrás del interruptor (T426)

- [x] Hay una versión nueva sobre la misma clase de estado, y está apagada por defecto. PR: T426 (2026-12-16), rama
      `claude/036-sesiones-de-caja-kit` (`Components/Recaudo/SesionesDeCajaConElKit/`; ventana `sesiones-de-caja` del interruptor). Un solo
      interruptor cambia las dos pantallas: Mi caja y el arqueo.
- [x] Con el interruptor encendido, el recorrido y el guion de teclado pasan igual: las mismas teclas llevan al mismo resultado (2026-12-16;
      las capturas de hoy no se regeneraron).
      - **Contra el servidor de la prueba, de verdad**: contar billete por billete, cerrar la caja y volver a abrirla con 500.000.
      - **Con respuestas simuladas** (la caja del piloto no tiene con quién intercambiar): mover efectivo, reclasificar, recibir, devolver,
        destino del efectivo, sorpresivo y corrección. Se comprueba lo mismo que hoy en lo que se manda: medio, valor, motivo, destino,
        custodio y clave de la operación.
      - **Además**: la caja de otro cajero se ve y no se elige, y el cierre ciego no muestra el efectivo esperado ni un total que lo delate; con
        «50.000» mal escrito no se registra un movimiento ni se pasa a revisar el arqueo;
        «Puntos de venta abiertos» muestra sus cifras, y «Mis cajas cerradas de hoy» manda la solicitud de reabrir con su motivo.
      - **Sin probar en el navegador**: el arqueo estricto (lotes del datáfono, sello y segundo custodio), la caja olvidada de otra persona y la
        caja única.
- [ ] Digitar no es más lento: el tiempo por tecla y por paso no pasa de 110 % del de la versión de hoy, sin teclas perdidas y con
      los mismos casos (mediana de 3 corridas, como en la etapa 0). 2026-12-16, en Windows, cada versión sola: por tecla, 46,3 ms contra
      48,1 ms (96 %), y todo lo digitado llegó entero. **Cuatro pasos pasan de 110 %**, y falta que el dueño diga si lo acepta:

      | Paso | Hoy | Con el kit | |
      |---|---|---|---|
      | «Reclasificar un medio» abre (dos listas) | 81 ms | 139 ms | 172 % |
      | «Movimiento de efectivo» abre (una lista) | 65 ms | 70 ms | 109 % |
      | «Recibir» abre (sin listas) | 56 ms | 48 ms | 85 % |
      | «Retirar la entrega» abre (sin listas) | 49 ms | 51 ms | 105 % |
      | Elegir el conteo por billetes | 30 ms | 38 ms | 126 % |
      | Enter de 50.000 a 20.000, después de escribir 10 | 31 ms | 38 ms | 122 % |
      | Enter entre los demás billetes y monedas (mediana) | 33 ms | 33 ms | 100 % |
      | «Siguiente: revisar» | 10 ms | 16 ms | 169 % |

      Indicio de dónde sale la demora de los diálogos: los que no tienen listas abren como hoy; el de dos listas tarda unos 55 ms más. Apunta a
      `CampoLista` (el `SfDropDownList` de Syncfusion) y no al diálogo. No es una causa probada: no se midió la lista sola, y en «Movimiento de
      efectivo», con una lista, la diferencia fue de 17 ms en una tanda de tres corridas y de 6 ms en la otra. No se cambió nada.

      En Linux hay **una sola corrida** (49814725549, con la versión de hoy primero), que sirve de indicio y no de medida:

      | Paso | Hoy | Con el kit | |
      |---|---|---|---|
      | «Reclasificar un medio» abre | 175 ms | 243 ms | 139 % |
      | «Movimiento de efectivo» abre | 137 ms | 135 ms | 99 % |
      | «Recibir» abre | 69 ms | 43 ms | 62 % |
      | «Retirar la entrega» abre | 70 ms | 54 ms | 77 % |
      | Elegir el conteo por billetes | 55 ms | 68 ms | 122 % |
      | «Siguiente: revisar» | 15 ms | 28 ms | 186 % |
      | Digitar, por tecla | 42,9 ms | 42,5 ms | 99 % |

- [x] En la versión nueva no queda ninguna tabla, campo, lista ni botón escritos directo (`revisar-pantalla` sin hallazgos, 2026-12-16).
      `PendientesDeRecaudo`, `SolicitudesDeReapertura`, `AprobacionPresenteDeRecaudo` y `SubirSoporte` los comparten otras pantallas de Recaudo:
      siguen como hoy por dentro y pasarán al kit con ellas.
- [x] Ningún archivo de la versión nueva pasa de 400 líneas (el mayor, `ArqueoEnDosPasos.razor`, 159).

Lo que cambia a propósito y el dueño tiene que ver al validar:

- **El «Motivo» se separó**: hoy «Movimiento de efectivo» y «Reclasificar un medio» comparten el campo, y al abrir el segundo aparece lo
  escrito en el primero. En la versión nueva «Reclasificar un medio» abre en blanco. En la de hoy no se tocó.
- **Un interruptor en vez de dos opciones**: «Un solo valor / Billete por billete» es ahora «Contar billete por billete», apagado o encendido.
- **«Neto» dice «Total»** en el pie de «Movimientos de efectivo» del arqueo.
- **Los centavos se ven** en las entregas y los movimientos si el valor los tiene; hoy se redondean al mostrarlos.
- **Los números van a la derecha**, las tablas son más compactas, y el texto de la lista «Movimiento» se lee completo.

## 4. Validación (T427, del dueño)

- [ ] QA. Fecha y quién probó:
- [ ] PRUEBAS COOFLOPAL en producción, encendida para esa cooperativa. Fecha:
- [ ] El usuario del dueño en la cooperativa real, encendida sólo para ese usuario. Fecha:
- [ ] Todos los usuarios de la cooperativa real. Fecha de encendido:

## 5. Retiro de la versión anterior (T427, del dueño)

- [ ] Pasaron 10 días hábiles desde el encendido para todos sin regresos (sin apagar el interruptor). Fecha:
- [ ] PR que borra la versión anterior; la ventana sale de las tres listas de pendientes. PR:

## Firma

Aprobada por el dueño: ______________________ Fecha: ____________
