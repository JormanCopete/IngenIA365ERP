// Lo que se está escribiendo de un movimiento (o de uno que se repite) y su revisión. El servicio revisa lo mismo.
import {
  PRIMER_DIA, VALOR_MAXIMO, type Catalogo, type ClaseDeMovimiento, type DatosDelMovimiento, type ErroresPorCampo,
} from '../../servicios/finanzas'
import { esDia } from './periodo'

export const GASTO = 'expense'
export const INGRESO = 'income'
export const TRASLADO = 'transfer'

export const LARGO_DE_NOTA = 200

export const CLASES: { clase: ClaseDeMovimiento; nombre: string }[] = [
  { clase: GASTO, nombre: 'Gasto' },
  { clase: INGRESO, nombre: 'Ingreso' },
  { clase: TRASLADO, nombre: 'Traslado' },
]

export interface BorradorDeMovimiento extends Omit<DatosDelMovimiento, 'amount'> {
  amount: number | null
}

/** Uno nuevo sale de la cuenta predeterminada: sin tocar nada más bastan el valor y la categoría. */
export function borradorNuevo(kind: ClaseDeMovimiento, catalogo: Catalogo): BorradorDeMovimiento {
  const cuenta = catalogo.accounts.find((c) => c.isDefault) ?? catalogo.accounts.find((c) => !c.archived)
  return { kind, amount: null, accountId: cuenta?.id ?? '', toAccountId: null, categoryId: null, note: '' }
}

/** Al cambiar entre gasto, ingreso y traslado no queda la categoría ni la cuenta de destino de lo otro. */
export function cambiarClaseDe<T extends BorradorDeMovimiento>(b: T, kind: ClaseDeMovimiento): T {
  return b.kind === kind ? b : { ...b, kind, categoryId: null, toAccountId: null }
}

export function revisarMovimiento(b: BorradorDeMovimiento): ErroresPorCampo {
  const errores: ErroresPorCampo = {}
  if (b.amount === null || b.amount < 1) errores.amount = 'Escribe un valor mayor que cero.'
  else if (b.amount > VALOR_MAXIMO) errores.amount = 'El valor es demasiado grande.'
  if (b.accountId === '') errores.accountId = 'Escoge una cuenta de la lista.'
  if (b.kind === TRASLADO) {
    if (!b.toAccountId || b.toAccountId === b.accountId) errores.toAccountId = 'Escoge a qué cuenta pasa el dinero.'
  } else if (!b.categoryId) errores.categoryId = 'Escoge una categoría.'
  if (b.note.trim().length > LARGO_DE_NOTA) errores.note = 'La nota es demasiado larga.'
  return errores
}

export function revisarFecha(date: string, hoy: string): ErroresPorCampo {
  if (!esDia(date) || date < PRIMER_DIA) return { date: 'Escribe una fecha válida.' }
  if (date > hoy) return { date: 'La fecha no puede ser posterior a hoy. Para algo que viene, prográmalo en Recurrentes.' }
  return {}
}

/** Lo que se manda, ya revisado. */
export function datosDe(b: BorradorDeMovimiento): DatosDelMovimiento {
  const traslado = b.kind === TRASLADO
  return {
    kind: b.kind,
    amount: b.amount ?? 0,
    accountId: b.accountId,
    toAccountId: traslado ? b.toAccountId : null,
    categoryId: traslado ? null : b.categoryId,
    note: b.note.trim(),
  }
}
