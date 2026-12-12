# Inventario y Comercial

> Historia movida **tal cual** desde `CLAUDE.md` el 2026-12-12 (feature 036, etapa 2): el texto es el que tenía la guía raíz,
> con sus fechas y su estado de entonces. Sólo son nuevos este aviso y los títulos. Índice: [README.md](README.md).

## Actualización masiva de productos (feature 016)

- **Actualización masiva de productos (feature 016)**: un solo camino, `ActualizadorDeProductos`. La plantilla
  `inventory.products-update` y el formulario (`/inventario/actualizacion-masiva`) terminan ahí; el formulario arma filas de la
  plantilla y corre por `EjecutorDeImportacion.EjecutarFilasAsync`, con la misma revisión, el mismo todo o nada y la misma auditoría.
  **Este repositorio es público**: `tools/implantacion/cooperativas/*/` lleva documentos y saldos y no se sube.

## Inventario comercial (feature 012)

- **Inventario comercial (feature 012, rama `012-inventario-comercial`, entrega I1, 2026-09-26; rama
  local, sin merge ni despliegue)**: un módulo comercial nuevo en reemplazo del traslado a medias de
  SOLIDO, por entregas (I1 núcleo; I2 integración con Contabilidad; I3 ventas y POS; I4 documentos
  electrónicos DIAN; I5 compras completas y costeo avanzado; I6 comercio ampliado; IC crédito con
  Cartera, bloqueada por D-02). **I1 construyó**: catálogo (unidades con conversiones, categorías,
  marcas, grupos contables con vigencia por producto, productos con códigos de barras e impuestos,
  causas de ajuste, canales), bodegas con ubicaciones y **bodega de tránsito por sucursal**, kardex y
  existencias, costo promedio ponderado (cooperativa o bodega), períodos con cierre y reapertura,
  saldo inicial y **activación bodega por bodega** con cifras de referencia (`/inventario/cifras-de-referencia`; ninguna pantalla nombra al sistema anterior) y comparativos, compra directa,
  recepción, factura y notas del proveedor, devolución y eventos RADIAN, traslados en dos pasos con
  diferencias aprobadas, movimiento entre ubicaciones, conteo físico con foto y ajuste aprobado, reorden
  y quiebre, nueve vistas en `/api/reports/inventory/{vista}` (`kardex`, `stock`, `valuation`,
  `legacy-comparison-kardex`, `legacy-comparison-valuation`, `radian-events`, `count-differences`,
  `documents`, `reorder-alerts`), vendedores como rol (`RolDeVendedor`, `/ventas/vendedores`), y la
  **plataforma** en `Application/Common` que no sabe de inventario: bandeja de salida de mensajes
  (`COR_IntegrationMessages`), ejecución por cooperativa (`IEjecutorEnCooperativa`, actor «Proceso de
  integración», `ProgramadorDeTareas`, arrendamientos `COR_BackgroundLeases`), idempotencia
  (`Idempotency-Key` → `COR_OperationKeys`), parámetros con vigencia (`COR_ParameterVersions`, un
  lector y un escritor), aprobaciones multinivel con montos por permiso (`COR_Approval*`,
  `SEC_PermissionAmountLimits`, aprobador presente con passkey o TOTP), alcance por bodega, alertas
  (`COR_Alerts` sobre `COR_Notifications`), catálogo tributario de Core, perfil tributario de la
  persona, DIVIPOLA, dieciséis plantillas de importación con revisión previa y auditoría con entrega
  garantizada y **cadena de sellos**. Tres migraciones pares: `RetiroDelInventarioHeredado`
  (**destructiva con guarda**: borra 23 tablas `INV_*` heredadas, conserva `INV_Salespeople`, se niega
  si alguna tiene filas sin la fila `COR_SystemSettings` `INV.RetiroHeredado.Aprobado`; diagnóstico del
  2026-09-25: 0 filas en todas las bases de DEV, QA y PDN), `PlataformaParaInventario` (19 tablas de
  plataforma y columnas en `COR_People`, `COR_Cities`, `COR_Branches`, `COR_Notifications`) e
  `InventarioComercialNucleo` (39 tablas `INV_`, `pg_trgm` para la búsqueda). Semillas Order 77–83
  (unidades, tipos de bodega, causas, un tipo de documento por clase con su consecutivo, tributario,
  DIVIPOLA, tipos de alerta); los permisos `Inventory.*` los siembra la API al arrancar, enteros desde
  I1. Rutas de pantalla `/inventario/*` (31), `/compras/*` (9), `/ventas/canales`, `/ventas/vendedores`,
  `/maestros/impuestos`. Reglas que no se negocian:
  **Inventario no escribe asientos ni conoce cuentas** (Q2 B): no lee ni escribe tablas de
  Contabilidad ni de Cartera (`InventarioNoConoceContabilidadNiCartera`); lo que cruza, cruza por
  **mensajes nacidos en la misma transacción** que el documento, por el único escritor
  `EmisorDeMensajes`, que nunca guarda (T7–T12); el mensaje lo origina la persona, nunca el proceso.
  En I1 **no hay despachador**: los mensajes quedan `Pending`/`InBatch` hasta I2, y el modo de paso
  (`EnLinea`, `PorLotes`, `NoPasa`) se sella al confirmar. **Sin contabilidad iniciada el defecto es
  `NoPasa`** (`ModoDePasoVigente`, decisión del dueño del 2026-09-26; lo pregunta
  `IContabilidadParaInventario.SinIniciarAsync`): con el defecto «en línea» una cooperativa nueva no
  confirmaba nada; un modo guardado a propósito se respeta. **Todo lo que mueve inventario es un
  `INV_Documents`** con su clase (34, fijas en `ClasesDeDocumento`, no son columna) y un tipo de la
  cooperativa; **un solo flujo de confirmación**, `ConfirmacionDeDocumento` (relectura → aprobación →
  guardia fiscal y validación previa → cerrojo → efecto de la clase → número → mensajes → un
  `SaveChanges`), con una estrategia `IEfectoDeClase` por clase. **El kardex es un hecho y las
  existencias son proyección**: `RegistroDeKardex` es su único escritor (más la reconstrucción, que no
  toca el kardex; `NadieEscribeElKardexFueraDelRegistro`), rechaza todas las líneas que no caben antes
  de escribir, y la verificación nocturna `inventario.integridad` compara. **Cerrojo pesimista en orden
  fijo** (setup → bodegas → orígenes → costo/existencias/detalle → numeración, por `Id`, igual en los
  dos motores) **y la numeración al final** por `Numerador` (`SoloElNumeradorNumera`; el borrador y lo
  que queda en aprobación no consumen número) (T15, T16). Lo confirmado **no se edita ni se reversa**:
  la **anulación es un documento nuevo** (`Voiding`, con su fecha, al costo del original, con
  `AjusteDeCostoReconocido` si la entrada ya promedió; `LoDeInventarioNoSeReversa`). Retroactivo
  rechazado en I1 salvo el saldo inicial de una bodega `NotActivated` y los ajustes de conteo
  (excepción de puesta en marcha, caso dorado 17). Precisión por alias (`PrecisionDeInventario`:
  cantidad 18,4; costo y factor 18,6; monto 18,2; tarifa 9,6 como fracción;
  `LasCantidadesYCostosTienenSuPrecision`). Toda escritura con `Idempotency-Key`
  (`LosComandosDeInventarioLlevanClave`); todo trabajo de fondo por `IEjecutorEnCooperativa`
  (`NingunTrabajoDeFondoOperaSinCooperativa`); la segregación compara `SEC_Users.Id`, nunca el entero
  del token (`LaSegregacionNoUsaUserIdDelToken`); sin valores legales en el código
  (`ElComercioNoTieneValoresLegalesFijos`, `LaUvtSeLeeEnUnSoloSitio`). **En producción ninguna bodega
  se activa en I1**: sin la consulta de saldos de I2, `POST …/activation` responde
  `Inventory.Activation.AccountingUnavailable` (fuera de producción se activa aceptando la diferencia
  con permiso y motivo). Para las entregas que siguen quedan fijadas en el diseño —sus puertos todavía
  no existen en el código; sí las pruebas de arquitectura que los vigilan—: **la factura por el puerto
  `ICanalDeEmisionElectronica`** con modelo canónico propio y el proveedor tecnológico sólo en su
  adaptador (`ElProveedorTecnologicoSoloLoConoceSuAdaptador`, `LasCredencialesDeFacturacionNoTocanLaBase`),
  **crédito provisional hasta IC** (consultas a Cartera por `IConsultasDeCartera`, sin HTTP), y el
  número de tarjeta que no se guarda (`LosPagosNoGuardanElNumeroDeTarjeta`). La auditoría de los módulos
  encadenados (Inventory, ElectronicInvoicing, Integration, Approvals, Alerts, Parameters, Taxes,
  PaymentMeans, Navigation; **Accounting fuera**, C1) va por `COR_AuditOutbox` en la transacción y la
  sella y lleva a Mongo `AuditOutboxForwarder`, con anclas HMAC de una clave propia (`AnchorKeyVersion`,
  nunca `dev-v1`; la de desarrollo tiene su secreto en el repositorio); la verificación es manual
  (`POST /api/audit/integrity/verify`, pestaña «Integridad» de `/admin/auditoria`): **no hay verificación
  nocturna de la cadena**. Verde al cierre de I1: e2e «Inventario e2e» en PostgreSQL y SQL Server (398
  pasan y 6 omitidas con motivo en cada motor). Recetas: `docs/manual/inventario-documentos-y-kardex.md`,
  `docs/manual/plataforma-de-integracion.md`, `docs/manual/plantillas-de-importacion.md`; runbooks
  `docs/operaciones/inventario-retiro-heredado.md`, `docs/operaciones/inventario-puesta-en-marcha.md`,
  `docs/operaciones/auditoria-cadena-de-sellos.md`. Pendiente del dueño antes de promover: segundo
  revisor y respaldos por base (T985), usuario de Mongo sólo de inserción y clave de anclas propia en
  producción (T986), confirmar D8/D9/C10 (T987), QA en DEV/QA y MAUI a mano (T996, T997).

## Unidades, precios y campos de venta

- **Unidades, precios y campos de venta (2026-11-15, pedido del dueño)**: con `Productos.VariasUnidades = NoPermitir` (el
  defecto) un producto sólo tiene su unidad base; el alta toma `Productos.UnidadBasePorDefecto` (UND). **El precio acompaña a la
  unidad**: cambiar la base (sin movimientos) mueve sus precios en todas las listas y retirar una alterna retira los suyos
  (`UnidadesDelProducto`; hasta ese día la actualización masiva sólo avisaba y los precios quedaban huérfanos — COOFLOPAL 07/11). La
  compra y la venta validan el uso de la unidad (`Inventory.Unit.NotForOperation`) y una alterna retirada ya no entra. La lista de
  precios se cambia en la ventana del producto (buscador único desde 3 caracteres) y cada cambio deja su fila en
  `INV_PriceListItemHistory`, escrita sólo por `HistoriaDePrecios`. La cotización se confirma sin cliente salvo
  `Comercial.CotizacionExigeCliente`. Campos adicionales de venta (`/ventas/campos-adicionales`, la placa): sellados por documento,
  obligatorios al confirmar, impresos en las notas del documento electrónico. Migración aditiva `HistoriaDePreciosYCamposDeVenta`.
  Receta: `docs/manual/unidades-precios-y-campos-de-venta.md`.

## Costo de venta al cierre del mes

- **Costo de venta al cierre del mes (2026-11-18, pedido del dueño)**: `Contabilidad.CostoDeVenta` (INV, general o por tipo, sellado al
  confirmar en `INV_Documents.CostAtPeriodClose`): con `AlCierreDelPeriodo` la venta y la compra pasan en línea y el costo no.
  - **Qué se difiere.** El costo propio de un documento con parte comercial (venta, POS, nota con devolución) y todo
    `AjusteDeCostoReconocido` de un documento diferido. La remisión no se difiere.
  - **Dónde espera.** En `INV_DeferredCosts`, tal cual habría viajado; la anulación deja su espejo.
  - **El cierre del mes de inventario** lo suma en un solo `CostoDelPeriodoReconocido` (origen `INV_PeriodCostPostings`). Contabilidad
    desglosa cada parte como su tipo, con la matriz de siempre: cambia cuándo pasa, no el asiento.
  - **Reapertura y cierre contable.** Reabrir el mes lo reversa. El cierre contable bloquea con `Accounting.Period.InventoryCostPending`
    mientras quede costo sin enviar (`CostoPendienteParaElCierre`, por `IEstadoOperativoParaElCierre`).
  - Migración aditiva `CostoDeVentaAlCierre`. Receta: `docs/manual/costo-de-venta-al-cierre.md`.

## Informe diario de ventas

- **Informe diario de ventas (2026-12-09, pedido del dueño)**: primera vista de `/ventas/informes` (`daily-sales`,
  `DailySalesReportQuery`, con `Inventory.Reports.View/Export`, sin migración). Un día (o un rango consolidado con «Por día»), filtrable por punto,
  caja y tipo, agrupado por categoría principal o subcategoría (`categoryLevel`); encabezado y bloques: numeración por serie con saltos, por
  categoría y tarifa de IVA, por medio de pago, por punto y caja y notas crédito, que se restan en el neto. Usa las cifras selladas en cada documento
  y cuadra al centavo; lo que no cuadra sale como renglón «Diferencia con…». Para eso `TablaExportable` ganó `Encabezado`, `Bloques`, `ContarFilas()` y
  el tipo `MonedaConCentavos`. `TablaDeReporte` y los tres exportadores los pintan, y las tablas sin bloques no cambian. Es un informe de control, sin
  consecutivo (el comprobante de informe diario dejó de ser obligatorio con el documento equivalente electrónico). Receta:
  `docs/manual/comercial-ventas-y-pos.md` § Informes de ventas.
  **Diseño (mismo día, pedido del dueño)**: la tabla compuesta lleva `Membrete` (nombre y NIT de la empresa), `Ubicacion`, `GeneradoEl` y el dato
  `Destacado` (el neto). Su PDF y su Excel los arma `DisenoDeInformeCompuesto` (API/Reports/Exportadores) en el morado de la marca: membrete centrado,
  resumen enmarcado en dos columnas, bandas de color, cuadrícula, totales sombreados, «$» y pie con la ubicación; la pantalla hace lo mismo con
  tokens (`.informe-compuesto`).
  **La caja de la venta (mismo día, pedido del dueño)**: la factura de oficina guarda la caja sólo en sus pagos; todas las vistas de ventas y caja
  la cuentan en la caja donde se cobró (`DatosDeVentasYCaja.LugaresAsync`, la menor sesión como `VentasDeLasSesiones`) y los filtros de punto, caja y
  sesión la traen. Sin pago en una caja va «Sin caja (oficina o crédito)». No cambia el documento, la DIAN, la contabilidad ni el cierre.
