# Canal digital del asociado (Cuenta365) — manual de la cooperativa (features 021 y 039)

El canal digital es **Cuenta365**: la página web (y la app de tiendas) donde el asociado consulta sus productos, paga en línea por la pasarela,
descarga extractos y certificados, recibe avisos y solicita créditos. Es un sistema aparte del ERP que **nunca toca la base de la
cooperativa**: todo lo que muestra o hace lo pide al ERP. Se administra desde el menú **Canal digital** del ERP.

## Puesta en marcha, en orden

1. **Configuración** (`Canal digital › Configuración`, permiso `Channel.Settings.Manage`): nombre que ve el asociado, colores,
   contacto de soporte, minutos de inactividad, vencimiento de la sesión de pago, si se pide código para pagar, política de
   excedentes (anticipo o saldo a favor), días de anticipación del aviso de cuota próxima, si se habilita a personas que no son
   asociadas. Publicar los **textos legales** (términos, política de datos y preguntas frecuentes): sin términos y política
   publicados, el canal no se enciende. Después, **Encender**.
2. **Destinos de pago** (`Channel.Destinations.Manage`): uno por sitio de la pasarela, ligado a un **convenio de recaudo de clase
   pasarela** (de él salen la cuenta bancaria, la comisión y el formato del reporte diario), con los medios (PSE, tarjeta) y la
   **hora de corte de los reversos** (20:00 por defecto). Enviar las **credenciales** del sitio: viajan al canal, que las cifra y
   las verifica; el ERP no las guarda. La URL de notificación que hay que registrar en la pasarela se muestra en la pantalla.
3. **Conceptos publicados**: qué productos ve y paga el asociado —créditos (por línea o todas), aportes, ahorro contractual,
   ahorro permanente o programado y **facturas pendientes** de cuentas por cobrar comerciales—, con sus formas de pago (exigible,
   parcial con mínimo, abono a capital con la opción preseleccionada, cancelación total), si se combinan en un pago, el destino
   (sin destino, sólo consulta) y qué documentos se publican (extracto, certificado, certificado tributario). Las líneas de crédito
   publicadas son también las que el asociado puede **simular y solicitar**.
4. **Habilitaciones** (`Channel.Enablements.*`): quién puede activar su cuenta. Una a una, por carga masiva (plantilla), o todos los
   asociados activos según la política. Inhabilitar pide motivo; el retiro del asociado inhabilita solo.
5. **Opciones de Cuenta365** (`Channel.Options.*`): qué ve el asociado en el menú y en qué orden. Ver la sección siguiente.

## Opciones de Cuenta365

`Canal digital › Opciones de Cuenta365` es el menú de la app, en el orden en que lo ve el asociado. Sin tocar nada, están encendidas las de siempre
(productos, pagar, mis pagos, extractos y certificados, solicitar un crédito y servicios del vehículo).

- **Encender o apagar**: una opción apagada desaparece de la app y tampoco se puede usar por su dirección. Apagar «Pagar en línea» impide pagos
  nuevos; los que ya están en la pasarela terminan y se aplican.
- **Subir y Bajar** cambian el orden. **Editar** cambia el nombre y el ícono, y dice si va en la **barra de acceso rápido** (hasta cuatro).
- **Agregar enlace**: una dirección https que se abre fuera de la app; antes, la app avisa que se sale y a qué dominio.
- **Agregar página**: un texto propio (horarios, sedes, requisitos). Se escribe con marcas sencillas: `# ` para un título, `**` a los lados para
  negrilla, `- ` para cada punto de una lista y `[texto](https://…)` para un enlace. No admite HTML.
- La columna **«En la app»** dice si la opción se muestra y, si no, por qué: está apagada, no está en el plan de la empresa o le falta algo (por
  ejemplo, un destino de pago).
- **Nada rige hasta «Guardar»**. Después, el asociado lo ve al entrar o al moverse por la app.

Lo que decide la plataforma está en `Consola SaaS › Cuenta365` (sólo el maestro): qué opciones tiene cada cooperativa en su plan, con motivo, y los
enlaces y páginas de la **zona pública** (sin ingresar) y la **zona personal** (con la cuenta, sin entidad elegida). Esos cambios llegan a la app en
unos cinco minutos.

## Mis finanzas y la cuenta gratuita

Son de Cuenta365, no de la cooperativa: **cualquier persona** se registra con su correo y lleva sus ingresos, gastos, presupuestos y movimientos que se
repiten. Lo que registra es sólo suyo: ni la cooperativa ni quien atiende lo ve. Se maneja en `Consola SaaS › Cuenta365` (sólo el maestro):

1. **Publicar los textos legales de Cuenta365**: términos y política de tratamiento de datos, revisados por un abogado. Son de IngenIA365, distintos
   de los de cada cooperativa. Mientras falte alguno, el registro está cerrado. Un texto publicado no se cambia: se publica una versión nueva, y la
   app la vuelve a pedir a todos.
2. **Agregar «Mis finanzas»** a la zona personal. Quitarla la esconde sin borrar lo registrado, y cada persona puede seguir descargándolo.

Quien se registró gratis y es asociado agrega su documento en `Mi perfil`, con un código que llega a los datos que tiene la cooperativa; desde ahí
ve sus productos con la misma cuenta. Quien pide **eliminar su cuenta** tiene unos días para arrepentirse. Se borran su ingreso y sus finanzas, no
su vínculo con la cooperativa ni los registros de ella.

## Operación diaria

- **Pagos en línea**: cada pago aprobado entra como recibo «en línea» de Recaudo contra el convenio del destino, a nombre del asociado,
  y se aplica a sus productos. Lo que no se pudo aplicar queda a favor del asociado y la alerta **«Pago en línea en revisión»** llega a
  quien resuelve saldos a favor. Un pago aprobado nunca se rechaza.
- **Conciliación**: cargar el reporte diario de la pasarela en Recaudo (Convenios › archivos de pasarela). Ver
  `canal-digital-conciliacion.md`.
- **Reverso** (`Channel.Payments.Reverse`): desde **Atención**, «Reversar» con motivo. Antes del corte va por la pasarela; después, es
  una devolución por Tesorería. Ver `canal-digital-reverso.md`.
- **Atención** (`Canal digital › Atención`, `Channel.Support.*`): buscar por la referencia del pago o por el documento; ver la cuenta
  del canal (activada, último ingreso, bloqueo, dispositivos), cada intento con su estado en la pasarela y lo que hizo el ERP;
  **Desbloquear**, **Cerrar sesiones** o **Reversar**. Sólo se ve lo de esta cooperativa: nunca si la persona está en otra.
- **Indicadores** (`Channel.Metrics.View`): personas habilitadas y activas, ingresos, intentos por estado, valor recaudado, rechazos
  por motivo y lo que el ERP aplicó, dejó en revisión o reversó, en un rango de fechas.
- **Novedades de contacto**: cuando el asociado cambia su correo o celular en el canal, la cooperativa lo ve y decide si actualiza la
  persona en Personas (el canal no la cambia solo).
- **Solicitudes de crédito del canal**: llegan a Cartera como **borrador** con canal de origen «Canal digital»; la oficina las completa
  (codeudores, garantías, documentos) y las radica como cualquier otra.

## Lo que ve el asociado

Si está vinculado a una sola entidad entra directo a ella; si está en varias, elige con cuál trabajar y cambia cuando quiera desde el menú.
En cada una ve sólo las opciones que esa entidad encendió: sus productos con lo exigible hoy, el pago en línea (con el retorno de la pasarela y el comprobante del ERP), el historial con los
reversados y devueltos, extractos y certificados generados en el momento, los avisos (cuota próxima, pago registrado, pago no
aprobado, pendiente resuelto y seguridad; los apaga en su perfil salvo los de seguridad) y el simulador y la solicitud de crédito.

Aparte de su entidad tiene **Mis finanzas** (si la plataforma la ofrece). En un equipo de confianza puede dejarla abierta por unos días para registrar un
gasto sin escribir la clave; para ver su entidad o pagar, la app siempre la pide.

## Recetas relacionadas

- `docs/manual/canal-digital-conciliacion.md` y `docs/manual/canal-digital-reverso.md`.
- `docs/operaciones/canal-digital-despliegue.md`, `canal-digital-llaves.md`, `canal-digital-app-tiendas.md` y
  `certificacion-pasarela-avalpay.md`.
