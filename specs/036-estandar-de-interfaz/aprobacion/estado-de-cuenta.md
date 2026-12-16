# Lista de aprobación — Estado de cuenta

| | |
|---|---|
| Ventana | Estado de cuenta (`/cartera/estado-de-cuenta`) |
| Molde | Consulta con detalle |
| Ola | 2 |
| Tareas | T420 (partir), T421 (versión con el kit), T422 (validación y retiro, del dueño) |
| Recorrido de la etapa 1 | `tests/IngenIA365ERP.Navegador.Tests/Recorridos/EstadoDeCuentaRecorrido.cs` |
| Interruptor | ventana `estado-de-cuenta` |

Archivos de la ventana:
  - `src/Presentation/IngenIA365ERP.Shared/Pages/Cartera/EstadoDeCuentaDeLaPersona.razor`

Cómo se llena: ver [README.md](README.md). Cada casilla lleva la fecha y el PR o la prueba que la respalda.

## 1. Base

- [x] El recorrido pasa en verde con la versión de hoy. Fecha y commit: 2026-12-15, sobre `4640ef9c2` con T420.

## 2. Partir sin cambiar nada (T420)

- [ ] La lógica está en una clase de estado y ningún archivo de la ventana pasa de 400 líneas. PR: T420 (2026-12-15). La lógica sí; la
      pantalla queda en 510 líneas (eran 1208), sólo con el dibujo de hoy, que se retira en T422.
- [x] El recorrido pasa con las capturas idénticas, sin regenerar ninguna. 2026-12-15.
- [ ] Integrado en `develop` y desplegado solo, sin la versión nueva. Fecha:

## 3. Versión con el kit, detrás del interruptor (T421)

- [x] Hay una versión nueva sobre la misma clase de estado, y está apagada por defecto. PR: #528
      (`Components/Cartera/EstadoDeCuentaConElKit/`, nueve archivos; ventana `estado-de-cuenta` del interruptor).
- [x] Con el interruptor encendido, el recorrido y el guion de teclado pasan igual: las mismas teclas llevan al mismo resultado
      (`EstadoDeCuentaConElKitRecorrido`, 2026-12-15; las capturas de hoy no se regeneraron). Exige además: Enter o doble clic en un producto
      abre sus cuotas; los movimientos se filtran; la simulación calcula; la vista guarda columnas y centavos; Ctrl+↑ / Ctrl+↓ mueven la
      elegida; una cuenta de aportes (con respuestas simuladas) muestra sus cuotas y su extracto, y las seis secciones por persona abren.
- [ ] Digitar no es más lento: el tiempo por tecla y por paso no pasa de 110 % del de la versión de hoy, sin teclas perdidas y con
      los mismos casos (mediana de 3 corridas, como en la etapa 0). 2026-12-15, cada versión sola: por tecla, 49,2 ms contra 48,9 ms
      (101 %), y todo lo digitado llegó entero. La suma de los pasos, 99 %. **Tres pasos pasan de 110 %**: F3, 63 ms contra 57 ms (111 %);
      F8, 134 ms contra 112 ms (120 %), y Ctrl+Alt+S, 63 ms contra 38 ms (166 %). Son los que abren un diálogo; los dos últimos traen campos
      de Syncfusion en vez de los del navegador. Falta que el dueño diga si lo acepta. Las cifras de arriba son de Windows; en Linux hay
      **una sola corrida** (49709918243, con la versión de hoy primero), que sirve de indicio y no de medida:

      | Tecla | Hoy | Con el kit | |
      |---|---|---|---|
      | F3, cuotas pendientes | 69 ms | 73 ms | 106 % |
      | F6, cuotas extras | 65 ms | 80 ms | 124 % |
      | F7, plan de pagos | 46 ms | 51 ms | 111 % |
      | F8, movimientos | 103 ms | 194 ms | 188 % |
      | Ctrl+Alt+S, simular | 47 ms | 74 ms | 156 % |
      | Digitar, por tecla | 43,6 ms | 43,5 ms | 100 % |

- [x] En la versión nueva no queda ninguna tabla, campo, lista ni botón escritos directo (`revisar-pantalla` sin hallazgos en los nueve
      archivos, 2026-12-15). `TablaDeReporte`, `BarraDeAtajos` y el buscador de personas son componentes compartidos y siguen igual.
- [x] Ningún archivo de la versión nueva pasa de 400 líneas (el mayor, `VentanaEstadoDeCuenta.razor`, 108).

## 4. Validación (T422, del dueño)

- [ ] QA. Fecha y quién probó:
- [ ] PRUEBAS COOFLOPAL en producción, encendida para esa cooperativa. Fecha:
- [ ] El usuario del dueño en la cooperativa real, encendida sólo para ese usuario. Fecha:
- [ ] Todos los usuarios de la cooperativa real. Fecha de encendido:

## 5. Retiro de la versión anterior (T422, del dueño)

- [ ] Pasaron 10 días hábiles desde el encendido para todos sin regresos (sin apagar el interruptor). Fecha:
- [ ] PR que borra la versión anterior; la ventana sale de las tres listas de pendientes. PR:

## Firma

Aprobada por el dueño: ______________________ Fecha: ____________
