# Lista de aprobación — Comprobante contable

| | |
|---|---|
| Ventana | Comprobante contable (`/contabilidad/comprobantes`) |
| Molde | Documento con líneas |
| Ola | 3 |
| Tareas | T435 (partir), T436 (versión con el kit), T437 (validación y retiro, del dueño) |
| Recorrido de la etapa 1 | `tests/IngenIA365ERP.Navegador.Tests/Recorridos/ComprobanteRecorrido.cs` |
| Recorrido de T435 | `tests/IngenIA365ERP.Navegador.Tests/Recorridos/VentanasDelComprobanteRecorrido.cs` |
| Interruptor | ventana `comprobante` |

Archivos de la ventana:
  - `src/Presentation/IngenIA365ERP.Shared/Pages/Contabilidad/Comprobantes.razor`
  - `src/Presentation/IngenIA365ERP.Shared/Pages/Contabilidad/Comprobante.razor`
  - `src/Presentation/IngenIA365ERP.Shared/Components/Contabilidad/LineasDeComprobante.razor`

Cómo se llena: ver [README.md](README.md). Cada casilla lleva la fecha y el PR o la prueba que la respalda.

## 1. Base

- [x] El recorrido pasa en verde con la versión de hoy. Fecha y commit: 2026-12-16, sobre `8d825f125`, dos corridas; el de T435, también.

## 2. Partir sin cambiar nada (T435)

- [x] La lógica está en una clase de estado y ningún archivo de la ventana pasa de 400 líneas. PR: T435 (2026-12-16), rama
      `claude/036-comprobante-partir`. `Comprobante.razor`, de 804 a 320 líneas; `LineasDeComprobante.razor`, de 695 a 268; `Comprobantes.razor`, de
      367 a 230.
- [x] El recorrido pasa con las capturas idénticas, sin regenerar ninguna. 2026-12-16, los dos recorridos, tres corridas. El de T435 se grabó con las
      pantallas sin partir y comprueba lo que se manda al servidor de la prueba: el borrador que se guarda solo, los saldos de la línea, F7 y F8,
      duplicar, cuadrar y quitar líneas, los errores, imprimir y Excel, subir un soporte y descartar un borrador que lo tiene, anular, F2 en una
      ventana, crear un tercero desde la línea, la apertura, y los filtros, el orden y las columnas de la lista. Simulados: el egreso de caja por
      legalizar y el comprobante de otro módulo. No cubre al usuario sin permiso de contabilizar o con sucursales restringidas, la fecha fuera de
      período ni la app de escritorio y móvil.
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
