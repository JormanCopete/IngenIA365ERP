import { useState } from 'react'
import { obtenerPlataforma } from '../plataforma'
import { AvisoDeError } from './Formulario'
import { Ventana } from './Ventana'

interface Props {
  url: string
  dominio: string
  alCerrar: () => void
}

/**
 * Antes de abrir un enlace de una entidad o de la plataforma: dice que se sale de Cuenta365 y a qué dominio (contracts/opciones.md §D). La
 * persona decide; quedarse es lo que hace Escape.
 */
export function AvisoDeSalida({ url, dominio, alCerrar }: Props) {
  const [error, setError] = useState<unknown>(null)

  const continuar = async (cerrar: () => void) => {
    setError(null)
    try {
      await obtenerPlataforma().abrirEnlace(url)
      cerrar()
    } catch (e) {
      setError(e)
    }
  }

  return (
    <Ventana titulo="Vas a salir de Cuenta365" alCerrar={alCerrar}>
      {(cerrar) => (
        <>
          <p>
            Vas a abrir <strong className="texto-largo">{dominio}</strong>. Cuenta365 no controla ese sitio: no escribas allí la clave con la que
            ingresas aquí.
          </p>
          <AvisoDeError error={error} />
          <div className="fila-de-botones">
            <button type="button" className="boton boton--primario" onClick={() => void continuar(cerrar)}>Continuar</button>
            <button type="button" className="boton boton--secundario" onClick={cerrar}>Quedarme aquí</button>
          </div>
        </>
      )}
    </Ventana>
  )
}
