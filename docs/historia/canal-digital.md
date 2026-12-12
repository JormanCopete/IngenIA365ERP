# Canal digital del asociado

> Historia movida **tal cual** desde `CLAUDE.md` el 2026-12-12 (feature 036, etapa 2): el texto es el que tenía la guía raíz,
> con sus fechas y su estado de entonces. Sólo son nuevos este aviso y los títulos. Índice: [README.md](README.md).

## Canal digital del asociado (feature 021)

- **Canal digital del asociado (feature 021, construida el 2026-11-14 y en develop desde el 2026-11-15; el satélite no se despliega
  mientras GitOps no tenga su workload, y sale después del 01/12)**: un **sistema satélite** en `canal/` —servicio Go (`canal/api`, PostgreSQL propio, River,
  sqlc, goose), PWA React (`canal/web`) y app MAUI de tiendas (`canal/app`, la misma PWA en un HybridWebView)— que rige la sección
  «Sistemas satélite» de la constitución v2.1.0. Reglas que no se negocian:
  - **El satélite nunca toca bases de cooperativas**: lee y avisa por la API de servicio del ERP `/api/canal/v1` (JWT ES256 de 60 s,
    `jti` de un solo uso, `sub` = la cooperativa de la ruta); el ERP le habla por `/internal/v1` (`ICanalSatelite`). Una ruta de
    servicio con `/people/{p}/` corre con el actor **asociado** (`Actor.AsociadoPorCanal`, sólo lo construye `ActorDeLaPeticion`); el
    mensaje contable lo origina él (`ActorKind.Member`, sin identidad central).
  - **El pago aprobado se aplica en línea por Recaudo** (`AplicacionDelCanal` → `AplicacionNoInteractiva`), con la llave del recibo
    `GW:{convenio:N}:{referencia}` que comparte con la **conciliación** del archivo de la pasarela: el orden entre aviso y archivo no
    importa y nada se aplica dos veces. **Un pago aprobado nunca se rechaza**: lo que no se aplica queda a favor del asociado y la
    alerta `Canal.PagoEnRevision` llega a quien resuelve saldos a favor. El aviso es idempotente por la referencia.
  - **La referencia** del intento es `{código de 3 letras}{AAMMDD}{secuencia base 36}{Luhn mod 36}` (18), en Go y en C#
    (`ReferenciaDelCanal`). Un intento abierto por concepto (`pending_concepts`); `attempt_events` sólo se anexa.
  - **El secreto de la pasarela vive sólo en el canal**, cifrado con KEK versionada; el ERP sólo lo reenvía y ve el estado. La tarjeta
    no se guarda nunca. Llaves y rotación: `docs/operaciones/canal-digital-llaves.md`.
  - **Reverso** (`Channel.Payments.Reverse`): antes del corte del destino por la pasarela y anulación del recibo con espejo; después,
    devolución por Tesorería (saldo a favor y orden de pago). Lo termina el ERP con la identidad del funcionario; el canal no llama de
    vuelta. El núcleo es `AplicacionDeAnulacion` (el de la anulación de la 015 con el destino del dinero).
  - Otros cobros: las facturas de cuentas por cobrar comerciales son el concepto `INVOICE:{comprobante}`; la aplicación no interactiva
    cobra `CommercialReceivable`. Documentos: `IssueLendingDocumentCommand { PorElCanal = true }` (`[JsonIgnore]`, sin usuario ni
    alcance). Crédito en línea: la solicitud queda en **borrador** con `IntakeChannel = Channel` (migración `SolicitudDesdeElCanal`).
  - Migraciones del canal: `canal/api/migrations/00001…00007` (goose). Del ERP: `CanalDigital` y `SolicitudDesdeElCanal`.
  - Recetas: `docs/manual/canal-digital.md` (índice para la cooperativa), `canal-digital-conciliacion.md`, `canal-digital-reverso.md`;
    `docs/operaciones/canal-digital-despliegue.md`, `-llaves.md`, `-app-tiendas.md`, `-revision-de-seguridad.md`,
    `certificacion-pasarela-avalpay.md`. Lo que sigue (del dueño): certificación con Avalpay (T111),
    prueba de la app en teléfonos, el workload del canal en GitOps y lo de `specs/021-canal-asociados-pagos/tasks.md` marcado como suyo.
