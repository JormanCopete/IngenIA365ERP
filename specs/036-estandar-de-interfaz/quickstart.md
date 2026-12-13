# Guía rápida — recorridos de navegador (036, etapa 1)

Los recorridos son las pruebas que abren el producto completo en un navegador real y hacen la operación de cada ventana del piloto de principio a fin.
El contrato está en [contracts/recorridos.md](contracts/recorridos.md); el diseño medido, en [research.md](research.md) §Hospedaje y §Capturas.

## Qué se necesita

- Docker Desktop corriendo (los mismos contenedores de las pruebas de integración).
- Nada más: la primera corrida publica el sitio web y baja Chromium sola.

## Correrlos

```powershell
dotnet build tests/IngenIA365ERP.Navegador.Tests -m:1
```

```powershell
dotnet test tests/IngenIA365ERP.Navegador.Tests --no-build --filter "FullyQualifiedName~Recorridos"
```

Un solo recorrido: `--filter "FullyQualifiedName~PersonasRecorrido"`.

La primera vez tarda unos cuatro minutos más (publica el sitio en `artifacts/navegador/web` y baja el navegador). Después arranca en cerca de un
minuto, más lo que tarde la siembra de las cooperativas del piloto.

## Variables

| Variable | Para qué |
|---|---|
| `NAVEGADOR_PUBLICAR=1` | Vuelve a publicar el sitio. **Hace falta después de cambiar una pantalla**: los recorridos corren contra lo publicado, no contra el código. |
| `NAVEGADOR_SITIO_WEB` | Una carpeta ya publicada (la usa el flujo de CI). |
| `NAVEGADOR_ESCRIBIR_CAPTURAS=1` | Reescribe las capturas de referencia. Sólo a propósito; el cambio se revisa en el PR. |
| `NAVEGADOR_VISIBLE=1` | Abre el navegador con ventana, para mirar el recorrido. |
| `NAVEGADOR_LENTO=250` | Pausa en milisegundos entre acciones, para seguirlo con la vista. |
| `DB_PROVIDER` | El motor de base de datos (`PostgreSql` por defecto, `SqlServer`), como en las pruebas de integración. |
| `NAVEGADOR_EXPLORAR=comercial,caja,sesiones,contable` | Deja el producto arriba, con esas cooperativas del piloto sembradas, para escribir un recorrido nuevo (`Herramientas/ProductoArriba`). Escribe el origen, los usuarios y sus claves en `artifacts/navegador/exploracion.json` (fuera de git). `NAVEGADOR_EXPLORAR_MINUTOS` lo apaga solo (90 por defecto); crear `artifacts/navegador/recargar` vuelve a publicar el sitio y `artifacts/navegador/detener` lo apaga. Mientras corre, el proyecto de pruebas no se puede compilar. |

## Las capturas de referencia

- Viven en `tests/IngenIA365ERP.Navegador.Tests/Capturas/{windows|linux}/{recorrido}/{nombre}.png`. Van por plataforma porque las letras no se dibujan
  igual en Windows y en Linux.
- Sin referencia, la captura se guarda como referencia nueva y la prueba lo dice; no falla.
- Si difiere más que la tolerancia, la prueba falla y deja en `TestResults/capturas/{recorrido}` la esperada, la obtenida y la diferencia en rojo.
- Pase o falle, cada recorrido deja ahí también `ultimo-estado.png`: cómo quedó la pantalla al terminar. Es lo primero que se mira ante un fallo.
- Lo que cambia entre corridas (fechas, consecutivos, nombres generados) va enmascarado en el propio recorrido.

## La impresión

El navegador de pruebas anula `print`: no abre la vista previa, cuenta cada impresión en `window.__impresiones` y avisa `afterprint` enseguida
(`NavegadorDePruebas.GuionInicial`). Un recorrido comprueba ahí que la tirilla se mandó a imprimir. **Al explorar una pantalla que imprime con otro
navegador, anule antes la impresión**: con ventana, la vista previa bloquea la página hasta cerrarla.

## Escribir un recorrido nuevo

1. Sembrar por la API, con los mismos ayudantes de las pruebas de integración (`Siembra/`). Nunca datos de una cooperativa real.
2. Entrar por la pantalla con `Sesion.EntrarAsync` (correo, clave y segundo factor de un usuario de la corrida).
3. Hacer la operación con el teclado (`Teclado.DigitarAsync`, `Teclado.TeclaAsync`, `Teclado.LectorAsync` para la ráfaga del lector) y comprobar
   después de cada paso dónde quedó el cursor (`Teclado.FocoAsync`).
4. Esperar por el estado de la pantalla (`Sesion.PantallaListaAsync`, un elemento visible), nunca por tiempo fijo.
5. Comparar las capturas de los momentos clave con `Capturas.CompararAsync`, enmascarando lo que cambia.
6. Comprobar el resultado en la pantalla y, donde aporta, por la API.

## En CI

El flujo `.github/workflows/navegador-nightly.yml` los corre cada noche y a mano. No van en `ci.yml`. Mientras no estén en el repositorio las
capturas de referencia de Linux, cada corrida las deja en el artefacto «capturas-linux» para revisarlas y agregarlas en un PR.

## Cuándo correrlos a mano

- Antes y después de cambiar una ventana del piloto (etapa 4).
- Antes de integrar el cambio de cultura de la etapa 3.
- Al cerrar una etapa. Usan contenedores: una sola vez al final, no mientras se trabaja.

## El catálogo del kit (etapa 3)

`Navegador.Tests.Kit` abre el catálogo vivo (`/dev/kit`) y compara una captura por componente (`Capturas/windows/kit/`); además recorre con
Enter las líneas de un documento y cierra los diálogos con Esc. **No usa contenedores ni la API**: publica el sitio y lo arranca como
`Staging`, con el navegador en **inglés** a propósito, para que se note si la cultura es-CO vuelve a depender del idioma del navegador.

```powershell
dotnet test tests/IngenIA365ERP.Navegador.Tests --no-build --filter "FullyQualifiedName~Navegador.Tests.Kit"
```

Después de cambiar un componente del kit o el catálogo, con `NAVEGADOR_PUBLICAR=1`. Una captura de referencia nueva se escribe sola si
no existe; para regenerarla, se borra el archivo y se revisa la imagen nueva en el diff.
