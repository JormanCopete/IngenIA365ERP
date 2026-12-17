// Feature 033, I5: los servicios del vehículo (radio, app y los conceptos de recaudo que la cooperativa ofrezca). El catálogo
// lo arma el ERP en cada consulta; el pago va aparte de créditos, aportes y facturas, con un renglón por servicio.
import { useQuery } from '@tanstack/react-query'
import { api } from './api'
import type { Destino, ItemDelPago } from './pagos'

export type TipoDeServicio = 'Facturacion' | 'Recaudo'

export interface VehiculoDelCatalogo {
  placa: string
  numeroInterno: string
  lateral: string | null
  /** El precio de cada servicio de facturación, por código: el de la suscripción o el de la cooperativa. Sin precio no se paga. */
  preciosPorServicio: Record<string, number>
}

export interface ServicioDelCatalogo {
  codigo: string
  tipo: TipoDeServicio
  nombre: string
  valorMaximo: number | null
}

export interface CatalogoDeServicios {
  vehiculos: VehiculoDelCatalogo[]
  servicios: ServicioDelCatalogo[]
  /** Nulo: la cooperativa no publicó el pago de servicios; se muestran sin dejar pagarlos. */
  destino: Destino | null
}

export const servicios = {
  catalogo: () => api.get<CatalogoDeServicios>('/vehicle-services'),
}

export const claveDeServicios = (cooperativa: string | null) => ['servicios-del-vehiculo', cooperativa] as const

export function useServicios(cooperativa: string | null) {
  return useQuery({ queryKey: claveDeServicios(cooperativa), queryFn: servicios.catalogo, enabled: cooperativa !== null })
}

/** La clave del renglón: SERVICE:{F|R}:{código}:{vehículo}. El recaudo puede ir sin vehículo. */
export function claveDeServicio(tipo: TipoDeServicio, codigo: string, vehiculo: string | null): string {
  return `SERVICE:${tipo === 'Recaudo' ? 'R' : 'F'}:${codigo.trim().toUpperCase()}:${(vehiculo ?? '').trim()}`
}

/** Lo elegido para un renglón: el valor como texto, para validarlo al continuar. */
export interface RenglonElegido {
  servicio: ServicioDelCatalogo
  vehiculo: VehiculoDelCatalogo | null
  valor: string
}

/** El precio fijo del renglón para el vehículo, o null si no lo tiene. */
export function precioFijo(r: Pick<RenglonElegido, 'servicio' | 'vehiculo'>): number | null {
  const p = r.vehiculo?.preciosPorServicio[r.servicio.codigo]
  return p && p > 0 ? Math.round(p) : null
}

/** El servicio de facturación no tiene precio para el vehículo elegido: el valor lo pone la cooperativa, no el asociado. */
export function sinPrecio(r: Pick<RenglonElegido, 'servicio' | 'vehiculo'>): boolean {
  return r.servicio.tipo === 'Facturacion' && r.vehiculo !== null && precioFijo(r) === null
}

/** El valor del renglón en pesos enteros, o NaN. */
export function valorDelRenglon(r: RenglonElegido): number {
  const fijo = precioFijo(r)
  if (fijo !== null) return fijo
  if (r.servicio.tipo === 'Facturacion') return Number.NaN
  const limpio = r.valor.replace(/[.\s$]/g, '')
  return /^\d{1,12}$/.test(limpio) ? Number(limpio) : Number.NaN
}

export const SIN_PRECIO = 'Este servicio no tiene un precio para ese vehículo. Consulta con tu cooperativa.'

/** El problema del renglón, o null. */
export function problemaDelRenglon(r: RenglonElegido): string | null {
  if (r.servicio.tipo === 'Facturacion' && !r.vehiculo) return 'Elige el vehículo.'
  if (sinPrecio(r)) return SIN_PRECIO
  const v = valorDelRenglon(r)
  if (!Number.isFinite(v) || v <= 0) return 'Escribe un valor en pesos, sin decimales.'
  if (r.servicio.valorMaximo && v > Math.floor(r.servicio.valorMaximo)) return 'El valor supera el máximo de este servicio.'
  return null
}

/** Los ítems del pago: un renglón por servicio, siempre por su valor («exigible»). */
export function itemsDeServicios(renglones: RenglonElegido[]): ItemDelPago[] {
  return renglones.map((r) => ({
    conceptKey: claveDeServicio(r.servicio.tipo, r.servicio.codigo, r.vehiculo?.placa ?? null),
    modality: 'Due',
    amount: valorDelRenglon(r),
    prepaymentChoice: null,
  }))
}

/** La descripción que se muestra en el resumen. */
export function descripcionDelRenglon(r: Pick<RenglonElegido, 'servicio' | 'vehiculo'>): string {
  return r.vehiculo ? `${r.servicio.nombre} · ${r.vehiculo.placa}` : r.servicio.nombre
}
