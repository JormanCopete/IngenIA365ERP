# Lista de aprobación — Comprobante contable

| | |
|---|---|
| Ventana | Comprobante contable (`/contabilidad/comprobantes`) |
| Molde | Documento con líneas |
| Ola | 3 |
| Tareas | T435 (partir), T436 (versión con el kit), T437 (validación y retiro, del dueño) |
| Recorrido de la etapa 1 | `tests/IngenIA365ERP.Navegador.Tests/Recorridos/ComprobanteRecorrido.cs` |
| Interruptor | ventana `comprobante` |

Archivos de la ventana:
  - `src/Presentation/IngenIA365ERP.Shared/Pages/Contabilidad/Comprobantes.razor`
  - `src/Presentation/IngenIA365ERP.Shared/Pages/Contabilidad/Comprobante.razor`
  - `src/Presentation/IngenIA365ERP.Shared/Components/Contabilidad/LineasDeComprobante.razor`

Cómo se llena: ver [README.md](README.md). Cada casilla lleva la fecha y el PR o la prueba que la respalda.

## 1. Base

- [ ] El recorrido pasa en verde con la versión de hoy. Fecha y commit:

## 2. Partir sin cambiar nada (T435)

- [ ] La lógica está en una clase de estado y ningún archivo de la ventana pasa de 400 líneas. PR:
- [ ] El recorrido pasa con las capturas idénticas, sin regenerar ninguna.
- [ ] Integrado en `develop` y desplegado solo, sin la versión nueva. Fecha:

## 3. Versión con el kit, detrás del interruptor (T436)

- [ ] Hay una versión nueva sobre la misma clase de estado, y está apagada por defecto. PR:
- [ ] Con el interruptor encendido, el recorrido y el guion de teclado pasan igual: las mismas teclas llevan al mismo resultado.
- [ ] Digitar no es más lento: el tiempo por tecla y por paso no pasa de 110 % del de la versión de hoy, sin teclas perdidas y con
      los mismos casos (mediana de 3 corridas, como en la etapa 0).
- [ ] En la versión nueva no queda ninguna tabla, campo, lista ni botón escritos directo (`revisar-pantalla` sin hallazgos).
- [ ] Ningún archivo de la versión nueva pasa de 400 líneas.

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
