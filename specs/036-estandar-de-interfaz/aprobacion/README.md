# Listas de aprobación de la etapa 4 (feature 036)

Una lista por ventana del piloto. La etapa 4 pasa cada ventana al kit en cinco pasos (`plan.md`, «Etapa 4»): base, partir sin cambiar
nada, versión nueva detrás del interruptor, validación y retiro de la versión anterior. La lista dice en qué paso va la ventana y
qué la respalda. **Una ventana está terminada cuando el dueño firma su lista.**

| Ola | Ventana | Molde | Tareas |
|---|---|---|---|
| 1 | [Personas](personas.md) | Lista con ficha | T410 · T411 · T412 |
| 1 | [Productos](productos.md) | Lista con ficha | T415 · T416 · T417 |
| 2 | [Estado de cuenta](estado-de-cuenta.md) | Consulta con detalle | T420 · T421 · T422 |
| 2 | [Sesiones de caja y cierre](sesiones-de-caja.md) | Consulta con detalle | T425 · T426 · T427 |
| 3 | [Compras](compras.md) | Documento con líneas | T430 · T431 · T432 |
| 3 | [Comprobante contable](comprobante.md) | Documento con líneas | T435 · T436 · T437 |
| 3 | [Solicitud de crédito](solicitud-de-credito.md) | Trámite con estados | T440 · T441 · T442 |
| 4 | [Nueva factura](nueva-factura.md) | Ventana de cobro | T445 · T446 · T447 |
| 4 | [Punto de venta](punto-de-venta.md) | Ventana de cobro | T450 · T451 · T452 |
| 4 | [Caja de Recaudo](caja-de-recaudo.md) | Ventana de cobro | T455 · T456 · T457 |

## Cómo se llena

- **Pasos 1 a 3** los marca quien hace el trabajo, en el mismo PR que los cumple: fecha, PR o prueba. Una casilla sin respaldo no se
  marca.
- **Pasos 4 y 5** son del dueño: él decide cuándo se enciende la versión nueva para cada cooperativa y para cada usuario, y cuándo se
  retira la anterior.
- **El interruptor** (T400) elige qué versión ve cada quien, por cooperativa y por usuario. Apagado, todos ven la versión de hoy. El
  PR de la versión nueva de cada ventana dice cómo encenderla para probar. Volver atrás es apagarlo: no hay que desplegar y no se
  tocan datos, porque las dos versiones escriben lo mismo por la misma API.
- **«Digitar no es más lento»** se mide como en la etapa 0 (`research.md`): el guion de teclado de la ventana con la versión de hoy y
  con la nueva, mediana de 3 corridas en el mismo equipo. La nueva no puede tardar más de 110 % por tecla ni por paso, ni perder
  teclas, ni cambiar los casos.
- **Las listas de pendientes**: mientras la versión anterior exista, sus archivos siguen en las tres listas con su cuenta, que no
  puede subir. La ventana sale de las listas en el paso 5, con el PR que borra la versión anterior.
