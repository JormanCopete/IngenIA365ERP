import { useLayoutEffect, useRef, type ClipboardEvent } from 'react'
import type { FieldError } from 'react-hook-form'
import { Campo } from '../../componentes/Formulario'
import { escribirValor, leerValor, leerValorPegado, posicionDelCursor } from './valor'

interface Props {
  etiqueta: string
  valor: number | null
  alCambiar: (valor: number | null) => void
  error?: FieldError | undefined
  ayuda?: string
  /** El primero que se escribe al abrir la ventana, en letra grande. */
  principal?: boolean
}

/** Un valor en pesos, con los puntos de miles puestos solos y sin mover el cursor de donde se está escribiendo. */
export function CampoDeValor({ etiqueta, valor, alCambiar, error, ayuda, principal = false }: Props) {
  const entrada = useRef<HTMLInputElement>(null)
  const aLaDerecha = useRef<number | null>(null)
  const texto = escribirValor(valor)

  // Sin lista de dependencias: si lo escrito no cambió el valor (una letra, un punto) también hay que devolver el cursor.
  useLayoutEffect(() => {
    if (aLaDerecha.current === null || !entrada.current) return
    const p = posicionDelCursor(entrada.current.value, aLaDerecha.current)
    aLaDerecha.current = null
    entrada.current.setSelectionRange(p, p)
  })

  const pegar = (e: ClipboardEvent<HTMLInputElement>) => {
    const pegado = leerValorPegado(e.clipboardData.getData('text'))
    const { selectionStart, selectionEnd, value } = e.currentTarget
    // Pegar dentro de un número a medio escribir sigue el camino de siempre; lo común es pegar el valor entero.
    if (pegado === null || (selectionStart !== 0 || selectionEnd !== value.length)) return
    e.preventDefault()
    aLaDerecha.current = 0
    alCambiar(pegado)
  }

  return (
    <Campo etiqueta={etiqueta} error={error} ayuda={ayuda}>
      {(p) => (
        <span className={principal ? 'valor valor--principal' : 'valor'}>
          <span aria-hidden="true">$</span>
          <input
            {...p}
            ref={entrada}
            className="campo__entrada"
            inputMode="numeric"
            autoComplete="off"
            placeholder="0"
            value={texto}
            onChange={(e) => {
              const { value, selectionStart } = e.target
              aLaDerecha.current = value.slice(selectionStart ?? value.length).replace(/\D/g, '').length
              alCambiar(leerValor(value))
            }}
            onPaste={pegar}
            {...(principal ? { 'data-foco': '' } : {})}
          />
        </span>
      )}
    </Campo>
  )
}
