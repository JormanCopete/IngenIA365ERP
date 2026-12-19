# Feature 037 — Auxiliar por usuario y módulo

**Estado**: aprobada por el dueño el 2026-12-19 («Realiza todo completo»), con los ejemplos en PDF revisados.
**Módulo**: Contabilidad → Informes. **Rama**: `037-auxiliar-por-usuario-y-modulo`.

## Problema

En las cooperativas la cuenta contable de caja no sólo la mueven Recaudo y Comercial (lo que el cajero arquea): también las notas de
ajuste de Cartera y los comprobantes manuales de Contabilidad. Al cerrar la caja nadie ve, en un solo sitio, qué módulo y qué usuario
movió esa cuenta, y el arqueo no cuadra con el saldo contable sin que se sepa por qué.

Se evaluó meter en el cierre de caja todo lo que mueva la cuenta de caja y se descartó: el arqueo cuenta lo que el cajero recibió y
entregó; un comprobante manual o una nota de ajuste no tiene sesión ni cajero, la hace otra persona, y Recaudo no lee la contabilidad
(cada módulo habla con Contabilidad sólo por su puerta). La respuesta es un informe de Contabilidad.

## Lo que se construye

Un informe contable, «Auxiliar por usuario y módulo», que sirve para cualquier cuenta (caja, bancos, puentes…):

1. **Filtros**: fecha (día o rango, con un tope parametrizable por cooperativa), cuentas (desde/hasta, o una lista de códigos), oficina,
   usuarios (lista), módulos (incluir o excluir; atajo «Fuera de Recaudo y Comercial»), tipo de comprobante y tercero.
2. **Agrupamientos** flexibles: hasta tres niveles en el orden que se elija entre Cuenta, Día, Usuario, Módulo, Tipo de comprobante,
   Oficina y Tercero.
3. **Nivel de detalle**: resumen (grupos y totales), detalle por comprobante o detalle por línea.
4. **Columnas opcionales** del detalle: tercero, descripción, documento cruce, centro de costo, oficina y hora de registro.
5. **Resúmenes** opcionales al final: por módulo y por usuario (débitos, créditos y neto).
6. **Vistas rápidas** fijas (las del PDF de ejemplos) y **vistas guardadas** por usuario (nombre + filtros y agrupamientos, sin fechas).
7. **Exportar** a Excel (grupos plegables), PDF y Word con el diseño del estado de cuenta y del informe diario de ventas.

## Reglas que no se negocian

- **Una sola tabla**: el servidor filtra, agrupa, suma y arma saldos; la pantalla y los tres archivos muestran esa misma tabla. La
  pantalla no suma ni agrupa (guía de `Pages/Contabilidad`).
- **Se lee por el punto único** `MovimientosContables`: sólo lo contabilizado, con el alcance de sucursal de quien consulta.
- **El saldo es de la cuenta, no del usuario.** Saldo inicial y final sólo en los grupos de Cuenta (y Cuenta → Día cuando no hay filtro
  de usuario, módulo, tipo ni tercero). En los demás grupos va el movimiento: débitos, créditos y neto (neto = débito − crédito).
- **Con filtro de usuario, módulo, tipo o tercero** no hay saldo corrido: el informe trae el bloque «Referencia de la cuenta» (saldo
  inicial real, lo filtrado, lo movido por los demás y el saldo final real).
- **El usuario** es el que registró el comprobante (`RegisteredBy`: el cajero en lo que viene de Recaudo y Comercial, no el proceso).
- **El módulo** es el `OriginModule` del comprobante, con el nombre de `ModuloContable`.
- **El tope del rango** es `Accounting.UserModuleLedger.MaxRangeMonths` (COR_SystemSettings, 12 de fábrica, de 1 a 60).
- **En pantalla** el detalle se corta en 5.000 filas con aviso («exporte para verlo completo»); los archivos llevan todo.
- Permisos: los de siempre (`Accounting.Reports.View` para ver y `Accounting.Reports.Export` para archivos). Cada exportación se audita.
- Sin migración. No cambia Recaudo, Comercial ni Cartera.

## Escenarios de aceptación

1. Con los datos del ejemplo 1 (dos cajas, cuatro módulos) el resumen por módulo da los mismos saldos iniciales, movimientos y saldos
   finales que el PDF, y el total de las cuentas cuadra.
2. Agrupado por cuenta → usuario → módulo, el neto de cada usuario suma el movimiento de la cuenta.
3. Detalle por comprobante de una caja en un día: saldo inicial, cada comprobante con su saldo corrido y saldo final.
4. Con «Fuera de Recaudo y Comercial», sólo salen los comprobantes de los demás módulos, con su subtotal por usuario y el total.
5. Con un usuario elegido: sus comprobantes y el bloque «Referencia de la cuenta» cuadran con el saldo final real.
6. Agrupado por cuenta → día: saldo inicial y final de cada día encadenados.
7. Un rango mayor que el tope responde `Accounting.Report.RangeTooLong` con el tope en meses.
8. El Excel, el PDF y el Word traen las mismas filas, niveles y totales que la pantalla.
9. Una vista guardada vuelve a cargar los mismos filtros y agrupamientos; una vista con una clave que no existe no se guarda.
