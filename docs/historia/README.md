# Historia de las features

Hasta el 2026-12-12 la guía raíz del repositorio (`CLAUDE.md`) llevaba, además de las reglas, la historia de cada feature: 173 KB que quien llegaba a
trabajar leía enteros, viniera a lo que viniera. La feature 036 (etapa 2) dejó la guía raíz en lo que hace falta siempre —principios, mapa de
carpetas, comandos y cómo se trabaja— y trajo aquí la historia, **sin cambiar el texto**, repartida por tema.

- Cada archivo conserva lo que decía la guía, con sus fechas y su estado de entonces («sin merge», «en develop»…). **Es historia**: para saber
  qué está hoy en cada ambiente, `docs/operaciones/estado-y-pendientes.md`.
- Lo único nuevo en cada archivo es el aviso del principio y los títulos.
- Las reglas que siguen vigentes («no se negocian») están dentro de cada tema. La guía raíz resume las que cruzan módulos y enlaza aquí.
- Que no se perdió nada lo comprueba un guion: `node tools/scripts/comprobar-historia-de-la-guia.mjs`.

## Qué hay en cada archivo

| Archivo | Qué trae |
|---|---|
| [plataforma.md](plataforma.md) | Ubicaciones del proyecto, la pila técnica, las migraciones consolidadas (`EsquemaBase`), una base de datos por cooperativa, los códigos de catálogo, el JSON de la API, el menú, los reportes, la arquitectura y cómo empezar. |
| [identidad-y-sesion.md](identidad-y-sesion.md) | Autenticación, identidad con documento (017), la sesión y su renovación, ventanas independientes, segundo factor, passkeys, política de métodos, recuperación por correo, el maestro, el pase de ingreso (027) y el llavero de cifrado. |
| [personas-y-roles.md](personas-y-roles.md) | La persona escrita en un solo sitio, el alta en un paso de empleados, asociados y vendedores (008 y 029) y el reingreso del asociado. |
| [contabilidad.md](contabilidad.md) | Contabilidad NIIF (009): el contrato de contabilización, consultas e informes, presupuesto, cierre y apertura, la carga de auxiliares, activos, impuestos y exógena. |
| [adjuntos.md](adjuntos.md) | Adjuntos (011): subida directa al almacén, enlaces firmados, la papelera, las reglas por dueño y las credenciales temporales. |
| [nomina.md](nomina.md) | Nómina: el motor de cálculo (005 y 006), prestaciones y liquidación definitiva (010 N1), PILA y procedimiento 2 (N2), dispersión bancaria (N4) y la cuenta contable por entidad. |
| [inventario-y-comercial.md](inventario-y-comercial.md) | Inventario comercial (012), la actualización masiva de productos (016), unidades, precios y campos de venta, el costo de venta al cierre y el informe diario de ventas. |
| [facturacion-electronica.md](facturacion-electronica.md) | El canal IngenIA Conecta (028) y la emisión electrónica asíncrona (023). |
| [recaudo-y-cajas.md](recaudo-y-cajas.md) | Caja única y conteo del efectivo, la caja común y el arqueo sencillo, los conceptos varios y sus descuentos (032), lo vencido y el anticipo en el mismo recibo, y el descuento por pago anticipado. |
| [tesoreria.md](tesoreria.md) | Tesorería con flujo claro (034): las cuatro etapas, el egreso directo y el reverso controlado. |
| [cartera.md](cartera.md) | Cartera financiera (013), causación por período (025), cargos masivos (026), notas de ajuste (035), recogida de créditos (028), la autorización general y el cambio de plazo, la solicitud radicada que se edita y los documentos para firma. |
| [captaciones.md](captaciones.md) | Captaciones y aportes (014) y las corridas masivas de aportes. |
| [transporte-y-conectores.md](transporte-y-conectores.md) | Transporte, servicios por vehículo, módulos habilitables por cooperativa y conectores externos (020). |
| [integraciones-de-entrada.md](integraciones-de-entrada.md) | Integraciones de entrada (033): la puerta de los sistemas externos, los dos tipos de registro y el aviso de vuelta. |
| [canal-digital.md](canal-digital.md) | El canal digital del asociado (021), el satélite de `canal/`. |
| [asistente.md](asistente.md) | El asistente integrado (041): qué construyó y las reglas que dejó. |
| [implantacion.md](implantacion.md) | El cotejo con cifras de referencia. |
| [interfaz.md](interfaz.md) | El sistema de diseño, el indicador de carga por zona y, ya escrito aquí, el estándar de interfaz de la feature 036 (la tabla única, las tres reglas y sus listas de pendientes). Lo vigente sobre la interfaz está en `src/Presentation/IngenIA365ERP.Shared/CLAUDE.md` y en [el manual del estándar](../manual/estandar-de-interfaz.md). |
| [totales-y-pruebas.md](totales-y-pruebas.md) | Las cifras del proyecto con el comando para medir cada una, y cómo están hechas las pruebas de integración. |

## Cómo se sigue escribiendo la historia

Una feature nueva **no** vuelve a engordar la guía raíz. Al cerrarla:

1. Su resumen —qué construyó, qué reglas dejó, qué migraciones trae y qué queda pendiente— va al archivo de su tema, bajo un título nuevo.
2. Si deja una regla que cruza módulos, una línea en «Reglas que cruzan módulos» de la guía raíz.
3. Si la regla sólo importa al trabajar en una carpeta, va en el `CLAUDE.md` de esa carpeta.
