# Lista de aprobación — Compras

| | |
|---|---|
| Ventana | Compras (`/compras/compra-directa`) |
| Molde | Documento con líneas |
| Ola | 3 |
| Tareas | T430 (partir), T431 (versión con el kit), T432 (validación y retiro, del dueño) |
| Recorrido de la etapa 1 | `tests/IngenIA365ERP.Navegador.Tests/Recorridos/ComprasRecorrido.cs` |
| Recorrido de T430 | `tests/IngenIA365ERP.Navegador.Tests/Recorridos/VentanasDeComprasRecorrido.cs` |
| Interruptor | ventana `compras` |

Archivos de la ventana:
  - `src/Presentation/IngenIA365ERP.Shared/Pages/Compras/CompraDirecta.razor`
  - `src/Presentation/IngenIA365ERP.Shared/Pages/Compras/FacturaProveedor.razor`

Cómo se llena: ver [README.md](README.md). Cada casilla lleva la fecha y el PR o la prueba que la respalda.

## 1. Base

- [ ] El recorrido pasa en verde con la versión de hoy. Fecha y commit: 2026-12-16, sobre `5965acc1b`; el de T430, también.

## 2. Partir sin cambiar nada (T430)

- [ ] La lógica está en una clase de estado y ningún archivo de la ventana pasa de 400 líneas. PR: T430 (2026-12-16), rama
      `claude/036-compras-partir`. La lógica sí. `CompraDirecta.razor`, de 516 a 268 líneas; `FacturaProveedor.razor`, de 1118 a 455, sólo con
      el dibujo de hoy, que se retira en T432.
- [x] El recorrido pasa con las capturas idénticas, sin regenerar ninguna. 2026-12-16, los dos recorridos, tres corridas. El de T430 se grabó
      con las pantallas sin partir y usa el servidor de la prueba: la compra y la factura desde el XML, la nota aclaratoria, la recepción de
      cada línea, descartar, anular, un evento RADIAN emitido por fuera y el proveedor sin IVA. No cubre emitir los eventos desde el ERP ni
      la factura que queda en aprobación.
- [ ] Integrado en `develop` y desplegado solo, sin la versión nueva. Fecha:

## 3. Versión con el kit, detrás del interruptor (T431)

- [ ] Hay una versión nueva sobre la misma clase de estado, y está apagada por defecto. PR:
- [ ] Con el interruptor encendido, el recorrido y el guion de teclado pasan igual: las mismas teclas llevan al mismo resultado.
- [ ] Digitar no es más lento: el tiempo por tecla y por paso no pasa de 110 % del de la versión de hoy, sin teclas perdidas y con
      los mismos casos (mediana de 3 corridas, como en la etapa 0).
- [ ] En la versión nueva no queda ninguna tabla, campo, lista ni botón escritos directo (`revisar-pantalla` sin hallazgos).
- [ ] Ningún archivo de la versión nueva pasa de 400 líneas.

## 4. Validación (T432, del dueño)

- [ ] QA. Fecha y quién probó:
- [ ] PRUEBAS COOFLOPAL en producción, encendida para esa cooperativa. Fecha:
- [ ] El usuario del dueño en la cooperativa real, encendida sólo para ese usuario. Fecha:
- [ ] Todos los usuarios de la cooperativa real. Fecha de encendido:

## 5. Retiro de la versión anterior (T432, del dueño)

- [ ] Pasaron 10 días hábiles desde el encendido para todos sin regresos (sin apagar el interruptor). Fecha:
- [ ] PR que borra la versión anterior; la ventana sale de las tres listas de pendientes. PR:

## Firma

Aprobada por el dueño: ______________________ Fecha: ____________
