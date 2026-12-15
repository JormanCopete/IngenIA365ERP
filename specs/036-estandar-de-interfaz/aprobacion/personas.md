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

- [x] Hay una versión nueva sobre la misma clase de estado, y está apagada por defecto. PR: rama `claude/036-personas-kit`
      (`Components/Personas/PersonasConElKit/`: `ListaDePersonas` sobre `EstadoDeLaListaDePersonas` y `DialogoDePersona` sobre
      `EstadoDelDialogoDePersona`; ventana `personas` del interruptor). El diálogo con el kit lo abre sólo esta lista: las otras
      quince pantallas siguen con `PersonaDialog`. Los campos son los de `PersonaCampos`, que comparten Empleados, Asociados,
      Vendedores y Agencias: pasan al kit cuando pase ese componente.
- [x] Con el interruptor encendido, el recorrido y el guion de teclado pasan igual: las mismas teclas llevan al mismo resultado
      (`PersonasConElKitRecorrido`, 2026-12-14, tres corridas seguidas junto al de hoy, sin regenerar capturas del de hoy). Exige
      además: con una o dos letras la búsqueda corre con Enter y el cursor no se va; lo buscado se resalta; la fila elegida enciende
      «Editar» y Enter sobre ella la abre; «Eliminar» pregunta antes y Esc no elimina.
- [x] Digitar no es más lento: el tiempo por tecla y por paso no pasa de 110 % del de la versión de hoy, sin teclas perdidas y con
      los mismos casos (mediana de 3 corridas, como en la etapa 0). 2026-12-14: por tecla, 47,4 ms contra 69,5 ms (68 %); los 8
      Enter suman 329,3 ms contra 384,3 ms (86 %); el paso más alto, 105 % (Enter en «Otros nombres»); buscar, 41 % (la grilla de
      hoy se redibuja con cada tecla). Todo lo digitado llegó entero al campo.
- [x] En la versión nueva no queda ninguna tabla, campo, lista ni botón escritos directo (`revisar-pantalla` sin hallazgos en los
      dos archivos, 2026-12-14).
- [x] Ningún archivo de la versión nueva pasa de 400 líneas (`ListaDePersonas.razor`, 188; `DialogoDePersona.razor`, 113).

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
