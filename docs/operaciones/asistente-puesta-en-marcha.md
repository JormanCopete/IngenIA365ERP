# Asistente integrado: puesta en marcha (feature 041, entrega A1)

El asistente responde cómo se hace algo en el ERP y explica informes con los permisos de quien pregunta. **No escribe nada.** Nace apagado en
todas las cooperativas y, sin configurar el proveedor del modelo, no llama a nadie.

## Antes de encenderlo

1. **Revisión jurídica del texto de aceptación.** El que trae la versión es un borrador (`2026-12-borrador`, en `TextoDeAceptacion.cs`). Al
   aprobar el definitivo se cambia el texto y su versión.
2. **Cuenta del proveedor del modelo**, con un espacio de trabajo sólo para el ERP y un tope de gasto mensual puesto en su consola.
3. **La llave**, en el secreto del despliegue. Nunca en el repositorio, la base ni un chat.
4. **Las preguntas de prueba** con el modelo real: `tests/asistente/README.md`.

## Configuración del despliegue

| Clave (variable de entorno) | Qué hace |
|---|---|
| `Asistente:Proveedor` (`Asistente__Proveedor`) | `Claude` para el modelo real, `Simulado` para ensayar sin gastar. Vacío: el panel dice que no está disponible |
| `Asistente:LlaveDelProveedor` (`Asistente__LlaveDelProveedor`) | La llave. Va del secreto |
| `Asistente:TopeGlobalMensualUsd` (`Asistente__TopeGlobalMensualUsd`) | Lo máximo que gastan en el mes todas las cooperativas juntas, con punto decimal. Vacío: sólo rige el tope de la consola del proveedor |
| `Asistente:UrlInterna` (`Asistente__UrlInterna`) | Sólo si la API no se alcanza a sí misma por `http://localhost` y su puerto |

Las migraciones son aditivas. La salida del servidor hacia el proveedor del modelo tiene que estar permitida.

## Encender una cooperativa

1. En **Plataforma › Asistente**, registre la aceptación: quién la dio, su cargo y la fecha. Sin ella el módulo no se deja habilitar.
2. En la cooperativa, habilite el módulo **Asistente** (`AST`). Quedan creados sus permisos: usar, leer informes y administrar.
3. Asigne los permisos a los roles.
4. En **Administración › Asistente**, encienda **«Asistente encendido»**. Ahí también se fijan el nivel, el tope del mes, las preguntas al día, si
   se guarda el texto y por cuántos días.

## Comprobar en cada ambiente

- La respuesta aparece **poco a poco**. Si llega toda de una vez, un intermediario está juntando los eventos: no debe guardar en memoria
  `text/event-stream`.
- «Explícame este informe» en un balance de prueba nombra cifras que están en el balance.
- Un usuario sin permiso para un informe recibe que no tiene permiso.
- En **Auditoría** quedan la respuesta y la lectura, sin el texto de la pregunta.

## Apagarlo

De menos a más: el parámetro de la cooperativa, el módulo, o quitar `Asistente:Proveedor` para todas. No se pierde nada.

## Si algo falla

| Señal en los registros | Qué es |
|---|---|
| `[Asistente.SinTarifa]` | El modelo elegido no tiene tarifa vigente. Se registra en Plataforma › Asistente; mientras tanto no responde |
| `[Asistente.Lectura]` | Un informe no respondió a la llamada interna. Revise `Asistente:UrlInterna` |
| `[Asistente.UsoConcurrente]` | Dos respuestas a la vez. Se corrige solo |
