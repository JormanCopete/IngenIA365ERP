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
