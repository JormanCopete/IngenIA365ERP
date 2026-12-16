# Canal digital — certificación de la pasarela Avalpay (feature 021, T111)

Lista para recorrer **en el ambiente de pruebas de Avalpay** antes de pedir la salida a producción de un sitio. La hace
el dueño (o quien él designe) con las credenciales de prueba que entregó Avalpay.

**Lo que este documento NO lleva, a propósito**: ninguna credencial, URL de la entidad, login ni llave secreta, y ningún
texto de la guía de certificación de Avalpay (es de uso confidencial). Las credenciales viven sólo en la base del canal,
cifradas, y se digitan en la pantalla del ERP (`/canal/destinos`, «Credenciales del sitio»). Este repositorio es público.

## Antes de empezar

1. El canal corre con `CANAL_PASARELA=placetopay` en el ambiente donde se certifica (DEV o QA, nunca producción).
2. En el ERP de la cooperativa de prueba:
   - el canal está encendido, con código de canal y textos legales publicados (términos, política, preguntas
     frecuentes de la cooperativa y de la pasarela);
   - hay un destino de pago con convenio de recaudo de tipo pasarela, y sus credenciales de prueba quedaron **activas**
     (el canal crea y consulta una sesión de prueba al guardarlas: si quedan «fallidas», el motivo lo dice);
   - en la pasarela, la URL de notificación del sitio es `https://<host del canal>/webhooks/placetopay/<id del sitio>`
     (el id lo muestra la pantalla del destino).
3. Una persona de prueba habilitada, con cuenta del canal activa, correo verificado y conceptos publicados: un crédito
   con valor exigible y un aporte con cuota pendiente.
4. Recaudo activado en la cooperativa de prueba (sin eso el aviso al ERP queda reintentando, lo cual también es una
   prueba válida del punto 13).

## Recorrido

Anotar en cada fila la fecha, el medio usado, la referencia y el resultado. «Dónde mirar» dice cómo comprobarlo sin
abrir la base.

| # | Caso | Qué debe pasar | Dónde mirar | Resultado |
|---|---|---|---|---|
| 1 | PSE aprobado | Resumen con detalle, total en COP y la pasarela; redirige; al volver: «Pago aprobado» con referencia, fecha y hora, valor, autorización/CUS | Pantalla de retorno; historial | 2026-12-15, local: **pasa** |
| 2 | PSE rechazado | Retorno «Pago rechazado», sin cobro; el producto se puede pagar otra vez | Retorno; lista de conceptos | 2026-12-15, local: **pasa**; tras el rechazo la pasarela ofrece reintentar, y el estado cambia cuando la persona sale |
| 3 | PSE pendiente | Retorno «Pago pendiente» con el contacto de la cooperativa; el producto queda bloqueado con el aviso de pago en proceso (referencia, valor, contacto) | Retorno; «Pagar en línea» | 2026-12-15, local: **pasa** |
| 4 | Pendiente que se resuelve | Sin volver a entrar, la sonda lo consulta a los 15 min y el historial muestra el estado final | Historial; auditoría `Canal.Pago.EstadoCambiado` con fuente `probe` | 2026-12-15, local: **pasa**: la sonda lo encontró aprobado (con la frecuencia de prueba, no 15 min) |
| 5 | Tarjeta aprobada | Igual que 1, con franquicia y medio de tarjeta; nada de la tarjeta en el canal ni en el ERP | Retorno; comprobante | **bloqueado**: el sitio de pruebas sólo tiene PSE; Avalpay debe habilitar tarjetas |
| 6 | Tarjeta rechazada | Igual que 2 | Retorno | **bloqueado**, igual que 5 |
| 7 | Doble clic en «Pagar» | Un solo intento y una sola sesión en la pasarela | Historial (una sola referencia) | 2026-12-15, local: **pasa** |
| 8 | Cancelar en la pasarela y volver | Retorno con el estado que diga la pasarela (no el de la URL) | Retorno | 2026-12-15, local: **pasa**: «La petición ha sido cancelada por el usuario» |
| 9 | Sesión vencida | Dejar pasar el vencimiento configurado (10–30 min): «La sesión de pago venció», sin cobro | Retorno; historial | 2026-12-15, local: **pasa** en el estado del intento («expired», sin cobro); la pantalla de retorno, sin mirar |
| 10 | Notificación de la pasarela | Llega firmada y converge con el retorno sin duplicar eventos | Auditoría `Canal.Webhook.Recibida` y un solo cambio de estado | pendiente: necesita una dirección pública (DEV) |
| 11 | Historial | Al menos las últimas cinco transacciones, en orden descendente, con fecha y hora, referencia, autorización/CUS, estado y valor COP | `/cooperativa/pagos` | 2026-12-15, local: **pasa** |
| 12 | Comprobante | En un pago aplicado, «Descargar comprobante» baja el PDF del ERP | Retorno e historial | 2026-12-15, local: **pasa** con la simulada |
| 13 | Aviso al ERP | El pago aprobado aparece como recibo «en línea» en Recaudo; con el ERP caído, se reintenta solo y el retorno dice «registrando» | Recaudo → recibos; retorno | 2026-12-15, local: **pasa**: recibo «en línea». Con el ERP caído, sin recorrer a mano |
| 14 | Términos y política | Antes de pagar, si la versión cambió, se piden aceptar; siempre enlazados desde el resumen y el pie | Resumen; pie de página | 2026-12-15, local: enlaces y aceptación al activar, **pasa**; volver a aceptar una versión nueva, sin recorrer |
| 15 | Preguntas frecuentes | Las de la cooperativa y las de la pasarela, desde el pie de página | `/ayuda/preguntas` | 2026-12-15, local: enlace visto en el pie; contenido sin revisar |
| 16 | Logo de la pasarela | Visible en el resumen antes de redirigir | Resumen | pendiente — hoy se muestra el nombre del destino; si la guía exige la imagen oficial, hay que cargarla |
| 17 | Datos del comprador | Documento, nombres, correo y celular viajan validados; un dato inválido lo dice antes de ir a la pasarela | Resumen (mensaje `Canal.Pago.DatosDelComprador`) | 2026-12-15, local: **pasa** |
| 18 | Reverso | Desde el ERP antes del corte diario: la pasarela lo reversa, el recibo queda anulado en Recaudo y el asociado lo ve «Reversado» en su historial; después del corte el ERP lo lleva a una devolución por Tesorería | `/api/channel/payments/{referencia}/reverse` (la pantalla llega con Atención, fase 11); historial del asociado | 2026-12-15, local: **pasa por Tesorería**: Avalpay no reversa PSE («reverse» no soportada). Por la pasarela, sólo con tarjeta: bloqueado como 5 |

## Lo que hay que confirmar con el analista de Avalpay

Quedó abierto en research.md (R11) y el adaptador tiene una suposición en cada caso; anotar la respuesta aquí y, si
contradice la suposición, abrir la corrección:

- **Sesión vencida**: confirmado el 2026-12-15 (`REJECTED` con motivo `EX` y sin pagos), como lo suponía el adaptador.
- **Estado `FAILED`**: si existe en la sesión; hoy cualquier estado desconocido se trata como fallido.
- **Documentos extranjeros**: PPT, PEP y pasaporte se envían como `PPN`.
- **Frecuencia de la consulta**: 15 minutos las primeras 24 horas (configurable con `CANAL_FRECUENCIA_PENDIENTES`);
  la guía de producción habla de 24 h.
- **Reverso**: PSE no lo admite (2026-12-15). Falta la ventana y las reglas para tarjetas (`/api/transaction` con
  `action = reverse`).
- **Tarjetas en el sitio de pruebas**: pedir que las habiliten; hoy, pidiendo sólo tarjetas, responde que el comercio no
  tiene medios de pago asociados.
- **Impuestos**: hoy no se envían (ningún concepto del canal los trae).

## Resultado

| Fecha | Sitio (últimos 4 del login) | Quién | Casos aprobados | Observaciones |
|---|---|---|---|---|
| | | | | |
