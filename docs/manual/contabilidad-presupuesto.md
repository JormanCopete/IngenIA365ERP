# Presupuesto: armarlo, proyectarlo y seguirlo

Ventana **Contabilidad → Presupuesto**. La versión completa está detrás del interruptor de ventanas nuevas `presupuesto`; sin él se ve la anterior, que
digita, copia, carga desde archivo y muestra la ejecución.

## Permisos

| Permiso | Para qué |
|---|---|
| `Accounting.Budget.View` | Ver el presupuesto, los escenarios y los informes. |
| `Accounting.Budget.Manage` | Digitar, copiar, armar escenarios, enviar para aprobación y explicar desviaciones. |
| `Accounting.Budget.Import` | Cargar el presupuesto o el histórico desde un archivo. |
| `Accounting.Budget.Approve` | Aprobar o devolver. Al aprobar otra versión se ve antes qué cambia con la anterior. |
| `Accounting.Budget.Configure` | Límites, responsables y vistas compartidas. |
| `Accounting.Reports.Export` | Descargar los informes en Excel, PDF o Word. |

## Armarlo

- **Digitar**: por mes, por trimestre o el total del año; se puede pegar desde Excel, cambiar en bloque y deshacer. Se guarda sólo lo que cambió.
- **Archivo**: la plantilla trae las cuentas o el presupuesto actual. Primero se revisa, sin guardar. «Actualizar» toca sólo las cuentas del archivo;
  «Reemplazar» retira las que no vienen. Un solo error impide cargar.
- **Copiar** otro año, con un ajuste en porcentaje.
- **Proyectar** (pestaña Escenarios): la base es lo ejecutado en uno o varios años; las reglas dicen, por clase, grupo o cuenta, con qué aumenta (IPC,
  salario mínimo, porcentaje o valor fijo). La regla más específica gana. Las empresas sin historia en el ERP la cargan desde un archivo.

Después de aprobado, cada cambio pide un motivo y crea otra versión.

## Los ocho informes

| Informe | Responde |
|---|---|
| Ejecución presupuestal | ¿Cómo vamos? |
| Mes a mes | Cada mes en su columna: ejecutado, presupuestado o diferencia. |
| Desviaciones | ¿Qué se salió?, con la explicación. Un clic en la cuenta la escribe. |
| Proyección de cierre | ¿Cómo terminamos el año?, según lo presupuestado o la tendencia. |
| Contra años anteriores | El presupuesto al lado de hasta cinco años ejecutados. |
| Por sucursal o centro | Una columna por cada uno; pasadas doce, las menores van juntas. |
| Comparativo | Qué cambió entre dos versiones, o contra un escenario. |
| Aprobado | El documento para el consejo, con supuestos y firmas. |

Van por meses completos de un solo año. «Columnas» elige cuáles y en qué orden; «Vistas» guarda filtros, opciones y columnas (no los meses). También se abren
desde **Informes contables** y el Centro de Reportes, con las opciones de siempre.

## Configuración (`PRE`)

| Parámetro | Defecto | Qué hace |
|---|---|---|
| `Presupuesto.ExigeOtroAprobador` | No | Quien elaboró o envió no puede aprobar. |
| `Presupuesto.UsaResponsables` | No | Cada responsable cambia sólo lo suyo, y se envía antes de aprobar. |
| `Presupuesto.UmbralDeAtencion` | 5 % | Desde qué diferencia desfavorable dice «Atención». |
| `Presupuesto.UmbralDeDesviacion` | 10 % | Desde cuál dice «Desviada». |
| `Presupuesto.DesviacionMinima` | 0 | Diferencias menores a estos pesos no se señalan. |
| `Presupuesto.Redondeo` | 1 | Redondeo con que empieza un escenario nuevo: pesos o miles. |

Con cualquiera de los dos primeros encendido, un cambio sobre lo aprobado queda en borrador y la versión aprobada sigue rigiendo hasta aprobar la nueva.

En el tablero de inicio salen los presupuestos por aprobar y cuántas cuentas se desviaron el mes pasado.
