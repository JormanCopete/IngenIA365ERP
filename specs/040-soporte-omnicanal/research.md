# Investigación — 040 Soporte omnicanal (2026-12-21, develop `b4c56cd0d`)

Todas las fuentes externas se consultaron el **2026-12-21** y están al final (§12). **«Oficial»** es la página del
propio proveedor o de la autoridad; **«tercero»**, un sitio ajeno (indicio, no dato). Lo que no se pudo confirmar dice
**«sin verificar»**. Precios en dólares, sin impuestos. Los «cálculos propios» son aritmética sobre las tarifas citadas
con el volumen que se declara; no son cifras de ninguna fuente.

Este documento es la investigación tal como se le presentó al dueño. **Sus decisiones están en `plan.md` §9** y cambian
dos de las recomendaciones de aquí: los casos van en una base de soporte aparte (§9) y la central telefónica entra
desde la primera entrega (§5 y §10).

## 1. Qué existe hoy y qué se reusa

| Lo que ya hay | Dónde | Cómo se reusa | Qué falta |
|---|---|---|---|
| Correo saliente con reintentos, cuenta de respaldo, plantillas y **modo de prueba** | `IEmailSender`, `SmtpEmailSender`, `CorreoSegunModoDeEnvio` | Acuses y respuestas del caso | El mensaje no admite dirección de respuesta ni cabeceras propias (hacen falta para el hilo): ampliación aditiva. **No hay correo entrante** |
| Puerto de mensajería con canal WhatsApp | `Application/Common/Messaging/ICanalDeMensajeria` (Cobranza, 013) | El adaptador real de WhatsApp se construye una vez y sirve a Soporte y a Cobranza | Hoy sólo existe el simulador; el puerto es de salida y por sondeo |
| Recepción de terceros con «guardar antes de responder», idempotencia, eventos, reproceso y mensajes muertos | 033 (`COR_Inbound*`, cola `erp.integracion.entrada`) | Es el molde de la entrada de correo, WhatsApp y telefonía | Vive por cooperativa; la entrada de soporte llega **antes** de saber de qué cooperativa es |
| Adjuntos directos al almacén, con enlace firmado | 011 (`IBlobStore`, `COR_Attachments`, `AttachmentList`) | Mismo almacén y mismos componentes de subida | El registro de adjuntos vive dentro de una cooperativa: hace falta el de soporte |
| Festivos nacionales y calendario hábil | `FestivosLey51`, `ICalendarioHabil`, `ADM_NationalValues` | Festivos del horario de atención | El calendario cuenta **días**, no **horas de atención**: motor nuevo, puro |
| Identidad central, consola del proveedor, roles centrales | `ADM_CentralUsers`, `ADM_Roles`, `/saas/*` | La consola de soporte es una zona más de la consola del proveedor | Sólo existe «maestro o nada»: faltan los papeles de agente y supervisor. No hay «entrar como» |
| Auditoría por cooperativa (encadenada) y de plataforma | `IAuditAppendOnlyWriter`, `AuditoriaDePlataforma` | Eventos del caso; copia de la sesión remota a la auditoría de la cooperativa | Ninguna pantalla lee la auditoría de plataforma |
| Notificaciones y alertas dentro del ERP | `COR_Notifications`, `/notificaciones` | Aviso de respuesta nueva al usuario | No hay campana en la barra ni **canal de empuje al navegador**: las pantallas consultan cada cierto tiempo |
| Tareas programadas con arrendamiento | `ITareaProgramada`, `ProgramadorDeTareas` | Molde del reloj de vencimientos y del despacho | Sólo recorre cooperativas: falta el equivalente de plataforma |
| Permisos, menú y módulos habilitables | `.RequirePermission`, `MapaDelMenu`, `ModulosHabilitables` | Permisos `Support.*` y encendido por cooperativa | — |
| Registro de accesos con ruta y título de pantalla | `RegistroDeAccesos` | El caso toma de ahí «dónde estaba» | — |
| Conectores de salida con credenciales cifradas y guarda de direcciones | 020 (`EjecutorHttpDeConector`) | Llamadas a las interfaces de la herramienta remota y de la central | — |
| Moldes de «caso con plazo» | `COR_DataSubjectRequests`, `ADM_IdentityCases` | Forma del estado y del vencimiento | — |
| App MAUI y Web con las mismas pantallas | `Shared` | El panel de soporte sirve a las dos | La app no abre enlaces externos (`tel:`, `mailto:`) y el guion de ventanas los ignora |

**No existe** nada de casos, hilos, tiempos pactados, telefonía ni sesiones remotas. No hay ningún uso de las
suscripciones del catálogo de cooperativas (`Tenant.PlanType` es texto libre).

## 2. Los caminos, comparados

Escenario de costo (para poder comparar; se recalcula con el tamaño real del equipo): **3 agentes**, unos 300 casos al
mes, 8.000 mensajes de WhatsApp de servicio y 300 plantillas, 600 minutos de llamadas entrantes y 400 salientes a
celular, 3.000 correos entrantes.

| | **A. Comprar: Zoho Desk** | **B. Comprar: Freshdesk Omni** | **C. Autoalojar: Chatwoot** | **D. Híbrido: núcleo en el ERP + proveedores sólo de transporte** |
|---|---|---|---|---|
| Licencia por agente al mes (pago anual) | Professional 20 · **Enterprise 35** (la que da horarios distintos por cliente) | Pro 79 (+39 la voz) | Community 0 (sin tiempos pactados) · Enterprise 99 | 0 |
| Licencias, 3 agentes | 60 – **105** | 237 (354 con voz) | 0 – 297 | 0 |
| WhatsApp (lo cobra Meta: §4) | 6 – 15, más 3 % al comprar créditos | 6 – 15, más 20 % de recargo | 6 – 15 | 6 – 15 |
| Correo entrante | Incluido | Incluido | Incluido | Menos de 1 (§6) |
| Soporte remoto | 1 usuario de Zoho Assist incluido; 8 por técnico adicional | Aparte (8 por técnico con Zoho Assist) | Aparte | 0 – 24 (§8) |
| Servidor | — | — | 25 – 50 (estimación propia: 4 núcleos, 4 GB, PostgreSQL y Redis propios) | El del ERP |
| **Total sin telefonía, al mes** | **≈ 70 – 140** | **≈ 270 – 280** | **≈ 35 – 90** (sin tiempos pactados) · ≈ 330 – 390 con Enterprise | **≈ 7 – 40** |
| Telefonía (§5) | Zoho Voice: ≈ 100 más, **si** vende números de Colombia (lecturas contradictorias) | Voz incluida en el complemento; minuto de Colombia sin verificar | Sólo en planes pagos, con una cuenta de telefonía aparte | ≈ 28 – 96 más, según proveedor |
| Por cada agente adicional | +35 | +79 (+39) | +0 / +99 | +0 (+8 si usa Zoho Assist) |
| **Horario y tiempos por cliente** | Nativo sólo en Enterprise (§3) | Rodeo: un grupo por horario | Rodeo: una bandeja por horario; tiempos pactados sólo en Enterprise | Nativo: es el diseño |
| **Pegado al ERP** | Ventana incrustada y enlaces; el caso, la identidad y los permisos viven afuera; el contexto de pantalla hay que enviarlo por integración | Igual que A | Igual que A, más un sistema nuevo que operar | Total: misma sesión, mismos permisos, contexto automático, la cooperativa ve sus casos dentro del ERP |
| **Dónde quedan las conversaciones** | Centro de datos del proveedor; ninguno en Latinoamérica | Estados Unidos, Europa u otra región a elegir; ninguna en Latinoamérica | Donde se instale | En la infraestructura del ERP |
| Canales listos el primer día | Todos | Todos | Correo, WhatsApp y ventana web | Sólo ERP y correo saliente; los demás llegan por entregas |
| Trabajo de construcción | Menor, pero no cero: inicio de sesión único, ventana incrustada, sincronizar cooperativas y contactos, pasar el contexto | Igual que A | Integración como A, más construir horario y tiempos por cliente (o pagar Enterprise) | El mayor: cinco entregas (`plan.md` §7) |
| Operación | La del proveedor | La del proveedor | Propia: otro lenguaje, otra base, otras copias de respaldo | Propia, dentro de lo que ya se opera |

**Lectura.** En dinero las diferencias son pequeñas: decenas a pocos cientos de dólares al mes. La decisión no la
define la licencia sino **dónde vive la trazabilidad** y **cuánto se quiere construir**:

- **A (Zoho Desk)** es el mejor producto comprado para este caso: es el único de los tres que tiene de fábrica el
  vínculo cliente → contrato → tiempos → horario, trae Zoho Assist y cuesta poco. Su límite es el pedido del dueño: el
  caso vive **fuera** del ERP.
- **B (Freshdesk Omni)** cuesta entre dos y tres veces más y resuelve el horario por cliente con rodeos.
- **C (Chatwoot)** es código abierto y barato, pero la edición gratuita no trae tiempos pactados, el horario es por
  bandeja, y habría que operar un sistema satélite nuevo (Ruby, PostgreSQL y Redis propios), que además exige enmienda
  de la constitución. *Zammad* (también de código abierto) sí liga cada acuerdo de tiempos a un calendario propio sin
  edición paga, pero pide 6 GB de memoria más un buscador aparte, y tiene las mismas objeciones de operación.
- **D (híbrido)** es el único que cumple «pegado principalmente a la misma plataforma de la aplicación», es el más
  barato de operar y reusa mucho de lo construido (§1). Cuesta trabajo de construcción y tiempo.

## 3. Horario y tiempos por cliente en los productos

| Producto | Tiempos por empresa cliente | Horario por empresa cliente | Edición mínima |
|---|---|---|---|
| Zoho Desk | Sí: por cuenta, o por contrato → plan de soporte → acuerdo | Sí, pero sólo Enterprise tiene más de un horario (hasta 100) | Enterprise: 35 anual / 45 mensual. Professional (20 / 30): tiempos por cliente con un único horario |
| Freshdesk | Sí: políticas con condición «empresa» | Indirecto: el horario es del **grupo** de agentes | Pro: 55 / 66 (Omni Pro 79 / 95) |
| Chatwoot | Sí: una regla de automatización aplica el acuerdo según la empresa | Indirecto: el horario es de la **bandeja** | Nube Business 39; autoalojado Enterprise 99. Community no trae tiempos pactados |
| Zammad | Sí: condiciones sobre la organización | Sí: cada acuerdo usa un calendario con horario, zona y festivos | Autoalojado sin costo de licencia |

Ninguno ofrece centro de datos en Latinoamérica ni menciona la ley colombiana de datos personales en sus páginas.

## 4. WhatsApp: reglas y tarifas vigentes

**Tres cosas cambiaron en 2026 y contradicen lo que suele repetirse** (Meta, oficial):

1. Desde el **1 de octubre de 2026** los mensajes de servicio (las respuestas dentro de la ventana de 24 horas)
   **volvieron a cobrarse**, con **1.000 gratis al mes por número**.
2. Las plantillas de utilidad dentro de la ventana también dejaron de ser gratis.
3. Para Colombia hay **alza anunciada el 1 de enero de 2027** en utilidad, autenticación y servicio.

| Punto | Dato |
|---|---|
| Unidad de cobro | Por mensaje entregado, según categoría y país del destinatario. Lo que escribe el cliente no se cobra |
| Tarifa a Colombia (oficial, desde 1-oct-2026) | Marketing 0,0125 · utilidad, autenticación y servicio **0,0008** por mensaje |
| Tarifa a Colombia desde 1-ene-2027 | Meta confirma el alza; dos terceros coinciden en **0,0020** (sin verificar contra la hoja oficial) |
| Ventana de atención | 24 horas desde el último mensaje del cliente; fuera de ella sólo se puede escribir con una **plantilla aprobada** |
| Plantillas | Revisión automática, hasta 24 horas; 250 plantillas sin verificar el negocio |
| Número | Propio y capaz de recibir un código; **un número que ya está en la aplicación de WhatsApp no se registra sin borrarlo**, salvo «coexistencia» |
| Coexistencia (mismo número en la aplicación y en la plataforma) | Sólo a través de un socio; no admite llamadas por la plataforma. Disponibilidad en Colombia: sin verificar en lista oficial |
| Verificación del negocio | No es obligatoria para empezar; sube límites (de 250 a 2.000 destinatarios nuevos al día; las respuestas dentro de la ventana no cuentan) |
| Consentimiento | Sólo se escribe a quien dio su número y aceptó; para llamar hace falta un permiso aparte |
| Automatización | Permitida, con salida clara y rápida a una persona |
| Avisos al sistema | Firma `X-Hub-Signature-256` sobre el cuerpo; reintentos hasta 7 días (puede haber duplicados) |
| Archivos | Llega un identificador; la dirección de descarga vale **5 minutos** y el identificador **7 días**: hay que copiar el archivo al almacén propio al recibirlo |
| Llamadas por WhatsApp | Las que inicia el cliente, gratis; las que inicia la empresa hacia Colombia, 0,0111 por minuto. No funciona con coexistencia |

**Costo del escenario** (cálculo propio; 1 número, 8.000 mensajes de servicio y 300 plantillas de utilidad al mes):

| Vía | Cargo de Meta | Recargo de la vía | Total al mes |
|---|---|---|---|
| **Plataforma de Meta directa** | 5,84 hoy · 14,60 desde enero (tercero) | 0 | **≈ 6 – 15** |
| Twilio | igual | 0,005 por mensaje entrante o saliente ≈ 81,50 | ≈ 87 – 96 |
| 360dialog | igual | 49 euros al mes por número, sin recargo por mensaje | ≈ 60 – 70 |
| Dentro de Zoho Desk | igual | 3 % al comprar créditos | ≈ 6 – 15 |
| Dentro de Freshdesk Omni | igual | 20 % | ≈ 7 – 18 |

Para este tamaño un intermediario cuesta varias veces lo que cobra Meta. La única razón técnica fuerte para usar uno es
la **coexistencia**: conservar el número que hoy está en la aplicación del celular.

## 5. Telefonía para Colombia

| Opción | Número | Minuto | Registro automático y clic para llamar | Fuente |
|---|---|---|---|---|
| **Registro manual + enlace para llamar** | El que ya se usa | El del plan actual | No: todo lo digita el agente | — |
| **Zadarma** | Bogotá, Medellín o Cali: 18 al mes | Entrantes gratis; saliente a celular 0,024 | Sí, sin costo: llamada de retorno, avisos de inicio, fin y grabación | Oficial |
| **Twilio** | Local: 17,50 al mes; exige comprobante de dirección en la ciudad del prefijo; no ofrece números celulares | Entrante **0,0945**; a celular 0,0377; grabación 0,0025 | Sí; además teléfono dentro del navegador | Oficial |
| Zoho Voice | Lecturas contradictorias: con el selector de país una lectura mostró número local a 18 y entrante a 0,035; otra lectura de la misma página no lista a Colombia | — | Exige Zoho Desk Professional o Enterprise | **Sin verificar** |
| Centrales virtuales locales | Aparte | Planes en pesos por extensión (desde unos 20.000 pesos) | Una anuncia interfaz de programación; las demás no dicen | Proveedores; sin verificar |
| Llamadas por WhatsApp | El número de soporte | Gratis si llama el cliente; 0,0111 si llama la empresa | Por la misma plataforma de WhatsApp | Oficial |

**Costo del escenario** (cálculo propio; 600 minutos entrantes y 400 salientes a celular, todo grabado): Twilio
**≈ 96** al mes; Zadarma **≈ 28** (el costo de su plan de centralita y de la grabación: sin verificar). La diferencia
es el minuto entrante.

**Lo que se pierde con el registro manual**: la duración y el resultado dependen de que el agente los digite; las
llamadas perdidas no dejan rastro; no se sabe quién llama antes de contestar; no hay grabación; el número es el celular
de una persona. **Lo que se gana**: cero costo, cero dependencia y ninguna carga legal por grabar.

**Grabar llamadas** (Ley 1581 de 2012, arts. 9 y 12; Decreto 1377 de 2013, arts. 7 y 8): aviso previo con la
finalidad, aceptación verbal o por conducta inequívoca (el silencio no vale) y conservar la prueba. No se encontró un
concepto de la autoridad dedicado a llamadas de soporte.

## 6. Correo entrante

| Opción | Precio | Cómo entra al ERP | Notas |
|---|---|---|---|
| **Amazon SES (recepción)** | 0,10 por 1.000 correos + 0,09 por 1.000 trozos de 256 KB: **menos de 1 al mes** con 3.000 correos | El correo crudo queda en el almacén (hasta 40 MB) y un aviso llega a una ruta de la API | La aplicación ya usa ese almacén; trae veredictos de correo no deseado, virus y autenticación del remitente. Hay que interpretar el correo crudo (la biblioteca ya está en el proyecto) |
| Postmark | Pro 16,50 al mes (10.000 correos) | Entrega el correo ya interpretado, con la respuesta separada del texto citado | Menos trabajo, otro proveedor |
| Mailgun | Basic 15 al mes | Igual que Postmark | — |
| Buzón compartido de Microsoft 365 | Sin licencia propia si ya hay inquilino | Suscripción a cambios del buzón, que se renueva antes de 7 días | Útil si el buzón de soporte ya vive allí |
| Sondeo por IMAP | Sin costo | Un proceso consulta el buzón | Demora, cortes y duplicados; la autenticación básica ya no es opción en los grandes proveedores |

**Cómo se arma el hilo** (práctica estable): primero un **código en la dirección de respuesta** (opaco, largo, por
caso); luego las cabeceras de respuesta; si nada coincide, **caso nuevo**. Nunca por el asunto. Se respetan las marcas
de respuesta automática para no entrar en bucles, se comprueba el remitente contra los contactos del caso y se usa un
subdominio propio con SPF, DKIM y DMARC.

## 7. Habeas Data y terceros (no es asesoría legal)

- **Papeles.** Sobre los datos del ERP la cooperativa es responsable y el proveedor es encargado. Sobre **la base de
  soporte** (quién escribió, su correo y teléfono, las conversaciones, las grabaciones) el proveedor decide fines y
  medios: es **responsable**. Meta, el proveedor de telefonía, el almacén y la herramienta remota son sus encargados.
- **Transmisión internacional.** Usar a esos terceros es *transmisión*: no exige consentimiento adicional del titular si
  hay **contrato de transmisión** (Decreto 1377 de 2013, arts. 24 y 25). **Estados Unidos** está en la lista de países
  con nivel adecuado (Circular Externa 005 de 2017 y sus modificaciones). La Circular Externa 003 de 2025 trae cláusulas
  modelo (texto oficial no leído: es un escaneo).
- **Lo que hay que tener**: autorización del contacto para escribirle por WhatsApp y prueba de ella; política de
  tratamiento del servicio de soporte que nombre los canales y los terceros; aviso de privacidad en el panel; atención
  de consultas (10 días hábiles) y reclamos (15); reporte de incidentes a la autoridad dentro de 15 días hábiles.
- **Minimizar.** El caso guarda lo que el solicitante escribe. El riesgo real es que alguien pegue datos de asociados en
  un chat de WhatsApp: la consola lo advierte, el panel del ERP pide adjuntar por el ERP y no por el canal externo, y el
  agente no pide documentos de terceros por canales externos.
- **Con el camino D** hay menos terceros con datos: sólo los de transporte. Con A, B o la nube de C, además, el
  proveedor de la mesa guarda **todas** las conversaciones fuera del país.

## 8. Soporte remoto: herramientas

| Herramienta | Precio (por mes, pago anual) | ¿Se puede abrir desde el caso? | ¿Devuelve inicio, fin y duración? |
|---|---|---|---|
| **AnyDesk** | Solo 24,90 · Standard 42,90 · Advanced 94,90 (precio visto desde Colombia) | Sí: el enlace `anydesk:<identificador>` abre el programa instalado. No hay forma de **crear** la sesión por interfaz | Sí, por su interfaz de consulta de historial, **desde Standard**; las credenciales se piden a su soporte |
| **Zoho Assist** | 8 / 13 / 21 por técnico; hay plan gratis de un técnico | Sí, por interfaz en **todas** las ediciones: devuelve un enlace para el técnico y otro para el cliente | Sí: informe de sesiones con inicio, fin, duración y técnico. Avisos automáticos y grabación sólo en la edición más alta |
| RustDesk (autoalojado) | Servidor Pro 11,88 – 23,88 | Sí | Sí, por su registro de auditoría |
| TeamViewer | 17,90 – 171,90 | — | Sólo referencia |

Conclusión: **cualquier herramienta se puede lanzar desde el caso** con un enlace y registrarse a mano (primera
entrega). Para que el registro sea automático, Zoho Assist es la más barata con interfaz completa; AnyDesk lo permite
sólo en lectura y según la licencia que se tenga.

## 9. Dónde vive el dato — decidido por el dueño

Un caso es de **dos partes**: una cooperativa y el proveedor. La bandeja del agente necesita ver los de todas, y un
correo o un WhatsApp llega **antes** de saber de qué cooperativa es.

| Opción | Veredicto |
|---|---|
| Base administrativa central, tablas `ADM_Support*` | **La que recomendaba esta investigación.** Es el lugar que la constitución define como «fuera de toda base de cooperativa»; ya aloja datos con cooperativa asociada (clientes de integración, módulos, casos de identidad). Las rutas del lado de la cooperativa filtran siempre por la cooperativa de la sesión |
| En la base de cada cooperativa (`COR_Support*`) | Descartada: la bandeja del agente obligaría a consultar N bases en cada pantalla, y la entrada externa no sabe a cuál escribir. Choca con «sin consultas entre cooperativas» |
| El proveedor como una cooperativa más, con los casos en su base | Descartada: el usuario de la cooperativa A tendría que leer y escribir en la base de otra «cooperativa» dentro de su petición, que es justo lo que el Principio IV prohíbe |
| **Una base de soporte aparte** | **Elegida por el dueño (2026-12-21).** Igual de central que la administrativa. Suma otra conexión, otras migraciones y otro respaldo; a cambio, la administrativa sigue siendo sólo identidad y catálogo, y el soporte se respalda, se retiene y se mueve por separado |

Cuidado que deja esta decisión: el Principio IV habla de **una** base central (la administrativa: «identidades
centrales, membresías, invitaciones y catálogo de cooperativas»). Una segunda base central hay que **nombrarla con una
enmienda**, junto con su prefijo de tablas (`plan.md` §3.2, §6 y D-02). Los **archivos** del caso quedan en el almacén
bajo el prefijo de la cooperativa dueña.

## 10. Recomendación

**Camino D, híbrido: el caso, el hilo, el horario y la consola dentro del ERP; los proveedores externos sólo como
transporte** (Meta para WhatsApp, un receptor de correo, y más adelante una central y la herramienta remota).

Por qué:

1. Es el único que cumple lo que el dueño pidió: **pegado a la misma plataforma**. El caso nace con cooperativa,
   usuario, pantalla, versión y error sin que nadie los escriba; el agente y el cliente usan su misma sesión; la
   cooperativa ve sus casos dentro del ERP.
2. **Horario y tiempos por cliente** son el centro del diseño, no un rodeo ni una edición cara.
3. Las conversaciones quedan en la infraestructura propia: menos terceros, Habeas Data más simple.
4. Reusa lo ya construido (§1) y deja algo que sirve a otros módulos: el adaptador real de WhatsApp es el que Cobranza
   espera desde la 013.
5. Es el de menor costo mensual, y no crece con el número de agentes.
6. Su **primera entrega sirve sola y no depende de ningún tercero**: casos desde el ERP, consola, horario por cliente y
   avisos por correo.

Lo que cuesta, sin maquillarlo: es el camino con **más construcción** (cinco entregas); WhatsApp y teléfono no están el
primer día; la operación de los canales (verificación ante Meta, plantillas, entrega del correo, correo no deseado)
queda en casa; y faltarán por un tiempo comodidades que los productos traen hechas.

**Cuándo elegir A en su lugar**: si lo urgente es tener WhatsApp y teléfono atendidos en semanas y se acepta que el
caso viva fuera del ERP. En ese caso, Zoho Desk Enterprise (≈ US$105 al mes por 3 agentes) con su ventana incrustada
en el ERP. No se pierde lo de fondo: el modelo de este plan permite importar después esos casos.

## 11. Lo que quedó sin verificar

| Punto | Estado |
|---|---|
| Tarifa de Meta para Colombia desde el 1-ene-2027 | Meta confirma el alza; la cifra viene de dos terceros |
| Coexistencia de WhatsApp en Colombia | Sin lista oficial de países |
| Zoho Voice con números de Colombia | Dos lecturas de la misma página, resultados distintos |
| Minuto de Colombia en la voz de Freshdesk; Vonage; Telnyx | No publicados o no accesibles |
| Precios de los intermediarios de WhatsApp colombianos y de las centrales virtuales locales | Por cotización |
| Costo del plan de centralita y de la grabación en Zadarma | No leído |
| Si Zoho Desk escribe en el caso la duración de la sesión de Zoho Assist | La página no lo dice |
| Campos exactos del historial de sesiones de AnyDesk | La documentación completa está tras su portal de clientes |
| Texto oficial de la Circular Externa 003 de 2025 | PDF escaneado |
| Costo del servidor para Chatwoot | Estimación propia |

Nota de procedimiento: una página de documentación de un producto traía texto dirigido a asistentes automáticos; no se
siguió y no afecta ningún dato de este informe.

## 12. Fuentes (consultadas el 2026-12-21)

**Mesas de ayuda**

- Zoho Desk, ediciones y precios (edición Latinoamérica): https://www.zoho.com/es-xl/desk/pricing-comparison.html
- Zoho Desk, acuerdos de tiempos y planes de soporte:
  https://help.zoho.com/portal/en/kb/desk/automation/escalate-sla/articles/understanding-and-working-with-slas ·
  https://help.zoho.com/portal/en/kb/desk/automation/support-plans/articles/understanding-and-working-with-support-plans
- Zoho Desk, horarios y festivos:
  https://help.zoho.com/portal/en/kb/desk/organization-settings/articles/setting-business-hours-and-holidays
- Zoho Desk, créditos de WhatsApp:
  https://help.zoho.com/portal/en/kb/desk/support-channels/instant-messaging/whatsapp/articles/purchasing-credits-for-whatsapp-in-im-and-cost-calculation
- Zoho, centros de datos: https://www.zoho.com/know-your-datacenter.html
- Freshdesk y Freshdesk Omni, precios: https://www.freshworks.com/freshdesk/pricing/ ·
  https://www.freshworks.com/freshdesk/omni/pricing/
- Freshdesk, políticas de tiempos (modificado 2026-08-20):
  https://support.freshdesk.com/support/solutions/articles/37626-understanding-sla-policies
- Freshdesk, varios horarios (modificado 2025-11-30):
  https://support.freshdesk.com/support/solutions/articles/98945-configuring-multiple-business-hours-in-freshdesk
- Freshdesk, WhatsApp y recargo (modificado 2026-07-16):
  https://support.freshdesk.com/support/solutions/articles/238137-whatsapp-for-freshdesk-business-integration
- Freshdesk, complemento de voz (modificado 2026-10-23):
  https://support.freshdesk.com/support/solutions/articles/50000014477-voice-add-on-feature-availability
- Freshworks, regiones de datos y subprocesadores:
  https://support.freshdesk.com/support/solutions/articles/235810-where-is-your-data-servers-located- ·
  https://www.freshworks.com/privacy/sub-processor/
- Chatwoot, precios de nube y autoalojado: https://www.chatwoot.com/pricing ·
  https://www.chatwoot.com/pricing/self-hosted-plans
- Chatwoot, requisitos de servidor: https://developers.chatwoot.com/self-hosted/deployment/requirements
- Chatwoot, acuerdos de tiempos (2026-06-24) y horario por bandeja:
  https://www.chatwoot.com/hc/user-guide/articles/1713167310-service-level-agreemtns ·
  https://www.chatwoot.com/hc/user-guide/articles/1777421876-business-hours-and-auto_responder
- Chatwoot, versión y licencia: https://github.com/chatwoot/chatwoot/releases (v4.21.0, 2026-12-17) ·
  https://github.com/chatwoot/chatwoot/blob/develop/LICENSE
- Zammad: https://zammad.com/en/pricing · https://admin-docs.zammad.org/en/latest/manage/slas.html ·
  https://docs.zammad.org/en/latest/prerequisites/hardware.html

**WhatsApp (Meta)**

- Precios y hoja de tarifas vigente desde 2026-10-01:
  https://developers.facebook.com/documentation/business-messaging/whatsapp/pricing
- Límites de mensajes: https://developers.facebook.com/documentation/business-messaging/whatsapp/messaging-limits
- Números: https://developers.facebook.com/documentation/business-messaging/whatsapp/business-phone-numbers/phone-numbers
- Plantillas: https://developers.facebook.com/documentation/business-messaging/whatsapp/templates/overview
- Coexistencia: https://developers.facebook.com/docs/whatsapp/embedded-signup/custom-flows/onboarding-business-app-users
- Política de mensajes (2026-09-23): https://whatsappbusiness.com/es-la/policy/
- Avisos al sistema y archivos: https://developers.facebook.com/docs/graph-api/webhooks/getting-started ·
  https://developers.facebook.com/docs/whatsapp/cloud-api/reference/media
- Llamadas y sus precios: https://developers.facebook.com/documentation/business-messaging/whatsapp/calling/pricing/
- Twilio, precios de WhatsApp (septiembre de 2026): https://www.twilio.com/en-us/whatsapp/pricing
- 360dialog, precios (2026-12-18): https://360dialog.com/pricing
- Tarifas del 1-ene-2027 (terceros): https://ideas.gohighlevel.com/changelog/whatsapp-message-rates-update-for-january-1-2027 ·
  https://www.ycloud.com/es/blog/whatsapp-api-message-pricing-update-effective-january-1-2027

**Telefonía**

- Twilio, voz en Colombia (diciembre de 2026) y requisitos: https://www.twilio.com/en-us/voice/pricing/co ·
  https://www.twilio.com/en-us/guidelines/co/regulatory
- Zadarma, números, llamadas e interfaz: https://zadarma.com/es/tariffs/numbers/colombia/ ·
  https://zadarma.com/es/tariffs/calls/ · https://zadarma.com/es/support/api/
- Zoho Voice: https://www.zoho.com/es-xl/voice/pricing.html · https://www.zoho.com/voice/help/numbers.html
- Centrales virtuales locales (proveedores): https://colombiared.com.co/servicios/pbx-virtual/ ·
  https://ameritic.com/ameritic/co/cloudpbx.html

**Correo entrante**

- Amazon SES, precios y recepción: https://aws.amazon.com/ses/pricing/ ·
  https://docs.aws.amazon.com/ses/latest/dg/receiving-email-concepts.html
- Postmark: https://postmarkapp.com/pricing · https://postmarkapp.com/developer/user-guide/inbound/parse-an-email
- Mailgun: https://www.mailgun.com/pricing/
- Microsoft 365, buzones compartidos y avisos de cambios:
  https://learn.microsoft.com/en-us/microsoft-365/admin/email/about-shared-mailboxes ·
  https://learn.microsoft.com/en-us/graph/change-notifications-overview
- Requisitos de Gmail para remitentes: https://support.google.com/a/answer/81126

**Soporte remoto**

- Zoho Assist, precios, ediciones e interfaz: https://www.zoho.com/es-xl/assist/pricing.html ·
  https://www.zoho.com/es-xl/assist/plan-comparison.html · https://www.zoho.com/assist/api/createasession.html ·
  https://www.zoho.com/assist/api/getsessionreports.html
- AnyDesk, precios, interfaz y enlace de apertura: https://anydesk.com/en/pricing ·
  https://support.anydesk.com/docs/rest-api (2025-07-24) · https://support.anydesk.com/docs/url-handler (2026-02-03)
- RustDesk: https://rustdesk.com/pricing · TeamViewer: https://www.teamviewer.com/en-us/pricing/overview/

**Habeas Data (Colombia)**

- Ley 1581 de 2012: https://www.funcionpublica.gov.co/eva/gestornormativo/norma.php?i=49981
- Decreto 1377 de 2013: https://www.funcionpublica.gov.co/eva/gestornormativo/norma.php?i=53646
- Circular Externa 005 de 2017 (países con nivel adecuado):
  https://cancilleria.gov.co/normograma/compilacion/docs/circular_superindustria_0005_2017.htm
- Circular Única de la Superintendencia de Industria y Comercio, Título V (versión 2022-09-29):
  https://sedeelectronica.sic.gov.co/sites/default/files/normatividad/092022/T%C3%ADtulo%20V%20Versi%C3%B3n%2029-09-2022.pdf
- Circular Externa 003 de 2025 (cláusulas modelo), referencia secundaria:
  https://www.cuatrecasas.com/es/latam/mercantil/art/transmision-transferencia-datos-impacto-circular-003-25
- Concepto 13-179901 de la Superintendencia (2013-09-11): https://www.sic.gov.co/sites/default/files/normatividad/Concepto_13-179901.pdf
