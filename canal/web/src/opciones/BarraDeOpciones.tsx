import { NavLink } from 'react-router'
import { EnlaceDeOpcion } from './EnlaceDeOpcion'
import { Icono } from './Icono'
import type { Opcion } from './opciones'
import './Opciones.css'

/** Accesos rápidos que caben entre «Inicio» y «Menú» sin que el dedo se equivoque. */
const EN_LA_BARRA = 3

/** La barra de la entidad: abajo en el teléfono, bajo el encabezado en pantallas anchas. Lo demás está en el menú. */
export function BarraDeOpciones({ opciones }: { opciones: Opcion[] }) {
  return (
    <nav className="barra" aria-label="Accesos rápidos">
      <NavLink to="/cooperativa" end className="barra__opcion">
        <Icono nombre="home" />
        <span>Inicio</span>
      </NavLink>
      {opciones.filter((o) => o.quick).slice(0, EN_LA_BARRA).map((o) => (
        <EnlaceDeOpcion key={o.code} opcion={o} zona="entidad" className="barra__opcion">
          <Icono nombre={o.icon} />
          <span>{o.name}</span>
        </EnlaceDeOpcion>
      ))}
      <NavLink to="/menu" className="barra__opcion">
        <Icono nombre="menu" />
        <span>Menú</span>
      </NavLink>
    </nav>
  )
}
