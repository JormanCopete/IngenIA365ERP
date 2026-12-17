import { describe, expect, it } from 'vitest'
import {
  claveDeServicio,
  itemsDeServicios,
  problemaDelRenglon,
  SIN_PRECIO,
  type RenglonElegido,
  type ServicioDelCatalogo,
  type VehiculoDelCatalogo,
} from './servicios'

const radio: ServicioDelCatalogo = { codigo: 'RADIO', tipo: 'Facturacion', nombre: 'Radio', valorMaximo: null }
const soat: ServicioDelCatalogo = { codigo: 'SOAT', tipo: 'Recaudo', nombre: 'SOAT', valorMaximo: 500000 }
const taxi: VehiculoDelCatalogo = { placa: 'ABC123', numeroInterno: '15', lateral: '245', preciosPorServicio: { RADIO: 85000 } }

describe('servicios del vehículo', () => {
  it('arma la clave del renglón', () => {
    expect(claveDeServicio('Facturacion', 'radio', 'ABC123')).toBe('SERVICE:F:RADIO:ABC123')
    expect(claveDeServicio('Recaudo', 'SOAT', null)).toBe('SERVICE:R:SOAT:')
  })

  it('toma el precio del vehículo en facturación y el valor escrito en recaudo', () => {
    const renglones: RenglonElegido[] = [
      { servicio: radio, vehiculo: taxi, valor: '' },
      { servicio: soat, vehiculo: null, valor: '350.000' },
    ]
    expect(itemsDeServicios(renglones)).toEqual([
      { conceptKey: 'SERVICE:F:RADIO:ABC123', modality: 'Due', amount: 85000, prepaymentChoice: null },
      { conceptKey: 'SERVICE:R:SOAT:', modality: 'Due', amount: 350000, prepaymentChoice: null },
    ])
  })

  it('un servicio facturable sin precio no se paga, aunque se escriba un valor', () => {
    const rastreo: ServicioDelCatalogo = { codigo: 'RASTREO', tipo: 'Facturacion', nombre: 'Rastreo', valorMaximo: null }
    expect(problemaDelRenglon({ servicio: rastreo, vehiculo: taxi, valor: '1000' })).toBe(SIN_PRECIO)
    expect(itemsDeServicios([{ servicio: rastreo, vehiculo: taxi, valor: '1000' }])[0]?.amount).toBeNaN()
  })

  it('pide el vehículo en facturación y respeta el máximo', () => {
    expect(problemaDelRenglon({ servicio: radio, vehiculo: null, valor: '1000' })).toBe('Elige el vehículo.')
    expect(problemaDelRenglon({ servicio: soat, vehiculo: null, valor: '600000' })).toBe('El valor supera el máximo de este servicio.')
    expect(problemaDelRenglon({ servicio: soat, vehiculo: null, valor: '12,5' })).toBe('Escribe un valor en pesos, sin decimales.')
    expect(problemaDelRenglon({ servicio: soat, vehiculo: null, valor: '350000' })).toBeNull()
  })
})
