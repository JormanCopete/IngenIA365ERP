import { useEffect, useId, useState, type ReactNode } from 'react'
import './Ventana.css'

interface Props {
  titulo: string
  /** Se llama siempre que se cierra: por un botón, por Escape o por el gesto de volver. */
  alCerrar: () => void
  /** El contenido recibe cómo cerrarse. Lo primero por escribir lleva `data-foco`. */
  children: (cerrar: () => void) => ReactNode
}

/**
 * Ventana sobre la pantalla con el `<dialog>` del navegador: el foco queda adentro, Escape cierra y al cerrar vuelve a donde estaba. Se cierra
 * siempre con close(), y quien la abrió la quita al recibir `alCerrar`.
 */
export function Ventana({ titulo, alCerrar, children }: Props) {
  const [ventana, setVentana] = useState<HTMLDialogElement | null>(null)
  const idDelTitulo = useId()
  useEffect(() => {
    if (!ventana || ventana.open) return
    ventana.showModal()
    ventana.querySelector<HTMLElement>('[data-foco]')?.focus()
  }, [ventana])
  return (
    <dialog ref={setVentana} className="ventana" aria-labelledby={idDelTitulo} onClose={alCerrar}>
      <h2 id={idDelTitulo}>{titulo}</h2>
      {children(() => ventana?.close())}
    </dialog>
  )
}
