import { EnlaceDeOpcion } from './EnlaceDeOpcion'
import { Icono } from './Icono'
import type { Opcion, Zona } from './opciones'
import './Opciones.css'

interface Props {
  opciones: Opcion[]
  zona: Zona
}

/** Las opciones en cuadros: el inicio de la entidad, la zona pública y la personal. */
export function CuadrosDeOpciones({ opciones, zona }: Props) {
  return (
    <ul className="cuadros">
      {opciones.map((o) => (
        <li key={o.code}>
          <EnlaceDeOpcion opcion={o} zona={zona} className="cuadro">
            <span className="cuadro__icono"><Icono nombre={o.icon} /></span>
            <span className="cuadro__nombre">{o.name}</span>
          </EnlaceDeOpcion>
        </li>
      ))}
    </ul>
  )
}

/** Las opciones en renglones: el menú. */
export function RenglonesDeOpciones({ opciones, zona }: Props) {
  return (
    <ul className="renglones">
      {opciones.map((o) => (
        <li key={o.code}>
          <EnlaceDeOpcion opcion={o} zona={zona} className="renglon">
            <Icono nombre={o.icon} />
            <span className="renglon__nombre">{o.name}</span>
            {o.kind === 'Link' && <span className="renglon__nota">Otro sitio</span>}
          </EnlaceDeOpcion>
        </li>
      ))}
    </ul>
  )
}
