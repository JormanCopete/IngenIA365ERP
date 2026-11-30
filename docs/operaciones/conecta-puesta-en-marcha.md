# Facturación electrónica por IngenIA Conecta: puesta en marcha

Feature 028 (`specs/028-canal-conecta/`). Receta para emitir las facturas y notas de una cooperativa por IngenIA
Conecta: primero en **pruebas** (`CONECTA-PRUEBAS`), después en **producción** (`CONECTA`). El modo `SIMULADO` sigue
igual.

> **Numeración del ERP (D1).** Conecta acepta el número que asigna el ERP desde su v0.1.4 (2026-11-28), sólo en los
> prefijos con `clientAssignsNumber = true` (lo enciende el administrador de Conecta:
> `PUT /v1/tenants/{id}/numbering-resolutions/{family}/{prefix}/client-numbering`). En el ERP lo habilita, por canal,
> `ElectronicInvoicing:Channels:{canal}:ConectaAceptaNumeroDelErp`: encendida para `CONECTA-PRUEBAS` en PDN y apagada
> para `CONECTA` hasta terminar las pruebas en habilitación. Apagada, «Verificar credencial» falla con
> `CONECTA-NUMERACION-DEL-ERP`.

## 0. Qué es cada modo

| Modo (canal) | Ambiente del ERP | Tenant en Conecta | Extremos admitidos | Dónde existe |
|---|---|---|---|---|
| `SIMULADO` | Habilitación (pruebas) | — | — | Siempre |
| `CONECTA-PRUEBAS` | Habilitación (pruebas) | en `Habilitation` | `QA` (`conecta-qa`) y `PDN` (Conecta producción con el tenant en habilitación) | DEV, QA y PDN |
| `CONECTA` | Producción | en `Production` | `PDN` | **Sólo PDN** (la API no lo registra en otro proceso) |

Las URL las fija GitOps (`ElectronicInvoicing__Channels__{canal con _}__Endpoints__{clave}`, p. ej. `CONECTA_PRUEBAS`); la pantalla sólo elige la
clave. El client id y el secreto viven en el Secret `erp-fe-credenciales`, nunca en la base, en `appsettings` ni en el
repositorio.

## 1. En Conecta (lo hace el administrador de la cooperativa en Conecta)

1. Confirmar que la cooperativa existe en Conecta y anotar su **identificador** (tenant id). COOFLOPAL en Conecta PDN:
   `266f0ee4-20b4-4676-8d76-946ade8e62b4`.
2. Revisar el canal de emisión: `GET /v1/tenants/{id}/emission-channel` debe responder `missing` vacío, en el
   ambiente correcto (`Habilitation` para pruebas, `Production` para real).
3. Revisar que cada prefijo que el ERP va a usar esté registrado y, con proveedor, enlazado (`provider-numberings`), con
   `clientAssignsNumber = true`, y anotar **su contador** (`currentNumber`).
   - **La numeración del ERP debe arrancar por encima de ese contador.** Los números que Conecta ya usó están ocupados: el
     ERP no los adopta (`CONECTA-NUMERO-OCUPADO`). Ejemplo: COOFLOPAL `SETT` iba en 98597 el 2026-11-28, así que el ERP
     arranca en 98598. «Verificar credencial» muestra el contador de cada prefijo.
4. Crear un **cliente API** (`POST /v1/api-clients`, rol `Operator`, scopes `documents:read` y `documents:write`,
   lista blanca de IP si se quiere). Conecta muestra el secreto **una sola vez**: se carga directo en el paso 2.
   Nunca se usa un cliente con `tenants:admin`.

## 2. El Secret del ERP

```powershell
.\tools\scripts\crear-secreto-facturacion-electronica.ps1 -Ambiente pdn -Tenant <publicId de la cooperativa en el ERP> -Canal CONECTA-PRUEBAS -Campos clientId,clientSecret
```

El `-Tenant` es el **PublicId de la cooperativa en el ERP** (`ADM_Tenants`), no el tenant de Conecta. El canal
`CONECTA` sólo se acepta con `-Ambiente pdn`, y pide escribir `PRODUCCION`. El kubelet refresca el archivo y la API lo
relee en a lo sumo 5 minutos, sin reiniciar.

## 3. En el ERP (Administración › Facturación electrónica)

1. **Resoluciones** (Maestros › Resoluciones DIAN):
   - registrar la resolución con su ambiente. Pruebas: `Testing`, p. ej. `SETT` 1–5.000.000;
   - **asociar el prefijo al canal** `CONECTA-PRUEBAS` desde la fecha de arranque;
   - una resolución de pruebas nunca se asocia al canal `CONECTA`, ni al revés: la unicidad (ambiente, prefijo,
     consecutivo) y la guardia lo impiden.
2. **Nueva vigencia**:
   - canal «IngenIA Conecta – pruebas» (el ambiente se fija solo);
   - la cooperativa en Conecta (el identificador del paso 1.1);
   - el servicio (`QA` o `PDN`);
   - correo al comprador (por defecto lo envía el ERP; con «el canal» lo envía Conecta: nunca los dos);
   - **representación gráfica (PDF)**: «la del ERP» (por defecto) o «la del proveedor». Con la del proveedor, el ERP baja
     el PDF de Factible por Conecta (`GET /v1/documents/{id}/pdf`) al validarse el documento, lo guarda como su
     representación, lo muestra y lo adjunta al correo. Si el proveedor no lo entrega, lo vuelve a pedir en los
     siguientes seguimientos (tres) y después usa la del ERP. Queda sellada en cada documento al numerarlo;
   - el motivo.
3. **Verificar credencial**. El resultado debe decir algo como «Conecta (PDN) · cooperativa … · Habilitation ·
   proveedor factible · prefijos enlazados: SETT». Si falla, el mensaje dice qué: ambiente, NIT distinto, falta algo
   en Conecta o D1.
4. Revisar «Preparación DIAN» en la misma pantalla: debe quedar «Electrónica» para los tipos en uso.

## 4. Primera emisión de prueba

1. Confirmar una factura pequeña (POS u oficina) con la serie asociada.
2. En Ventas › Documentos electrónicos, comprobar:
   - estado «Validado»;
   - CUFE;
   - los tres archivos: XML firmado, respuesta de la DIAN y AttachedDocument;
   - el mismo número que muestra Conecta en su tablero.
3. Emitir una **nota crédito** total sobre esa factura y una **nota débito**, y comprobar lo mismo con CUDE.
4. Si algo queda «Enviado» más de unos minutos, «Consultar» en la bandeja. El procesador también consulta solo.
5. Anotar en la tabla del final: fecha, número, tiempos y observaciones.

## 5. Paso a real (`CONECTA`)

Lista de chequeo, **todas** antes de empezar:

- [x] D1 desplegado en Conecta (v0.1.4, 2026-11-28).
- [ ] `ElectronicInvoicing__Channels__CONECTA__ConectaAceptaNumeroDelErp=true` en el overlay de PDN (GitOps preparado el 2026-11-29) y los prefijos reales con
  `clientAssignsNumber`.
- [ ] Pruebas del paso 4 bien en `CONECTA-PRUEBAS` (factura, nota crédito y nota débito), con el contador.
- [ ] Puntos «por cotejar» revisados con el contador (`specs/028-canal-conecta/contracts/canal-conecta.md` §4):
  régimen 48/49, tarifa 0 = exento, escala del descuento, referencia de la nota y correo del adquirente.
- [ ] Tenant de Conecta en **Production** con su canal y prefijos reales enlazados.
- [ ] Resoluciones **reales** registradas en el ERP con ambiente «Producción» y asociadas al canal `CONECTA` desde la
  fecha de paso.
- [ ] Secret `{tenant}.CONECTA.json` cargado (otro cliente API, el de producción).
- [ ] Quien activa tiene `ElectronicInvoicing.Settings.ActivateProduction`.

### 5.1 Antes de la ventana (se deja listo días u horas antes; nada de esto emite)

1. **GitOps**: `ElectronicInvoicing__Channels__CONECTA__ConectaAceptaNumeroDelErp=true` en el overlay de PDN y sincronizar.
   Mientras ninguna cooperativa tenga una vigencia `CONECTA`, encenderla no cambia nada.
2. **Secret**: el administrador de Conecta crea el cliente API de producción y se carga sin pasar por el chat:

   ```powershell
   .\tools\scripts\crear-secreto-facturacion-electronica.ps1 -Ambiente pdn -Tenant <publicId de la cooperativa en el ERP> -Canal CONECTA -Campos clientId,clientSecret
   ```

3. **Conecta**: el tenant queda en `Production`, con el canal listo (`missing` vacío) y cada prefijo real registrado,
   enlazado a la numeración del proveedor y con `clientAssignsNumber`. Los prefijos son los de la factura, la nota
   crédito y la nota débito. Se anota el contador de cada uno.
4. **Datos para la ventana**: resolución real de la factura (número, fecha, prefijo, rango, vigencia) y prefijos de las
   notas, tal como están en el proveedor. El emisor del ERP (razón social, NIT, dirección, municipio, correo) debe
   coincidir con el RUT. Si no coincide, la DIAN avisa `FAJ43b`.
5. **Producto de prueba**: un servicio **excluido** de IVA con precio digitado en la venta. Con IVA, 1 peso se parte en
   0,84 + 0,16 y los redondeos de la DIAN complican la prueba.

### 5.2 La ventana (unos 15 minutos, con las cajas sin vender)

1. **Resolución real**: en Maestros › Resoluciones DIAN, se registra con ambiente «Producción». El rango arranca por
   encima del contador de Conecta. Se asocia al canal `CONECTA` desde hoy.
2. **Prefijo de la factura**: el plano de tipos de documento (`inventory.document-types`) cambia el prefijo fiscal del
   tipo que usan las cajas y la oficina (p. ej. `FE`) al prefijo real. La pantalla no lo edita, el plano sí. Lo ya
   emitido conserva su prefijo y sigue por su canal.
3. **Prefijo y siguiente número de las notas**: el mismo plano fija el consecutivo de `NC` y del tipo de nota débito con
   el prefijo del proveedor y el siguiente número por encima de su contador en Conecta.
4. **Nueva vigencia**: canal «IngenIA Conecta – producción», el tenant de producción, servicio `PDN`, correo al
   comprador, representación gráfica y motivo. Se escribe `PRODUCCION`. Si el correo lo envía el ERP, en Conecta el
   canal debe tener `issuerDeliversToCustomer=true` (Conecta v0.1.7): si no, el comprador recibe dos correos.
5. **Verificar credencial**: debe decir `Production` y los prefijos enlazados. Con un fallo, se vuelve a la vigencia
   anterior (§6) y se revisa la tabla del §8.
6. **Factura de 1 peso**: consumidor final, con el servicio de prueba a precio digitado 1. Se comprueba §4.2: estado
   «Validado», CUFE, archivos y número en Conecta.
7. **Nota crédito total** sobre esa factura: «Validado» y CUDE.
8. Se abren las cajas. Desde aquí cada venta es real.

Lo que no se puede deshacer: un número validado por la DIAN en producción ya está expedido. Volver a `SIMULADO` sólo
evita los siguientes.

Lo numerado antes en pruebas **no pasa** a producción: sigue por su canal y su ambiente (§10.5 de `dian.md`).

## 6. Volver atrás

- De `CONECTA-PRUEBAS` a `SIMULADO`: nueva vigencia con el simulado. Lo pendiente de Conecta sigue consultándose por
  Conecta.
- De `CONECTA` a otro canal: nueva vigencia. Lo ya numerado sigue por `CONECTA`. Si hay que retirarlo, «Transmitir por
  el canal vigente» sólo aplica a resoluciones asociadas al canal nuevo.
- Contingencia del facturador (tipo 03): `CONECTA*` no la transmite todavía. Si Conecta no responde, las ventas siguen
  numerándose normal y quedan en cola, y la alerta «Canal sin respuesta» avisa. La 03 manual responde
  `ElectronicInvoicing.Contingency.NotSupportedByChannel`.

## 7. Configuración técnica (GitOps, `ingenia365-gitops/workloads/erp`)

- Volumen del Secret `erp-fe-credenciales` (`optional: true`, sin `subPath`) en `/secrets/facturacion-electronica/`,
  componente `facturacion-electronica-credenciales`.
- Variables por overlay:

  ```
  # DEV y QA
  ElectronicInvoicing__Channels__CONECTA_PRUEBAS__Endpoints__QA=https://conecta-qa.ingenia365.com
  # PDN
  ElectronicInvoicing__Channels__CONECTA_PRUEBAS__Endpoints__PDN=https://conecta.ingenia365.com
  ElectronicInvoicing__Channels__CONECTA__Endpoints__PDN=https://conecta.ingenia365.com
  # D1 (por canal): encendido en PDN para CONECTA-PRUEBAS desde el 2026-11-28
  ElectronicInvoicing__Channels__CONECTA_PRUEBAS__ConectaAceptaNumeroDelErp=true
  ```

  `SyncWaitSeconds` (8) y `PollIntervalMs` (500) son la espera tras el 202. No deben pasar de
  `Dian.EsperaMaximaPosSegundos`.
- La salida del pod de la API hacia `conecta*.ingenia365.com:443` debe estar abierta.

## 8. Diagnóstico

| Mensaje (regla) | Qué significa | Qué hacer |
|---|---|---|
| `CONECTA-EXTREMO` | El servicio elegido no está en la lista de esta instalación | Revisar las variables `Endpoints` del overlay |
| `CONECTA-CREDENCIAL` / `CONECTA-TOKEN` | Falta el archivo del Secret o Conecta no acepta el client id o el secreto | Recargar el Secret (paso 2) |
| `CONECTA-PERMISO` | El cliente no puede emitir para ese tenant (tenant, rol o IP) | Revisar el cliente API en Conecta |
| `CONECTA-NUMERACION` / `CONECTA-CANAL` | Numeración agotada o no enlazada, o canal de Conecta no listo | Revisar en Conecta |
| `CONECTA-NUMERACION-DEL-ERP` | La compuerta del canal está apagada | Encender `ConectaAceptaNumeroDelErp` del canal en el overlay |
| `CONECTA-NUMERACION-CLIENTE` | El prefijo no tiene `clientAssignsNumber` en Conecta | Pedirlo al administrador de Conecta |
| `CONECTA-FUERA-DE-RANGO` | El número no cae en una resolución vigente de Conecta | Revisar rango y fechas en Conecta y en el ERP |
| `CONECTA-NUMERO-OCUPADO` | Otro documento ya usa ese número en Conecta | **Detener**: la numeración del ERP se cruza con el contador de Conecta; avisar a soporte |
| `CONECTA-NUMERO` | Conecta numeró distinto al ERP | **Detener** y avisar a soporte: no corregir a mano |
| `CONECTA-AMBIENTE` | El tenant de Conecta está en otro ambiente que el modo | Revisar el tenant o la vigencia |
| `CONECTA-TOTALES` (aviso) | Conecta calculó otro total | Revisar el documento; si hace falta, caso b |
| `CONECTA-TRIBUTO-POR-UNIDAD` | Un impuesto por unidad que Conecta no recibe | Mientras tanto, esos productos no se facturan por Conecta |

Los registros del ERP llevan `[FE.Conecta]` con canal, operación, número, HTTP y duración. Nunca llevan el token ni el
secreto. El `traceId` de Conecta queda en el mensaje de la transmisión, para cruzar con su línea de tiempo.

## Resultados de las pruebas manuales

| Fecha | Modo / servicio | Documento | Resultado | Tiempo hasta validar | Observaciones |
|---|---|---|---|---|---|
| | | | | | |
