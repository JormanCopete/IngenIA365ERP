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
  /** Los servicios que juntos cuestan menos para este vehículo. */
  combos?: ComboDelCatalogo[] | null
}

/** Un combo: se paga en un solo renglón, por su precio, y sale en una sola factura con el descuento. */
export interface ComboDelCatalogo {
  /** Los códigos de sus servicios unidos por «+». */
  codigo: string
  nombre: string
  codigos: string[]
  precioNormal: number
  precio: number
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

/** La clave del renglón elegido. */
export function claveDelRenglon(r: RenglonElegido): string {
  return claveDeServicio(r.servicio.tipo, r.servicio.codigo, r.vehiculo?.placa ?? null)
}

/** Un combo que aplica a lo elegido: el vehículo y las claves de los renglones que cubre. */
export interface ComboAplicado {
  combo: ComboDelCatalogo
  vehiculo: VehiculoDelCatalogo
  claves: string[]
}

/** Los combos que aplican solos: un vehículo con todos los servicios del combo en el pago. Gana el que más ahorra. */
export function combosAplicados(renglones: RenglonElegido[]): ComboAplicado[] {
  const libres = new Set(renglones.filter((r) => r.servicio.tipo === 'Facturacion' && r.vehiculo).map(claveDelRenglon))
  const vehiculos = [...new Map(renglones.flatMap((r) => (r.vehiculo ? [[r.vehiculo.placa, r.vehiculo] as const] : []))).values()]
  const aplicados: ComboAplicado[] = []
  for (const vehiculo of vehiculos) {
    const combos = [...(vehiculo.combos ?? [])].sort((a, b) => b.precioNormal - b.precio - (a.precioNormal - a.precio))
    for (const combo of combos) {
      const claves = combo.codigos.map((c) => claveDeServicio('Facturacion', c, vehiculo.placa))
      if (!claves.every((c) => libres.has(c))) continue
      claves.forEach((c) => libres.delete(c))
      aplicados.push({ combo, vehiculo, claves })
    }
  }
  return aplicados
}

/** Lo que se descuenta por un combo. */
export function descuentoDelCombo(c: ComboDelCatalogo): number {
  return Math.round(c.precioNormal) - Math.round(c.precio)
}

/** Un renglón del pago con la descripción que se muestra en el resumen. */
export interface RenglonDelPago {
  item: ItemDelPago
  descripcion: string
}

/** Los renglones del pago: uno por combo y uno por cada servicio suelto, siempre por su valor («exigible»). */
export function renglonesDelPago(renglones: RenglonElegido[]): RenglonDelPago[] {
  const item = (conceptKey: string, amount: number): ItemDelPago => ({ conceptKey, modality: 'Due', amount, prepaymentChoice: null })
  const aplicados = combosAplicados(renglones)
  const cubiertas = new Set(aplicados.flatMap((a) => a.claves))
  return [
    ...aplicados.map((a) => ({
      item: item(claveDeServicio('Facturacion', a.combo.codigo, a.vehiculo.placa), Math.round(a.combo.precio)),
      descripcion: `${a.combo.nombre} · ${a.vehiculo.placa}`,
    })),
    ...renglones
      .filter((r) => !cubiertas.has(claveDelRenglon(r)))
      .map((r) => ({ item: item(claveDelRenglon(r), valorDelRenglon(r)), descripcion: descripcionDelRenglon(r) })),
  ]
}

/** Los ítems del pago. */
export function itemsDeServicios(renglones: RenglonElegido[]): ItemDelPago[] {
  return renglonesDelPago(renglones).map((r) => r.item)
}

/** La descripción que se muestra en el resumen. */
export function descripcionDelRenglon(r: Pick<RenglonElegido, 'servicio' | 'vehiculo'>): string {
  return r.vehiculo ? `${r.servicio.nombre} · ${r.vehiculo.placa}` : r.servicio.nombre
}
