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

## Cuenta365: opciones por empresa y zonas (feature 039, M1)

Escrito el 2026-12-21, al construir la primera entrega. La app de asociados se llama **Cuenta365** (decisión del dueño, 2026-12-16): una sola
para todas las empresas, en `canal/`. Lo que decidió esta entrega y la regla que dejó:

- **El catálogo de opciones está en el código**, `Domain/Platform/CatalogoDeOpciones.cs`: cada opción la atiende una pantalla de la app, así que
  una fila en una tabla no la puede crear. Un código no cambia nunca. Una opción nueva nace **sin** disponibilidad; las seis de la 021 nacieron
  disponibles y encendidas para que nadie notara el cambio.
- **Tres capas, en este orden**: disponible (la da la plataforma por cooperativa, base administrativa), encendida (la decide la empresa, base de
  la cooperativa) y requisitos (lo que le falta, por ejemplo un destino de pago). `OpcionesDelCanal.Resolver` es el único que las junta; el asociado
  ve la opción sólo si pasa las tres, y la pantalla de la empresa dice cuál falla.
- **El ERP publica la lista resuelta y el canal la hace cumplir**: no basta con esconder el botón, la ruta apagada responde 403
  `Canal.Opcion.NoDisponible`. Apagar «Pagar en línea» impide pagos nuevos; lo que ya está en la pasarela termina y se aplica (un pago aprobado nunca
  se rechaza).
- **Los enlaces y las páginas propias** (hasta 20 por empresa y por zona) son sólo https, sin usuario ni clave en la dirección, y las páginas van en
  Markdown **sin HTML**. Todo enlace pasa por «Vas a salir de Cuenta365», que dice el dominio.
- **La zona pública** (sin ingresar) y **la personal** (con la cuenta, sin entidad elegida) las administra la plataforma; el canal las lee de
  `/api/canal/v1/platform` y las sirve en `/api/v1/platform`, sin datos de ninguna persona.
- **Cuándo se ve un cambio**: guardar en la empresa avisa al canal (`AvisoDeOpcionesAlCanalFilter`, cuerpo `{"directory":true}`) y se ve al entrar o
  al moverse; lo del maestro lo recoge la pasada de cinco minutos.
- **Una sola lista de íconos**, escrita tres veces porque ni las pantallas ni la app pueden referenciar el dominio: la vigila
  `LosIconosDeCuenta365SonLosMismos`.
- **La persona lee «entidad»; el ERP, «cooperativa»**. La carpeta `canal/`, sus variables `CANAL_*`, los permisos `Channel.*` y las rutas
  `/cooperativa` no cambiaron de nombre: los usan los enlaces ya enviados y los ambientes montados.
- Migraciones: `OpcionesDeCuenta365` (base de la cooperativa) y `OpcionesDeCuenta365Admin` (administrativa), en par; del canal, `00008_opciones.sql`.
- Pantallas: `/canal/opciones` (`Channel.Options.View` y `.Manage`) y `/saas/cuenta365` (maestro). Especificación, plan y las entregas que siguen
  (finanzas personales, contenido, medios de pago, votaciones y eventos): `specs/039-cuenta365-multiempresa/`.
