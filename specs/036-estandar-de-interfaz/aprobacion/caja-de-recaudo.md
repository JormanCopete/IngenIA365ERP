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

- [ ] Hay una versión nueva sobre la misma clase de estado, y está apagada por defecto. PR:
- [ ] Con el interruptor encendido, el recorrido y el guion de teclado pasan igual: las mismas teclas llevan al mismo resultado.
- [ ] Digitar no es más lento: el tiempo por tecla y por paso no pasa de 110 % del de la versión de hoy, sin teclas perdidas y con
      los mismos casos (mediana de 3 corridas, como en la etapa 0).
- [ ] En la versión nueva no queda ninguna tabla, campo, lista ni botón escritos directo (`revisar-pantalla` sin hallazgos).
- [ ] Ningún archivo de la versión nueva pasa de 400 líneas.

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
