# Lista de aprobación — Solicitud de crédito

| | |
|---|---|
| Ventana | Solicitud de crédito (`/cartera/solicitudes/nueva`) |
| Molde | Trámite con estados |
| Ola | 3 |
| Tareas | T440 (partir), T441 (versión con el kit), T442 (validación y retiro, del dueño) |
| Recorrido de la etapa 1 | `tests/IngenIA365ERP.Navegador.Tests/Recorridos/SolicitudDeCreditoRecorrido.cs` |
| Recorrido de T440 | `tests/IngenIA365ERP.Navegador.Tests/Recorridos/VentanasDeLaSolicitudRecorrido.cs` |
| Recorrido de T441 | los dos de arriba corren con las dos versiones; `RecogidasYGarantiasRecorrido.cs` abre lo que recoge, las garantías y el pagaré |
| Interruptor | ventana `solicitud-de-credito` (cubre la solicitud nueva, la corrección, la edición de una radicada y el expediente) |

Archivos de la ventana:
  - `src/Presentation/IngenIA365ERP.Shared/Pages/Cartera/SolicitudNueva.razor`
  - `src/Presentation/IngenIA365ERP.Shared/Pages/Cartera/SolicitudDetalle.razor`

Cómo se llena: ver [README.md](README.md). Cada casilla lleva la fecha y el PR o la prueba que la respalda.

## 1. Base

- [x] El recorrido pasa en verde con la versión de hoy. Fecha y commit: 2026-12-17, sobre `a151ef63d`; el de T440, también.

## 2. Partir sin cambiar nada (T440)

- [x] La lógica está en una clase de estado y ningún archivo de la ventana pasa de 400 líneas. PR: T440 (2026-12-17), rama
      `claude/036-solicitud-partir`. `SolicitudNueva.razor`, de 512 a 255 líneas; `SolicitudDetalle.razor`, de 503 a 338.
- [x] El recorrido pasa con las capturas idénticas, sin regenerar ninguna. 2026-12-17, los dos recorridos, tres corridas. El de T440 se grabó con las
      pantallas sin partir y comprueba lo que se manda: corregir un borrador con codeudor, avalista, compra con descuento y un crédito que recoge; editar
      una radicada con su motivo; las que no se pueden corregir; y el expediente devuelto (asociar un documento, radicar), por decidir (central, decidir,
      anular), en un nivel colegiado, aprobado y terminado. El borrador es de verdad y los demás estados los contesta la prueba. No cubre: crear una
      persona desde la solicitud, volver a simular al corregir, la vivienda, cambiar lo que recoge, subir el archivo, las garantías y los documentos
      para firma, al usuario sin permiso, ni la app de escritorio y móvil.
- [ ] Integrado en `develop` y desplegado solo, sin la versión nueva. Fecha:

## 3. Versión con el kit, detrás del interruptor (T441)

- [x] Hay una versión nueva sobre la misma clase de estado, y está apagada por defecto. PR: T441 (2026-12-17), rama
      `claude/036-solicitud-kit` (`Components/Cartera/SolicitudConElKit/`). Antes se partieron, sin cambiar nada y con las capturas de hoy iguales, el
      simulador, los productos que recoge, las garantías con el pagaré y los documentos para firma.
- [x] Con el interruptor encendido, el recorrido y el guion de teclado pasan igual: las mismas teclas llevan al mismo resultado (2026-12-17; las
      capturas de hoy no se regeneraron). El mismo guion corre con las dos versiones y comprueba lo mismo en lo que se manda al servidor. El recorrido
      nuevo cubre marcar lo que se recoge, sus modos, sus valores y volver a proyectar; registrar una garantía y cambiarla de estado; generar el pagaré
      con sus datos digitados, firmarlo y su custodia; y el pagaré físico y el desmaterializado. No cubre: crear una persona desde la solicitud, una línea
      con descuento condicionado desde el simulador, volver a simular al corregir, la vivienda en UVR, enviar la simulación por correo, al usuario sin
      permiso ni la app de escritorio y móvil.
- [ ] Digitar no es más lento: el tiempo por tecla y por paso no pasa de 110 % del de la versión de hoy, sin teclas perdidas y con
      los mismos casos (mediana de 3 corridas, como en la etapa 0). 2026-12-17, en Windows, cada versión sola. **En conjunto es igual**; cuatro pasos
      sueltos pasan de 110 %. Falta que el dueño diga si lo acepta:

      | Medida | Hoy | Con el kit | |
      |---|---|---|---|
      | Por tecla | 47,6 ms | 47,0 ms | 99 % |
      | Un Enter (mediana) | 33,3 ms | 33,4 ms | 100 % |
      | La suma de los pasos | 764 ms | 777 ms | 102 % |
      | «Simular» pinta el plan de 24 cuotas | 208 ms | 175 ms | 84 % |
      | «Usar en la solicitud» abre los datos | 68 ms | 102 ms | **152 %** |
      | Enter en la fecha de desembolso | 33 ms | 50 ms | **151 %** |
      | Enter en las cuotas | 29 ms | 37 ms | **130 %** |
      | Enter en la línea | 27 ms | 34 ms | **124 %** |
      | Enter en el gasto | 31 ms | 36 ms | **113 %** |

      Un cuadro de la pantalla dura 17 ms: salvo «Usar en la solicitud», 35 ms más, la diferencia de cada paso es de un cuadro o menos. Con las dos
      versiones en la misma corrida, «Usar en la solicitud» dio 96 % y 88 %, la fecha 149 % y 101 %, y las cuotas 99 % y 98 %: varían de una medida a otra. El
      Enter en la línea sí salió siempre por encima, entre 106 % y 135 %.
- [x] En la versión nueva no queda ninguna tabla, campo, lista ni botón escritos directo (`revisar-pantalla` sin hallazgos, 2026-12-17).
      `PersonSearchPicker`, `PersonaDialog`, `SubirSoporte`, `PasosDeSolicitud` y el indicador de carga los comparten otras pantallas: siguen como hoy por
      dentro.
- [x] Ningún archivo de la versión nueva pasa de 400 líneas (el mayor, `ProductosQueRecoge.razor`, 184).

Lo que cambia a propósito y el dueño tiene que ver al validar:

- **Un solo botón principal en el simulador**: es «Simular» hasta que hay un plan que sirve; entonces pasa a ser «Usar en la solicitud».
  «Simular» de «Productos que recoge» deja de verse como principal, y «Volver a generar» los documentos, también.
- **Los documentos para firma** se digitan con el campo de su clase: el dinero y los números con punto decimal, y la fecha con el calendario.
- **Al generar el pagaré por primera vez** se conserva el aviso «Salieron con espacio para llenar a mano». En la versión de hoy se pierde.
- **El ingreso con nómina propia**: lo que pide la ley va debajo de su campo, no en una casilla aparte.
- **Un valor que no se entiende** («50.000») detiene también simular, generar, decidir y registrar la garantía, y dice qué no se hizo.
- **Los valores van a la derecha y sin «.00»**, las fechas se escriben día/mes/año, las listas son las del kit y las tablas son más compactas. «Registrar
  garantía» queda debajo de sus campos.
- **El detalle de lo que se recoge** se despliega sobre un fondo gris claro; «Por cuotas» va debajo de la tabla de cuotas.

## 4. Validación (T442, del dueño)

- [ ] QA. Fecha y quién probó:
- [ ] PRUEBAS COOFLOPAL en producción, encendida para esa cooperativa. Fecha:
- [ ] El usuario del dueño en la cooperativa real, encendida sólo para ese usuario. Fecha:
- [ ] Todos los usuarios de la cooperativa real. Fecha de encendido:

## 5. Retiro de la versión anterior (T442, del dueño)

- [ ] Pasaron 10 días hábiles desde el encendido para todos sin regresos (sin apagar el interruptor). Fecha:
- [ ] PR que borra la versión anterior; la ventana sale de las tres listas de pendientes. PR:

## Firma

Aprobada por el dueño: ______________________ Fecha: ____________
