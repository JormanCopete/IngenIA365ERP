# Facturación electrónica

> Historia movida **tal cual** desde `CLAUDE.md` el 2026-12-12 (feature 036, etapa 2): el texto es el que tenía la guía raíz,
> con sus fechas y su estado de entonces. Sólo son nuevos este aviso y los títulos. Índice: [README.md](README.md).

## Canal IngenIA Conecta (feature 028)

- **Canal IngenIA Conecta (feature 028, `specs/028-canal-conecta/`)**: la facturación electrónica sale por Conecta,
  la plataforma propia de facturación (repositorio hermano `Conecta365`, que este repositorio **no** modifica).
  Por cooperativa hay tres modos:
  - `SIMULADO`;
  - `CONECTA-PRUEBAS`: sólo `Testing`, con el tenant de Conecta en `Habilitation`;
  - `CONECTA`: sólo `Production`, sólo en un proceso de producción con la sección
    `ElectronicInvoicing:Channels:CONECTA`, con el permiso `ElectronicInvoicing.Settings.ActivateProduction` y la
    confirmación `PRODUCCION`.

  El client id y el secret van **sólo** en el Secret `erp-fe-credenciales` (`{tenant}.{canal}.json`). La vigencia
  guarda el tenant de Conecta y la **clave** de un extremo de la lista blanca de `appsettings`, nunca la URL, así el
  secreto no viaja a un host leído de la base. El ERP sigue numerando: Conecta lo acepta desde su v0.1.4
  (2026-11-28, pedido D1) en los prefijos con `clientAssignsNumber`, y la compuerta `ConectaAceptaNumeroDelErp` está encendida sólo
  para `CONECTA-PRUEBAS` en PDN. Un 409 de número ocupado sólo se adopta si el total coincide. La vigencia elige la **representación
  gráfica** (`GraphicRepresentationBy`, sellada en cada documento, migración aditiva `RepresentacionDelProveedor`): con la del proveedor el
  seguimiento baja el PDF de Conecta (`/pdf`), lo guarda como la del documento y lo adjunta; si no la hay tras tres seguimientos, la del ERP. §15 de
  `dian.md` se reescribió: el «servicio central» de la 010 se retiró y Conecta hace de software propio o de
  proveedor.

## Emisión electrónica asíncrona (feature 023)

- **Emisión electrónica asíncrona (feature 023, rama `claude/dian-asincrona-rabbitmq-798014`, 2026-11-11; sin merge ni despliegue)**:
  el cobro del POS ya no queda atado a la DIAN. Reglas que no se negocian:
  - **La orden de emitir ya era un outbox**: la fila de `COR_ElectronicDocuments` nace en la transacción de la venta. No hay tabla nueva;
    la 023 le suma `TransientFailures`, `DeadAt`, `EnqueuedAt` y el **seguimiento durable** `FollowUpDueAt` (canónico, representación y
    correo, que ya no corren en el intento ni en la petición: `CompleteElectronicDocumentFollowUpCommand`). Migración par aditiva `EmisionAsincrona`.
  - **RabbitMQ sólo despierta y reparte** (`Infrastructure/IngenIA365ERP.Messaging`, único con `RabbitMQ.Client`;
    `SoloElAdaptadorDeMensajeriaConoceAlBroker`): avisos sin datos de negocio (`Application/Common/Mensajeria/Aviso`) en colas quorum
    `erp.fe.emision`, `erp.fe.seguimiento`, `erp.integracion`, confirmación del broker, ack tras guardar. **La verdad es la base**: sin broker la
    API vende, `/health/ready` dice `rabbitmq: Degraded` y el barrido (`ProcesadorDeDocumentosElectronicos`) emite; con broker, el barrido sólo
    republica lo vencido. `Mensajeria:Proveedor = EnProceso` (defecto) usa un canal por réplica.
  - **El cobro no llama al canal** (`ElCobroNoEsperaAlCanal`): `EsperaEnLineaDelPos` lee la fila hasta `Dian.EsperaMaximaPosSegundos` (defecto
    **2 s**, 0 = no esperar) y entrega **siempre** la tirilla: con CUDE/QR si validó, sin ellos y con «pendiente de validación DIAN» si no (D7: el
    CUDE lo genera el canal, no el ERP). La espera vencida ya no alimenta el circuito.
  - **Tope y muertos**: `Dian.TopeDeIntentos` e `Integracion.TopeDeIntentos` (12) cuentan sólo fallas transitorias; agotado → `DeadAt`, alerta
    (`Dian.DocumentoSinEnviar`, `Dian.SeguimientoDetenido`, `Integracion.EntregaDetenida`) y `/admin/mensajes-muertos` con reproceso auditado
    (`/api/platform/dead-letters`, `Platform.DeadLetters.View/Reprocess`). Los rechazos de la DIAN no mueren: se corrigen como siempre. En
    contingencia no muere antes del plazo de transmisión. Nadie intenta solo un muerto.
  - Caja con **`DirectPrint`** (impresión sin vista previa, N copias; en web requiere Chrome `--kiosk-printing`; MAUI silencioso pendiente).
  - Métricas Prometheus en `Metricas:Puerto` 9464 (`erp_trabajos_*`, `erp_cobro_espera_segundos`); componente GitOps `mensajeria` (activado sólo
    en DEV, rama local `erp/023-mensajeria` del repo GitOps) y Secret por `tools/scripts/crear-secreto-rabbitmq.ps1`.
  - Las e2e de la fixture base corren con la cola en proceso **sin consumidor** (las pasadas se conducen a mano); `ApiConMensajeriaFixture` usa
    RabbitMQ de verdad (Testcontainers) y `ApiSinBrokerFixture` un broker inalcanzable.
  Recetas: `docs/manual/emision-asincrona-y-mensajes-muertos.md`, `docs/operaciones/mensajeria-rabbitmq.md`. Pendiente del dueño: aval de la
  contadora a la tirilla sin CUDE, Secret y sincronización en DEV/QA, y la activación en PDN (cuota y scrape).
