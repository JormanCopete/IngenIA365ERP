# Lista de aprobación — Solicitud de crédito

| | |
|---|---|
| Ventana | Solicitud de crédito (`/cartera/solicitudes/nueva`) |
| Molde | Trámite con estados |
| Ola | 3 |
| Tareas | T440 (partir), T441 (versión con el kit), T442 (validación y retiro, del dueño) |
| Recorrido de la etapa 1 | `tests/IngenIA365ERP.Navegador.Tests/Recorridos/SolicitudDeCreditoRecorrido.cs` |
| Recorrido de T440 | `tests/IngenIA365ERP.Navegador.Tests/Recorridos/VentanasDeLaSolicitudRecorrido.cs` |
| Interruptor | ventana `solicitud-de-credito` |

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

- [ ] Hay una versión nueva sobre la misma clase de estado, y está apagada por defecto. PR:
- [ ] Con el interruptor encendido, el recorrido y el guion de teclado pasan igual: las mismas teclas llevan al mismo resultado.
- [ ] Digitar no es más lento: el tiempo por tecla y por paso no pasa de 110 % del de la versión de hoy, sin teclas perdidas y con
      los mismos casos (mediana de 3 corridas, como en la etapa 0).
- [ ] En la versión nueva no queda ninguna tabla, campo, lista ni botón escritos directo (`revisar-pantalla` sin hallazgos).
- [ ] Ningún archivo de la versión nueva pasa de 400 líneas.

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
