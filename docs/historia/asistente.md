# Asistente integrado (feature 041)

Entrega A1 (2026-12-22), sin unir ni desplegar. Plan y tareas: `specs/041-asistente-integrado/`. Puesta en marcha:
`docs/operaciones/asistente-puesta-en-marcha.md`.

## Qué construyó

- Un panel en la barra del ERP que responde «cómo se hace» con las guías del manual y explica el informe que está en pantalla.
- El módulo habilitable `AST`, sus permisos y los parámetros `Asistente.*`. Las páginas `/admin/asistente` y `/saas/asistente`.
- Las tablas `COR_Assistant*` y `ADM_Assistant*`, en una migración aditiva por base.

## Reglas que dejó

- **El asistente no escribe.** No tiene herramienta que guarde, apruebe ni pague.
- **Lee como el usuario**: por las rutas de la propia API, con su sesión, y sólo las de `CatalogoDeLecturasDelAsistente`.
- **Sólo `IngenIA365ERP.LanguageModels` conoce al proveedor del modelo.** Las pruebas nunca lo llaman.
- **El prefijo de las instrucciones es igual para todas las cooperativas**: nada variable entra en él, o se pierde la caché y sube el costo.
- **Lo que sale va enmascarado, siempre.** Una lectura nueva declara sus columnas de identidad.
- **El texto de las preguntas no va a la auditoría** ni lo ve el administrador.
- **Si cambia el manual, el menú o una receta marcada**, se corre `tools/scripts/generar-conocimiento.ps1` y se sube el archivo generado.
- **Una receta de `docs/manual/` entra al asistente** sólo con la marca `<!-- asistente: usuario-final | módulo | claves -->` al final, y sin nombres
  de cooperativas ni de personas.

Las vigila `ElAsistenteRespetaSusLimites` y `ElConocimientoDelAsistenteEstaAlDia`.
