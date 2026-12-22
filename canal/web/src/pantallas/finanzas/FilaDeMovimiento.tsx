import { Icono } from '../../opciones/Icono'
import { pesos } from '../../servicios/conceptos'
import type { Catalogo, DatosDelMovimiento, Movimiento } from '../../servicios/finanzas'
import { INGRESO, TRASLADO } from './movimiento'
import { estiloDelColor, retratoDe } from './nombres'

/** El signo va escrito: el color solo no dice si entró o salió. */
export function valorConSigno({ kind, amount }: Pick<DatosDelMovimiento, 'kind' | 'amount'>): string {
  if (kind === TRASLADO) return pesos(amount)
  return `${kind === INGRESO ? '+' : '−'} ${pesos(amount)}`
}

interface Props {
  movimiento: Movimiento
  catalogo: Catalogo
  alTocar: () => void
  /** La fecha, donde la lista no va por días. */
  cuando?: string
}

export function FilaDeMovimiento({ movimiento: m, catalogo, alTocar, cuando }: Props) {
  const r = retratoDe(m, catalogo)
  const detalle = [cuando, r.cuenta, m.note, m.recurrenceId && 'Se registró solo', !m.counts && m.kind !== TRASLADO && 'No suma en el balance']
  return (
    <button type="button" className="renglon movimiento" onClick={alTocar}>
      <span className="ficha" style={estiloDelColor(r.color)}><Icono nombre={r.icono} /></span>
      <span className="renglon__nombre">
        {r.nombre}
        <span className="movimiento__detalle">{detalle.filter(Boolean).join(' · ')}</span>
      </span>
      <strong className="movimiento__valor">{valorConSigno(m)}</strong>
    </button>
  )
}
