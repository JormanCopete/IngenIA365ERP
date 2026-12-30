// Mis finanzas (feature 039, contracts/finanzas.md): lo que la persona registra, sólo suyo. Los saldos y los totales los calcula el servicio;
// aquí viven en la memoria de TanStack Query, nunca en el almacenamiento ni en el historial del navegador.
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import type { FieldError } from 'react-hook-form'
import { obtenerPlataforma } from '../plataforma'
import { api, ErrorDelCanal } from './api'
import { base64DeBlob } from './pagos'

export type ClaseDeMovimiento = 'expense' | 'income' | 'transfer'
export type ClaseDeCuenta = 'cash' | 'bank' | 'card' | 'savings' | 'other'
export type PeriodoDePresupuesto = 'weekly' | 'biweekly' | 'monthly' | 'yearly'
export type Frecuencia = 'daily' | 'weekly' | 'biweekly' | 'monthly' | 'bimonthly' | 'quarterly' | 'semiannual' | 'yearly'

export interface CuentaPropia {
  id: string
  name: string
  kind: ClaseDeCuenta
  openingBalance: number
  balance: number
  includeInBalance: boolean
  isDefault: boolean
  archived: boolean
}

export interface Categoria {
  id: string
  kind: 'expense' | 'income'
  name: string
  icon: string
  color: string
  archived: boolean
}

export interface Catalogo {
  accounts: CuentaPropia[]
  categories: Categoria[]
  icons: string[]
  colors: string[]
  /** El día de hoy según el servicio: con él se escogen los períodos y la fecha de lo nuevo. */
  today: string
}

/** Lo que comparten un movimiento y uno que se repite. */
export interface DatosDelMovimiento {
  kind: ClaseDeMovimiento
  amount: number
  accountId: string
  toAccountId: string | null
  categoryId: string | null
  note: string
}

export interface Movimiento extends DatosDelMovimiento {
  id: string
  date: string
  recurrenceId: string | null
  /** Si entra en las cifras del período: un traslado o una cuenta fuera del balance, no. */
  counts: boolean
}

export interface ParteDelResumen {
  categoryId: string
  kind: 'expense' | 'income'
  total: number
  count: number
}

export interface Presupuesto {
  id: string
  /** Nulo: todos los gastos. */
  categoryId: string | null
  period: PeriodoDePresupuesto
  amount: number
  alertPercent: number
  spent: number
  from: string
  to: string
}

export interface Resumen {
  income: number
  expense: number
  balance: number
  categories: ParteDelResumen[]
  accountsBalance: number
  recent: Movimiento[]
  budgets: Presupuesto[]
}

export interface Recurrente extends DatosDelMovimiento {
  id: string
  frequency: Frecuencia
  mode: 'auto' | 'remind'
  startsOn: string
  endsOn: string | null
  nextOn: string | null
  isActive: boolean
}

/** Un presupuesto que con este movimiento llegó a su aviso. */
export interface AlertaDePresupuesto {
  budgetId: string
  categoryId: string | null
  percent: number
}

export interface FiltrosDeMovimientos {
  from?: string | undefined
  to?: string | undefined
  kind?: string | undefined
  account?: string | undefined
  category?: string | undefined
  q?: string | undefined
  cursor?: string | undefined
}

export const VALOR_MAXIMO = 999_999_999_999
export const PRIMER_DIA = '2000-01-01'

export function conFiltros(ruta: string, filtros: object): string {
  const parametros = new URLSearchParams()
  for (const [nombre, valor] of Object.entries(filtros)) if (typeof valor === 'string' && valor !== '') parametros.set(nombre, valor)
  const texto = parametros.toString()
  return texto ? `${ruta}?${texto}` : ruta
}

export const finanzas = {
  catalogo: () => api.get<Catalogo>('/finances/catalog'),
  resumen: (from?: string, to?: string) => api.get<Resumen>(conFiltros('/finances/summary', { from, to })),
  movimientos: (f: FiltrosDeMovimientos) => api.get<{ entries: Movimiento[]; cursor: string }>(conFiltros('/finances/entries', f)),
  guardarMovimiento: (id: string, m: DatosDelMovimiento & { date: string }) =>
    api.put<{ budgetAlerts: AlertaDePresupuesto[] }>(`/finances/entries/${id}`, m),
  quitarMovimiento: (id: string) => api.delete<undefined>(`/finances/entries/${id}`),
  guardarCuenta: (id: string, c: Omit<CuentaPropia, 'id' | 'balance'>) => api.put<undefined>(`/finances/accounts/${id}`, c),
  quitarCuenta: (id: string) => api.delete<undefined>(`/finances/accounts/${id}`),
  guardarCategoria: (id: string, c: Omit<Categoria, 'id'>) => api.put<undefined>(`/finances/categories/${id}`, c),
  quitarCategoria: (id: string) => api.delete<undefined>(`/finances/categories/${id}`),
  presupuestos: () => api.get<{ budgets: Presupuesto[] }>('/finances/budgets'),
  guardarPresupuesto: (id: string, p: Pick<Presupuesto, 'categoryId' | 'period' | 'amount' | 'alertPercent'>) =>
    api.put<undefined>(`/finances/budgets/${id}`, p),
  quitarPresupuesto: (id: string) => api.delete<undefined>(`/finances/budgets/${id}`),
  recurrentes: () => api.get<{ recurrences: Recurrente[] }>('/finances/recurrences'),
  guardarRecurrente: (id: string, r: Omit<Recurrente, 'id' | 'nextOn'>) =>
    api.put<{ budgetAlerts: AlertaDePresupuesto[] }>(`/finances/recurrences/${id}`, r),
  quitarRecurrente: (id: string) => api.delete<undefined>(`/finances/recurrences/${id}`),
}

const TIPO_XLSX = 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet'

/** Baja en Excel los movimientos del período (sin fechas, todos) y las cuentas con su saldo. */
export async function descargarMisFinanzas(from?: string, to?: string): Promise<void> {
  const libro = await api.get<Blob>(conFiltros('/finances/export', { from, to }), { formato: 'archivo' })
  const nombre = ['mis-finanzas', from, to].filter(Boolean).join('_') + '.xlsx'
  await obtenerPlataforma().abrirDocumento(await base64DeBlob(libro), nombre, TIPO_XLSX)
}

/** Todo lo de Mis finanzas cuelga de esta clave: un cambio mueve saldos, totales y presupuestos, y se vuelve a pedir entero. */
export const CLAVE_FINANZAS = 'finanzas'

export function useCatalogo() {
  return useQuery({ queryKey: [CLAVE_FINANZAS, 'catalogo'], queryFn: finanzas.catalogo, staleTime: 60_000 })
}

/** Un cambio en Mis finanzas: al terminar se refresca lo que se ve. */
export function useCambio<TDatos, TResultado>(hacer: (datos: TDatos) => Promise<TResultado>, alTerminar?: (r: TResultado) => void) {
  const clienteDeConsultas = useQueryClient()
  return useMutation({
    mutationFn: hacer,
    onSuccess: (r) => {
      alTerminar?.(r)
      return clienteDeConsultas.invalidateQueries({ queryKey: [CLAVE_FINANZAS] })
    },
  })
}

/** Los errores de un formulario por el nombre del campo en el servicio. */
export type ErroresPorCampo = Record<string, string>

/** El servicio dice en qué campo está el problema (`data.campo`): se muestra allí y no arriba. */
export function erroresDelServicio(error: unknown): ErroresPorCampo {
  if (!(error instanceof ErrorDelCanal) || error.data === null || typeof error.data !== 'object') return {}
  const campo = (error.data as { campo?: unknown }).campo
  return typeof campo === 'string' ? { [campo]: error.message } : {}
}

/** Como lo pide `Campo`. */
export function errorDe(errores: ErroresPorCampo, campo: string): FieldError | undefined {
  const mensaje = errores[campo]
  return mensaje ? { type: 'validate', message: mensaje } : undefined
}
