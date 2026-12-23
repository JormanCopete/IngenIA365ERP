# Tareas — 041 Asistente integrado, entrega A1 (niveles 1 y 2)

**Entrada**: `spec.md`, `plan.md`, `research.md`. **Orden de construir**: dada por el dueño el 2026-12-22, sólo para la A1.
**Entrega**: un PR hacia `develop`, sin unir ni desplegar. El módulo nace apagado en todas las cooperativas.

## A1a — Guía

- [x] T001 Dominio: conversación, mensaje (sólo anexar), calificación, tarifa, ajustes, aceptación y uso; costo, topes, cifras y enmascarado puros.
- [x] T002 Migración aditiva en par (base de la cooperativa y administrativa) con la tarifa inicial del modelo.
- [x] T003 Módulo `AST`, permisos `Assistant.Use`, `Assistant.ReadData` y `Assistant.Admin`, y los siete parámetros `Asistente.*`.
- [x] T004 Puerto `IModeloDeLenguaje`, proyecto `IngenIA365ERP.LanguageModels` con el modelo real y el simulado.
- [x] T005 Conocimiento generado (`tools/scripts/generar-conocimiento.ps1`) desde el manual, el menú y las recetas marcadas, con su prueba.
- [x] T006 Orquestador: prefijo fijo con caché, bucle con tope de vueltas, enlaces verificados y fuentes.
- [x] T007 Rutas de `/api/assistant`, respuesta por eventos, historial, borrar y calificar.
- [x] T008 Panel, botón en la barra, sugerencias por pantalla, historial y «Detener».
- [x] T009 Páginas de la cooperativa (`/admin/asistente`) y de la plataforma (`/saas/asistente`); aceptación exigida para habilitar.
- [x] T010 Tarea diaria: vacía los textos vencidos y recalcula el uso.

## A1b — Explicar

- [x] T020 Lista cerrada de lecturas y ejecutor «como el usuario» por la propia API.
- [x] T021 La consulta de la pantalla se publica desde el cliente HTTP y el panel ofrece «Explícame este informe».
- [x] T022 Enmascarado siempre encendido, resumen de informes grandes y verificación de cifras.
- [x] T023 Auditoría de cada respuesta y de cada lectura, sin textos.

## Calidad

- [x] T030 Pruebas de dominio, aplicación, arquitectura y Shared; una prueba de punta a punta con el modelo simulado.
- [x] T031 Preguntas de prueba (`tests/asistente/`) y evaluador a pedido (`tools/scripts/evaluar-asistente.mjs`).
- [ ] T032 Preguntas del nivel 2 con cifras conocidas: piden una cooperativa de ejemplo con datos fijos.
- [ ] T033 Correr el evaluador con el modelo real y pasar el umbral (90 % y ninguna trampa). Pide la llave.

## Antes de encender (del dueño, A0)

- [ ] T040 Cuenta del proveedor del modelo, espacio de trabajo con tope de gasto y llave en el secreto del despliegue.
- [ ] T041 Revisión jurídica del texto de aceptación; hoy es un borrador y su versión lo dice.
- [ ] T042 Marcar para el asistente las demás recetas de `docs/manual/`, después de revisarlas.
- [ ] T043 Probar en QA que ningún intermediario junta los eventos de la respuesta.

## Lo que cambió frente al plan

| El plan decía | Quedó | Por qué |
|---|---|---|
| Contadores de topes en Redis | Se suman de los mensajes en cada pregunta | Una sola fuente; el volumen no pide un contador aparte |
| `TablaDeInforme` publica la consulta | La publica el cliente HTTP, por la ruta pedida | Sirve también a las pantallas que aún no usan el molde |
| Molde `PanelLateral` del kit sobre `SfSidebar` | Panel propio en `Components/Asistente` | No pesa en la descarga; la 040 puede sacarlo al kit si lo necesita |
| Tope duro sólo en la consola del proveedor | Además `Asistente:TopeGlobalMensualUsd` en el despliegue | El ERP se detiene solo y lo dice |
| Eventos `accion` y `uso` | No existen | Las acciones son del nivel 3; el uso se ve en las páginas de consumo |
| Resultado de las pruebas en `/saas/asistente` | Lo escribe el evaluador en la consola | Se corre a pedido, fuera del producto |

**Límite conocido del enmascarado**: cubre las columnas que cada lectura declara y los patrones de documento, correo y teléfono. Un nombre que el
usuario escriba a mano en su pregunta, y que no haya salido de una lectura, viaja como lo escribió. Lo debe decir el texto de aceptación.
