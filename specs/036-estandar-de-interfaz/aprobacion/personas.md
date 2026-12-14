# Lista de aprobación — Personas

| | |
|---|---|
| Ventana | Personas (`/maestros/personas`) |
| Molde | Lista con ficha |
| Ola | 1 |
| Tareas | T410 (partir), T411 (versión con el kit), T412 (validación y retiro, del dueño) |
| Recorrido de la etapa 1 | `tests/IngenIA365ERP.Navegador.Tests/Recorridos/PersonasRecorrido.cs` |
| Interruptor | ventana `personas` |

Archivos de la ventana:
  - `src/Presentation/IngenIA365ERP.Shared/Pages/Maestros/Personas.razor`
  - `src/Presentation/IngenIA365ERP.Shared/Components/Personas/PersonaDialog.razor`

Cómo se llena: ver [README.md](README.md). Cada casilla lleva la fecha y el PR o la prueba que la respalda.

## 1. Base

- [x] El recorrido pasa en verde con la versión de hoy. Fecha y commit: 2026-12-13, `develop` en `1627b586c` (los 10 recorridos, 11 de 11).

## 2. Partir sin cambiar nada (T410)

- [x] La lógica está en una clase de estado y ningún archivo de la ventana pasa de 400 líneas. PR: rama `claude/036-personas-partir`
      (`EstadoDeLaListaDePersonas`, `EstadoDelDialogoDePersona`; Personas 170 líneas, PersonaDialog 190).
- [x] El recorrido pasa con las capturas idénticas, sin regenerar ninguna (2026-12-13, tres corridas seguidas).
- [ ] Integrado en `develop` y desplegado solo, sin la versión nueva. Fecha:

## 3. Versión con el kit, detrás del interruptor (T411)

- [ ] Hay una versión nueva sobre la misma clase de estado, y está apagada por defecto. PR:
- [ ] Con el interruptor encendido, el recorrido y el guion de teclado pasan igual: las mismas teclas llevan al mismo resultado.
- [ ] Digitar no es más lento: el tiempo por tecla y por paso no pasa de 110 % del de la versión de hoy, sin teclas perdidas y con
      los mismos casos (mediana de 3 corridas, como en la etapa 0).
- [ ] En la versión nueva no queda ninguna tabla, campo, lista ni botón escritos directo (`revisar-pantalla` sin hallazgos).
- [ ] Ningún archivo de la versión nueva pasa de 400 líneas.

## 4. Validación (T412, del dueño)

- [ ] QA. Fecha y quién probó:
- [ ] PRUEBAS COOFLOPAL en producción, encendida para esa cooperativa. Fecha:
- [ ] El usuario del dueño en la cooperativa real, encendida sólo para ese usuario. Fecha:
- [ ] Todos los usuarios de la cooperativa real. Fecha de encendido:

## 5. Retiro de la versión anterior (T412, del dueño)

- [ ] Pasaron 10 días hábiles desde el encendido para todos sin regresos (sin apagar el interruptor). Fecha:
- [ ] PR que borra la versión anterior; la ventana sale de las tres listas de pendientes. PR:

## Firma

Aprobada por el dueño: ______________________ Fecha: ____________
