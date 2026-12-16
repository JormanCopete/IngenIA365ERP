# Lista de aprobación — Sesiones de caja y cierre

| | |
|---|---|
| Ventana | Sesiones de caja y cierre (`/recaudo/sesiones`) |
| Molde | Consulta con detalle |
| Ola | 2 |
| Tareas | T425 (partir), T426 (versión con el kit), T427 (validación y retiro, del dueño) |
| Recorrido de la etapa 1 | `tests/IngenIA365ERP.Navegador.Tests/Recorridos/SesionesDeCajaRecorrido.cs` |
| Recorrido de T425 | `tests/IngenIA365ERP.Navegador.Tests/Recorridos/VentanasDeMiCajaRecorrido.cs` |
| Interruptor | ventana `sesiones-de-caja` |

Archivos de la ventana:
  - `src/Presentation/IngenIA365ERP.Shared/Pages/Recaudo/Sesiones.razor`
  - `src/Presentation/IngenIA365ERP.Shared/Pages/Recaudo/CierreDeCaja.razor`

Cómo se llena: ver [README.md](README.md). Cada casilla lleva la fecha y el PR o la prueba que la respalda.

## 1. Base

- [x] El recorrido pasa en verde con la versión de hoy. Fecha y commit: 2026-12-15, sobre `43ea686e8`; el de T425, también.

## 2. Partir sin cambiar nada (T425)

- [x] La lógica está en una clase de estado y ningún archivo de la ventana pasa de 400 líneas. PR: T425 (2026-12-15), rama
      `claude/036-sesiones-de-caja-partir`. `Sesiones.razor`, de 680 a 352 líneas; `CierreDeCaja.razor`, de 407 a 150.
- [x] El recorrido pasa con las capturas idénticas, sin regenerar ninguna. 2026-12-15, los dos recorridos, tres corridas. El de T425 se grabó
      con la versión sin partir: movimiento de efectivo, entregas, reclasificación, destino del efectivo, arqueo sorpresivo y corrección, con
      respuestas simuladas (la caja del piloto no tiene con quién intercambiar); comprueba lo que la pantalla manda. No cubre la caja olvidada
      de otra persona ni el arqueo estricto.
- [ ] Integrado en `develop` y desplegado solo, sin la versión nueva. Fecha:

## 3. Versión con el kit, detrás del interruptor (T426)

- [ ] Hay una versión nueva sobre la misma clase de estado, y está apagada por defecto. PR:
- [ ] Con el interruptor encendido, el recorrido y el guion de teclado pasan igual: las mismas teclas llevan al mismo resultado.
- [ ] Digitar no es más lento: el tiempo por tecla y por paso no pasa de 110 % del de la versión de hoy, sin teclas perdidas y con
      los mismos casos (mediana de 3 corridas, como en la etapa 0).
- [ ] En la versión nueva no queda ninguna tabla, campo, lista ni botón escritos directo (`revisar-pantalla` sin hallazgos).
- [ ] Ningún archivo de la versión nueva pasa de 400 líneas.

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
