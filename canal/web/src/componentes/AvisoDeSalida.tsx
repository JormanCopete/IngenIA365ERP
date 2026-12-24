import { useEffect, useRef, useState } from 'react'
import { obtenerPlataforma } from '../plataforma'
import { AvisoDeError } from './Formulario'
import './AvisoDeSalida.css'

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
  const ventana = useRef<HTMLDialogElement>(null)
  const [error, setError] = useState<unknown>(null)

  // Se cierra siempre con close(): el navegador devuelve el foco a donde estaba y avisa por onClose.
  useEffect(() => {
    if (ventana.current && !ventana.current.open) ventana.current.showModal()
  }, [])
  const cerrar = () => ventana.current?.close()

  const continuar = async () => {
    setError(null)
    try {
      await obtenerPlataforma().abrirEnlace(url)
      cerrar()
    } catch (e) {
      setError(e)
    }
  }

  return (
    <dialog ref={ventana} className="aviso-de-salida" aria-labelledby="aviso-de-salida-titulo" onClose={alCerrar}>
      <h2 id="aviso-de-salida-titulo">Vas a salir de Cuenta365</h2>
      <p>
        Vas a abrir <strong className="aviso-de-salida__dominio">{dominio}</strong>. Cuenta365 no controla ese sitio: no escribas allí la clave
        con la que ingresas aquí.
      </p>
      <AvisoDeError error={error} />
      <div className="fila-de-botones">
        <button type="button" className="boton boton--primario" onClick={() => void continuar()}>Continuar</button>
        <button type="button" className="boton boton--secundario" onClick={cerrar}>Quedarme aquí</button>
      </div>
    </dialog>
  )
}
