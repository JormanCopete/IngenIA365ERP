# Plan de implementación: 036 — Estándar de interfaz

**Rama**: `claude/036-estandar-de-interfaz-8ee641` | **Fecha**: 2026-12-12 | **Spec**: [spec.md](spec.md)

**Entrada**: el plan aprobado por el dueño el 2026-12-12, medido sobre `origin/develop` `56152070c`.

## Resumen

Syncfusion pasa a ser el estándar de la interfaz en cinco etapas: **0** una prueba medida que cierra las tres dudas del estándar; **1** una red de
seguridad de navegador (un recorrido por cada una de las 10 ventanas del piloto); **2** el contexto y las reglas para los agentes; **3** un kit de
componentes cuyo motor es Syncfusion; **4** las 10 ventanas pasan al kit, partidas en piezas, detrás de un interruptor. No cambia base de datos, API ni
reglas de negocio: sólo la capa de pantallas, las pruebas y la documentación.

Esta sesión ejecuta las etapas 0, 1 y 2. Las etapas 3 y 4 se encargan después.

## Contexto técnico

**Lenguaje y versión**: C# sobre .NET 10 (SDK 10.0.302 fijado en `global.json`); JavaScript sin empaquetador para la capa de teclado.

**Dependencias**: Blazor WebAssembly (`IngenIA365ERP.Web` + `Web.Client`) y MAUI (`IngenIA365ERP.App`) sobre `IngenIA365ERP.Shared`; Syncfusion Blazor
33.2.8 **por paquetes de componente** (15 instalados: grilla, campos, listas, calendarios, diálogos, navegación, avisos, árbol, gráficas…). Nuevas, sólo
en proyectos de prueba: `Microsoft.Playwright` (navegador), `bunit` (componentes).

**Almacenamiento**: no aplica. La feature no toca datos.

**Pruebas**: xUnit 2 + FluentAssertions. Nuevo proyecto `tests/IngenIA365ERP.Navegador.Tests` (Playwright + Testcontainers, reúsa
`CentralIdentityApiFixture` y los ayudantes de siembra de `API.IntegrationTests`); bUnit en `tests/IngenIA365ERP.Shared.Tests`; pruebas de arquitectura
sobre el texto de los `.razor` en `tests/IngenIA365ERP.Architecture.Tests` (`ReglaSobreFuente`, `RepoPath`).

**Plataforma**: navegador (Chromium en las pruebas) y app instalable; servidor Linux en los ambientes.

**Tipo de proyecto**: aplicación web con API; esta feature es sólo de la capa de presentación y de sus pruebas.

**Metas de rendimiento**: digitar no es más lento que hoy (tolerancia del 10 % en tiempo por tecla), cero teclas perdidas (D-02, SC-007).

**Restricciones**:

- El equipo del dueño se queda sin memoria: máximo dos procesos compilando, una suite a la vez y `-m:1`. Mientras se trabaja sólo se compila por proyecto;
  las suites se corren al cerrar cada etapa y lo que usa contenedores, una sola vez al final de la etapa.
- El ejecutor del CI principal va justo de memoria: los recorridos **no** entran a `ci.yml`; van a un flujo nocturno aparte.
- Repositorio público: datos sembrados inventados, sin credenciales reales. Ningún texto nombra al sistema anterior.
- Sin migraciones. Si algo llegara a necesitar una, se detiene y se pregunta.

**Alcance**: unas 420 pantallas; el piloto son 10 ventanas (17 archivos de pantalla, 13.600 líneas).

## Constitution Check

| #    | Principio | Estado | Nota |
|------|-----------|--------|------|
| I    | Spec-First | PASS | spec → plan → tasks antes del primer cambio. |
| II   | Clean Architecture | PASS | Sólo Presentation y tests. El proyecto de navegador referencia la API como lo hace `API.IntegrationTests`; ninguna capa nueva depende hacia afuera. |
| III  | CQRS + MediatR | N/A | No hay comandos ni endpoints nuevos. |
| IV   | Multi-tenancy | PASS | Las pruebas crean su cooperativa por `/api/saas/tenants/with-admin`, como las e2e. El interruptor (etapa 4) es por cooperativa y por usuario y se lee por los parámetros existentes. |
| V    | Person centralizada | N/A | |
| VI   | PublicId | N/A | Sin DTOs ni rutas nuevas. |
| VII  | Soft-delete + auditoría | N/A | Sin entidades. |
| VIII | Validación dual | PASS | El kit conserva la validación en pantalla; la del servidor no cambia. |
| IX   | Errores visibles | PASS | El guion de revisión y los recorridos fallan con mensaje; ningún `catch` vacío nuevo (`PrincipioIX_NoEmptyCatch`). |
| X    | Trazabilidad | N/A | |
| XI   | Inmutabilidad contable | N/A | |
| XII  | Migraciones | PASS | No hay. |
| UI   | Indicador de carga, sin colores literales ni `<style>` | PASS | El kit lo trae puesto (`TablaDeDatos`, `Dialogo`); `LasMedidasLasPoneElKit` lo refuerza. |
| Satélite | — | N/A | No toca `canal/`. |

Sin violaciones: «Complexity Tracking» no aplica.

## Estructura

### Documentación de la feature

```text
specs/036-estandar-de-interfaz/
├── spec.md
├── plan.md                      # este archivo
├── research.md                  # etapa 0: medidas, decisiones y el estándar cerrado
├── contracts/
│   ├── estandar.md              # la tabla del estándar y las medidas fijas, como contrato del kit
│   └── recorridos.md            # qué comprueba el recorrido de cada ventana (flujo, teclado, capturas)
├── quickstart.md                # cómo correr recorridos, regenerar capturas y la revisión (se escribe al cerrar la etapa 1)
├── checklists/requirements.md
└── tasks.md
```

`data-model.md` no existe: la feature no tiene modelo de datos.

### Código

```text
tests/
├── IngenIA365ERP.Navegador.Tests/          # etapa 1 (nuevo)
│   ├── Infraestructura/                    # host completo (API + web + pasarela), sesión, capturas, lector
│   ├── Siembra/                            # la cooperativa del piloto, sobre los ayudantes de API.IntegrationTests
│   ├── Recorridos/                         # uno por ventana (10)
│   └── Capturas/                           # referencias .png, versionadas
├── IngenIA365ERP.Shared.Tests/             # etapa 1: + bUnit (Componentes/)
└── IngenIA365ERP.Architecture.Tests/
    └── Principles/                         # etapa 2: LasPantallasUsanElKit, LasPantallasNoPasanDeSuTamano,
                                            #          LasMedidasLasPoneElKit + Pendientes/*.txt

.github/workflows/navegador-nightly.yml     # etapa 1: recorridos cada noche y a mano
CLAUDE.md                                   # etapa 2: < 15 KB
src/Presentation/IngenIA365ERP.Shared/CLAUDE.md   # etapa 2: la tabla del estándar
docs/historia/                              # etapa 2: lo que sale de CLAUDE.md, por feature
docs/manual/estandar-de-interfaz.md         # etapa 2
.claude/skills/pantalla-nueva/SKILL.md      # etapa 2
.claude/settings.json                       # etapa 2: gancho al editar .razor
tools/scripts/revisar-pantalla.*            # etapa 2: el guion de revisión

src/Presentation/IngenIA365ERP.Shared/Components/Kit/   # etapa 3 (no en esta sesión)
```

## El estándar: qué se usa para cada cosa

Syncfusion es el motor; el kit son los moldes con las medidas ya puestas. Una pantalla no elige anchos, tamaños de página ni estilos de botón: usa el
molde. Las tres filas que dependían de la etapa 0 quedaron cerradas el 2026-12-12 con sus medidas ([research.md](research.md)): en las tres Syncfusion no
igualó a lo actual y, por la regla D-02, se queda el componente propio **dentro del kit**. La tabla está copiada en [contracts/estandar.md](contracts/estandar.md).

| Necesidad | Componente del kit | Motor de Syncfusion | Qué reemplaza |
|---|---|---|---|
| Lista o consulta | `TablaDeDatos` | `SfGrid` (paginar, ordenar, filtrar, elegir columnas) | tablas a mano en 281 pantallas |
| Desglose corto de sólo lectura | `TablaDeDetalle` | **Propio** (tabla simple con los estilos de la grilla; cinco `SfGrid` abren 7 veces más lento) | tablas compactas dentro de diálogos |
| Líneas de un documento | `LineasDeDocumento` | **Propio** (la tabla de líneas de hoy; la grilla de Syncfusion tarda 62 % más y pierde lecturas del lector) | las grillas de líneas de compras, ventas y comprobantes |
| Árbol | `ArbolDeDatos` | `SfTreeGrid` | — |
| Diálogo | `Dialogo`, en cinco tamaños | `SfDialog` | 30 anchos |
| Pestañas | `Pestanas` | `SfTab` | 39 juegos hechos a mano |
| Texto | `CampoTexto`, `CampoNota` | `SfTextBox` | `<input>` directos (2.038) |
| Dinero y cantidad | `CampoDinero`, `CampoCantidad` | **Propio** (`CampoDeValor` con `LecturaDeValor`; `SfNumericTextBox` lee mal 17 de 44 casos) | campo de valor suelto y campos numéricos del navegador |
| Fecha y rango | `CampoFecha`, `RangoDeFechas` | `SfDatePicker`, `SfDateRangePicker` | campos de fecha del navegador |
| Lista corta | `CampoLista` | `SfDropDownList` | `<select>` (1.074) |
| Catálogo grande con búsqueda | `SelectorDeCatalogo` | `SfComboBox` con búsqueda en el servidor | listas con cientos de opciones |
| Casilla e interruptor | `CampoCasilla`, `CampoInterruptor` | `SfCheckBox`, `SfSwitch` | casillas del navegador |
| Selección múltiple | `SeleccionMultiple` (ya existe) | `SfMultiSelect` | — |
| Botones y barra de acciones | `Boton`, `BarraDeAcciones` | `SfButton`, `SfToolbar` | 19 combinaciones de estilo |
| Avisos | servicio de notificaciones (ya existe) | `SfToast` | — |
| Espera | `IndicadorDeCarga` (ya existe) | `SfSpinner` | — |

**Medidas fijas del kit**

- **Diálogos**: S 560, M 720, L 900, XL 1.100 y Completo. Cada ancho actual sube al tamaño siguiente; ninguno se encoge.
- **Botones**: cuatro variantes (principal, secundario, peligro y plano) en dos tamaños.
- **Grillas**: un solo tamaño de página por defecto, con el cambio recordado por usuario.
- **Buscadores de persona, cuenta y producto**: se quedan como están en el piloto.

**Los cinco moldes**

| Molde | Ejemplos |
|---|---|
| Lista con ficha | Personas, Productos |
| Consulta con detalle | Estado de cuenta, Sesiones de caja |
| Documento con líneas | Comprobante, Compra, Cotización |
| Ventana de cobro | Caja, Punto de venta, Nueva factura |
| Trámite con estados | Solicitud de crédito |

## Las 10 ventanas del piloto (D-01)

| # | Ola | Ventana | Molde | Ruta | Archivos (líneas hoy) |
|---|---|---|---|---|---|
| 1 | 1 | Personas, lista y diálogo | Lista con ficha | `/maestros/personas` | `Pages/Maestros/Personas.razor` (376), `Components/Personas/PersonaDialog.razor` (420) |
| 2 | 1 | Productos, lista y ficha | Lista con ficha | `/inventario/productos`, `/inventario/productos/{id}` | `Pages/Inventario/Productos.razor` (553), `ProductoDetalle.razor` (826) |
| 3 | 2 | Estado de cuenta de la persona | Consulta con detalle | `/cartera/estado-de-cuenta` | `Pages/Cartera/EstadoDeCuentaDeLaPersona.razor` (1.208; 13 tablas a mano, 5 diálogos) |
| 4 | 2 | Sesiones de caja y cierre | Consulta con detalle | `/recaudo/sesiones`, `/recaudo/sesiones/{id}/cierre` | `Pages/Recaudo/Sesiones.razor` (680), `CierreDeCaja.razor` (407) |
| 5 | 3 | Compra directa y factura de proveedor | Documento con líneas | `/compras/compra-directa`, `/compras/facturas-proveedor/nueva` | `Pages/Compras/CompraDirecta.razor` (516), `FacturaProveedor.razor` (1.118), `Components/Compras/LineasDeCompra.razor` (289) |
| 6 | 3 | Comprobante contable, lista y digitación | Documento con líneas | `/contabilidad/comprobantes`, `/contabilidad/comprobantes/nuevo` | `Pages/Contabilidad/Comprobantes.razor` (367), `Comprobante.razor` (804), `Components/Contabilidad/LineasDeComprobante.razor` (695) |
| 7 | 3 | Solicitud de crédito, nueva y detalle | Trámite con estados | `/cartera/solicitudes/nueva`, `/cartera/solicitudes/{id}` | `Pages/Cartera/SolicitudNueva.razor` (512), `SolicitudDetalle.razor` (503) |
| 8 | 4 | Nueva factura | Ventana de cobro | `/ventas/facturas/nueva` | `Pages/Ventas/NuevaFactura.razor` (1.082) |
| 9 | 4 | Punto de venta | Ventana de cobro | `/pos` | `Pages/Pos/PuntoDeVenta.razor` (1.563) |
| 10 | 4 | Caja de Recaudo | Ventana de cobro | `/recaudo/caja` | `Pages/Recaudo/Caja.razor` (1.780) |

Las rutas de archivo son relativas a `src/Presentation/IngenIA365ERP.Shared/`. Con estas diez quedan partidas cinco de las ocho páginas de más de 1.000
líneas. Las ventanas 8, 9 y 10 se construyen ya, apagadas; encenderlas es decisión del
dueño (D-05, 2026-12-17).

## Las etapas

### Etapa 0 — Prueba medida

Se miden, en una rama de prueba que no se integra y con el mismo equipo para las dos variantes:

1. **Campo de dinero**: `SfNumericTextBox` con cultura `es-CO` frente a `Components/Comunes/CampoDeValor.razor`, con los casos de
   `tests/IngenIA365ERP.Shared.Tests/Pagos/LecturaDeValorTests.cs` («50000», «50.000», «50 000», pegar un valor, una ráfaga del lector que cae en el campo).
2. **Líneas de documento**: la grilla editable de `SfGrid` frente a `Components/Compras/LineasDeCompra.razor` y
   `Components/Contabilidad/LineasDeComprobante.razor`: 30 líneas con teclado y con lector, tiempo por tecla y teclas perdidas.
3. **Tablas pequeñas**: abrir un diálogo con cinco `SfGrid` frente a cinco tablas simples, como los de `Pages/Cartera/EstadoDeCuentaDeLaPersona.razor`.
4. **Hospedaje**: cómo levantar el producto completo para un navegador de pruebas, y si Playwright para .NET trae comparación de capturas.

- **Regla de decisión** (D-02): Syncfusion gana si iguala a lo actual: tolerancia del 10 % en tiempo, cero teclas perdidas, los mismos casos. Si no, se
  queda el componente propio dentro del kit, con el mismo aspecto.
- **Hecho cuando**: `research.md` tiene la tabla con los resultados y el estándar de la sección anterior queda cerrado.

### Etapa 1 — Red de seguridad

- **Proyecto nuevo de pruebas de navegador** con Playwright en .NET, que reúsa la siembra de las pruebas de integración.
- **Un recorrido por cada ventana del piloto (10)**, grabado con la versión actual antes de tocar nada, con tres partes: el flujo completo de la operación;
  el guion de teclado (Enter, teclas F y una ráfaga del lector); capturas de referencia en tamaño fijo. Lo que comprueba cada uno está en
  [contracts/recorridos.md](contracts/recorridos.md).
- **Pruebas de componente** (bUnit) en el proyecto de pruebas del cliente, listas para el kit.
- **Dónde corren**: en local al terminar cada ventana y cada noche en un flujo aparte del CI (`navegador-nightly.yml`, con `load-nightly.yml` como
  precedente). No entran a `ci.yml`.
- **Regla de caché de Cloudflare** para `/_framework` y `/_content`: es de infraestructura, fuera del repositorio. **Pendiente del dueño.**
- **Hecho cuando**: los 10 recorridos pasan tres veces seguidas sobre la versión actual.
- **Riesgo para producción**: ninguno; no se toca código de la aplicación.

El diseño del hospedaje, de la siembra y de la comparación de capturas lo fija la etapa 0 (`research.md`, sección «Hospedaje»).

### Etapa 2 — Contexto para los agentes

- **`CLAUDE.md` raíz de 173 KB a menos de 15 KB**: principios, mapa de carpetas y comandos. La historia de cada feature se mueve a `docs/historia/`, no se
  borra, y queda enlazada. Conserva el bloque final de spec-kit.
- **Un `CLAUDE.md` por carpeta**: el de `src/Presentation/IngenIA365ERP.Shared/` con la tabla del estándar cerrada, y uno por módulo donde aporte.
- **Manual del estándar** en `docs/manual/estandar-de-interfaz.md`, con un ejemplo por componente y por molde.
- **Habilidad «pantalla nueva»** en `.claude/skills/`: elegir el molde, usar el kit, correr la revisión.
- **Revisión automática al guardar**: un guion que revisa el `.razor` editado y dice qué componente del kit va; enganchado en `.claude/settings.json`.
- **Pruebas de arquitectura nuevas**, cada una con su lista de pendientes que sólo puede encogerse:
  - `LasPantallasUsanElKit`: nada de tablas, campos, listas o botones directos, ni de Syncfusion sin pasar por el kit;
  - `LasPantallasNoPasanDeSuTamano`: 400 líneas por archivo; la lógica va en su clase;
  - `LasMedidasLasPoneElKit`: sin anchos, tamaños de página ni estilos escritos en la pantalla.
- Las que ya existen sobre pantallas (`LosCamposConTeclasPropiasLoDicen`, `LasPantallasDeCobroSonAgiles`, `LosEventosDeSyncfusionVanEnSuComponente`,
  `LasComprasNoUsanElCampoNumericoDelNavegador`) se conservan.
- **Hecho cuando** (plan): un agente sin contexto previo crea una pantalla de prueba y las pruebas la aceptan sin corrección manual.
- **Hecho cuando** (esta sesión, antes de que exista el kit): las suites sin contenedores pasan y `CLAUDE.md` raíz pesa menos de 15 KB sin perder
  contenido (todo lo retirado está en `docs/` y enlazado). La comprobación con un agente sin contexto se repite al cerrar la etapa 3.
- **Riesgo para producción**: ninguno.

**El orden entre las pruebas y el kit.** Las pruebas se escriben en la etapa 2 y el kit nace en la etapa 3. Se resuelve así:

1. **Desde la etapa 2 (vigente al integrarse)**: cada prueba mide lo de hoy y lo congela. Su lista de pendientes guarda, por archivo, **cuánto** incumple
   (número de tablas, campos, listas y botones directos; líneas; medidas escritas). Falla si un archivo **sube** su cuenta, si aparece un archivo nuevo que
   incumple o si la lista crece. Una pantalla nueva no puede nacer con una tabla a mano ni con 401 líneas.
2. **Excepciones de transición**: mientras un componente del kit no exista, la prueba admite en pantallas nuevas el componente de Syncfusion directo
   que el kit va a envolver (por ejemplo `SfGrid` hasta que exista `TablaDeDatos`). La tabla «necesidad → componente del kit → existe» vive en un solo
   archivo que leen la prueba y el guion de revisión.
3. **En la etapa 3 (por componente)**: al crear cada componente del kit se marca «existe» en esa tabla; desde ese momento la prueba exige el componente
   del kit y deja de admitir el de Syncfusion directo en pantallas nuevas. Las que ya lo usaban entran a la lista de pendientes en ese mismo cambio.
4. **En la etapa 4 (por ventana)**: cada ventana migrada sale de las listas; la lista no vuelve a aceptarla.

### Etapa 3 — El kit sobre Syncfusion (no en esta sesión)

- **Cultura y textos**: formato colombiano y textos de Syncfusion en español, fijados una sola vez para la web y para la app instalable. Hoy
  `Web.Client/Program.cs`, `Web/Program.cs` y `App/MauiProgram.cs` sólo llaman a `AddSyncfusionBlazor()`. Va en un cambio aparte.
- **Los componentes de la tabla**, cada uno con medidas y estilos fijos, contrato de teclado (F1, Enter que avanza, selección al entrar), estado de espera
  y de error, y pruebas de componente.
- **Catálogo vivo** en `/dev/kit`, sólo fuera de producción.
- **Las cinco plantillas de molde.**
- Las pruebas de arquitectura existentes se ajustan para que reconozcan el kit.
- **Hecho cuando**: el dueño aprueba el catálogo vivo y las pruebas del kit pasan.
- **Riesgo para producción**: bajo. Lo único visible es el cambio de cultura, que se valida primero en QA.

### Etapa 4 — Las 10 ventanas (no en esta sesión)

Cada ventana sigue los mismos cinco pasos:

1. **Grabar la base**: el recorrido de la etapa 1, en verde con la versión actual.
2. **Partir sin cambiar nada**: la lógica sale a una clase de estado; el dibujo queda en piezas de menos de 400 líneas. El recorrido sigue en verde y las
   capturas son idénticas. Se despliega solo.
3. **Versión nueva con el kit**, sobre la misma lógica y detrás del interruptor.
4. **Validación**: QA → PRUEBAS COOFLOPAL en producción → el usuario del dueño en la cooperativa real → todos los usuarios.
5. **Retiro de la versión anterior** a los 10 días hábiles sin regresos.

**Hecho cuando**, por ventana: el recorrido y el guion de teclado pasan igual que antes; digitar no es más lento (tolerancia del 10 %); no queda ninguna
tabla, campo, lista ni botón directo; ningún archivo pasa de 400 líneas; el dueño firma la lista de aprobación.

### Etapa 5 — Réplica al resto (no comprometida)

Se clasifican las ~410 pantallas restantes por molde y se migran por módulo, primero las más usadas y las tres páginas gigantes fuera del piloto (Nota de
ajuste, el menú y Registro de asociado). El costo por pantalla lo da el piloto.

## Cómo se valida y cómo se regresa

- **Interruptor por cooperativa**: un parámetro dice qué ventanas nuevas están encendidas. Se enciende primero en PRUEBAS COOFLOPAL.
- **Interruptor por usuario**: el dueño puede ver la versión nueva en la cooperativa real sin que cambie para los cajeros.
- **Regreso**: apagar el interruptor. No requiere despliegue ni toca datos: las dos versiones escriben lo mismo por la misma API.
- **Despliegue**: el de siempre (DEV, QA y producción a mano). Sin migraciones en ninguna etapa; si el interruptor llegara a necesitar una, se detiene y
  se pregunta.
- **Medición**: cada mes, los arreglos que tocan pantallas y las incidencias, comparados con los 107 arreglos medidos desde el 1/11.

## Entrega

Un PR por etapa hacia `develop`; ninguno se integra sin autorización del dueño y nada se despliega.

| PR | Contenido |
|---|---|
| Etapa 0 | `specs/036-estandar-de-interfaz/` completo, con `research.md` |
| Etapa 1 | proyecto de navegador, capturas de referencia, bUnit, flujo nocturno |
| Etapa 2 | `CLAUDE.md` raíz y por carpeta, `docs/historia/`, manual, habilidad, guion y gancho, pruebas de arquitectura |

## Riesgos

| Riesgo | Cobertura |
|---|---|
| Perder la agilidad de teclado en Caja, POS y factura | La etapa 0 mide antes de decidir; guion de teclado grabado; van de últimas; interruptor |
| La grilla de Syncfusion es más pesada en pantallas con muchas tablas | La etapa 0 mide; `TablaDeDetalle` para los desgloses cortos |
| El cambio de cultura altera cómo se ven los números | Cambio aparte, validado en QA, con las capturas de referencia |
| Dos versiones de una ventana durante la validación | Comparten la lógica; la anterior se retira con fecha |
| Capturas que fallan por diferencias mínimas | Tamaño fijo, animaciones apagadas y tolerancia definida |
| Los agentes vuelven al camino viejo | Pruebas de arquitectura con lista que sólo encoge y revisión al guardar |
| Cierre de año y enero son la época de más carga | Las ventanas de cobro se construyen ya, apagadas, y las enciende el dueño cuando decida; partirlas no cambia nada de lo que se ve |
| Los recorridos agotan la memoria del equipo o del CI | Un solo navegador, una cooperativa sembrada por corrida, sin paralelismo; flujo nocturno aparte |

## Calendario

| Fechas | Etapa | Lo ve el usuario |
|---|---|---|
| 14/12 – 18/12 | 0. Prueba medida | no |
| 14/12 – 08/01 | 1. Red de seguridad y 2. Contexto | no |
| 04/01 – 22/01 | 3. Kit y catálogo vivo | sólo el formato de números |
| 18/01 – 29/01 | 4. Ola 1: Personas y Productos | sí, con interruptor |
| 25/01 – 05/02 | 4. Ola 2: Estado de cuenta y Sesiones | sí, con interruptor |
| 01/02 – 12/02 | 4. Ola 3: Compras, Comprobante y Solicitud | sí, con interruptor |
| desde el 17/12 | 4. Ola 4: Factura, Punto de venta y Caja (se construyen; las enciende el dueño, sin fecha) | no, mientras estén apagadas |

Las fechas son estimadas. Lo que más pesa es la validación del dueño en cada ola.

## Pendientes del dueño

- La regla de caché de Cloudflare para `/_framework` y `/_content` (infraestructura, pendiente desde noviembre).
- Aprobar el catálogo vivo (etapa 3) y firmar la lista de cada ventana (etapa 4).
