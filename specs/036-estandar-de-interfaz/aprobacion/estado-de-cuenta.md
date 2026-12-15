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

- [ ] Hay una versión nueva sobre la misma clase de estado, y está apagada por defecto. PR:
- [ ] Con el interruptor encendido, el recorrido y el guion de teclado pasan igual: las mismas teclas llevan al mismo resultado.
- [ ] Digitar no es más lento: el tiempo por tecla y por paso no pasa de 110 % del de la versión de hoy, sin teclas perdidas y con
      los mismos casos (mediana de 3 corridas, como en la etapa 0).
- [ ] En la versión nueva no queda ninguna tabla, campo, lista ni botón escritos directo (`revisar-pantalla` sin hallazgos).
- [ ] Ningún archivo de la versión nueva pasa de 400 líneas.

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
