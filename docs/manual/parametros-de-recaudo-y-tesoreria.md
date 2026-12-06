# Parámetros de Recaudo y de Tesorería

Desde el 2026-11-25 (pedido del dueño), cada módulo tiene su propia pantalla de parámetros. Hasta ese día no había ninguna. La pantalla de parámetros de
Inventario los rechaza a propósito, porque «tienen su ruta y su permiso», pero esa ruta nunca se construyó. Por eso los parámetros de Recaudo (`RCD`) y
de Tesorería (`TES`) regían siempre con su valor de fábrica.

| Módulo | Pantalla | Ruta de la API | Ver | Cambiar |
|---|---|---|---|---|
| Recaudo | Recaudo → Configuración → Parámetros (`/recaudo/configuracion/parametros`) | `/api/receipts/parameters` | `Receipts.Setup.View` | `Receipts.Setup.Manage` |
| Tesorería | Tesorería → Parámetros (`/tesoreria/parametros`) | `/api/treasury/parameters` | `Treasury.Parameters.View` | `Treasury.Parameters.Manage` |

Para Recaudo se usan los permisos de configuración que ya existían. Los de Tesorería son nuevos y los siembra la API al arrancar. El perfil «Tesorero» trae
el de ver, y el administrador trae los dos.

## Cómo se usa

- Los parámetros se agrupan por tema, que es lo que va antes del primer punto de la clave: `Caja`, `Recibo`, `Giros`, `Cheques`, `Gmf`… En Recaudo, la
  caja va primero. El buscador filtra por la clave y por la descripción.
- Cada parámetro muestra su valor vigente y desde cuándo rige, o «De fábrica» si nadie lo ha cambiado. También muestra lo programado a futuro.
- **Cambiar** no edita el valor en su sitio: registra una **vigencia nueva**, con el valor, la fecha desde la que rige (hoy por defecto) y el motivo. La
  vigencia anterior se cierra la víspera y queda en el **Historial**.
- Las reglas de cada módulo las aplica el servidor, y la pantalla muestra su mensaje tal cual. Por ejemplo:
  - `Caja.SesionUnica` no se enciende sin una caja unida y sin la cuenta puente (ver [caja-unica.md](caja-unica.md)).
  - `Caja.SoloCajerosAsignados` (encendido de fábrica, 2026-11-25) hace que cada caja de Recaudo, del punto de venta y de la caja única la abran sólo
    sus cajeros (ver [mi-caja-y-arqueo.md](mi-caja-y-arqueo.md#quién-abre-cada-caja)).
  - `Caja.CierreCiego` (`No` de fábrica, 2026-12-02; tres valores desde el 2026-12-03): con el arqueo sencillo, el cajero cuenta sin ver lo
    esperado y lo ve al registrar el conteo. Con `SoloEfectivo` sólo el efectivo se cuenta a ciegas y los demás medios vienen llenos con lo esperado;
    con `TodosLosMedios`, ninguno lo muestra (ver [mi-caja-y-arqueo.md](mi-caja-y-arqueo.md#cierre-ciego-con-el-arqueo-sencillo-2026-12-02)).
  - `Caja.PuntoDeVentaEnRecaudo` (`No` de fábrica, 2026-12-04; `Ver` o `Concentrar`): Recaudo ve las cajas del punto de venta y, con `Concentrar`,
    recibe todo su efectivo en la caja principal. `Concentrar` no se pone sin una oficina con caja principal. `Caja.CierreDelDiaUnico` (`No` de
    fábrica) cierra el día de toda la oficina desde Recaudo, y no se pone sin `Concentrar` (ver
    [mi-caja-y-arqueo.md](mi-caja-y-arqueo.md#el-punto-de-venta-dentro-de-recaudo-2026-12-04)).
  - `Caja.UnaPersonaHaceTodo` (apagado de fábrica, feature 031): quien registra una operación de la caja también la aprueba o la confirma (ver
    [recaudo-una-persona-y-saldos-a-favor.md](recaudo-una-persona-y-saldos-a-favor.md)).
  - `Caja.MedioDeSaldoAFavor` (vacío de fábrica, feature 031): el código del medio con que la caja usa los saldos a favor de la persona (misma receta).
  - `Caja.ConsignacionDesdeLaCaja` (`No` de fábrica, 2026-12-04; `SoloCajaPrincipal` o `TodasLasCajas`): la caja consigna efectivo directo al
    banco desde Egresos de caja (ver [mi-caja-y-arqueo.md](mi-caja-y-arqueo.md#consignar-al-banco-desde-la-caja-2026-12-04)).
  - `Caja.ConsignacionConfirmaConConstancia` (No de fábrica, 2026-12-05): con la constancia del banco adjunta, la consignación queda confirmada en
    el banco en el acto; sin ella, en tránsito hasta que Tesorería la confirme.
  - `Recaudo.HoraDeCorte` tiene que caer antes del ciclo diario de Cartera.
  - `Caja.ConMoraPermiteAnticipar` (apagado de fábrica, 2026-11-26) sólo cuenta con `Caja.ConMoraSoloExigible` encendido. Deja que un mismo recibo
    pague lo vencido y además anticipe o abone, siempre que lo vencido vaya primero (ver
    [recaudo-manual-del-cajero.md](recaudo-manual-del-cajero.md#10-la-caja-desde-el-2026-11-16-pedido-del-dueño)).
- Las cajas leen sus parámetros al momento de cada operación. Por eso cambiar `Caja.ArqueoEstricto` o `Caja.SesionUnica` rige también para las sesiones que
  ya están abiertas.

## Por dentro

- Las dos rutas reenvían a las consultas y al comando de la plataforma (`ListParametersQuery`, `GetParameterHistoryQuery`, `AddParameterVersionCommand`),
  con el módulo fijo por la ruta y sin ámbito: las claves de estos módulos son generales.
- Las reglas propias de cada módulo están en `ReglasDeParametrosDeRecaudo` y `ReglasDeParametrosDeTesoreria`.
- La pantalla es un solo componente, `Components/Comunes/ParametrosDelModulo.razor`.
- El cliente es `ConfiguracionDeRecaudoClient`, con el módulo `RCD` o `TES`.
