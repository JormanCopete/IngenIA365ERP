# Auxiliar por usuario y módulo

**Dónde**: Contabilidad › Consultas e informes › *Auxiliar por usuario y módulo* (`/contabilidad/auxiliar-por-usuario`), y su tarjeta en el
Centro de Reportes. Permisos: `Accounting.Reports.View` para ver y `Accounting.Reports.Export` para Excel, PDF y Word. Feature 037.

## Para qué sirve

Dice qué movió una cuenta —la caja, un banco, un puente— y **quién** lo movió y **desde qué módulo**, en un día o un rango: con qué saldo
empezó, qué entró y salió por Recaudo, Comercial (Inventario), las notas de ajuste de Cartera, los comprobantes manuales de Contabilidad y
los demás módulos, y con qué saldo terminó. Sirve de anexo al cierre de caja: el arqueo cuenta lo que pasó por la caja; este informe dice
qué más movió la cuenta contable de esa caja.

## Cómo se usa

1. Elija las **fechas** (un día o un rango; el tope lo pone la cooperativa) y la **cuenta**: «Cuenta desde» sola es esa cuenta y lo que
   cuelga de ella; con «hasta» es un rango; «Cuentas sueltas» son códigos exactos separados por coma.
2. Si quiere, filtre por **usuarios**, **módulos** (o *excluya* los elegidos: con Recaudo e Inventario queda lo que no vino de la caja) y
   **tipo de comprobante**.
3. Elija cómo **agrupar** (hasta tres niveles: cuenta, día, usuario, módulo, tipo de comprobante, oficina, tercero) y el **detalle**:
   resumen, por comprobante o por línea, con las columnas que quiera ver.
4. Pulse **Consultar**. Los grupos se abren y se cierran; un clic en un comprobante lo abre y un clic en una cuenta lleva al libro auxiliar.
5. **Excel, PDF y Word** traen la misma tabla, completa (en pantalla el detalle se corta en 5.000 renglones y lo avisa). En Excel los grupos
   quedan plegables.

Las **vistas rápidas** traen los agrupamientos de uso diario (por módulo, comprobantes de la caja, por día, por usuario y módulo, fuera de
Recaudo y Comercial…). **Guardar vista** guarda los filtros y agrupamientos con un nombre (no las fechas), hasta diez por usuario.

## Cómo se leen los saldos

- **El saldo es de la cuenta**, de todos los usuarios y módulos. Por eso el saldo inicial y final sólo salen en el grupo de **cuenta** (y en
  el de **día** debajo de la cuenta), y el saldo corrido del detalle sólo cuando el detalle cuelga de la cuenta o del día.
- Los grupos de usuario, módulo y demás muestran el **movimiento**: débitos, créditos y **neto** (débito − crédito).
- **Con filtro** de usuario, módulo, tipo o tercero el saldo de la cuenta ya no sale de lo que se ve: el informe trae el bloque
  **«Referencia de las cuentas»** con el saldo inicial real, lo filtrado, lo que movieron los demás y el saldo final real. Si los demás
  también movieron la cuenta, la fila sale en ámbar.
- El **usuario** es quien registró el comprobante: en lo que viene de Recaudo y Comercial, el cajero. El **módulo** es el que originó el
  comprobante.

## Lo que configura la cooperativa

- `Accounting.UserModuleLedger.MaxRangeMonths` (Parámetros del sistema, módulo ACC): cuántos meses puede abarcar el informe, de 1 a 60;
  **12** de fábrica.
- Para que la cuenta de caja sólo la muevan Recaudo y Comercial, en el plan de cuentas se marcan en la cuenta sólo esos módulos («aplica
  a»): los demás comprobantes la rechazan al contabilizar.

## Para quien mantiene

- Servidor: `Application/Accounting/Reports/AuxiliarPorUsuario/`. `ArmadorDelAuxiliar` es puro (toda regla de saldos vive ahí y la prueban
  `ArmadorDelAuxiliarTests` con cifras hechas a mano); `UserModuleLedgerQuery` lee por `MovimientosContables`. Rutas
  `GET /api/reports/accounting/user-module-ledger` y `.../options`.
- Las filas del informe llevan `Nivel` y `Clase` (`FilaExportable`): los tres exportadores del diseño compuesto los pintan.
- Pantalla: `Pages/Contabilidad/AuxiliarPorUsuario.razor` sobre `ConsultaDelAuxiliar` y el componente del kit `TablaDeInforme`
  (`SfTreeGrid`). Los catálogos de la pantalla y del dominio los vigila `LosCatalogosDelAuxiliarSonLosMismos`.
