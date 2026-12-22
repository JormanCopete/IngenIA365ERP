# Research — Feature 039

Hallazgos previos al plan (2026-12-21). El plan continúa este archivo.

## R1 · Pasarelas y Bre-B (FR-044 a FR-047)

**Lo comprobado en documentación pública:**

| Pasarela | PSE y tarjeta | Aviso automático firmado | Bre-B para cobrar | Pruebas |
|---|---|---|---|---|
| Placetopay (la actual, por Avalpay) | Sí, ya integrados en la 021 | Sí, ya integrado | No consta en las páginas leídas | Sí, en uso |
| Wompi | Sí, y también Nequi y código QR de Bancolombia | Sí: evento `transaction.updated` con suma de verificación SHA-256 y secreto propio | No: su guía de Bre-B es de dispersión (pagos que salen) | Sí |
| ePayco | No comprobado | No comprobado | Lo anuncia la prensa, sin documentación técnica legible | No comprobado |
| Kushki | No comprobado | No comprobado | Documentación con contraseña | No comprobado |

**Recomendación**: Wompi como segunda pasarela, porque es la única alternativa con documentación completa a la vista. Su anulación sólo
aplica a tarjeta: PSE, Nequi y QR se devuelven por Tesorería, la regla que ya existe (FR-049).

**Bre-B**: el medio queda en el modelo y apagado. Se enciende cuando un proveedor confirme por escrito cobro con valor y referencia
propios y aviso automático firmado (FR-047). La primera consulta va a la pasarela actual, para no sumar otro contrato.

Fuentes: <https://docs.wompi.co/docs/colombia/metodos-de-pago/>, <https://docs.wompi.co/docs/colombia/eventos/>,
<https://docs.wompi.co/en/docs/colombia/guia-integracion-breb/>, <https://docs.placetopay.dev/checkout>,
<https://www.valoraanalitik.com/epayco-integra-bre-b-a-su-plataforma-y-habilita-pagos-inmediatos-para-mas-de-15-millones-de-comercios/>.
No leído: referencia de sesión de Placetopay, eventos Bre-B de Wompi, documentación de ePayco (redirige a otro sitio) y de Kushki.

## R2 · Eliminar la cuenta (FR-011)

Con registro dentro de la app, las tiendas exigen poder eliminar la cuenta: Apple, iniciándolo **dentro** de la app (guía 5.1.1(v));
Google Play, además, con un **enlace web** declarado en la ficha de seguridad de los datos. Por eso FR-011 pide las dos vías.

Fuentes: <https://developer.apple.com/support/offering-account-deletion-in-your-app>,
<https://support.google.com/googleplay/android-developer/answer/13327111>.

## R3 · Dónde vive el catálogo (D1, D2, D4)

**Decisión**: en el código del ERP (`CatalogoDeOpciones`), como `ModulosHabilitables`. La disponibilidad, en la base administrativa; lo que
enciende la empresa, en su base. El ERP publica la lista resuelta en `GET /tenants`.
**Porqué**: una opción necesita una pantalla y rutas que la atiendan, y eso es una versión. Con la lista resuelta en un solo lugar no hay
dos copias de las reglas. Es el mismo patrón que ya administra el maestro.
**Descartado**: catálogo en tabla (permitiría encender lo que no existe); configurar en el canal (el canal no tiene administración y las
empresas ya trabajan en el ERP).

## R4 · Requisitos (FR-016)

| Opción | Requisito |
|---|---|
| Mis productos | Algún concepto publicado que no sea servicio del vehículo |
| Pagar en línea | Algún concepto, que no sea servicio, con destino de pago activo |
| Servicios del vehículo | El concepto publicado con destino activo |
| Extractos y certificados | Algún concepto que publique extracto o certificado |
| Solicitar un crédito | Alguna línea de crédito activa publicada |
| Mis pagos | Ninguno: el historial se ve aunque ya no se pueda pagar |

Son las condiciones con que esas pantallas ya deciden si tienen algo que mostrar. No se exige credencial verificada: hoy tampoco, y en
desarrollo no se puede verificar.

## R5 · Orden de despliegue (D5)

`tenants.options` nace nula. Nula es «el ERP todavía no manda opciones» y se lee como las seis de hoy, encendidas. Una lista vacía es otra
cosa: la empresa apagó todo. Si el ERP no conoce `GET /platform` (404), el canal conserva lo que tenga y lo dice en el log.

## R6 · Comprobación en el servidor (FR-015, D6)

El acotamiento ya vuelve a leer la habilitación en cada petición; esa misma consulta trae ahora las opciones, así que comprobar no cuesta
otra. Cada ruta declara qué opciones la abren. Sin opciones en el contexto la ruta **se niega**: olvidar el acotamiento no abre nada.

Quedan abiertas a propósito: consultar un pago por su identificador y descargar su comprobante (un pago en curso termina aunque apaguen la
opción), los textos legales, el perfil y los avisos.

## R7 · Texto con formato (D7, FR-043)

La app convierte un Markdown corto (títulos, párrafos, listas, negrita, enlaces https) en elementos, sin interpretar HTML: lo que no
reconoce sale como texto. No hace falta una librería de limpieza porque nunca hay HTML. M3 usa el mismo componente.

## R8 · Nombre visible (D9, D10)

«Entidad» sirve para cooperativas, fondos y cualquier otra, y es la palabra que ya usaba el selector. No se renombra lo que rompería la
integración sin que nadie lo note: carpeta, base, variables `CANAL_*`, emisores, permisos `Channel.*` y rutas `/cooperativa`, que están
en enlaces ya enviados por correo.

## R9 · Identificador de la app

`com.ingenia365.cuenta365` es definitivo y se fija antes de la primera publicación. Al desplegar hay que actualizar
`CANAL_ANDROID_PAQUETE`, `CANAL_IOS_APP_ID` y las apps de Firebase; mientras tanto la web no cambia.

# M2 (2026-12-22)

## R10 · Una sesión con dos niveles (FR-010)

**Decisión**: una sola sesión con dos ventanas. La **completa** es la de la 021 (5 a 15 minutos sin uso, 8 horas en total). La **personal**
dura hasta 30 días y sólo si la persona lo pidió en ese equipo. Cuando la completa vence, la sesión no termina: baja a personal, suelta la
empresa y no puede volver a subir. Lo de la empresa y lo de seguridad piden la clave; al darla se cierra esa sesión y nace otra.
**Porqué**: la persona no maneja dos sesiones ni dos cookies, y un token viejo nunca recupera el acceso a la empresa.
**Por qué hay que pedirla**: el equipo queda de confianza con sólo escribir el código, y puede ser prestado. Por defecto la sesión termina como
hoy; «Mantener abierta en este equipo» se ofrece al entrar a Mis finanzas y se quita desde el perfil.
**Biometría**: en la app el token vive en el almacén seguro y se lee con huella o rostro cuando el teléfono los tiene. En el navegador
protege el bloqueo del equipo: una página no puede exigir la huella para leer una cookie.
**Descartado**: dos tokens (dos vencimientos, dos cierres y dos listas de sesiones); 30 días para todos (deja las finanzas abiertas en un café
internet).

## R11 · Ingresar con el correo (FR-006, FR-009)

`accounts.login_email`, único y en minúsculas, sólo con un correo **confirmado con código**. Los correos de la 021 ya pasaron por un código:
la migración los toma cuando ninguna otra cuenta tiene el mismo; los repetidos (una pareja con un solo correo) siguen entrando con documento.
Al cambiar de correo, el nuevo queda para ingresar si está libre.
El freno por intentos cuenta aparte el documento y el correo. Con una llave común, bloquear uno y mirar el otro diría que son de la misma persona.

## R12 · Registro sin revelar cuentas (FR-005, FR-006)

Pedir el código responde igual con un correo nuevo y con uno que ya tiene cuenta: en el segundo caso el desafío es un señuelo y al dueño del
correo le llega «ya tienes una cuenta». Al recuperar la clave pasa lo mismo al revés: a un correo con el que nadie ingresa le llega «no hay una
cuenta con este correo», para que ni la demora ni una falla del correo digan cuál tiene cuenta. El registro está **cerrado** mientras la plataforma no publique sus dos textos legales (sin ellos no
habría a qué dar el consentimiento) o no tenga nada en la zona personal (la cuenta no serviría para nada).

## R13 · Quién responde por estos datos (FR-005)

IngenIA365, no la empresa. Los textos los publica el maestro en el ERP, con versiones que no se editan, igual que los de cada empresa, y viajan
en `GET /platform`. Quien ya tenía cuenta por la 021 los acepta la primera vez que entra a Mis finanzas y declara que es mayor de edad. Una
versión nueva se vuelve a pedir. **Un abogado debe revisar esos textos antes de abrir el registro.**

## R14 · Ligar el documento y unir cuentas (FR-007, FR-008)

Ligar usa el mismo recorrido de la activación: señuelos, código al contacto que **la empresa** tiene y textos de la empresa. Si el documento ya
tiene cuenta, se ofrece unir. Unir pide lo mismo que ingresar en la otra, su clave y un código, y la clave de la cuenta de la sesión: una de las
dos desaparece y no basta con encontrar una sesión abierta. Se avisa a los correos de las dos. Sobrevive la que tiene documento; dos con
documento no se unen, porque son dos personas. Las categorías iniciales se funden; lo demás pasa entero. Se cierran las sesiones y los equipos
sólo de la cuenta que desaparece, que queda sin ningún dato de la persona; si la sesión era de ella, se abre una en la que queda y el equipo
conserva la confianza que tenía.

## R15 · Eliminar la cuenta (FR-011)

La clave confirma. Se cierran sesiones, equipos y avisos, y corre un plazo de 30 días (configurable, nunca más). En ese plazo ingresar sólo
sirve para recuperarla o salir. Después un trabajo suprime: quedan los pagos, la auditoría y la constancia de los textos aceptados, sobre una
cuenta sin nombre, documento ni contacto. También se cambian los resúmenes del documento y del correo que guardan los códigos: un resumen de un
número corto se adivina probando. Los de correos que la persona ya no usa se cambian a los 30 días, y los intentos fallidos se borran al día
siguiente. El enlace que pide Google es `/cuenta/eliminar`, visible sin ingresar.

## R16 · Mis finanzas (FR-022 a FR-030)

- **Quién pone el identificador**: la app. `PUT /{recurso}/{id}` crea o cambia; repetirlo por mala señal no duplica. La llave es
  `(cuenta, id)`, así que un identificador ajeno no choca ni se descubre.
- **Una sola consulta para las cifras**: devuelve ingresos y gastos por categoría y los totales son la suma de esas filas. No pueden
  contradecirse. No cuentan los traslados ni las cuentas que la persona sacó del balance.
- **El período lo calcula la app** y el servidor recibe desde y hasta; el de los presupuestos lo calcula el servidor, porque decide avisos.
- **Hoy** es el día en Colombia, no el del servidor.
- **Recurrentes**: el día pedido se guarda y cada fecha se calcula desde el inicio, nunca desde la anterior: por eso el 31 vuelve al 31. El
  movimiento nace con un identificador que sale del recurrente y la fecha: correr el trabajo dos veces no duplica.
- **Quincenal**: dos veces al mes, el día pedido y quince después, con tope en el último día. Quien pone 15 recibe 15 y 30 (28 en febrero).
- **Avisos sin contenido**: «Uno de tus presupuestos llegó al 80 %», sin nombre ni valor, porque se ven con el teléfono bloqueado.
- **Hoja de cálculo**: un xlsx escrito a mano con la librería estándar (dos hojas simples); los textos van como texto, nunca como fórmula.
- **Descartado**: borrar por estado (son anotaciones de la persona; la enmienda 2.2.0 lo permite); saldo guardado (se suma siempre).

## R17 · La opción `finances` (FR-013, FR-018)

El catálogo gana las opciones **de la plataforma**. El maestro agrega «Mis finanzas» a la zona personal (la enciende) y, si quiere, a la pública
(la anuncia). Sin ella en la zona personal, o sin los dos textos legales publicados, el canal no la ofrece y niega sus rutas; exportar y
eliminar la cuenta siguen, para que nadie quede atrapado.
