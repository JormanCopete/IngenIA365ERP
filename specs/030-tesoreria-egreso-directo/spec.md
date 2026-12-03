# 030 — Tesorería: egreso directo, una persona y bandeja de pagos

**Rama**: `feat/030-tesoreria-una-persona` · **Creada**: 2026-12-02 · **Estado**: construida, sin desplegar
**Base**: la 015 (Recaudo y Tesorería) y el diagnóstico de Tesorería del 2026-12-02 (PDF entregado al dueño).

**Entrada** (dueño, 2026-12-02): «Definitivamente no funciona bien la tesorería o no entiendo… parece que faltaran cosas o el flujo no es indicado y no es
fácil, parece tener muchos procesos muy aislados». Tras el diagnóstico: «sí, realiza todas las fases».

## Problema

1. **No hay un egreso directo.** Para pagar un servicio hay que causar en Contabilidad, convertir en Cuentas por pagar, armar un lote, enviarlo, aprobarlo,
   marcarlo enviado y registrar el resultado: siete pantallas, sin una que diga en cuál va.
2. **La segregación es fija.** Quien prepara un lote no lo aprueba ni descarga su archivo; la orden manual pide dos aprobadores distintos de quien la prepara.
   En una cooperativa donde una sola persona hace todo, el lote no sale nunca.
3. **Lo causado a mano sin documento cruce no aparece en Cuentas por pagar**: la consulta exigía cruce, y en el plan de la cooperativa ninguna cuenta 24 lo pide.
4. **Las pantallas están aisladas**: un lote aprobado no dice que sigue «generar el archivo» ni dónde; Resultados no filtra por lote.

## Requisitos

- **FR-001** Parámetro `TES/UnaPersonaHaceTodo` (Sí/No, **No** por defecto, con vigencia, en Parámetros de Tesorería). Encendido: quien prepara un lote o pide un
  traslado lo aprueba; descarga el archivo del lote; revisa las órdenes marcadas; registra el resultado aunque la cooperativa exija tercera persona; la orden
  manual queda aprobada con **una** aprobación, que puede dar quien la preparó. **El beneficiario nunca aprueba lo suyo.** El fondo de liquidez, los firmantes
  y la conciliación no cambian. Apagado, todo sigue como en la 015.
- **FR-002** La única puerta del motor de aprobaciones para estas excepciones es `ExcepcionesDeAutoaprobacion` (saldo inicial de inventario y Tesorería), leída
  una vez por petición; la regla fija `EvaluadorDePolitica.ValidarDecision` gana `admiteParticipantes`.
- **FR-003** Una cuenta por pagar causada en Contabilidad (comprobante del módulo contable, vivo, sin reversar) **sin documento cruce** se lista con su comprobante
  como clave (`CG#7`, `ClaveDeCuentaPorPagar`); la orden y el pago llevan esa clave como cruce y se restan; el débito del pago va a la cuenta donde quedó la deuda.
  Lo que llega de otro módulo sin cruce no se lista.
- **FR-004** Lotes dice el **siguiente paso** de cada lote con el enlace a la pantalla donde se hace; el diálogo ofrece «Armar y enviar a aprobación»; Resultados
  acepta `?lote=` y deja marcadas sus órdenes enviadas.
- **FR-005** **Egreso directo** (`/tesoreria/egresos`, permiso `Treasury.Payables.Pay`): beneficiario, concepto, cuenta de origen, forma (portal, archivo,
  cheque), imputación (cuentas de gasto con centro de costo, retenciones con base, contrapartida en una cuenta del rol «Cuentas por pagar contables») y envío.
  Encadena las APIs existentes —borrador y contabilización del comprobante, conversión en orden, lote, envío a aprobación, aprobación, envío por el portal y
  resultado con constancia— cada una con su permiso, su segregación y su auditoría. Si un paso falla, lo hecho queda y «Continuar» sigue desde ahí.
- **FR-006** **Bandeja de pagos** (`/tesoreria/bandeja`, `Treasury.Orders.View`): pestañas Por pagar (cuentas por pagar sin orden y órdenes recibidas,
  pendientes o listas, con sus motivos), En aprobación (lotes en borrador o por aprobar), Enviado (aprobados, con archivo o enviados) y Pagado (últimas 100), con
  el enlace a donde sigue cada una. No escribe nada.

## Fuera de alcance

- Un tipo de comprobante propio del egreso (se elige uno manual; `CG` por defecto).
- Egreso en efectivo desde Tesorería (sigue en Recaudo, `EG`).
- «Uso del fondo» del lote sigue como texto (pendiente del diagnóstico, punto 7).

## Criterios de éxito

- **SC-001** Con `UnaPersonaHaceTodo = Sí`, una sola persona registra un egreso por el portal de punta a punta en Egreso directo, sin otra pantalla.
- **SC-002** Con el parámetro en No, las pruebas de segregación de la 015 siguen verdes sin cambios.
- **SC-003** Una cuenta por pagar digitada en un `CG` sin cruce aparece en Cuentas por pagar y su pago la deja en cero.
