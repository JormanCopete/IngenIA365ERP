import { NavLink } from 'react-router'
import { Icono } from '../../opciones/Icono'
import '../../opciones/Opciones.css'

const DESTINOS = [
  { a: '/finanzas', nombre: 'Resumen', icono: 'chart' },
  { a: '/finanzas/movimientos', nombre: 'Movimientos', icono: 'receipt' },
  { a: '/finanzas/presupuestos', nombre: 'Presupuestos', icono: 'coins' },
  { a: '/finanzas/recurrentes', nombre: 'Recurrentes', icono: 'repeat' },
  { a: '/finanzas/ajustes', nombre: 'Ajustes', icono: 'tools' },
]

/** La barra de Mis finanzas, donde va la de la entidad. */
export function BarraDeFinanzas() {
  return (
    <nav className="barra barra--a-la-medida" aria-label="Mis finanzas">
      {DESTINOS.map((d) => (
        <NavLink key={d.a} to={d.a} end className="barra__opcion">
          <Icono nombre={d.icono} />
          <span>{d.nombre}</span>
        </NavLink>
      ))}
    </nav>
  )
}
