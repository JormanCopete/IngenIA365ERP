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
