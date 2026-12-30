// Package finanzas: «Mis finanzas» (feature 039, M2; FR-022 a FR-030). Lo que la persona anota de su propio dinero: cuentas, ingresos, gastos,
// traslados, presupuestos y lo que se repite. Es sólo de ella: no va a ninguna empresa ni al ERP, y se borra cuando ella lo borra.
//
// Reglas que se repiten en todo el paquete:
//   - El identificador lo pone la app y PUT crea o cambia: repetirlo por mala señal no duplica.
//   - Todo cambio toma primero la fila de la cuenta (LockAccount): dos cambios de la misma persona van uno detrás del otro.
//   - Las cifras se suman siempre; no hay saldos guardados.
//   - «Hoy» es el día en Colombia.
package finanzas
