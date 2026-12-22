# Feature Specification: Cuenta365, app y web multiempresa del asociado

**Feature Branch**: `039-cuenta365-multiempresa`

**Created**: 2026-12-21

**Status**: Aprobada para planear y construir M1 (dueño, 2026-12-21)

**Input**: «Mi aplicación móvil y web debe permitir la separación por cliente y por usuarios: si un asociado está vinculado a
distintas entidades, que éstas alimenten la aplicación de forma automática y, después de autenticarse, si está en más de una elija
con cuál trabajar y si no, entre por defecto a la suya. Debe ser configurable: opciones habilitables por empresa para usarse
después de autenticarse, otras que no lo necesiten, como "Mis finanzas", y campañas que yo pueda pautar, más otras nuevas que se
puedan agregar. Comienza con los servicios que necesita la primera cooperativa, parametrizables por empresa, incluidos los medios
de pago como PSE y otros. Móvil y web con la misma base de código y las mismas funcionalidades; la web, PWA.»

## Contexto

El canal digital del asociado (feature 021) ya da ingreso con documento y clave, varias empresas por persona, consulta de créditos,
aportes y ahorros, pago por PSE, historial, documentos y solicitud de crédito, con un solo código para la web instalable y la app.
Dos cosas le faltan para ser el producto que se quiere: **todas las empresas ven lo mismo** (los enlaces están fijos en el código) y
**no hay nada para quien no ha ingresado**.

Existe además una app de ejemplo del dueño, hecha para otros clientes, con módulos probados en uso real: finanzas personales,
noticias, convenios, auxilios, promociones, votaciones y eventos con control de acceso. Esa app se compila una vez por cliente y todo
pide ingreso. Es la **guía funcional** de esta feature: se toman sus funciones y sus reglas, no su código ni su forma de separar
clientes.

Esta feature **amplía el canal de la 021**; no crea otra aplicación. Lo que la 021 decidió sigue vigente salvo lo que aquí se
enmienda de forma expresa (sección «Enmiendas a la 021»).

## Glosario

| Término | Significado |
|---|---|
| **Empresa** | Cliente del ERP (cooperativa, fondo u otra entidad) que ofrece la app a sus asociados. En la 021, «entidad». |
| **Plataforma** | IngenIA365, dueña de la app. Administra lo que es común a todas las empresas. |
| **Cuenta** | La de una persona en Cuenta365. Una por persona, sirva para una empresa, para varias o para ninguna. |
| **Cuenta personal** | Cuenta creada con el registro gratuito, sin empresa. |
| **Vínculo** | La relación de una cuenta con una empresa, comprobada con un código enviado al contacto que la empresa tiene de esa persona. |
| **Opción** | Cada entrada del menú: «Mis finanzas», «Pagar», «Votaciones»… |
| **Zona pública** | Lo que se ve sin ingresar. |
| **Zona personal** | Lo que se ve al ingresar, sin elegir empresa. |
| **Zona de la empresa** | Lo que se ve al ingresar y elegir (o entrar directo a) una empresa. |
| **Campaña** | Pieza destacada con vigencia, ubicación y botón. |
| **Contenido** | Noticia, convenio, auxilio o promoción que publica una empresa y se consulta en su lista. |

## Clarifications

### Session 2026-12-21

- Q: ¿Dónde se guarda lo que la persona anota en «Mis finanzas» si no es asociada? → A: En una cuenta con **registro gratuito**
  (correo y clave), aunque no sea asociada de ninguna empresa.
- Q: ¿Quién publica campañas? → A: La plataforma, en la zona pública y dentro de las empresas que elija, y **cada empresa** para sus
  propios asociados si tiene la opción habilitada. Sin pauta pagada de terceros.
- Q: ¿Qué lleva la primera entrega, además de lo que ya existe? → A: «Mis finanzas»; noticias, convenios, auxilios y promociones;
  votaciones; eventos.
- Q: ¿Qué medios de pago, además de PSE? → A: Tarjeta por la pasarela actual, Bre-B o código QR, otra pasarela y pago en caja con
  código. Todos habilitables por empresa.
- Q: ¿Cuál es la segunda pasarela? → A: Se decide después. El sistema queda listo para varias y la segunda se conecta cuando el dueño
  la escoja.
- Q: Ninguna pasarela revisada documenta cobros con Bre-B con aviso automático; ¿qué se hace? → A: El medio queda listo y **apagado**;
  se enciende cuando un proveedor lo confirme. No habrá confirmación manual.
- Q: ¿Cómo se avanza? → A: Plan, tareas y construcción de M1 en una rama aparte, sin tocar calidad ni producción; el dueño revisa M1
  antes de seguir con M2.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Una sola entrada para todas mis empresas (Priority: P1)

La persona ingresa una vez y la app ya sabe con qué empresas está vinculada, porque se lo dice el ERP de cada una. Si es una, entra
directo; si son varias, elige y puede cambiar sin volver a ingresar.

**Why this priority**: es la razón de ser del producto y la condición de todo lo demás.

**Independent Test**: con una persona en una empresa y otra en dos, ingresar y comprobar a dónde llega cada una; vincular a la primera
en una segunda empresa y ver que aparece sin que haga nada.

**Acceptance Scenarios**:

1. **Given** una persona vinculada a una sola empresa, **When** ingresa, **Then** llega al inicio de esa empresa sin elegir nada.
2. **Given** una persona vinculada a dos o más, **When** ingresa, **Then** elige con cuál trabajar, con la última que usó de primera.
3. **Given** una cuenta con vínculo en la empresa A, **When** la empresa B registra a esa misma persona como asociada activa, **Then**
   B aparece en su lista en máximo 15 minutos, sin registro ni clave nuevos.
4. **Given** una persona trabajando en la empresa A, **When** cambia a la B, **Then** ve la marca, las opciones y los datos de B y nada
   de A.
5. **Given** un asociado que se retira de la empresa A, **When** el ERP lo inhabilita, **Then** deja de ver A desde la siguiente
   consulta y conserva su cuenta, su zona personal y las demás empresas.
6. **Given** una persona con cuenta y sin ninguna empresa, **When** ingresa, **Then** llega a la zona personal, no a un mensaje de
   error.

---

### User Story 2 - Cada empresa con sus opciones (Priority: P1)

La plataforma decide qué opciones tiene disponibles cada empresa; la empresa enciende las que quiere, les pone orden y nombre, y sus
asociados ven sólo ésas.

**Why this priority**: es lo que hace el producto configurable y vendible a más de un cliente. Sin esto, cada módulo nuevo les
aparecería a todos.

**Independent Test**: con dos empresas, encender «Votaciones» en una y no en la otra, y comprobar en la app y por dirección directa
que sólo la primera la ofrece.

**Acceptance Scenarios**:

1. **Given** una opción que la plataforma no puso a disposición de la empresa, **When** el administrador abre la configuración,
   **Then** la ve como «no disponible en tu plan» y no puede encenderla.
2. **Given** una opción encendida, **When** el asociado abre la app, **Then** la ve con el nombre, el orden y la ubicación que la
   empresa eligió.
3. **Given** una opción apagada, **When** alguien escribe su dirección o la llama por fuera de la pantalla, **Then** el sistema la
   rechaza; no basta con esconderla.
4. **Given** un cambio en las opciones, **When** pasan máximo 15 minutos, **Then** los asociados lo ven sin actualizar la app desde
   la tienda.
5. **Given** una empresa que quiere enlazar su página o un formulario propio, **When** crea una opción de tipo enlace o página
   informativa, **Then** aparece en el menú sin publicar una versión nueva.
6. **Given** una empresa que no ha configurado nada, **When** enciende la app, **Then** queda con las opciones que ya da el canal hoy.

---

### User Story 3 - Zona pública y registro gratuito (Priority: P1)

Quien descarga la app sin ser asociado ve algo útil: campañas, información y «Mis finanzas». Con su correo y una clave crea una cuenta
gratuita. Si después resulta ser asociado de una empresa, activa el vínculo en esa misma cuenta.

**Why this priority**: abre la app al público y es requisito de «Mis finanzas».

**Independent Test**: instalar la app sin ser asociado, registrarse, usar la zona personal, y luego activar un vínculo con una empresa
de prueba sin perder nada.

**Acceptance Scenarios**:

1. **Given** alguien sin ingresar, **When** abre la app, **Then** ve las opciones y campañas públicas y cómo ingresar o registrarse.
2. **Given** alguien sin ingresar que toca «Mis finanzas», **When** la abre, **Then** ve de qué se trata y puede registrarse o
   ingresar; al terminar llega a «Mis finanzas».
3. **Given** un correo sin cuenta, **When** la persona se registra, **Then** confirma el correo con un código, crea su clave, acepta los
   textos de la plataforma y queda adentro. No se le pide documento.
4. **Given** un correo que ya tiene cuenta, **When** alguien intenta registrarlo, **Then** la pantalla responde igual que con uno
   nuevo y el dueño del correo recibe el aviso de que ya tiene cuenta.
5. **Given** una cuenta personal, **When** la persona activa su vínculo con documento y el código que llega **al contacto que la
   empresa tiene de ella**, **Then** la misma cuenta queda vinculada y conserva sus finanzas.
6. **Given** una cuenta personal, **When** escribe el documento de otra persona, **Then** no obtiene acceso ni se entera de si esa
   persona existe en alguna empresa.
7. **Given** una persona que ya tenía cuenta por su documento y además creó una personal, **When** demuestra que ambas son suyas
   ingresando en las dos, **Then** puede unirlas y sus finanzas pasan a la del documento.
8. **Given** una persona que quiere irse, **When** pide eliminar su cuenta desde la app, **Then** pierde el acceso de inmediato y sus
   datos personales y finanzas se suprimen en el plazo publicado; los soportes de pagos se conservan por ley y se le dice.

---

### User Story 4 - Mis finanzas (Priority: P2)

La persona anota ingresos y gastos en segundos, los reparte por categorías y cuentas, pone presupuestos, programa los que se repiten y
ve en una gráfica en qué se le va el dinero.

**Why this priority**: es el gancho para quien no es asociado y la función más usada de la app de ejemplo.

**Independent Test**: con una cuenta sin empresa, registrar movimientos de un mes, un presupuesto y un recurrente, y comparar los
totales con una suma a mano.

**Acceptance Scenarios**:

1. **Given** una cuenta nueva, **When** abre «Mis finanzas», **Then** encuentra una cuenta «Efectivo» y categorías listas para usar.
2. **Given** el tablero, **When** toca «+» o «−», **Then** registra un movimiento con valor y categoría en máximo cuatro toques
   después de escribir el valor.
3. **Given** movimientos del período, **When** mira el tablero, **Then** ve ingresos, gastos, balance y la gráfica por categoría, y se
   mueve entre día, semana, mes, año, todo o un rango.
4. **Given** dos cuentas propias, **When** pasa dinero de una a otra, **Then** cambian los dos saldos y no cuenta como ingreso ni gasto.
5. **Given** un presupuesto con aviso al 80 %, **When** el gasto lo alcanza, **Then** recibe un aviso, una sola vez por período.
6. **Given** un movimiento que se repite el día 31, **When** el mes tiene 30 días o menos, **Then** se registra el último día del mes y
   el siguiente vuelve al 31.
7. **Given** una persona vinculada a una empresa, **When** la empresa consulta lo que sea de ella, **Then** nunca ve sus finanzas ni
   que las usa.
8. **Given** sus movimientos, **When** pide exportarlos, **Then** obtiene un archivo de hoja de cálculo con el rango elegido.

---

### User Story 5 - Campañas (Priority: P2)

La plataforma pauta campañas en la zona pública y dentro de las empresas que elija; cada empresa, si tiene la opción, pauta las suyas
para sus asociados.

**Why this priority**: es el medio de promoción del dueño y no depende de otros módulos.

**Independent Test**: publicar una campaña pública, una para una sola empresa y una de la empresa, y revisar quién ve cuál y cuándo
deja de verse.

**Acceptance Scenarios**:

1. **Given** una campaña pública vigente, **When** alguien abre la app sin ingresar, **Then** la ve en la ubicación elegida.
2. **Given** una campaña de la plataforma dirigida a las empresas A y B, **When** ingresa un asociado de C, **Then** no la ve.
3. **Given** una campaña de la empresa A, **When** la misma persona trabaja en B o en la zona personal, **Then** no la ve.
4. **Given** una campaña emergente, **When** la persona la cierra, **Then** no vuelve a salirle.
5. **Given** la fecha final, **When** se cumple, **Then** deja de verse sin que nadie haga nada.
6. **Given** una campaña con botón, **When** la persona lo toca, **Then** llega a la opción de la app o a la página web configurada, y
   si es una página externa la app lo avisa.
7. **Given** una campaña en curso, **When** su autor consulta los resultados, **Then** ve cuántas veces se mostró y cuántas se tocó,
   sin nombres de personas.
8. **Given** una campaña inconveniente de una empresa, **When** la plataforma la suspende con motivo, **Then** deja de verse y la
   empresa ve el motivo.

---

### User Story 6 - Noticias, convenios, auxilios y promociones (Priority: P2)

La empresa publica sus contenidos con imagen y vigencia, y el asociado los consulta en listas claras.

**Why this priority**: es lo que la empresa necesita para comunicarse sin depender de otros medios.

**Independent Test**: publicar un contenido de cada tipo, verlo como asociado, vencerlo y comprobar que sale de la lista.

**Acceptance Scenarios**:

1. **Given** una noticia publicada, **When** el asociado abre «Noticias», **Then** la ve con imagen, título y fecha, de la más
   reciente a la más antigua.
2. **Given** un convenio, **When** lo abre, **Then** ve beneficio, condiciones, cobertura, vigencia y contacto.
3. **Given** un auxilio, **When** lo abre, **Then** ve en qué consiste, condiciones y valor.
4. **Given** un contenido en borrador o vencido, **When** el asociado mira la lista, **Then** no aparece.
5. **Given** un contenido marcado para avisar, **When** se publica, **Then** los asociados que aceptan avisos reciben uno.
6. **Given** que la empresa no publicó nada, **When** el asociado abre la opción, **Then** lee que todavía no hay contenidos, no un
   error.

---

### User Story 7 - Pagar con el medio que ofrece mi empresa (Priority: P1)

Cada empresa decide qué medios acepta y por cuál pasarela; el asociado ve sólo ésos y paga igual en todos.

**Why this priority**: el pago es el servicio principal de la primera empresa, y tenerlo atado a una sola pasarela limita la venta.

**Independent Test**: con dos empresas en pasarelas distintas, pagar una cuota en cada una y ver el recibo en el ERP de cada cual.

**Acceptance Scenarios**:

1. **Given** una empresa con PSE y tarjeta, **When** el asociado va a pagar, **Then** ve los dos medios; en una que sólo tiene PSE, ve
   uno.
2. **Given** una empresa que usa otra pasarela, **When** el asociado paga, **Then** el recorrido y el resultado son los mismos y el
   dinero llega a la cuenta de esa empresa.
3. **Given** una empresa con Bre-B o código QR, **When** el asociado elige ese medio, **Then** ve el código o la llave con el valor
   exacto, paga desde su banco y la app confirma sola cuando el dinero llega.
4. **Given** un pago aprobado por cualquier medio, **When** llega el aviso, **Then** se aplica una sola vez, aunque el aviso llegue
   repetido.
5. **Given** un medio que no admite devolución por la pasarela, **When** un funcionario reversa el pago, **Then** la devolución sale
   por Tesorería, como hoy.
6. **Given** una empresa que cambia de pasarela, **When** hay pagos pendientes en la anterior, **Then** se terminan de resolver en la
   anterior.

---

### User Story 8 - Pagar en caja con un código (Priority: P2)

Quien prefiere pagar en efectivo arma el pago en la app, muestra un código y el cajero lo lee: no hay que buscar a la persona ni
preguntarle qué paga.

**Why this priority**: agiliza la caja de la primera empresa y no depende de terceros.

**Independent Test**: armar un pago en la app, leer el código en Recaudo, cobrar y ver el recibo en la app.

**Acceptance Scenarios**:

1. **Given** una selección de conceptos, **When** la persona elige «Pagar en caja», **Then** ve un código para leer y uno corto para
   dictar, con su vencimiento.
2. **Given** un código vigente, **When** el cajero lo lee, **Then** se abre el recibo con esa persona y esos conceptos, **con los
   valores del momento**, y si cambiaron se lo dice.
3. **Given** el recibo abierto, **When** el cajero recibe el dinero y confirma, **Then** queda un recibo de caja normal y la app
   muestra el pago con su comprobante.
4. **Given** un código usado, vencido, anulado o de otra empresa, **When** el cajero lo lee, **Then** ve cuál de esos casos es y no se
   abre ningún recibo.

---

### User Story 9 - Votaciones (Priority: P3)

La empresa convoca una votación, define quién puede votar y los asociados votan una sola vez desde la app; el resultado se publica al
cierre.

**Why this priority**: da valor en asambleas, que son de fecha conocida; no bloquea la operación diaria.

**Independent Test**: una votación secreta y una abierta con un censo de prueba, votar, intentar votar dos veces, cerrar, escrutar y
comparar con el conteo a mano.

**Acceptance Scenarios**:

1. **Given** una votación abierta y una persona del censo, **When** entra a «Votaciones», **Then** la ve, responde la papeleta y recibe
   un comprobante de que votó.
2. **Given** alguien que ya votó, **When** lo intenta otra vez, desde cualquier equipo, **Then** no puede y ve su comprobante.
3. **Given** una votación secreta, **When** cualquiera consulta, incluido el administrador, **Then** no puede saber qué votó nadie, ni
   ve conteos antes del escrutinio.
4. **Given** alguien que no está en el censo o está inhábil, **When** abre la votación, **Then** ve por qué no puede votar.
5. **Given** la hora de cierre, **When** se cumple, **Then** la votación se cierra sola y no recibe más votos.
6. **Given** una votación cerrada, **When** se escruta, **Then** el resultado muestra votos por opción, participación, si hubo quórum y
   un sello que permite comprobar que no se alteró.
7. **Given** una votación con votos, **When** alguien intenta cambiar la papeleta, el censo en bloque o el secreto, **Then** no puede.

---

### User Story 10 - Eventos con pase (Priority: P3)

La empresa publica un evento con cupos; el asociado se inscribe con sus acompañantes y recibe un pase con código QR.

**Why this priority**: como las votaciones, es de uso por temporada.

**Independent Test**: publicar un evento con cupo de tres, inscribir a dos personas que quieren dos puestos cada una y ver que el
segundo no pasa del cupo.

**Acceptance Scenarios**:

1. **Given** un evento con inscripciones abiertas, **When** el asociado se inscribe, **Then** llena los datos que la empresa pidió,
   agrega los acompañantes permitidos y recibe su pase.
2. **Given** el último cupo, **When** dos personas lo piden a la vez, **Then** una lo obtiene y la otra ve que se agotó.
3. **Given** una inscripción, **When** la cancela dentro del plazo, **Then** el cupo vuelve a estar disponible y el pase deja de servir.
4. **Given** un pase, **When** lo abre sin señal, **Then** lo ve, porque quedó guardado en el equipo.
5. **Given** un evento cancelado, **When** la empresa lo cancela, **Then** los inscritos reciben el aviso.

---

### User Story 11 - La puerta del evento, incluso sin señal (Priority: P3)

La empresa designa a los encargados de la puerta; con la misma app leen los pases y saben al instante si la persona entra, con o sin
internet.

**Why this priority**: completa los eventos; depende de la historia 10.

**Independent Test**: preparar dos equipos, ponerlos en modo avión, leer el mismo pase en los dos, reconectar y revisar que el
duplicado queda señalado.

**Acceptance Scenarios**:

1. **Given** una persona designada para la puerta de un evento, **When** ingresa, **Then** ve la opción «Puerta» sólo para ese evento;
   nadie más la ve.
2. **Given** un equipo preparado con la lista del evento, **When** no hay señal, **Then** lee pases y decide igual.
3. **Given** un pase falso, alterado, anulado, reemplazado, de otro evento o ya usado, **When** se lee, **Then** lo rechaza y dice cuál
   de esos casos es.
4. **Given** lecturas hechas sin señal, **When** vuelve la conexión, **Then** se envían solas, sin duplicarse, y un pase leído en dos
   puertas queda señalado.
5. **Given** un asistente sin teléfono, **When** el encargado lo busca por nombre o documento, **Then** puede registrar su entrada.
6. **Given** el final del evento, **When** pasa el plazo de conservación, **Then** la lista de asistentes se borra de los equipos.

---

### User Story 12 - La misma app en el teléfono y en la web (Priority: P1)

La persona usa las mismas funciones en el navegador, instalando la web en su equipo, o en la app de la tienda.

**Why this priority**: es condición del dueño y evita mantener dos productos.

**Independent Test**: recorrer las historias 1 a 11 en un navegador de computador, en la web instalada en un teléfono y en la app.

**Acceptance Scenarios**:

1. **Given** cualquier opción, **When** se abre en la web o en la app, **Then** hace lo mismo y se ve igual, salvo lo que sólo el
   teléfono puede dar (biometría y avisos de la tienda).
2. **Given** la web, **When** la persona la instala, **Then** queda con su ícono, abre a pantalla completa y muestra algo útil sin
   señal.
3. **Given** una versión nueva de la web, **When** la persona la tiene abierta, **Then** se le ofrece actualizar sin perder lo que
   hace.

### Edge Cases

- **La persona cambia de documento** (de tarjeta de identidad a cédula): el vínculo sigue a la persona del ERP y la cuenta no se
  duplica; mientras la 021 no lo resuelva, se atiende por soporte.
- **Dos personas comparten un correo** (hoy ocurre entre asociados): el correo sólo sirve para ingresar en una cuenta; las demás
  siguen ingresando con su documento.
- **La empresa apaga la app completa**: sus asociados dejan de verla; quien no tiene otra queda en la zona personal.
- **La plataforma retira una opción a una empresa con datos** (una votación abierta, inscritos en un evento): se le avisa qué hay en
  curso antes de confirmar; los datos se conservan.
- **El ERP de la empresa no responde**: la zona pública y la personal siguen funcionando; la de la empresa lo dice y no muestra cifras
  viejas.
- **Campaña que apunta a una opción apagada**: no se muestra a esas empresas, y a su autor se le dice.
- **Pago por Bre-B o QR con valor distinto** al del código: se recibe, no se rechaza, y sigue la regla de excedentes y faltantes de la
  empresa.
- **Dinero que llega después de vencer el código**: se concilia y se aplica como hoy un pago aprobado tarde.
- **El asociado paga en línea y en caja lo mismo**: el código de caja se anula solo cuando el concepto se paga por otro medio; si los
  dos alcanzan a entrar, el segundo sigue la regla de excedentes.
- **Persona retirada de la empresa después de votar**: su voto cuenta; el censo queda como estaba al abrir.
- **Reloj del equipo de la puerta mal puesto**: la app lo detecta al preparar el equipo y avisa.
- **Menor de edad**: el registro gratuito es para mayores de 18 años; un asociado menor usa el vínculo de su empresa según la 021.

## Requirements *(mandatory)*

### Functional Requirements

#### Cuenta, vínculos y zonas

- **FR-001**: Una persona MUST tener una sola cuenta para todas sus empresas y para la zona personal.
- **FR-002**: Los vínculos MUST alimentarse solos desde el ERP de cada empresa, según su política de habilitación, sin que la persona
  ni un funcionario hagan nada en la app; un vínculo nuevo o retirado MUST reflejarse en máximo 15 minutos.
- **FR-003**: Con un vínculo, el ingreso MUST llevar directo a esa empresa; con varios, MUST pedir elegir y ofrecer de primera la
  última usada; sin ninguno, MUST llevar a la zona personal.
- **FR-004**: Cambiar de empresa MUST ser posible sin ingresar de nuevo y MUST descartar lo que se veía de la anterior.
- **FR-005**: El registro gratuito MUST pedir nombre, correo, clave, declaración de mayoría de edad y aceptación de los textos legales
  de la plataforma, y MUST confirmar el correo con un código. MUST NOT pedir documento.
- **FR-006**: El registro, el ingreso y la recuperación MUST responder igual exista o no la cuenta.
- **FR-007**: Un documento MUST quedar ligado a una cuenta sólo después de verificar el código enviado al contacto que **la empresa**
  tiene de esa persona; lo que la persona escriba sobre sí misma MUST NOT dar acceso a nada.
- **FR-008**: Una cuenta personal MUST poder activar vínculos conservando sus finanzas; dos cuentas de la misma persona MUST poder
  unirse sólo si demuestra el control de ambas.
- **FR-009**: Una cuenta MUST poder ingresar con su documento o con su correo confirmado; un correo MUST servir para ingresar en una
  sola cuenta.
- **FR-010**: La zona de la empresa MUST conservar las reglas de sesión de la 021. La zona personal MUST poder quedar abierta más
  tiempo en un equipo de confianza (por defecto 30 días), protegida con biometría cuando el equipo la tenga; pasar de la personal a la
  de la empresa MUST exigir un ingreso vigente según la 021.
- **FR-011**: La persona MUST poder eliminar su cuenta desde la app y desde la web: el acceso termina de inmediato y los datos
  personales y las finanzas se suprimen en máximo 30 días; se conserva sólo lo que la ley obliga (soportes de pagos y su auditoría).
- **FR-012**: Ninguna empresa MUST poder saber si una persona tiene cuenta personal, si usa «Mis finanzas» ni con qué otras empresas
  está vinculada.

#### Opciones por empresa

- **FR-013**: MUST existir un catálogo de opciones de la plataforma; cada opción dice su zona (pública, personal o de la empresa), su
  nombre, su ícono y sus requisitos.
- **FR-014**: La plataforma MUST decidir qué opciones están disponibles para cada empresa; la empresa MUST poder encender, apagar,
  ordenar y renombrar las disponibles, y elegir hasta cuatro para la barra de accesos rápidos.
- **FR-015**: Una opción apagada o no disponible MUST rechazarse también cuando se pide por fuera de la pantalla.
- **FR-016**: Una opción cuyos requisitos no se cumplen (p. ej. pagar sin un destino de pago configurado) MUST NOT mostrarse al
  asociado, y la configuración MUST decir qué falta.
- **FR-017**: La plataforma y la empresa MUST poder agregar opciones de tipo **enlace** y **página informativa** sin publicar una
  versión nueva de la app. Los enlaces MUST ser seguros (https) y anunciar que se sale de la app.
- **FR-018**: La plataforma MUST decidir qué opciones aparecen en la zona pública y en la personal, y su orden.
- **FR-019**: Los cambios de opciones MUST verse en la app en máximo 15 minutos y quedar en la auditoría con quién, cuándo, antes y
  después.
- **FR-020**: Una versión de la app que no conozca una opción MUST ignorarla sin fallar.
- **FR-021**: Al activarse esta feature, cada empresa que ya usa el canal MUST conservar las opciones que tenía.

#### Mis finanzas

- **FR-022**: La persona MUST poder registrar, corregir y eliminar ingresos, gastos y traslados entre sus cuentas, con fecha, valor,
  categoría, cuenta y nota.
- **FR-023**: MUST poder administrar sus cuentas (efectivo, banco, tarjeta, ahorro, otra) con saldo inicial, y decidir cuáles suman en
  el balance.
- **FR-024**: MUST tener categorías iniciales y poder crear, cambiar y archivar las suyas, con íconos y colores de una lista cerrada.
- **FR-025**: El tablero MUST mostrar ingresos, gastos, balance, reparto por categoría y últimos movimientos por día, semana, mes, año,
  todo o rango; las mismas exclusiones MUST aplicar a todas las cifras del tablero.
- **FR-026**: MUST poder definir presupuestos por categoría o totales, semanales, quincenales, mensuales o anuales, con aviso al llegar
  a un porcentaje; un aviso por presupuesto y período.
- **FR-027**: MUST poder programar movimientos que se repiten, que se registren solos o sólo avisen; un día inexistente en el mes MUST
  pasar al último día de ese mes sin mover los siguientes.
- **FR-028**: MUST poder exportar sus movimientos a hoja de cálculo.
- **FR-029**: Los datos de «Mis finanzas» MUST ser sólo de la persona: ninguna empresa los ve, y la plataforma MUST NOT usarlos para
  dirigir campañas.
- **FR-030**: «Mis finanzas» MUST funcionar igual para quien tiene empresa y para quien no, y no depender del ERP.

#### Campañas

- **FR-031**: Una campaña MUST tener título, texto, imagen, ubicación (inicio público, inicio personal, inicio de la empresa o aviso
  emergente), vigencia, prioridad y, si se quiere, un botón hacia una opción de la app o una página segura.
- **FR-032**: La plataforma MUST poder dirigir una campaña a la zona pública, a la personal, a todas las empresas o a las que elija.
- **FR-033**: Una empresa con la opción encendida MUST poder publicar campañas sólo para sus asociados y sólo dentro de su zona.
- **FR-034**: Cuando compitan por una ubicación, MUST mostrarse por prioridad y luego por fecha, con un máximo de cinco por ubicación
  (configurable por la plataforma); una emergente por ingreso.
- **FR-035**: Una emergente cerrada MUST NOT volver a mostrarse a esa persona; sin ingresar, en ese equipo.
- **FR-036**: El autor MUST ver cuántas veces se mostró y se tocó cada campaña, sin identificar personas.
- **FR-037**: La plataforma MUST poder suspender una campaña de una empresa con motivo visible para ella.
- **FR-038**: Una campaña que enlace a una opción apagada en una empresa MUST NOT mostrarse en esa empresa.

#### Contenidos

- **FR-039**: La empresa MUST poder publicar noticias, convenios, auxilios y promociones; cada tipo es una opción que se enciende por
  separado.
- **FR-040**: Todo contenido MUST tener título, texto, imagen opcional, vigencia y estado (borrador, publicado, retirado). Los convenios
  suman beneficio, condiciones, cobertura y contacto; los auxilios, condiciones y valor.
- **FR-041**: El asociado MUST ver sólo lo publicado y vigente de la empresa elegida, de lo más reciente a lo más antiguo.
- **FR-042**: La empresa MUST poder avisar a sus asociados al publicar, respetando las preferencias de avisos de cada uno.
- **FR-043**: Los textos con formato MUST limpiarse de todo lo que pueda ejecutar código, tanto al guardar como al mostrar.

#### Medios de pago por empresa

- **FR-044**: Cada empresa MUST poder elegir, por destino de pago, la pasarela y los medios que ofrece: PSE, tarjeta, Bre-B o código QR.
- **FR-045**: El sistema MUST admitir más de una pasarela a la vez; agregar otra MUST NOT cambiar el recorrido del asociado ni la forma
  en que el ERP aplica, concilia o reversa.
- **FR-046**: Un pago MUST quedar atado a la pasarela con que se creó hasta que se resuelva, aunque la empresa cambie de pasarela.
- **FR-047**: En Bre-B o QR, el canal MUST mostrar el código o la llave con el valor exacto y la referencia, y confirmar sin que la
  persona suba comprobantes; un pago sin confirmación automática MUST NOT darse por aprobado.
- **FR-048**: Todo pago aprobado por cualquier medio MUST seguir las reglas de la 021: se aplica una sola vez, nunca se rechaza y se
  concilia a diario.
- **FR-049**: La devolución MUST usar la pasarela si el medio la admite y si no, Tesorería.
- **FR-050**: Las credenciales de cada pasarela MUST guardarse cifradas, por empresa, y nunca mostrarse completas.

#### Pago en caja con código

- **FR-051**: El asociado MUST poder generar un código de caja con los conceptos elegidos, legible por cámara o lector y dictable, con
  vencimiento (por defecto, el final del mismo día; configurable por empresa).
- **FR-052**: El código MUST servir una vez, sólo en la empresa que lo emitió, y MUST NOT llevar datos personales ni valores.
- **FR-053**: Al leerlo, Recaudo MUST abrir el recibo con la persona y los conceptos, con los valores del momento; el cajero MUST poder
  ajustarlos con las reglas de caja de siempre.
- **FR-054**: El recibo MUST ser un recibo de caja normal, y la app MUST mostrarlo como pagado con su comprobante.
- **FR-055**: Un código MUST anularse solo cuando venza o cuando sus conceptos se paguen por otro medio, y la persona MUST poder
  anularlo.

#### Votaciones

- **FR-056**: La empresa MUST poder crear votaciones con preguntas de una o varias opciones, mínimo y máximo de selecciones, voto en
  blanco, ventana de fechas, secreto o no, quórum y visibilidad del resultado.
- **FR-057**: El censo MUST tomarse de los asociados activos de la empresa a una fecha de corte, con ajuste de hábiles e inhábiles a mano
  o por archivo, y quedar congelado al abrir; después sólo se admiten altas individuales con motivo.
- **FR-058**: Cada persona del censo MUST poder votar una sola vez, garantizado aunque lo intente a la vez desde varios equipos.
- **FR-059**: En una votación secreta MUST ser imposible relacionar persona y voto, también para quien tenga acceso a los datos: el voto
  no guarda quién, ni cuándo, ni un orden que permita deducirlo.
- **FR-060**: En una votación secreta MUST NOT haber conteos parciales para nadie antes del escrutinio, y el desglose MUST callarse si
  los votos son tan pocos que lo revelarían.
- **FR-061**: La votación MUST cerrarse sola al llegar su fecha; una escrutada MUST NOT reabrirse; una con votos MUST NOT cambiar de
  papeleta ni de secreto.
- **FR-062**: El resultado MUST incluir votos por opción, participación, quórum y un sello de integridad, y exportarse como acta.
- **FR-063**: La persona MUST recibir un comprobante de que votó; en una secreta, sin decir qué votó.

#### Eventos y puerta

- **FR-064**: La empresa MUST poder crear eventos con lugar, fechas, imagen, cupo, ventana de inscripción, acompañantes por asociado y
  datos adicionales a pedir.
- **FR-065**: Los inscritos MUST NOT superar el cupo aunque se inscriban a la vez.
- **FR-066**: Cada inscripción MUST dar un pase con código QR firmado que no se pueda falsificar, individual por asistente o uno por
  grupo según el evento, visible sin señal en el equipo donde se abrió.
- **FR-067**: Un pase anulado o reemplazado MUST dejar de servir.
- **FR-068**: La empresa MUST designar por evento a los encargados de la puerta, que son personas con cuenta; ese permiso MUST NOT
  darles nada más de la administración.
- **FR-069**: Un equipo registrado para la puerta MUST poder decidir sin señal con la lista del evento descargada, que lleva sólo lo
  necesario, y enviar después lo registrado sin duplicar.
- **FR-070**: Un pase leído en dos equipos sin señal MUST quedar señalado al sincronizar.
- **FR-071**: La lista de asistentes MUST borrarse de los equipos al terminar el evento y el plazo de conservación (por defecto 3 días).
- **FR-072**: La empresa MUST ver inscritos, asistentes y entradas, y exportarlos.

#### Móvil, web y marca

- **FR-073**: La app y la web MUST salir de la misma base de código y ofrecer las mismas opciones; la web MUST poder instalarse.
- **FR-074**: Sin empresa elegida, la app MUST mostrar la marca de la plataforma (Cuenta365); con una empresa, el nombre, el logo y los
  colores de la empresa, con contraste legible aunque el color elegido no lo tenga.
- **FR-075**: Ningún texto, color, contacto, opción ni medio de pago propio de una empresa MUST estar escrito en el código.
- **FR-076**: Sin señal, la app MUST abrir y decirlo; MUST NOT mostrar cifras de una empresa guardadas de antes.

#### Administración, permisos y auditoría

- **FR-077**: Lo de cada empresa MUST administrarse desde el ERP de esa empresa, con permisos separados por tema (opciones, campañas,
  contenidos, votaciones, eventos, pagos).
- **FR-078**: Lo de la plataforma (catálogo, disponibilidad por empresa, zona pública, campañas generales, textos legales) MUST
  administrarlo sólo la cuenta maestra.
- **FR-079**: Toda creación, cambio, publicación, suspensión y consulta de resultados MUST quedar auditada; los votos secretos se
  auditan sólo como participación.
- **FR-080**: Todo valor por defecto de esta especificación MUST poder cambiarse por empresa o por plataforma, según de quién sea.

### Enmiendas a la 021

| Regla de la 021 | Cambio |
|---|---|
| FR-015: la cuenta es única por documento | Sigue siéndolo para quien tiene documento comprobado; se admite además la cuenta sin documento (registro gratuito). |
| FR-020: los textos legales son de la empresa | La cuenta personal acepta los de la **plataforma**, que pasa a ser responsable de esos datos; los de cada empresa siguen para su zona. |
| FR-025: sin empresas, el canal lo dice y ofrece salir | Sin empresas se entra a la zona personal. |
| FR-027: sesión de 5 minutos | Sigue igual en la zona de la empresa; la personal tiene la suya (FR-010). |
| Fuera de alcance: cerrar la cuenta desde el canal | Entra en el alcance (FR-011): quien puede registrarse tiene que poder irse, y las tiendas lo exigen. |
| D12: medios PSE y tarjeta | Se suman Bre-B o QR y el pago en caja. Sigue sin guardarse ninguna tarjeta. |
| Regla 4 del canal: no guarda saldos ni movimientos | Se refiere a los de las empresas y sigue vigente; las finanzas que anota la persona son suyas y viven en su cuenta. |

### Key Entities

- **Cuenta**: la persona en la app; nombre, correo confirmado, documento comprobado (si lo hay), textos aceptados, estado.
- **Vínculo**: cuenta y empresa, con su estado y su última vez de uso. Lo gobierna el ERP de la empresa.
- **Opción del catálogo**: zona, tipo (función, enlace, página), nombre, ícono, requisitos.
- **Opción de la empresa**: disponible o no (plataforma); encendida, orden, nombre propio y acceso rápido (empresa).
- **Cuenta de dinero, categoría, movimiento, presupuesto y recurrente**: lo de «Mis finanzas»; pertenecen a una cuenta de persona.
- **Campaña**: autor (plataforma o empresa), destinatarios, ubicación, vigencia, prioridad, estado y conteos.
- **Contenido**: tipo, textos, imagen, vigencia, estado; pertenece a una empresa.
- **Destino de pago**: suma la pasarela y los medios que ofrece.
- **Código de caja**: persona, conceptos, vencimiento, estado y recibo que lo usó.
- **Votación, pregunta, opción, censo, participación, voto y resultado**: el voto secreto no guarda relación con la participación.
- **Evento, campo adicional, inscripción, asistente, pase, encargado de puerta, equipo y entrada**.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Una persona con una sola empresa llega a sus productos en máximo 10 segundos después de ingresar, sin elegir nada.
- **SC-002**: El 100 % de los asociados activos de una empresa con la política automática aparecen vinculados sin intervención, y un
  asociado nuevo en máximo 15 minutos.
- **SC-003**: Poner en marcha una empresa nueva, con marca, opciones y un medio de pago, toma menos de 2 horas de configuración y
  ninguna versión nueva de la app.
- **SC-004**: En pruebas con dos empresas, ninguna opción apagada se puede usar por ningún camino y ningún dato de una se ve en la otra.
- **SC-005**: El registro gratuito se completa en menos de 2 minutos en 9 de cada 10 intentos de prueba.
- **SC-006**: Registrar un gasto toma menos de 15 segundos, y los totales del tablero coinciden al peso con una suma hecha a mano.
- **SC-007**: Una campaña o un contenido publicado se ve en máximo 15 minutos y deja de verse en máximo 15 minutos después de vencer.
- **SC-008**: El mismo recorrido de pago funciona con al menos dos pasarelas (una puede ser la simulada mientras se escoge la segunda) y con el código de caja, con cero pagos aplicados dos veces
  y cero pagos aprobados sin aplicar o sin quedar en revisión.
- **SC-009**: Cobrar con código de caja toma menos de la mitad del tiempo que buscar a la persona y armar el recibo a mano.
- **SC-010**: En una votación secreta de prueba, un revisor con acceso completo a los datos no logra relacionar ningún voto con su autor.
- **SC-011**: La puerta decide en menos de 2 segundos por pase, sin señal, y al reconectar no se pierde ni se duplica ninguna entrada.
- **SC-012**: Las historias 1 a 11 se completan igual en navegador, web instalada y app.

## Entregas

Todas forman la primera salida para la primera cooperativa. Se construyen y se prueban en este orden, porque cada una deja algo que
las siguientes usan.

| Entrega | Contenido | Historias |
|---|---|---|
| **M1 · Base configurable** | Catálogo de opciones por empresa, menú y accesos rápidos, zona pública, nombre y marca Cuenta365 en la app y la web | US1, US2, US12 |
| **M2 · Cuenta personal y Mis finanzas** | Registro gratuito, unión y eliminación de cuentas, «Mis finanzas» completo | US3, US4 |
| **M3 · Contenidos y campañas** | Noticias, convenios, auxilios, promociones, campañas de la plataforma y de la empresa | US5, US6 |
| **M4 · Medios de pago** | Código de caja, tarjeta, varias pasarelas por empresa, Bre-B listo y apagado | US7, US8 |
| **M5 · Votaciones** | Convocatoria, censo, voto, escrutinio | US9 |
| **M6 · Eventos y puerta** | Eventos, inscripción, pase y puerta sin señal | US10, US11 |

## Assumptions

- **Dos niveles de decisión**: la plataforma pone a disposición y la empresa enciende. Permite vender módulos por separado.
- **Menú en vez de una app por cliente**: ninguna empresa tendrá app propia en las tiendas; todas usan Cuenta365 con su marca adentro.
  Las apps por cliente que ya existen, de otro producto, conviven y no se tocan.
- **Las empresas son clientes del ERP**. Conectar a quienes usan otro sistema contable no entra aquí.
- **Zona personal sin empresa**: por ahora «Mis finanzas», campañas y perfil; el catálogo permite sumar otras.
- **La validez legal de una votación** la da el estatuto de cada empresa; la app da los medios.
- **Pesos colombianos y español** en todo, incluidas las finanzas personales.
- **Las opciones nuevas con lógica propia** sí exigen una versión nueva; los enlaces y páginas informativas, no.
- **La marca, el dominio y el identificador** ya están decididos (Cuenta365); aplicarlos en dominio, tiendas y ambientes es un paso de
  despliegue con autorización aparte.

## Dependencias

- **Cierre de las pruebas de la 021** en el ambiente de calidad, que siguen en curso. Esta feature se construye aparte y no las toca.
- **Tarjeta**: que la pasarela actual active ese medio en el sitio de la empresa.
- **Segunda pasarela**: el dueño la escoge después; hasta entonces M4 deja la selección por destino y la prueba con la simulada.
- **Bre-B o QR**: un proveedor que avise solo cuando el dinero llega. Sin ese aviso el medio no se puede encender (FR-047).
- **Textos legales de la plataforma**: términos y política de datos propios de Cuenta365, porque IngenIA365 pasa a ser responsable de los
  datos de las cuentas gratuitas. Los redacta o revisa un abogado.
- **Constitución**: la regla de baja lógica convive con la supresión de datos personales a pedido del titular (FR-011); el plan debe
  decir cómo se cumplen las dos.

## Fuera de alcance

- Pauta pagada de terceros y su cobro.
- Leer movimientos de bancos o importarlos a «Mis finanzas».
- Registrar movimientos de «Mis finanzas» sin señal.
- Votación pública sin ingreso, poderes, delegados y transmisión de asambleas.
- Zonas y sillas numeradas, y venta de boletas.
- Formulario de vinculación de asociados en línea.
- Guardar tarjetas, débito automático y pagos por otra persona.
- Migrar a Cuenta365 los datos de las apps por cliente existentes.
