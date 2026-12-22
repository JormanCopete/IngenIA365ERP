import { Icono } from '../../opciones/Icono'
import { pesos } from '../../servicios/conceptos'
import type { Presupuesto } from '../../servicios/finanzas'

export type EstadoDelPresupuesto = 'bien' | 'cerca' | 'pasado'

/** Cómo va: «pasado» sólo si gastó más de lo que puso; justo en el tope todavía cumplió. */
export function estadoDelPresupuesto({ spent, amount, alertPercent }: Pick<Presupuesto, 'spent' | 'amount' | 'alertPercent'>): EstadoDelPresupuesto {
  if (spent > amount) return 'pasado'
  return spent * 100 >= amount * alertPercent ? 'cerca' : 'bien'
}

export function MedidorDePresupuesto({ nombre, presupuesto: p }: { nombre: string; presupuesto: Presupuesto }) {
  const estado = estadoDelPresupuesto(p)
  const resta = p.amount - p.spent
  const texto = estado === 'pasado' ? `Te pasaste por ${pesos(-resta)}` : resta === 0 ? 'Llegaste al tope' : `Te quedan ${pesos(resta)}`
  return (
    <div className={`medidor medidor--${estado}`}>
      <div className="medidor__cifras">
        <strong>{nombre}</strong>
        <span>{pesos(p.spent)} de {pesos(p.amount)}</span>
      </div>
      <div className="medidor__riel" role="meter" aria-label={`Gastado de ${nombre}`} aria-valuemin={0} aria-valuemax={p.amount}
        aria-valuenow={Math.min(p.spent, p.amount)} aria-valuetext={`${pesos(p.spent)} de ${pesos(p.amount)}`}>
        <span className="medidor__barra" style={{ inlineSize: `${Math.min(100, (p.spent / p.amount) * 100)}%` }} />
      </div>
      <span className="medidor__estado">
        {estado !== 'bien' && <Icono nombre="warning" />}
        {texto}
      </span>
    </div>
  )
}
