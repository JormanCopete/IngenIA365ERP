# Guía de `tests/` — las pruebas

| Proyecto | Qué prueba | Necesita |
|---|---|---|
| `IngenIA365ERP.Domain.Tests` | Motores puros y reglas del dominio, con casos dorados | nada |
| `IngenIA365ERP.Application.Tests` | Comandos, consultas y servicios | nada |
| `IngenIA365ERP.Architecture.Tests` | Reglas sobre el fuente y sobre los ensamblados | nada |
| `IngenIA365ERP.Shared.Tests` | Lógica de las pantallas que no necesita navegador | nada |
| `IngenIA365ERP.API.IntegrationTests` | El ciclo entero por HTTP contra bases reales | Docker Desktop |
| `IngenIA365ERP.Load.Tests` | Carga; sólo mide con `RUN_LOAD_TESTS` | — |

## Cómo se corren

```powershell
dotnet build tests/IngenIA365ERP.Architecture.Tests -m:1
dotnet test tests/IngenIA365ERP.Architecture.Tests --no-build --filter "FullyQualifiedName~LasPantallasUsanElKit"
dotnet test tests/IngenIA365ERP.API.IntegrationTests --filter "FullyQualifiedName~IntegrationTests.Lending"
```

- **Un proceso a la vez y con `-m:1`.** Dos compilaciones o dos suites juntas agotan la memoria del equipo. Lo que tarde más de
  dos minutos va en segundo plano.
- **Mientras se construye, sólo las pruebas de lo que se tocó** (`--filter`). Las suites completas y las de integración se corren
  una vez, al terminar todas las fases de la feature.
- **Las de integración** levantan contenedores y no necesitan nada más que Docker: la fixture pone sus llaves, su maestro y su
  WebAuthn. Hay **una sola fixture**, `CentralIdentityApiFixture`; el motor se elige con `DB_PROVIDER` y las de rendimiento sólo
  miden con `RUN_PERF_TESTS=1`. Las pruebas que cambian todo el libro corren en una cooperativa aislada, no en la compartida.

## Reglas para escribir una prueba

- **Una prueba no pasa por no mirar nada.** Nada de `return` al principio según una variable de entorno: se cuenta como pasada sin
  haber comprobado nada. Si no aplica, `[Fact(Skip = "motivo")]`. Una regla sobre el fuente comprueba también que encontró lo que
  iba a revisar.
- **Las de arquitectura son reglas sobre el fuente.** Se arman con los ayudantes de `Architecture.Tests/Helpers`: `RepoPath`
  (la raíz y los `.razor` de producción), `ReglaSobreFuente`, `FuenteSinComentarios` y `EstandarDeInterfaz`. El resumen de la
  clase cuenta **por qué** existe la regla y el mensaje de fallo dice qué hacer. Los nombres van en español.
- **Los casos dorados se calculan a mano** y viven junto a su prueba. El archivo esperado se regenera sólo a propósito, con su
  variable (`PILA_ESCRIBIR_ESPERADO=1`, `CARTERA_ESCRIBIR_ESPERADO=1`…), nunca solo, y el cambio se revisa en el diff.
- **Sin datos de cooperativas ni credenciales en las pruebas**: el repositorio es público.

## Las listas de pendientes del estándar de interfaz

`LasPantallasUsanElKit`, `LasMedidasLasPoneElKit` y `LasPantallasNoPasanDeSuTamano` guardan en
`IngenIA365ERP.Architecture.Tests/Principles/Pendientes/` la cuenta de cada archivo que todavía incumple. La lista **sólo se
encoge**:

| La prueba dice | Qué pasó | Qué se hace |
|---|---|---|
| `NUEVO` | Un archivo que no estaba incumple | Se corrige el archivo |
| `SUBIÓ` | Un archivo de la lista tiene más que antes | Se corrige el archivo |
| `BAJÓ` | Un archivo tiene menos que en la lista | Se baja la lista |
| `SOBRA` | Una entrada de un archivo que ya cumple o ya no existe | Se baja la lista |

Bajar la lista (no agrega ni sube nada):

```bash
ESTANDAR_ESCRIBIR_PENDIENTES=1 dotnet test tests/IngenIA365ERP.Architecture.Tests --filter "FullyQualifiedName~LasPantallasUsanElKit"
```

En PowerShell: `$env:ESTANDAR_ESCRIBIR_PENDIENTES = '1'` antes del comando y `Remove-Item Env:ESTANDAR_ESCRIBIR_PENDIENTES`
después. Con `todo` en vez de `1` la lista se escribe con las cuentas de hoy: **sólo** en el cambio que marca `"existe": true` un
componente del kit en `tools/scripts/estandar-de-interfaz.json`, porque ese día sus usos directos entran a la lista. Nunca se
agrega una entrada a mano para que la prueba pase.

Qué va en vez de lo encontrado, línea por línea: `node tools/scripts/revisar-pantalla.mjs <archivo.razor>`; con `--todo`, todas
las pantallas contra las tres listas. El guion y las pruebas leen la misma tabla y cuentan igual: si se cambia una mitad, se cambia
la otra.

Totales y la historia de las suites: [docs/historia/totales-y-pruebas.md](../docs/historia/totales-y-pruebas.md).
