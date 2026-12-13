# Transporte y conectores

> Historia movida **tal cual** desde `CLAUDE.md` el 2026-12-12 (feature 036, etapa 2): el texto es el que tenía la guía raíz,
> con sus fechas y su estado de entonces. Sólo son nuevos este aviso y los títulos. Índice: [README.md](README.md).

## Transporte y conectores (feature 020)

- **Transporte y conectores (feature 020, rama `020-transporte-servicios-conectores`, 2026-11-08; sin merge ni despliegue)**: vehículos,
  propietario, documentos, conductores, servicios por vehículo facturados cada mes por Comercial y el aviso a sistemas externos al quedar
  pagado un servicio. Reglas que no se negocian:
  - **Módulos habilitables por cooperativa** (nace aquí): el maestro los enciende en `/saas/modulos` (`ADM_TenantModules`). Tres capas:
    `FiltroDeModuloHabilitado` (403 `Module.NotEnabled`, también al maestro; `TransportGroup` y `RequireModulo`), `RecorteDePermisosPorModulo`
    y `enabledModules` en `/permissions/mine` (`ModuloHabilitado.razor` en el menú). Encender **no escribe en la cooperativa**: lo deja listo la
    tarea `modulos.aprovisionar` (`IProvisionadorDeModulo`), idempotente. Apagar no borra ni cierra el participante: los pagos siguen.
    Lo vigila `LosModulosHabilitablesTienenSuFiltro`.
  - **Destinos opcionales en la bandeja** (`TipoDeMensaje.DestinosOpcionales`): `PagoAplicado`, `PagoReversado`, `ReciboEmitido`,
    `ReciboAnulado` y `DocumentoAnulado` van también a `TRN` si la cooperativa tiene el participante; sin él no queda rastro. Cartera,
    Recaudo y Comercial no conocen Transporte.
  - **Transporte factura sólo por Comercial** (`ElTransporteFacturaPorComercial`): una factura por vehículo y período, una forma de pago a
    crédito por servicio (cada una una obligación de Cartera), `ExternalReference = TRN:{vehículo}:{aaaamm}`; no se factura dos veces
    (índice único de `TRN_ServiceCharges` entre no anulados). El precio pactado entra como precio de lista (`AgreedPrice`, `[JsonIgnore]`).
    La corrida masiva la avanza la pantalla por tandas.
  - **El aviso**: `ApplyChargeAllocationsCommand` (por `DestinoTransporte`) asigna los pagos a los cargos —el mismo mensaje no asigna dos
    veces—; el que queda saldado emite **una sola** `SolicitudDeConector` v1 (`TRN → CON`, `AdmiteProceso`) con las variables resueltas al
    pagar y la versión sellada. Pago anulado tras avisar: envío `PaymentVoided`, marca y alerta (el externo no deshace); el repago no avisa.
  - **Conectores como dato**: el maestro define y versiona (`/saas/conectores`, `ADM_Connectors*`, versiones inmutables con huella) y
    habilita por cooperativa; la copia `COR_Connectors*` la hace la tarea `conectores.replicar`. Plantillas `{{var:int|dec2|date(…)}}`,
    `cred.*` sólo en la autenticación, mapa de respuestas en orden (lo no previsto es revisar). **Una sola salida HTTP**:
    `EjecutorHttpDeConector` en `ExternalChannels`, sin redirecciones ni reintentos propios, con `GuardaDeDireccion` en el `ConnectCallback`
    (ninguna IP interna; cierra el DNS rebinding) y circuito por cooperativa y conector. `Conectores:PermitirRedesPrivadas` sólo en pruebas:
    el arranque falla si vale `true` en Production.
  - **Credenciales cifradas en la base** (única excepción, FR-057): `COR_ConnectorCredentials.ProtectedPayload` con DataProtection (propósito
    propio y la cooperativa como subpropósito); sólo `AlmacenDeCredencialesDeConector` las descifra; nunca salen ni van a la auditoría
    (`SetConnectorCredentialsCommand.Fields` lleva `[JsonIgnore]`). El token vive en memoria. Lo vigilan `LasCredencialesDeConectoresNoSalen`,
    `SoloElAlmacenDescifraCredenciales` y `SoloElAdaptadorDeConectoresHablaHttp`.
  - `DestinoConectores` (`CON`): conector deshabilitado o sin credenciales → envío `OnHold` (sale al habilitar o poner credenciales); el tope
    cuenta llamadas reales; un 401 reinicia sesión una vez; tablero `/transporte/envios` con reintentar y cerrar a mano.
  - **El aviso tiene interruptor** (2026-11-18): `Transporte.AvisoAlSistemaExterno` (módulo de parámetros `TRN`), **apagado por defecto**. Lo lee
    sólo `EmisionDeSolicitudDeConector`: apagado, el cargo queda pagado con `ReviewFlag = NoticeOff` y no nace nada, y como sólo se avisa al
    pasar a pagado, encenderlo no avisa lo anterior.
  - **Servicios vendidos en Comercial con la placa en la línea** (2026-11-18, COOFLOPAL vende la radio en el POS y la factura con precio
    digitado): `INV_DocumentLines.ItemReference` es genérico y lo pide el puerto `IReferenciaDeLineaDeVenta` (Comercial no conoce Transporte;
    lo implementa `VentasDeServiciosDeVehiculo`). Se digita placa, lateral (`RadioCode`) o número interno y se guarda la placa; sin ella la
    venta no confirma (`Inventory.Line.ReferenceRequired`). Al confirmar nace un cargo por línea (`ChargeOrigin.Sale`, sin corrida; el
    índice único por vehículo, servicio y período es sólo de `Billing`); el contado se reparte por prioridad y lo demás va a la primera forma
    a crédito, con `RequiresPaidOff` si esa obligación cubre más que el servicio. Migración aditiva `ServiciosDeVehiculoEnVentas`.
  - **Vehículos externos** (2026-11-25, pedido del dueño): lo digitado que no es del parque y es un número de 1 a 10 dígitos
    (`VentasDeServiciosDeVehiculo.LateralExterno`) es el lateral de un vehículo de fuera; el cargo nace con `VehicleId` nulo y
    `VehicleReference`, y avisa con ese lateral en `vehiculo.radioMovil`; la placa viaja vacía y al enviar **va el lateral como placa**
    (`DestinoConectores.Valores`, pedido del dueño: el conector de la radio exige `hcplaca`). Una placa fuera del parque se sigue rechazando.
    Migración aditiva `VentaDeServicioAVehiculoExterno` (`VehicleId` y `OwnerPersonId` nulos). **Desde el 2026-11-26 el externo pide
    también su placa** (pedido del dueño): el puerto `IReferenciaDeLineaDeVenta` admite un complemento genérico (`FaltaComplemento`,
    `RotuloDelComplemento`, separador `ReferenciaDeLinea.Separador` = `/`) y Comercial no confirma una línea que lo pide
    (`Inventory.Line.ReferenceComplementRequired`); la línea guarda `lateral/placa` (desde el 2026-11-30 el lateral admite letras y la placa puede coincidir con una del parque; el lateral del parque con placa aparte es el del parque), el cargo la lleva en
    `ServiceCharge.ExternalPlate` y el aviso la manda en `vehiculo.placa` (el lateral como placa queda sólo para los cargos anteriores).
    Migración aditiva `PlacaDelVehiculoExterno`.
  - **Suscripciones, lista y facturación** (2026-11-25, pedido del dueño, sin migración):
    - **La lista se filtra en un solo sitio**, `FiltroDeVehiculos`. Lo usan la lista paginada y el informe `vehiculos` que la exporta, así
      lo que se ve y lo que se descarga es lo mismo. La vinculación se filtra con `AfiliacionVigente.VigenteEn`, la misma regla que
      `Retirado` hecha expresión; una prueba fija que dicen lo mismo.
    - **«Suscrito»** cuenta toda suscripción viva que no terminó antes de hoy, también la que empieza después.
    - **Terminar** acepta cualquier fecha desde el inicio y pide motivo.
    - **Quitar** (baja lógica, con motivo) y **mover el inicio** se permiten sólo sin cargos `Billing` no anulados en la vigencia
      (`SuscripcionDeServicio.PeriodosFacturadosAsync`): lo facturado se termina. Las ventas sueltas con la placa no cuentan.
    - **La plantilla termina**: el `hasta` de una fila sobre una suscripción existente la termina por `Terminar`.
    - **Antes de facturar se avisa, no se bloquea** (`CheckServiceBillingPeriodQuery`, `GET /billing/check`): período anterior al mes en
      curso o suscripciones por facturar que empezaron después del día 1. La pantalla pide confirmar.
    - **La corrida interrumpida se continúa** con las mismas tandas (`/runs/{id}/next`). `lastActivityAt` hace pedir confirmación si avanzó
      hace menos de dos minutos.
    - **Anular y volver a facturar** (2026-11-25, segundo pedido):
      - `NotaCreditoEmitida` va también a `TRN`, como destino opcional. `ApplyChargeAllocationsCommand` recalcula el valor de cada cargo
        desde la factura y sus notas confirmadas (`FacturasDeServicios.AcreditadoPorLineaAsync`); por eso repetir el mensaje no cambia
        nada.
      - En cero, el cargo se anula con la regla de `DocumentoAnulado`; la nota parcial sólo baja el valor.
      - `PorReferenciaAsync` ya no devuelve una factura acreditada del todo; si la devolviera, refacturar le colgaría cargos sin emitir nada.
      - «Anular la corrida» (`VoidServiceBillingRunCommand`, `POST /billing/runs/{id}/void`, permisos `Billing.Run` y `Inventory.Sales.Void`)
        anula por Comercial, por tandas, lo abierto y sin pagos: nota de anulación total para la factura electrónica, documento contrario
        para el comprobante. Deja los cargos `Voided` en la misma petición.
    - **Exportar para validar**: el informe `facturacion` admite `run`, y trae el estado DIAN y la obligación de Cartera. La vista nueva
      `facturacion-previa` es la vista previa como tabla. `GET /api/inventory/sales/documents/export` exporta la lista de ventas
      filtrada, con `Inventory.Reports.Export` y `ExportPersonalData`.

  Migraciones aditivas: `ModulosYConectoresDePlataforma` (admin) y `Transporte` (cooperativa: 15 `TRN_`, 5 `COR_Connector*`,
  `COR_People.IsDriver`). Rutas `/api/transport/*`, `/api/saas/tenants/{id}/modules`, `/api/saas/connectors`, `/api/core/connectors`,
  `/api/reports/transport/{vista}`. Recetas: `docs/manual/transporte.md`, `docs/manual/conectores-externos.md`,
  `docs/operaciones/transporte-puesta-en-marcha.md`. Pendiente del dueño: definir el conector real con su URL y credenciales (fuera del
  repositorio), recorrer las pantallas y MAUI a mano, y autorizar el despliegue.
