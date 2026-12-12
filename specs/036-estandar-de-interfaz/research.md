# Resultados de la etapa 0 — prueba medida (036)

**Fecha**: 2026-12-12 · **Rama de la prueba** (no se integra): `claude/036-etapa0-prueba-medida` · **Regla aplicada**: D-02 del [plan](plan.md).

## Resumen

Se midieron las tres dudas del estándar con el producto completo publicado como en producción, en el mismo equipo y con el mismo guion para las dos
variantes. Syncfusion **no igualó** a lo actual en ninguna de las tres, así que, por la regla D-02, en las tres se queda el componente propio **dentro
del kit**, con el mismo aspecto que el resto. Lo demás del estándar no cambia: Syncfusion sigue siendo el motor por defecto.

| Duda | Resultado | Qué queda en el kit |
|---|---|---|
| Campo de dinero y de cantidad | Syncfusion lee mal 17 de 44 casos; lo actual, ninguno. En tiempo, empate. | `CampoDinero` y `CampoCantidad` sobre el campo de valor propio (`CampoDeValor` + `LecturaDeValor`). |
| Líneas de documento | En compras Syncfusion tarda 62 % más y pierde 28 de 30 lecturas del lector. En el comprobante iguala el tiempo sólo en un montaje que no sirve para digitar de verdad. | `LineasDeDocumento` sobre la tabla propia de hoy. |
| Desglose corto de sólo lectura | El diálogo con cinco grillas tarda 7 veces más en abrir (131 ms frente a 18 ms). | `TablaDeDetalle` como tabla simple. |

Las excepciones viven en el kit, nunca en una pantalla (decisión 2 del dueño): una pantalla pide `CampoDinero`, `LineasDeDocumento` o `TablaDeDetalle`
y no sabe con qué motor están hechos.

## Cómo se midió

- **Equipo**: AMD Ryzen 7 7700X (8 núcleos), 64 GB, Windows 11. Las dos variantes en el mismo equipo, en la misma corrida y alternando el orden.
- **Producto**: la API con sus contenedores, el sitio web publicado en `Release` (WebAssembly, como sale a producción) y una puerta común delante. .NET
  10.0, Syncfusion 33.2.8, cultura `es-CO`. La capa de teclado (`teclado.js`) y las consultas al servidor son las reales.
- **Navegador**: el Chromium de Playwright para .NET 1.66.0, sin ventana, 1366×768.
- **Las dos variantes** se montaron en páginas de prueba dentro de la aplicación: la actual usa el componente de hoy tal cual; la de Syncfusion, el
  componente de Syncfusion configurado según su documentación vigente, con los mismos datos y los mismos atributos de la capa de teclado.
- **Tres formas de digitar**:
  - *a velocidad de máquina*: cada tecla sale en cuanto el cursor llegó a donde debía. Mide cuánto tarda la pantalla en responder.
  - *a ciegas*: una tecla cada 60 ms sin mirar la pantalla (una persona muy rápida). Si la pantalla va más lenta que los dedos, se pierden teclas.
  - *lector*: 30 lecturas seguidas de 13 dígitos (uno cada 8 ms) terminadas en Enter, una cada 350 ms.
- **Qué se comprueba**: al final, lo que quedó en las líneas se compara dato por dato con lo digitado. Una línea distinta es una tecla perdida.
- **Repeticiones**: tres por variante en líneas y campo; dos rondas de 21 aperturas en las tablas. Se informa la mediana.

Los datos crudos quedan en la rama de la prueba (`artifacts/navegador/medicion/*.json` al correrla); aquí va lo que decide.

## 1. Campo de dinero

`SfNumericTextBox` (cultura `es-CO`, validación al digitar) frente a `Components/Comunes/CampoDeValor.razor`. Los casos son los de
`tests/IngenIA365ERP.Shared.Tests/Pagos/LecturaDeValorTests.cs`, digitados y pegados, en un campo de pesos (sin decimales) y en uno de dos decimales.

| Medida | Campo actual | Syncfusion |
|---|---|---|
| Casos bien leídos, pesos digitados | 13 de 13 | 8 de 13 |
| Casos bien leídos, pesos pegados | 13 de 13 | 7 de 13 |
| Casos bien leídos, dos decimales digitados | 9 de 9 | 6 de 9 |
| Casos bien leídos, dos decimales pegados | 9 de 9 | 6 de 9 |
| **Total** | **44 de 44** | **27 de 44** |
| «50000», «50.000» y «50 000» dan cincuenta mil | sí | sí |
| Enter pasa al campo siguiente | sí | sí |
| Ráfaga del lector que cae en el campo: el valor no cambia y el código llega al campo de producto | sí | sí |
| Tiempo por tecla (240 teclas, mediana de 3) | 0,68 ms | 0,88 ms |
| Teclas que tardaron 50 ms o más | 0 | 0 |

**En qué falla Syncfusion.** No rechaza lo que no entiende: lo convierte en otro número sin avisar.

| Se escribe | Campo | Lo actual | Syncfusion |
|---|---|---|---|
| `12.5` | pesos | no lo acepta y lo deja marcado | 125 |
| `12.5` | dos decimales | 12,50 | **125,00** |
| `1.234,56` | pesos | no lo acepta | 123.456 digitado; 1.235 pegado |
| `1,234.56` | dos decimales | 1.234,56 | 1,23 digitado; vacío pegado |
| `1,250,000` pegado | pesos | 1.250.000 | vacío |
| `12.34.5` | pesos | no lo acepta | 12.345 |
| `1,234` | dos decimales | no lo acepta (ambiguo) | 1,23 |
| `-5.000` | pesos sin negativos | no lo acepta | −5.000 (se podría impedir con un mínimo) |

El caso que más pesa es el segundo: quien escribe doce y medio con punto obtiene ciento veinticinco, diez veces más, y el campo no dice nada.

**Decisión**: se queda el campo propio. **Motivo**: no cumple «los mismos casos». El tiempo no decide: las dos variantes responden en menos de un
milisegundo por tecla. **Alternativa considerada**: corregir a Syncfusion por fuera (interceptar lo digitado y lo pegado antes de que lo lea); eso es
volver a escribir `LecturaDeValor` alrededor de un componente que ya no aporta nada.

## 2. Líneas de documento

### 2.1 Compras

La grilla editable de `SfGrid` (edición por lote, celda a celda) frente a `Components/Compras/LineasDeCompra.razor`. Treinta líneas: código del
producto, cantidad, precio y descuento, y de vuelta al campo de producto. 480 teclas por corrida.

| Medida (mediana de 3) | Líneas actuales | Syncfusion |
|---|---|---|
| A velocidad de máquina: tiempo de las 30 líneas | 4,05 s | 6,56 s (**+62 %**) |
| A velocidad de máquina: tiempo por tecla | 8,4 ms | 13,7 ms |
| Paso producto → cantidad (incluye la consulta al servidor) | 56,5 ms | 83,2 ms |
| Paso cantidad → precio | 7,3 ms | 19,8 ms |
| Paso precio → descuento | 6,7 ms | 19,8 ms |
| Paso descuento → producto | 5,3 ms | 25,6 ms (20 ms son una espera que el montaje necesita) |
| Trabajo del navegador atendiendo las teclas | 0,65 s | 1,9 a 2,0 s |
| Teclas que tardaron 50 ms o más | 0 | 2 a 3 |
| A velocidad de máquina: líneas correctas | 30 de 30 | 30 de 30 |
| A ciegas (60 ms por tecla): líneas correctas | 30 de 30 | 30 de 30 |
| A ciegas: tiempo total | 40,3 s | 42,0 s (+4 %) |
| **Lector, 30 lecturas seguidas: líneas correctas** | **30 de 30** (las tres veces) | **2 de 30** (las tres veces) |

Con el lector, la primera lectura agrega la línea y deja el cursor en la cantidad; la segunda cae ahí. Con las líneas actuales la capa de teclado la
reconoce y la manda al campo de producto. Con la grilla de Syncfusion la lectura que cae en su editor deja la grilla a medio editar (dos celdas
abiertas a la vez) y de ahí en adelante no entra ninguna línea más.

### 2.2 Comprobante

La grilla editable de `SfGrid` frente a `Components/Contabilidad/LineasDeComprobante.razor`. Treinta líneas: cuenta, débito y detalle (con la consulta
de la cuenta al servidor en cada una).

| Medida (mediana de 3) | Líneas actuales | Syncfusion, en su montaje más favorable |
|---|---|---|
| A velocidad de máquina: tiempo de las 30 líneas | 7,73 s (720 teclas) | 6,33 s (690 teclas) |
| A velocidad de máquina: tiempo por tecla | 10,7 ms | 9,2 ms |
| A ciegas (60 ms por tecla): tiempo total | 55,2 s | 54,7 s |
| Líneas correctas, en las dos formas | 30 de 30 | 30 de 30 |
| Teclas que tardaron 50 ms o más | 0 a 1 | 1 a 3 |

En tiempo Syncfusion iguala (va incluso algo más rápido, en parte porque su recorrido tiene una tecla menos por línea). Pero **ese número sólo se
consiguió en un montaje que no sirve para digitar un comprobante real**: las 31 filas ya creadas de antemano y sin las columnas de sólo lectura (el
número de línea y el nombre de la cuenta). Con lo que el comprobante necesita, ninguna de las configuraciones probadas funcionó:

| Lo que el comprobante necesita | Qué pasó con la grilla de Syncfusion (33.2.8) |
|---|---|
| Que al terminar la última línea se abra la siguiente con el teclado | La forma documentada (Tab en la última celda agrega una fila) no agregó la fila; el cursor se fue de la grilla. |
| Agregar la fila desde el código al guardar la última celda | La fila no se pinta si se agrega dentro del evento; agregándola después, la grilla se vuelve a enlazar y **pierde la cuenta ya digitada** de la línea nueva. |
| Ver el nombre de la cuenta junto al código mientras se digita | Con columnas de sólo lectura entre las editables, Tab se detiene en ellas (una tecla de más) y al pasar de fila el cursor queda en una celda que no es un campo: **lo que se digita se pierde**. |
| Poner el nombre de la cuenta al salir del código | Hacerlo con `SetCellValueAsync` saca a la grilla de edición; funciona con `UpdateCellAsync`. |

No es una prueba de que sea imposible: es lo que dieron las configuraciones que se alcanzaron a probar, todas según la documentación vigente. Lo que
sí queda medido es que igualar a lo actual pide trabajo alrededor de la grilla y que, sin ese trabajo, se pierden teclas.

**Decisión**: `LineasDeDocumento` se hace sobre la tabla propia de hoy. **Motivo**: en compras Syncfusion queda fuera de la tolerancia (62 % más lento
a velocidad de máquina) y pierde las lecturas del lector; en el comprobante no cumple los mismos casos. **Alternativa considerada**: la grilla de
Syncfusion sólo para comprobantes; se descarta porque dejaría dos motores para una misma necesidad y el comprobante fue donde más teclas se perdieron
al montarla.

A una persona muy rápida (60 ms por tecla) las dos variantes le siguen el paso sin perder teclas; la diferencia aparece con el lector y en el margen
que queda cuando el equipo es lento.

## 3. Tablas pequeñas

Un diálogo con cinco tablas de 12 filas y totales, con la forma de los de `Pages/Cartera/EstadoDeCuentaDeLaPersona.razor`: del clic a las cinco tablas
pintadas. Dos rondas de 21 aperturas por variante.

| Medida | Cinco tablas simples | Cinco `SfGrid` |
|---|---|---|
| Primera apertura | 56 y 73 ms | 506 y 486 ms |
| Aperturas siguientes, mediana | 19 y 17 ms | 134 y 130 ms (**7 veces más**) |
| Aperturas siguientes, percentil 95 | 24 y 23 ms | 169 y 187 ms |
| Elementos en la página | 575 | 880 |

**Decisión**: `TablaDeDetalle` es una tabla simple con el aspecto de la grilla. **Motivo**: fuera de la tolerancia por mucho, y un desglose corto no
necesita ordenar, filtrar ni paginar. En términos absolutos 130 ms no se nota en un diálogo suelto; sí en una pantalla como el estado de cuenta, que
abre varios seguidos. **Alternativa considerada**: `SfGrid` para todo; se descarta por el costo en las pantallas con muchos desgloses (riesgo que el
plan ya traía).

## 4. El estándar, cerrado

Las tres filas que el plan dejó para la etapa 0:

| Necesidad | Componente del kit | Motor | Por qué |
|---|---|---|---|
| Desglose corto de sólo lectura | `TablaDeDetalle` | Tabla propia (HTML), con los estilos de la grilla | §3 |
| Líneas de un documento | `LineasDeDocumento` | Tabla propia: las grillas de líneas de hoy, llevadas al kit | §2 |
| Dinero y cantidad | `CampoDinero`, `CampoCantidad` | Campo propio: `CampoDeValor` con `LecturaDeValor` | §1 |

Las otras filas quedan como estaban (Syncfusion). La tabla completa y las medidas fijas están en [contracts/estandar.md](contracts/estandar.md).

**Qué cambia para la etapa 3**: el kit no envuelve tres componentes de Syncfusion sino que acoge tres componentes propios que ya existen y ya están
probados. Es menos trabajo y menos riesgo del previsto en esas tres piezas; el aspecto se iguala con los estilos del kit.

## 5. Hospedaje: cómo se levanta el producto completo para un navegador

Comprobado con una prueba que pasa (un administrador recién creado entra por la pantalla con su segundo factor).

| Pieza | Cómo |
|---|---|
| API | Dentro de la prueba, con la misma fixture de las pruebas de integración (contenedores, migraciones, maestro, siembra), pero escuchando en un puerto real: `WebApplicationFactory` de .NET 10 trae `UseKestrel(puerto)` y `StartServer()`. La fixture ganó un solo punto de extensión (`ArrancarHost`) y nada más cambió. |
| Sitio web | `IngenIA365ERP.Web` publicado en `Release` y corriendo como proceso aparte (su `Program` choca de nombre con el de la API, así que no cabe dentro de la prueba). Sirve la aplicación WebAssembly con sus archivos con huella, como en producción. |
| Un solo origen | Una puerta común (YARP) dentro de la prueba: `/api` y `/hubs` van a la API y lo demás al sitio. Sin ella el navegador vería dos orígenes y la sesión no se comportaría como en producción. |
| Navegador | Chromium de Playwright para .NET, sin ventana; 1366×768, `es-CO`, `America/Bogota`, animaciones apagadas. Se instala solo la primera vez. |
| Ingreso | Por la pantalla, como una persona: correo, clave y el código del segundo factor (el autenticador se inscribe por la API al sembrar). Cada recorrido entra por su cuenta: la sesión vive en la pestaña y el refresh rota. |
| Siembra | Los mismos ayudantes de las pruebas de integración, por la API. Ningún dato real. |

Tiempos en este equipo: la primera corrida publica el sitio (unos cuatro minutos); después, levantar todo tarda cerca de un minuto, más la siembra.
Después de cambiar una pantalla hay que volver a publicar (`NAVEGADOR_PUBLICAR=1`): los recorridos corren contra lo publicado.

**Alternativas consideradas**: servir el sitio con `dotnet run` (no es lo que sale a producción y tarda más); levantar la API como proceso aparte (se
pierde la siembra en proceso de la fixture); `docker compose` con las imágenes (lento y lejos del código que se está cambiando).

## 6. Capturas de referencia

**Playwright para .NET no trae la comparación de capturas.** `ToHaveScreenshot` existe sólo en su corredor de Node; en .NET hay
`ToMatchAriaSnapshotAsync`, que compara el árbol de accesibilidad, no la imagen. Por eso la comparación es un ayudante propio
(`Infraestructura/Capturas.cs`):

| Regla | Valor |
|---|---|
| Captura | Página a 1366×768, escala 1, animaciones apagadas, cursor de texto oculto, lo que cambia enmascarado en gris. |
| Comparación | Píxel a píxel, hecha en el mismo navegador (un lienzo), sin bibliotecas de imágenes. |
| Un píxel es distinto si | algún canal de color cambia más de 24 sobre 255. |
| **Tolerancia** | hasta el **0,05 %** de los píxeles (unos 520 de 1.049.088). |
| Referencias | `tests/IngenIA365ERP.Navegador.Tests/Capturas/{windows|linux}/{recorrido}/{nombre}.png`: por plataforma, porque las letras no se dibujan igual. |
| Sin referencia | La captura queda como referencia nueva y la prueba lo dice; no falla. |
| Regenerar | Sólo a propósito, con `NAVEGADOR_ESCRIBIR_CAPTURAS=1`; el cambio se revisa en el PR. |
| Al fallar | Quedan la esperada, la obtenida y la diferencia en rojo en `TestResults/capturas`. |

Las referencias de Linux (las que usa el flujo nocturno) las genera el propio flujo la primera vez y las deja como artefacto para revisarlas y
agregarlas en un PR.

## 7. Lo que la etapa 3 debe saber de la grilla editable de Syncfusion

Sirve para `TablaDeDatos` (listas y consultas), que es donde el estándar la usa. Si algún día se vuelve a intentar para líneas, esto ya está probado
en la 33.2.8:

1. En edición por lote, Tab guarda la celda y abre la siguiente; el editor de una plantilla necesita `ID` igual al nombre del campo.
2. `SetCellValueAsync` dentro de `CellSaved` saca a la grilla de edición; `UpdateCellAsync` no.
3. Si el componente que contiene la grilla se redibuja, la grilla sale de edición: hay que aislarla (`ShouldRender`).
4. `CellSaved` sólo se dispara si el valor cambió.
5. Enter en una celda en edición guarda y baja; en la última fila el cursor sale de la grilla.
6. Las columnas de sólo lectura reciben el cursor con Tab.
7. La fila nueva con Tab en la última celda (documentada) no se dio en este montaje.
8. Una fila agregada a la colección dentro de `CellSaved` no se pinta; agregada después, el reenlace pierde lo digitado.
9. Un `@onkeydown` en el contenedor no recibe el Tab de la grilla.
10. Una ráfaga del lector que cae en un editor de la grilla la deja a medio editar.

## 8. Límites de esta medición

- Se midió en un solo equipo, rápido. En uno lento las diferencias de tiempo crecen; las de casos y teclas perdidas no dependen del equipo.
- La variante de Syncfusion es la mejor que se logró montar en esta etapa con su documentación vigente, no necesariamente la mejor posible.
- El paso «descuento → producto» de la variante de Syncfusion en compras incluye 20 ms de espera propia del montaje; sin ellos seguiría 47 % por
  encima de lo actual.
- En el comprobante la variante de Syncfusion se midió sólo en su montaje más favorable (§2.2).
- La cultura `es-CO` la tomó la aplicación del navegador de la prueba, que se abre con esa región. Fijarla para todos los usuarios y poner en español
  los textos de Syncfusion es de la etapa 3 (T300).
