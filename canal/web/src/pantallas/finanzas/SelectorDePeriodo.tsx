import { useSearchParams } from 'react-router'
import { Icono } from '../../opciones/Icono'
import { PRIMER_DIA } from '../../servicios/finanzas'
import { cambiarClase, escribirPeriodo, leerPeriodo, nombreDelPeriodo, periodoVecino, PERIODOS, type ClaseDePeriodo, type Periodo } from './periodo'

/** El período que se mira vive en la dirección: volver atrás y compartir pantallas entre tablero y movimientos lo conservan. */
export function usePeriodo(hoy: string | undefined) {
  const [parametros, setParametros] = useSearchParams()
  const periodo = hoy ? leerPeriodo(parametros, hoy) : null
  const cambiar = (p: Periodo) =>
    setParametros((actuales) => {
      const nuevos = new URLSearchParams(actuales)
      for (const nombre of ['ver', 'desde', 'hasta']) nuevos.delete(nombre)
      for (const [nombre, valor] of Object.entries(escribirPeriodo(p))) nuevos.set(nombre, valor)
      return nuevos
    }, { replace: true })
  return { periodo, cambiar }
}

export function SelectorDePeriodo({ periodo: p, hoy, cambiar }: { periodo: Periodo; hoy: string; cambiar: (p: Periodo) => void }) {
  const [antes, despues] = [periodoVecino(p, -1, hoy), periodoVecino(p, 1, hoy)]
  const nombre = nombreDelPeriodo(p, hoy)
  return (
    <div className="periodo">
      <label className="periodo__clase">
        <span className="solo-lectores">Ver por</span>
        <select className="campo__entrada" value={p.clase} onChange={(e) => cambiar(cambiarClase(p, e.target.value as ClaseDePeriodo, hoy))}>
          {PERIODOS.map((x) => <option key={x.clase} value={x.clase}>{x.nombre}</option>)}
        </select>
      </label>
      {p.clase === 'rango' ? (
        <div className="periodo__rango">
          <label>
            <span className="solo-lectores">Desde</span>
            <input type="date" className="campo__entrada" min={PRIMER_DIA} max={p.hasta} value={p.desde ?? ''}
              onChange={(e) => e.target.value && cambiar({ ...p, desde: e.target.value, hasta: (p.hasta ?? hoy) < e.target.value ? e.target.value : p.hasta })} />
          </label>
          <label>
            <span className="solo-lectores">Hasta</span>
            <input type="date" className="campo__entrada" min={p.desde} max={hoy} value={p.hasta ?? ''}
              onChange={(e) => e.target.value && cambiar({ ...p, hasta: e.target.value, desde: (p.desde ?? hoy) > e.target.value ? e.target.value : p.desde })} />
          </label>
        </div>
      ) : (
        <div className="periodo__pasos">
          {p.clase !== 'todo' && (
            <button type="button" className="boton boton--icono" aria-label="Período anterior" disabled={!antes} onClick={() => antes && cambiar(antes)}>
              <Icono nombre="left" />
            </button>
          )}
          <span className="periodo__nombre" aria-live="polite">{nombre}</span>
          {p.clase !== 'todo' && (
            <button type="button" className="boton boton--icono" aria-label="Período siguiente" disabled={!despues} onClick={() => despues && cambiar(despues)}>
              <Icono nombre="right" />
            </button>
          )}
        </div>
      )}
    </div>
  )
}
