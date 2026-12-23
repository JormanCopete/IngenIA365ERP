import { useState } from 'react'
import { AvisoDeError } from '../../componentes/Formulario'

interface Props {
  /** «este gasto», «esta cuenta». */
  que: string
  consecuencia?: string
  borrar: () => void
  ocupado: boolean
  error: unknown
}

/** Borrar pide un segundo toque en el mismo sitio: no se deshace. */
export function BotonDeBorrar({ que, consecuencia, borrar, ocupado, error }: Props) {
  const [preguntando, setPreguntando] = useState(false)
  return (
    <div className="borrar">
      {preguntando ? (
        <div role="group" aria-label={`Borrar ${que}`}>
          <p>¿Borrar {que}? {consecuencia ?? 'No se puede deshacer.'}</p>
          <p className="fila-de-botones">
            <button type="button" className="boton boton--peligro" onClick={borrar} disabled={ocupado}>Sí, borrar</button>
            <button type="button" className="boton boton--enlace" onClick={() => setPreguntando(false)}>No</button>
          </p>
        </div>
      ) : (
        <button type="button" className="boton boton--enlace" onClick={() => setPreguntando(true)}>Borrar {que}</button>
      )}
      <AvisoDeError error={error} />
    </div>
  )
}
