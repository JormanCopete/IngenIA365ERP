import { useState, type ReactNode } from 'react'
import { NavLink } from 'react-router'
import { AvisoDeSalida } from '../componentes/AvisoDeSalida'
import { destinoDe, type Opcion, type Zona } from './opciones'

interface Props {
  opcion: Opcion
  zona: Zona
  className: string
  children: ReactNode
}

/** Lo que abre una opción: su pantalla, o el aviso de salida si es un enlace a otro sitio. */
export function EnlaceDeOpcion({ opcion, zona, className, children }: Props) {
  const [saliendo, setSaliendo] = useState(false)
  const destino = destinoDe(opcion, zona)
  if (!destino) return null
  if (destino.tipo === 'ruta') {
    return <NavLink to={destino.ruta} className={className}>{children}</NavLink>
  }
  return (
    <>
      <button type="button" className={className} aria-haspopup="dialog" onClick={() => setSaliendo(true)}>{children}</button>
      {saliendo && <AvisoDeSalida url={destino.url} dominio={destino.dominio} alCerrar={() => setSaliendo(false)} />}
    </>
  )
}
